using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Mixer.FxSound;

/// <summary>The parts of FxSound's status.json this app uses.</summary>
internal sealed record FxSoundStatus(
    [property: JsonRequired, JsonPropertyName("power")] bool IsPowered,
    [property: JsonRequired, JsonPropertyName("presets")] FxSoundPresets Presets,
    [property: JsonRequired, JsonPropertyName("selected_preset")] string SelectedPreset,
    [property: JsonRequired, JsonPropertyName("output_devices")] IReadOnlyList<string> Outputs,
    [property: JsonRequired, JsonPropertyName("selected_output")] string SelectedOutput);

internal sealed record FxSoundPresets(
    [property: JsonRequired, JsonPropertyName("built_in")] IReadOnlyList<FxSoundPreset> BuiltIn,
    [property: JsonRequired, JsonPropertyName("user_defined")] IReadOnlyList<FxSoundPreset> UserDefined);

internal sealed record FxSoundPreset([property: JsonRequired, JsonPropertyName("name")] string Name);
