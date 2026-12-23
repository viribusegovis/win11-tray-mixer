using System.IO;
using System.Text.Json;

namespace Mixer;

/// <summary>Choices made in the UI, stored in %APPDATA%\Mixer\settings.json.</summary>
internal sealed record AppSettings(bool IsAutoPresetOn)
{
    private static readonly string _path = Path.Combine(AppData.Folder, "settings.json");

    public static AppSettings Load() =>
        File.Exists(_path) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) is AppSettings settings
            ? settings
            : new AppSettings(false);

    public void Save()
    {
        Directory.CreateDirectory(AppData.Folder);
        File.WriteAllText(_path, JsonSerializer.Serialize(this));
    }
}
