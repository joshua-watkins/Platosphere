using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Platosphere.Gui.Tests
{
    /// <summary>
    /// A running copy of the app, driven through UI Automation. Disposing it closes the app, killing it if it
    /// doesn't close by itself.
    /// </summary>
    internal sealed class AppSession : IDisposable
    {
        /// <summary>How long to wait for the app to show something before failing.</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly Process process;

        public AutomationElement Window { get; }

        private AppSession(Process process, AutomationElement window)
        {
            this.process = process;
            Window = window;
        }

        /// <summary>
        /// The app's .exe: the one the PLATOSPHERE_APP_UNDER_TEST environment variable names, such as the trimmed
        /// build the installer publishes (pub\obj\x64\Debug\publish\Application\Platosphere.exe), or else the one
        /// the build recorded.
        /// </summary>
        public static string ExePath => Environment.GetEnvironmentVariable("PLATOSPHERE_APP_UNDER_TEST") is { Length: > 0 } path
            ? path
            : typeof(AppSession).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "AppUnderTest").Value;

        /// <summary>
        /// Starts the app, optionally with a file to open, and waits for its window. The app keeps its own files
        /// (the recent worlds list) in <paramref name="dataFolder"/>, so tests never touch the user's.
        /// </summary>
        public static AppSession Launch(string dataFolder, string file = null)
        {
            ProcessStartInfo start = new ProcessStartInfo(ExePath) { UseShellExecute = false };
            start.Environment["PLATOSPHERE_DATA_FOLDER"] = dataFolder;
            if (file != null)
                start.ArgumentList.Add(file);
            Process process = Process.Start(start);
            try
            {
                IntPtr handle = Poll(() =>
                {
                    process.Refresh();
                    if (process.HasExited)
                        Assert.Fail($"The app exited at start-up with code {process.ExitCode}.");
                    return process.MainWindowHandle;
                }, h => h != IntPtr.Zero, "the app's window");
                return new AppSession(process, AutomationElement.FromHandle(handle));
            }
            catch
            {
                Kill(process);
                throw;
            }
        }

        public bool HasExited
        {
            get { process.Refresh(); return process.HasExited; }
        }

        /// <summary>Waits for <paramref name="read"/> to return a value that passes <paramref name="isDone"/>.</summary>
        public static T Poll<T>(Func<T> read, Func<T, bool> isDone, string what)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                T value = read();
                if (isDone(value))
                    return value;
                if (elapsed.Elapsed > Timeout)
                    Assert.Fail($"Timed out waiting for {what}.");
                Thread.Sleep(100);
            }
        }

        public AutomationElement FindByName(string name) => Find(AutomationElement.NameProperty, name);

        public AutomationElement FindById(string automationId) => Find(AutomationElement.AutomationIdProperty, automationId);

        private AutomationElement Find(AutomationProperty property, string value)
            => Window.FindFirst(TreeScope.Descendants, new PropertyCondition(property, value));

        /// <summary>Waits for the element with this name to appear.</summary>
        public AutomationElement WaitForName(string name) => Poll(() => FindByName(name), e => e != null, $"\"{name}\"");

        /// <summary>Waits for the element with this automation ID to appear.</summary>
        public AutomationElement WaitForId(string automationId) => Poll(() => FindById(automationId), e => e != null, $"#{automationId}");

        /// <summary>Waits for the element with this name to go.</summary>
        public void WaitForNoName(string name) => Poll(() => FindByName(name), e => e == null, $"\"{name}\" to close");

        /// <summary>Presses a button (or other invokable element) by its name.</summary>
        public void Invoke(string name)
            => ((InvokePattern)WaitForName(name).GetCurrentPattern(InvokePattern.Pattern)).Invoke();

        public bool IsEnabled(string name) => WaitForName(name).Current.IsEnabled;

        /// <summary>Clicks a check box by its automation ID.</summary>
        public void Toggle(string automationId)
            => ((TogglePattern)WaitForId(automationId).GetCurrentPattern(TogglePattern.Pattern)).Toggle();

        /// <summary>Sets a slider by its automation ID.</summary>
        public void SetValue(string automationId, double value)
            => ((RangeValuePattern)WaitForId(automationId).GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(value);

        /// <summary>Reads a slider by its automation ID.</summary>
        public double GetValue(string automationId)
            => ((RangeValuePattern)WaitForId(automationId).GetCurrentPattern(RangeValuePattern.Pattern)).Current.Value;

        /// <summary>The names of the open tabs, in order.</summary>
        public string[] TabNames()
            => Window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem))
                .Cast<AutomationElement>().Select(e => e.Current.Name).ToArray();

        /// <summary>Presses the close button on the tab with this name.</summary>
        public void CloseTab(string name)
        {
            AutomationElement tab = Poll(() => Window.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                new PropertyCondition(AutomationElement.NameProperty, name))), e => e != null, $"the \"{name}\" tab");
            AutomationElement close = tab.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "CloseButton"));
            Assert.IsNotNull(close, $"the \"{name}\" tab has a close button");
            ((InvokePattern)close.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }

        /// <summary>Chooses an item in a combo box, by the combo box's automation ID and the item's name.</summary>
        public void Select(string automationId, string itemName)
        {
            AutomationElement comboBox = WaitForId(automationId);
            ExpandCollapsePattern expand = (ExpandCollapsePattern)comboBox.GetCurrentPattern(ExpandCollapsePattern.Pattern);
            expand.Expand(); // The items exist only while the list is open.
            AutomationElement item = Poll(() => Window.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                new PropertyCondition(AutomationElement.NameProperty, itemName))), e => e != null, $"the \"{itemName}\" item");
            ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            Poll(() => expand.Current.ExpandCollapseState, state => state == ExpandCollapseState.Collapsed, "the list to close");
        }

        /// <summary>The selected item's name in a combo box or list, by its automation ID.</summary>
        public string SelectedName(string automationId)
        {
            AutomationElement[] selected = ((SelectionPattern)WaitForId(automationId).GetCurrentPattern(SelectionPattern.Pattern)).Current.GetSelection();
            return selected.Length == 0 ? null : selected[0].Current.Name;
        }

        /// <summary>
        /// The window as it's drawn, the 3D view included. PrintWindow with PW_RENDERFULLCONTENT captures composed
        /// content such as the swap chain, and works whether or not the window is in front.
        /// </summary>
        public Bitmap Capture()
        {
            IntPtr handle = new IntPtr(Window.Current.NativeWindowHandle);

            // The app is DPI aware, so measure it in physical pixels too, or the capture is cropped.
            IntPtr previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                GetWindowRect(handle, out Rect rect);
                Bitmap bitmap = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top, PixelFormat.Format32bppArgb);
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    IntPtr hdc = graphics.GetHdc();
                    try { PrintWindow(handle, hdc, PW_RENDERFULLCONTENT); }
                    finally { graphics.ReleaseHdc(hdc); }
                }
                return bitmap;
            }
            finally
            {
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>Closes the window as the user would, and waits for the app to exit.</summary>
        public void Close()
        {
            RequestClose();
            if (!process.WaitForExit(Timeout))
                Assert.Fail("The app didn't exit after its window was closed.");
        }

        /// <summary>Asks the window to close, as its close button does, without waiting: the app may ask first.</summary>
        public void RequestClose() => ((WindowPattern)Window.GetCurrentPattern(WindowPattern.Pattern)).Close();

        public void Dispose()
        {
            Kill(process);
            process.Dispose();
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(Timeout);
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
        }

        /// <summary>
        /// Clicks the middle of an element with the real mouse, as a person would. Unlike invoking it through UI
        /// Automation, this goes through Windows' hit testing, so it fails if something (such as the title bar's drag
        /// area) takes the click instead.
        /// </summary>
        public void Click(AutomationElement element)
        {
            SetForegroundWindow(new IntPtr(Window.Current.NativeWindowHandle));
            System.Windows.Rect bounds = element.Current.BoundingRectangle; // Physical screen pixels.
            IntPtr previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                SetCursorPos((int)(bounds.X + bounds.Width / 2), (int)(bounds.Y + bounds.Height / 2));
                Input[] inputs =
                {
                    new Input { Type = INPUT_MOUSE, Mouse = new MouseInput { Flags = MOUSEEVENTF_LEFTDOWN } },
                    new Input { Type = INPUT_MOUSE, Mouse = new MouseInput { Flags = MOUSEEVENTF_LEFTUP } },
                };
                SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
            }
            finally
            {
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>
        /// Drags with the real mouse from a point in the window (in physical pixels from its top-left corner) by an
        /// offset, and returns how far the window moved.
        /// </summary>
        public (int X, int Y) DragWindow(int fromX, int fromY, int byX, int byY)
        {
            IntPtr handle = new IntPtr(Window.Current.NativeWindowHandle);
            SetForegroundWindow(handle);
            IntPtr previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                GetWindowRect(handle, out Rect before);
                DragFrom(before.Left + fromX, before.Top + fromY, byX, byY);
                GetWindowRect(handle, out Rect after);
                return (after.Left - before.Left, after.Top - before.Top);
            }
            finally
            {
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>
        /// Drags with the real mouse by an offset, starting from the middle of an element moved by
        /// (<paramref name="fromX"/>, <paramref name="fromY"/>); all in physical pixels.
        /// </summary>
        public void Drag(AutomationElement element, int fromX, int fromY, int byX, int byY)
        {
            SetForegroundWindow(new IntPtr(Window.Current.NativeWindowHandle));
            System.Windows.Rect bounds = element.Current.BoundingRectangle; // Physical screen pixels.
            IntPtr previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                DragFrom((int)(bounds.X + bounds.Width / 2) + fromX, (int)(bounds.Y + bounds.Height / 2) + fromY, byX, byY);
            }
            finally
            {
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>
        /// Turns the real mouse wheel by <paramref name="notches"/> (positive away from you) with the pointer at the
        /// middle of an element moved by (<paramref name="fromX"/>, <paramref name="fromY"/>) physical pixels.
        /// </summary>
        public void Wheel(AutomationElement element, int fromX, int fromY, int notches)
        {
            SetForegroundWindow(new IntPtr(Window.Current.NativeWindowHandle));
            System.Windows.Rect bounds = element.Current.BoundingRectangle;
            IntPtr previous = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                MoveMouse((int)(bounds.X + bounds.Width / 2) + fromX, (int)(bounds.Y + bounds.Height / 2) + fromY);
                for (int i = 0; i < Math.Abs(notches); i++)
                {
                    Thread.Sleep(30);
                    SendInput(1, [new Input { Type = INPUT_MOUSE, Mouse = new MouseInput { Flags = MOUSEEVENTF_WHEEL, MouseData = unchecked((uint)(120 * Math.Sign(notches))) } }], Marshal.SizeOf<Input>());
                }
                Thread.Sleep(200);
            }
            finally
            {
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>A slider's maximum, by its automation ID.</summary>
        public double GetMaximum(string automationId)
            => ((RangeValuePattern)WaitForId(automationId).GetCurrentPattern(RangeValuePattern.Pattern)).Current.Maximum;

        /// <summary>Presses the left button at a screen point, moves by an offset in ten steps, and lets go.</summary>
        private static void DragFrom(int x, int y, int byX, int byY)
        {
            MoveMouse(x, y);
            Thread.Sleep(50);
            SendInput(1, [new Input { Type = INPUT_MOUSE, Mouse = new MouseInput { Flags = MOUSEEVENTF_LEFTDOWN } }], Marshal.SizeOf<Input>());
            for (int step = 1; step <= 10; step++)
            {
                Thread.Sleep(20);
                MoveMouse(x + byX * step / 10, y + byY * step / 10);
            }
            Thread.Sleep(50);
            SendInput(1, [new Input { Type = INPUT_MOUSE, Mouse = new MouseInput { Flags = MOUSEEVENTF_LEFTUP } }], Marshal.SizeOf<Input>());
            Thread.Sleep(200);
        }

        /// <summary>
        /// Moves the mouse to a screen point as real input. SetCursorPos moves the cursor without the mouse input
        /// that XAML's pointer events come from (and a move to where the cursor already is sends none).
        /// </summary>
        private static void MoveMouse(int x, int y)
        {
            int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
            int width = GetSystemMetrics(SM_CXVIRTUALSCREEN), height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
            SendInput(1, [new Input
            {
                Type = INPUT_MOUSE,
                Mouse = new MouseInput
                {
                    // Absolute positions run from 0 to 65535 across the whole virtual desktop.
                    X = (int)Math.Round((x - left) * 65535.0 / (width - 1)),
                    Y = (int)Math.Round((y - top) * 65535.0 / (height - 1)),
                    Flags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
                },
            }], Marshal.SizeOf<Input>());
        }

        private const uint INPUT_MOUSE = 0, MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004,
            MOUSEEVENTF_WHEEL = 0x0800, MOUSEEVENTF_VIRTUALDESK = 0x4000, MOUSEEVENTF_ABSOLUTE = 0x8000;
        private const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77, SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X, Y;
            public uint MouseData, Flags, Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public MouseInput Mouse;
        }

        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count, Input[] inputs, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        private const uint PW_RENDERFULLCONTENT = 2;
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr window, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    }
}
