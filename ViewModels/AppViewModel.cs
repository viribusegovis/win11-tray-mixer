using System.Windows.Media;
using Mixer.Audio;

namespace Mixer.ViewModels;

internal sealed class AppViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private double _volume;
    private bool _isMuted;

    public AppViewModel(AudioService audio, AppSnapshot snapshot)
    {
        _audio = audio;
        Snapshot = snapshot;
        Update(snapshot);
    }

    public AppSnapshot Snapshot { get; private set; }

    public string Key => Snapshot.App.Key;

    public string Name => Snapshot.App.Name;

    public ImageSource? Icon => Snapshot.App.Icon;

    public bool CanRoute => Snapshot.App.CanRoute;

    /// <summary>0 to 100.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (Set(ref _volume, value))
            {
                _audio.SetAppVolume(Snapshot, (float)(value / 100));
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
                _audio.SetAppMute(Snapshot, value);
            }
        }
    }

    public void ResetRoute() => _audio.ResetAppRoute(Snapshot);

    public void Update(AppSnapshot snapshot)
    {
        Snapshot = snapshot;
        // Written through the fields so that reading Windows' state does not send it back.
        Set(ref _volume, snapshot.Volume * 100.0, nameof(Volume));
        Set(ref _isMuted, snapshot.IsMuted, nameof(IsMuted));
    }
}
