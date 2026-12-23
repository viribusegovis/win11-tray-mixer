using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Mixer.Audio;
using Mixer.FxSound;

namespace Mixer.ViewModels;

internal sealed class MixerViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private AudioSnapshot _snapshot = new(0, []);
    private IReadOnlyList<AppSnapshot> _appsThroughFxSound = [];
    private IReadOnlyList<AppSnapshot> _appsWithoutFxSound = [];
    private string? _message;
    private AppViewModel? _draggedApp;
    private bool _isFxSoundActive;

    public MixerViewModel(AudioService audio, FxSoundClient fxSound, Dispatcher dispatcher)
    {
        _audio = audio;
        FxSound = new FxSoundViewModel(fxSound, CarryVolumesAcrossPowerChange, HandOverFromFxSound, problem => Message = problem);
        FxSound.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FxSoundViewModel.Status))
            {
                ShowDevices();
            }
        };
        AutoPreset = new AutoPresetViewModel(FxSound, dispatcher, problem => Message = problem);
    }

    public AutoPresetViewModel AutoPreset { get; }

    public ObservableCollection<DeviceViewModel> Devices { get; } = [];

    public FxSoundViewModel FxSound { get; }

    /// <summary>FxSound can be controlled and its virtual device is present.</summary>
    public bool IsFxSoundActive
    {
        get => _isFxSoundActive;
        private set => Set(ref _isFxSoundActive, value);
    }

    /// <summary>Last problem reported by Windows or FxSound, or null.</summary>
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

    private DeviceSnapshot? FxSoundDevice => _snapshot.Devices.FirstOrDefault(device => FxSoundClient.IsFxSoundDevice(device.Name));

    public void Apply(AudioSnapshot snapshot)
    {
        bool isFxSoundStale = !DescribeFxSoundInputs(_snapshot).SequenceEqual(DescribeFxSoundInputs(snapshot));
        _snapshot = snapshot;
        RememberApps(snapshot);
        AutoPreset.ShowPlayingApps(snapshot.Devices.SelectMany(device => device.Apps).Where(app => app.IsPlaying).Select(app => app.App).ToList());
        ShowDevices();

        if (isFxSoundStale && FxSoundDevice is not null)
        {
            _ = FxSound.RefreshAsync();
        }
    }

    public void SetDefault(DeviceViewModel device)
    {
        if (FxSoundDevice is not DeviceSnapshot fxSound || FxSound.Status is not { IsPowered: true })
        {
            _audio.SetDefaultDevice(device.Id);
            return;
        }

        // Windows keeps playing into FxSound; only the device behind it changes.
        if (!fxSound.IsDefault)
        {
            _audio.SetDefaultDevice(fxSound.Id);
        }
        _ = FxSound.SetOutputAsync(device.Name);
    }

    public void Move(AppViewModel app, DeviceViewModel device)
    {
        if (device.HasFxSound)
        {
            // Pinning to the physical device would bypass FxSound; following the default goes through it.
            _audio.ResetAppRoute(app.Snapshot);
        }
        else
        {
            _audio.RouteApp(app.Snapshot, device.Id);
        }
    }

    // FxSound changes its output by itself when any of these change.
    private static IEnumerable<(string Id, bool IsDefault, bool PlaysFxSound)> DescribeFxSoundInputs(AudioSnapshot snapshot) =>
        snapshot.Devices.Select(device => (device.Id, device.IsDefault, device.Apps.Any(app => FxSoundClient.IsFxSoundApp(app.App.Key))));

    private void ShowDevices()
    {
        // Every command triggers another snapshot, so a stale one can simply be skipped.
        if (_snapshot.Revision != _audio.RequestedRevision)
        {
            return;
        }

        CollectionSync.Mirror(
            Devices,
            DeviceCards.Build(_snapshot.Devices, FxSound.Status),
            device => device.Id,
            card => card.Device.Id,
            card => new DeviceViewModel(_audio, card),
            (existing, card) => existing.Update(card));
        IsFxSoundActive = FxSound.Status is not null && FxSoundDevice is not null;
    }

    // By the time a power change made outside this app is noticed, Windows has already moved the apps,
    // so the last ones seen on either side are kept.
    private void RememberApps(AudioSnapshot snapshot)
    {
        if (snapshot.Devices.FirstOrDefault(device => device.IsDefault) is not DeviceSnapshot current)
        {
            return;
        }

        if (FxSoundClient.IsFxSoundDevice(current.Name))
        {
            _appsThroughFxSound = current.Apps;
        }
        else
        {
            _appsWithoutFxSound = current.Apps.Where(app => !FxSoundClient.IsFxSoundApp(app.App.Key)).ToList();
        }
    }

    private void CarryVolumesAcrossPowerChange(bool isPowered)
    {
        DeviceSnapshot? target = isPowered
            ? FxSoundDevice
            : _snapshot.Devices.FirstOrDefault(device => device.Name == FxSound.Status?.SelectedOutput);
        if (target is not null)
        {
            _audio.CarryVolumes(isPowered ? _appsWithoutFxSound : _appsThroughFxSound, target.Id);
        }
    }

    private void HandOverFromFxSound(string outputName)
    {
        if (_snapshot.Devices.FirstOrDefault(device => device.Name == outputName) is DeviceSnapshot output)
        {
            _audio.SetDefaultDevice(output.Id);
        }

        // Nothing plays the virtual device any more, so apps pinned to it would be silent.
        if (FxSoundDevice is DeviceSnapshot fxSound)
        {
            _audio.ClearRoutesTo(fxSound.Id);
        }
    }
}
