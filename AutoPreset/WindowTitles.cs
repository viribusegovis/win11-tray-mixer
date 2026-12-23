using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Mixer.AutoPreset;

internal static class WindowTitles
{
    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

    public static IReadOnlyList<string> Read()
    {
        var titles = new List<string>();
        var buffer = new StringBuilder(1024);
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindowText(window, buffer, buffer.Capacity) > 0)
            {
                titles.Add(buffer.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return titles;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
}
