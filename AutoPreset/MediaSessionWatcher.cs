using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;

using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Mixer.AutoPreset;

/// <summary>
/// Follows Windows' media controls through their events. Windows raises those on worker threads;
/// everything here runs on the dispatcher.
/// </summary>
internal sealed class MediaSessionWatcher
{
    private readonly Dispatcher _dispatcher;
    private readonly Action<IReadOnlyList<MediaSession>> _onChanged;
    private readonly TypedEventHandler<Session, PlaybackInfoChangedEventArgs> _playbackChanged;
    private readonly TypedEventHandler<Session, MediaPropertiesChangedEventArgs> _propertiesChanged;
    private SessionManager? _manager;
    private IReadOnlyList<Session> _sessions = [];
    private int _latestRead;

    /// <param name="onChanged">Called on the dispatcher with the sessions that are playing.</param>
    public MediaSessionWatcher(Dispatcher dispatcher, Action<IReadOnlyList<MediaSession>> onChanged)
    {
        _dispatcher = dispatcher;
        _onChanged = onChanged;
        _playbackChanged = (_, _) => Post(ReadAsync);
        _propertiesChanged = (_, _) => Post(ReadAsync);
    }

    public void Start() => Post(StartAsync);

    // Awaited inside the posted delegate, so a failure surfaces on the dispatcher instead of getting lost.
    private void Post(Func<Task> work) => _dispatcher.BeginInvoke(new Action(async () => await work()));

    private async Task StartAsync()
    {
        _manager = await SessionManager.RequestAsync();
        _manager.SessionsChanged += (_, _) => Post(FollowSessionsAsync);
        await FollowSessionsAsync();
    }

    private Task FollowSessionsAsync()
    {
        foreach (Session session in _sessions)
        {
            session.PlaybackInfoChanged -= _playbackChanged;
            session.MediaPropertiesChanged -= _propertiesChanged;
        }

        // Held in a field because events stop once a session object is collected.
        _sessions = _manager!.GetSessions();
        foreach (Session session in _sessions)
        {
            session.PlaybackInfoChanged += _playbackChanged;
            session.MediaPropertiesChanged += _propertiesChanged;
        }
        return ReadAsync();
    }

    private async Task ReadAsync()
    {
        int read = ++_latestRead;
        var playing = new List<MediaSession>();
        foreach (Session session in _sessions)
        {
            try
            {
                // Despite their annotations, these reads can come back null, which used to crash the app.
                GlobalSystemMediaTransportControlsSessionPlaybackInfo? info = session.GetPlaybackInfo();
                if (info?.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    continue;
                }

                GlobalSystemMediaTransportControlsSessionMediaProperties? properties = await session.TryGetMediaPropertiesAsync();
                if (properties is null)
                {
                    continue;
                }

                playing.Add(new MediaSession(session.SourceAppUserModelId, properties.Title, info.PlaybackType));
            }
            catch (COMException)
            {
                // The player closed between the event and this call; SessionsChanged follows.
            }
        }

        if (read == _latestRead)
        {
            _onChanged(playing);
        }
    }
}
