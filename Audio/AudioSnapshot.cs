using System.Collections.Generic;
using System.Windows.Media;

namespace Mixer.Audio;

/// <param name="Revision">Number of the last user command already reflected in this snapshot.</param>
internal sealed record AudioSnapshot(int Revision, IReadOnlyList<DeviceSnapshot> Devices);

internal sealed record DeviceSnapshot(
    string Id,
    string Name,
    bool IsDefault,
    float Volume,
    bool IsMuted,
    IReadOnlyList<AppSnapshot> Apps);

/// <summary>One app on one device. An app with several sessions or processes is a single entry.</summary>
internal sealed record AppSnapshot(
    AppIdentity App,
    IReadOnlyList<string> SessionIds,
    IReadOnlyList<int> ProcessIds,
    float Volume,
    bool IsMuted);

/// <param name="Key">Groups processes of the same app: AUMID, executable path, or process name.</param>
/// <param name="CanRoute">False for system sounds, which Windows always plays on the default device.</param>
internal sealed record AppIdentity(string Key, string Name, ImageSource? Icon, bool CanRoute);
