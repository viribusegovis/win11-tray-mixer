using Windows.Media;

namespace Mixer.AutoPreset;

/// <summary>A playing entry of Windows' media controls.</summary>
/// <param name="SourceId">App user model ID or executable name of the player.</param>
internal sealed record MediaSession(string SourceId, string Title, MediaPlaybackType? Type);
