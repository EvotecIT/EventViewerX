using System;
using System.IO;
using System.Runtime.InteropServices;

namespace EventViewerX.Native;

internal sealed class WindowsEventBookmarkRenderer : IDisposable {
    private readonly NativeEventBuffer _buffer = new();

    internal EventBookmark? Render(IntPtr eventHandle) {
        using WindowsEventNativeMethods.EventHandle bookmark = WindowsEventNativeMethods.EvtCreateBookmark(null);
        if (bookmark.IsInvalid) {
            throw new System.ComponentModel.Win32Exception(
                Marshal.GetLastWin32Error(),
                "Failed to create a Windows event bookmark.");
        }
        if (!WindowsEventNativeMethods.EvtUpdateBookmark(bookmark, eventHandle)) {
            throw new System.ComponentModel.Win32Exception(
                Marshal.GetLastWin32Error(),
                "Failed to update a Windows event bookmark.");
        }

        if (!WindowsEventNativeMethods.EvtRenderRaw(
                IntPtr.Zero,
                bookmark.DangerousGetHandle(),
                WindowsEventNativeMethods.RenderFlags.Bookmark,
                _buffer.Capacity,
                _buffer.Pointer,
                out int bufferUsed,
                out _)) {

            int error = Marshal.GetLastWin32Error();
            if (error != WindowsEventNativeMethods.ErrorInsufficientBuffer) {
                throw new System.ComponentModel.Win32Exception(
                    error,
                    "Failed to render a Windows event bookmark.");
            }

            _buffer.EnsureCapacity(bufferUsed);
            if (!WindowsEventNativeMethods.EvtRenderRaw(
                    IntPtr.Zero,
                    bookmark.DangerousGetHandle(),
                    WindowsEventNativeMethods.RenderFlags.Bookmark,
                    _buffer.Capacity,
                    _buffer.Pointer,
                    out bufferUsed,
                    out _)) {
                throw new System.ComponentModel.Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Failed to render a Windows event bookmark.");
            }
        }

        string bookmarkXml = Marshal.PtrToStringUni(_buffer.Pointer) ?? string.Empty;
        if (string.IsNullOrEmpty(bookmarkXml)) {
            throw new InvalidDataException(
                "The Windows Event Log API returned an empty bookmark.");
        }
        return new EventBookmark(bookmarkXml);
    }

    public void Dispose() {
        _buffer.Dispose();
    }
}
