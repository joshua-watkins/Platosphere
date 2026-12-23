using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;

namespace Platosphere.ViewModel
{
    /// <summary>
    /// What the right-click menus ask of Windows: showing a file in File Explorer, and putting text on the clipboard.
    /// The view models call these through delegates of their own, which tests replace.
    /// </summary>
    public static class Shell
    {
        /// <summary>Opens the file's folder in File Explorer with the file selected.</summary>
        public static void ShowInFolder(string path)
            => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();

        /// <summary>Puts text on the clipboard, kept there after the app closes.</summary>
        public static void CopyText(string text)
        {
            DataPackage package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(text);
            Clipboard.SetContent(package);
            Clipboard.Flush();
        }
    }
}
