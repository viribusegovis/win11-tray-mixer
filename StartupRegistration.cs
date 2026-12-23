using System;
using Microsoft.Win32;

namespace Mixer;

/// <summary>Starts the app with Windows through the current user's Run key, which needs no admin rights.</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Mixer";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled => ReadCommand() is not null;

    public static void Enable()
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, Command);
    }

    public static void Disable()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Points an existing entry at this exe, in case it was moved since.</summary>
    public static void UpdatePath()
    {
        if (ReadCommand() is string command && command != Command)
        {
            Enable();
        }
    }

    private static string? ReadCommand()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }
}
