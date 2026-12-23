using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mixer.Audio;

/// <summary>Resolves the display name and icon of the app behind an audio session.</summary>
internal static class AppIdentityReader
{
    private const int QueryLimitedInformation = 0x1000;
    private const int IconSize = 48;

    public static AppIdentity SystemSounds { get; } = new("system-sounds", "", "System sounds", null, false);

    /// <summary>Returns null when the process has already exited.</summary>
    public static AppIdentity? Read(int processId)
    {
        IntPtr process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process == IntPtr.Zero)
        {
            return ReadProtected(processId);
        }

        try
        {
            string path = ReadImagePath(process);
            string processName = Path.GetFileNameWithoutExtension(path);
            string? appId = ReadAppUserModelId(process);
            // Packaged processes without a Start entry have an AUMID but no shell item; use their exe.
            if (appId is not null
                && SHCreateItemFromParsingName(@"shell:AppsFolder\" + appId, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem appItem) >= 0)
            {
                return new AppIdentity(appId, processName, appItem.GetDisplayName(0), ReadIcon(appItem), true);
            }

            string? description = FileVersionInfo.GetVersionInfo(path).FileDescription;
            string name = string.IsNullOrWhiteSpace(description) ? processName : description.Trim();
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem exeItem));
            return new AppIdentity(path.ToLowerInvariant(), processName, name, ReadIcon(exeItem), true);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    // Anti-cheat and other protected processes refuse OpenProcess, but their name is still public.
    private static AppIdentity? ReadProtected(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return new AppIdentity(process.ProcessName, process.ProcessName, process.ProcessName, null, true);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? ReadAppUserModelId(IntPtr process)
    {
        int length = 512;
        var buffer = new StringBuilder(length);
        return GetApplicationUserModelId(process, ref length, buffer) == 0 ? buffer.ToString() : null;
    }

    private static string ReadImagePath(IntPtr process)
    {
        int length = 32768;
        var buffer = new StringBuilder(length);
        if (!QueryFullProcessImageName(process, 0, buffer, ref length))
        {
            throw new Win32Exception();
        }
        return buffer.ToString();
    }

    private static ImageSource ReadIcon(IShellItem item)
    {
        const int iconOnly = 0x4;
        IntPtr bitmap = ((IShellItemImageFactory)item).GetImage(new NativeSize { Width = IconSize, Height = IconSize }, iconOnly);
        try
        {
            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(bitmap);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandlerSlot();
        void GetParentSlot();
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetDisplayName(int nameType);
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        IntPtr GetImage(NativeSize size, int flags);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, IntPtr bindContext, in Guid interfaceId, out IShellItem item);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder appId);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
}
