using System.Collections.ObjectModel;
using System.Linq;
using Mixer.Audio;
using Mixer.FxSound;

namespace Mixer.ViewModels;

internal sealed class MixerViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private string? _message;
    private AppViewModel? _draggedApp;

    public MixerViewModel(AudioService audio, FxSoundClient fxSound)
    {
        _audio = audio;
        FxSound = new FxSoundViewModel(fxSound, problem => Message = problem);
    }

    public FxSoundViewModel FxSound { get; }

    public ObservableCollection<DeviceViewModel> Devices { get; } = [];

    /// <summary>Last problem reported by Windows, or null.</summary>
    public string? Message
    {
        get => _message;
        set => Set(ref _message, value);
    }

    public AppViewModel? DraggedApp
    {
        get => _draggedApp;
        set => Set(ref _draggedApp, value);
    }

    public void Apply(AudioSnapshot snapshot)
    {
        // Every command triggers another snapshot, so a stale one can simply be dropped.
        if (snapshot.Revision != _audio.RequestedRevision)
        {
            return;
        }

        // FxSound follows device changes on its own, so its state has to be read again.
        bool haveDevicesChanged = !Devices.Select(device => (device.Id, device.IsDefault))
            .SequenceEqual(snapshot.Devices.Select(device => (device.Id, device.IsDefault)));

        CollectionSync.Mirror(
            Devices,
            snapshot.Devices,
            device => device.Id,
            device => device.Id,
            device => new DeviceViewModel(_audio, device, FxSoundClient.IsFxSoundDevice(device.Name) ? FxSound : null),
            (existing, device) => existing.Update(device));

        if (haveDevicesChanged && Devices.Any(device => device.FxSound is not null))
        {
            _ = FxSound.RefreshAsync();
        }
    }
}
