namespace Mixer.AutoPreset;

/// <summary>Ordered by priority: a higher value wins when several are playing.</summary>
internal enum MediaKind { None, Music, Movie }

/// <summary>What is playing now. A different source counts as different media even for the same kind.</summary>
internal sealed record PlayingMedia(MediaKind Kind, string Source)
{
    public static PlayingMedia Nothing { get; } = new(MediaKind.None, "");
}
