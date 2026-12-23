using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mixer.AutoPreset;

/// <summary>User-editable rules, stored in %APPDATA%\Mixer\preset-rules.json.</summary>
/// <param name="MusicSites">Site names as they appear in page or window titles.</param>
internal sealed record PresetRules(
    [property: JsonRequired] string MusicPreset,
    [property: JsonRequired] string MoviePreset,
    [property: JsonRequired] string DefaultPreset,
    [property: JsonRequired] IReadOnlyList<string> MusicApps,
    [property: JsonRequired] IReadOnlyList<string> MovieApps,
    [property: JsonRequired] IReadOnlyList<string> MusicSites,
    [property: JsonRequired] IReadOnlyList<string> MovieSites)
{
    private const string FileName = "preset-rules.json";

    private static readonly JsonSerializerOptions _format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // Keeps "Disney+" readable for whoever edits the file.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static PresetRules Defaults { get; } = new(
        "Music",
        "Movies",
        "General",
        ["Spotify", "AppleMusic", "TIDAL", "foobar2000", "MusicBee"],
        ["Nuvio", "vlc", "mpv", "Plex", "Stremio", "Kodi", "Netflix", "PrimeVideo"],
        ["YouTube Music", "Spotify"],
        ["Netflix", "Disney+", "Prime Video", "Max", "HBO Max", "Plex"]);

    /// <summary>Reads the rules, creating the file with defaults the first time.</summary>
    /// <exception cref="InvalidDataException">The file is not readable or not valid; the message names the problem.</exception>
    public static PresetRules Load()
    {
        string path = Path.Combine(AppData.Folder, FileName);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(AppData.Folder);
            File.WriteAllText(path, JsonSerializer.Serialize(Defaults, _format));
            return Defaults;
        }

        try
        {
            return JsonSerializer.Deserialize<PresetRules>(File.ReadAllText(path), _format)
                ?? throw new InvalidDataException($"{path} is empty.");
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"{path} could not be read: {exception.Message}", exception);
        }
    }

    public string PresetFor(MediaKind kind) => kind switch
    {
        MediaKind.Movie => MoviePreset,
        MediaKind.Music => MusicPreset,
        _ => DefaultPreset,
    };
}
