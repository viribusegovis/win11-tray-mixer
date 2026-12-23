using System.Collections.ObjectModel;
using Mixer.Audio;

namespace Mixer.ViewModels;

internal sealed class DeviceViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private string _name = "";
    private bool _isDefault;
    private bool _hasFxSound;
    private bool _isExpanded;
    private bool _isDropTarget;
    private double _volume;
    private bool _isMuted;

    public DeviceViewModel(AudioService audio, DeviceCard card)
    {
        _audio = audio;
        Id = card.Device.Id;
        Update(card);
    }

    public string Id { get; }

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

    /// <summary>FxSound is on and plays through this device.</summary>
    public bool HasFxSound
    {
        get => _hasFxSound;
        private set => Set(ref _hasFxSound, value);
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

    public void Update(DeviceCard card)
    {
        DeviceSnapshot snapshot = card.Device;
        HasFxSound = card.HasFxSound;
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
