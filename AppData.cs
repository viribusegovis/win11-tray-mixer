using System;
using System.IO;

namespace Mixer;

internal static class AppData
{
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mixer");
}
