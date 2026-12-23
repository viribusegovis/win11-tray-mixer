using System.Collections.ObjectModel;
using Mixer.Audio;

namespace Mixer.ViewModels;

internal sealed class DeviceViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private string _name = "";
    private bool _isDefault;
    private bool _isExpanded;
    private bool _isDropTarget;
    private double _volume;
    private bool _isMuted;

    public DeviceViewModel(AudioService audio, DeviceSnapshot snapshot, FxSoundViewModel? fxSound)
    {
        _audio = audio;
        FxSound = fxSound;
        Id = snapshot.Id;
        Update(snapshot);
    }

    public string Id { get; }

    /// <summary>Set only on the FxSound virtual device.</summary>
    public FxSoundViewModel? FxSound { get; }

    public ObservableCollection<AppViewModel> Apps { get; } = [];

    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    public bool IsDefault
    {
        get => _isDefault;
        private set
        {
            if (Set(ref _isDefault, value))
            {
                IsExpanded = value;
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => Set(ref _isDropTarget, value);
    }

    /// <summary>0 to 100.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (Set(ref _volume, value))
            {
                _audio.SetDeviceVolume(Id, (float)(value / 100));
            }
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (Set(ref _isMuted, value))
            {
                _audio.SetDeviceMute(Id, value);
            }
        }
    }

    public void MakeDefault() => _audio.SetDefaultDevice(Id);

    public void Receive(AppViewModel app) => _audio.RouteApp(app.Snapshot, Id);

    public void Update(DeviceSnapshot snapshot)
    {
        Name = snapshot.Name;
        IsDefault = snapshot.IsDefault;
        // Written through the fields so that reading Windows' state does not send it back.
        Set(ref _volume, snapshot.Volume * 100.0, nameof(Volume));
        Set(ref _isMuted, snapshot.IsMuted, nameof(IsMuted));
        CollectionSync.Mirror(
            Apps,
            snapshot.Apps,
            app => app.Key,
            app => app.App.Key,
            app => new AppViewModel(_audio, app),
            (existing, app) => existing.Update(app));
    }
}
