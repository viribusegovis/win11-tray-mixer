using System;
using System.Collections.Generic;
using System.Linq;
using Mixer.Audio;
using Mixer.FxSound;

namespace Mixer.ViewModels;

/// <param name="HasFxSound">FxSound is on and plays through this device.</param>
internal sealed record DeviceCard(DeviceSnapshot Device, bool HasFxSound);

internal static class DeviceCards
{
    /// <summary>
    /// Folds the FxSound virtual device into the physical device it plays through. Without a status,
    /// or while that physical device is missing, every device keeps its own card.
    /// </summary>
    public static IReadOnlyList<DeviceCard> Build(IReadOnlyList<DeviceSnapshot> devices, FxSoundStatus? status)
    {
        DeviceSnapshot? virtualDevice = devices.FirstOrDefault(device => FxSoundClient.IsFxSoundDevice(device.Name));
        DeviceSnapshot? target = devices.FirstOrDefault(device => device != virtualDevice && device.Name == status?.SelectedOutput);
        if (status is null || virtualDevice is null || target is null)
        {
            return devices.Select(device => new DeviceCard(device, false)).ToList();
        }

        // FxSound mirrors volume and mute between both devices, so the physical one's are shown.
        DeviceSnapshot merged = target with
        {
            IsDefault = target.IsDefault || virtualDevice.IsDefault,
            Apps = MergeApps(virtualDevice.Apps.Concat(target.Apps)),
        };
        return devices
            .Where(device => device != virtualDevice)
            .Select(device => device == target ? merged : device)
            .Select(device => new DeviceCard(
                device with { Apps = device.Apps.Where(app => !FxSoundClient.IsFxSoundApp(app.App.Key)).ToList() },
                status.IsPowered && device == merged))
            .OrderByDescending(card => card.Device.IsDefault)
            .ThenBy(card => card.Device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // An app can have streams on both devices, for example system sounds.
    private static List<AppSnapshot> MergeApps(IEnumerable<AppSnapshot> apps) => apps
        .GroupBy(app => app.App.Key)
        .Select(group => group.First() with
        {
            SessionIds = group.SelectMany(app => app.SessionIds).Distinct().ToList(),
            ProcessIds = group.SelectMany(app => app.ProcessIds).Distinct().ToList(),
            IsMuted = group.All(app => app.IsMuted),
            IsPlaying = group.Any(app => app.IsPlaying),
        })
        .OrderBy(app => app.App.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();
}
