using System;
using System.Collections.Generic;
using System.Linq;
using Mixer.Audio;
using Windows.Media;

namespace Mixer.AutoPreset;

/// <summary>Decides from everything that is playing whether it is music, a movie, or neither.</summary>
internal static class MediaDetector
{
    private static readonly string[] _titleSeparators = [" - ", " | ", " – ", " — ", " • ", " · ", ": "];

    /// <param name="apps">Apps with a running audio stream.</param>
    /// <param name="sessions">Playing media sessions.</param>
    /// <param name="windowTitles">Titles of all open windows; a browser only names the site there.</param>
    public static PlayingMedia Detect(
        PresetRules rules,
        IReadOnlyList<AppIdentity> apps,
        IReadOnlyList<MediaSession> sessions,
        IReadOnlyList<string> windowTitles)
    {
        List<PlayingMedia> playing = apps
            .Select(app => MatchApp(rules, [app.ProcessName, app.Name, .. SplitId(app.Key)]))
            .Concat(sessions.Select(session => ClassifySession(rules, session, windowTitles)))
            .OfType<PlayingMedia>()
            .ToList();
        if (playing.Count == 0)
        {
            return PlayingMedia.Nothing;
        }

        MediaKind kind = playing.Max(media => media.Kind);
        IEnumerable<string> sources = playing.Where(media => media.Kind == kind).Select(media => media.Source).Distinct().Order(StringComparer.Ordinal);
        return new PlayingMedia(kind, string.Join('\n', sources));
    }

    private static PlayingMedia? ClassifySession(PresetRules rules, MediaSession session, IReadOnlyList<string> windowTitles)
    {
        if (MatchApp(rules, SplitId(session.SourceId)) is PlayingMedia app)
        {
            return app;
        }

        // Browsers report every medium as Music, so the site has to be tried before the type.
        HashSet<string> sites = FindSiteNames(session.Title, windowTitles);
        MediaKind kind =
            rules.MovieSites.Any(sites.Contains) ? MediaKind.Movie
            : rules.MusicSites.Any(sites.Contains) ? MediaKind.Music
            : session.Type switch
            {
                MediaPlaybackType.Video => MediaKind.Movie,
                MediaPlaybackType.Music => MediaKind.Music,
                _ => MediaKind.None,
            };
        return kind == MediaKind.None ? null : new PlayingMedia(kind, session.SourceId);
    }

    /// <summary>
    /// Parts of the titles that can name a site. The medium's own title is cut out of the window title
    /// first, so a song by MAX is not mistaken for the streaming service.
    /// </summary>
    private static HashSet<string> FindSiteNames(string title, IReadOnlyList<string> windowTitles)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(title))
        {
            return names;
        }

        // Sites that publish no metadata show up under their page title: "Netflix", "Dune | Max",
        // "Prime Video: Dune".
        string[] parts = title.Split([" | ", ": "], StringSplitOptions.TrimEntries);
        names.Add(parts[0]);
        names.Add(parts[^1]);

        foreach (string windowTitle in windowTitles)
        {
            int start = windowTitle.IndexOf(title, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                string rest = windowTitle[..start] + " - " + windowTitle[(start + title.Length)..];
                names.UnionWith(rest.Split(_titleSeparators, StringSplitOptions.TrimEntries));
            }
        }
        return names;
    }

    private static PlayingMedia? MatchApp(PresetRules rules, IReadOnlyList<string> names)
    {
        HashSet<string> normalized = names.Select(Normalize).ToHashSet();
        if (rules.MovieApps.FirstOrDefault(rule => normalized.Contains(Normalize(rule))) is string movieApp)
        {
            return new PlayingMedia(MediaKind.Movie, Normalize(movieApp));
        }
        return rules.MusicApps.FirstOrDefault(rule => normalized.Contains(Normalize(rule))) is string musicApp
            ? new PlayingMedia(MediaKind.Music, Normalize(musicApp))
            : null;
    }

    // "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify.exe", or a path, whose folders say
    // nothing about the app.
    private static string[] SplitId(string id) => id[(id.LastIndexOf('\\') + 1)..].Split(['.', '_', '!', '-']);

    // Lets "PrimeVideo" match an app called "Prime Video".
    private static string Normalize(string name) => string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
