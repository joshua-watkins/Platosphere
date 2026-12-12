using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere.View
{
    /// <summary>
    /// Hands a DXGI swap chain to a <see cref="SwapChainPanel"/>, through the panel's ISwapChainPanelNative COM
    /// interface (microsoft.ui.xaml.media.dxinterop.h). This is the one call Vortice.WinUI was used for; that package
    /// depends on the whole Windows App SDK, AI libraries and all, which would otherwise be installed with the app.
    /// </summary>
    internal static class SwapChainPanelNative
    {
        /// <summary>ISwapChainPanelNative's interface ID.</summary>
        private static readonly Guid InterfaceId = new Guid("63aad0b8-7c24-40ff-85a8-640d944cc325");

        /// <summary>The method's place in the interface's table, after IUnknown's three.</summary>
        private const int SetSwapChainSlot = 3;

        /// <summary>Shows <paramref name="swapChain"/> (an IDXGISwapChain pointer) in the panel; zero detaches it.</summary>
        public static unsafe void SetSwapChain(SwapChainPanel panel, IntPtr swapChain)
        {
            ArgumentNullException.ThrowIfNull(panel);
            IntPtr unknown = WinRT.MarshalInspectable<SwapChainPanel>.FromManaged(panel); // A reference of its own.
            try
            {
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in InterfaceId, out IntPtr native));
                try
                {
                    IntPtr* table = *(IntPtr**)native;
                    var setSwapChain = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)table[SetSwapChainSlot];
                    Marshal.ThrowExceptionForHR(setSwapChain(native, swapChain));
                }
                finally
                {
                    Marshal.Release(native);
                }
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }
    }
}
