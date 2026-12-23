using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Mixer.Audio;

/// <summary>
/// Owns every Core Audio object on one MTA thread (session notifications are not delivered to STA
/// clients). Windows notifications only request a refresh; each refresh publishes a full snapshot.
/// </summary>
internal sealed class AudioService
{
    private const int ActiveDevices = 1;
    private const int ClassContextAll = 23;
    private const int RefreshDelayMs = 50;
    private const int RouteCheckDelayMs = 2000;
    private const int CarryWindowMs = 5000;
    private const int NotFound = unchecked((int)0x80070490);
    private const int DeviceInvalidated = unchecked((int)0x88890004);

    private static readonly PropertyKey FriendlyNameKey = new()
    {
        FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
        PropertyId = 14,
    };

    private readonly BlockingCollection<Action> _work = [];
    private readonly Timer _refreshTimer;
    private int _refreshPending;

    // Everything below is touched only by the audio thread.
    private readonly Dictionary<string, Device> _devices = [];
    private readonly HashSet<string> _resetApps = [];
    private readonly Dictionary<(string AppKey, string DeviceId), CarriedVolume> _carriedVolumes = [];
    private IMMDeviceEnumerator _enumerator = null!;
    private DeviceNotifications _deviceNotifications = null!;
    private AudioPolicyConfig _policyConfig = null!;
    private int _appliedRevision;

    public AudioService()
    {
        _refreshTimer = new Timer(_ => Enqueue("read audio devices", Refresh));
    }

    /// <summary>Raised on the audio thread.</summary>
    public event Action<AudioSnapshot>? SnapshotPublished;

    /// <summary>Raised on the audio thread with a message for the user.</summary>
    public event Action<string>? Failed;

    /// <summary>
    /// Number of the last command issued by the UI thread. Snapshots with an older revision predate
    /// the user's latest input and would make sliders jump back.
    /// </summary>
    public int RequestedRevision { get; private set; }

    public void Start()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "Core Audio" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public void SetDeviceVolume(string deviceId, float volume) =>
        Command("change the device volume", () => FindDevice(deviceId)?.Volume.SetMasterVolumeLevelScalar(volume, Guid.Empty));

    public void SetDeviceMute(string deviceId, bool isMuted) =>
        Command("mute the device", () => FindDevice(deviceId)?.Volume.SetMute(isMuted, Guid.Empty));

    public void SetDefaultDevice(string deviceId) =>
        Command("change the default device", () =>
        {
            // The communications role is left alone, as Settings does, so a separate call headset survives.
            var policy = (IPolicyConfig)new PolicyConfigClass();
            policy.SetDefaultEndpoint(deviceId, Role.Console);
            policy.SetDefaultEndpoint(deviceId, Role.Multimedia);
        });

    public void SetAppVolume(AppSnapshot app, float volume) =>
        Command($"change the volume of {app.App.Name}", () =>
        {
            ForgetCarriedVolumes(app.App.Key);
            foreach (Session session in FindSessions(app))
            {
                session.Volume.SetMasterVolume(volume, Guid.Empty);
            }
        });

    public void SetAppMute(AppSnapshot app, bool isMuted) =>
        Command($"mute {app.App.Name}", () =>
        {
            ForgetCarriedVolumes(app.App.Key);
            foreach (Session session in FindSessions(app))
            {
                session.Volume.SetMute(isMuted, Guid.Empty);
            }
        });

    public void RouteApp(AppSnapshot app, string deviceId) =>
        Command($"move {app.App.Name}", () =>
        {
            CarryVolume(app, deviceId);
            foreach (int processId in app.ProcessIds)
            {
                _policyConfig.SetRoute(processId, deviceId);
            }
            _resetApps.Remove(app.App.Key);
            ScheduleRouteCheck(app.App, deviceId);
        });

    public void ResetAppRoute(AppSnapshot app) =>
        Command($"reset {app.App.Name}", () =>
        {
            if (ReadDefaultDeviceId() is string defaultId)
            {
                CarryVolume(app, defaultId);
            }
            foreach (int processId in app.ProcessIds)
            {
                _policyConfig.ClearRoute(processId);
            }
            _resetApps.Add(app.App.Key);
        });

    /// <summary>Gives the apps the same volume and mute state on the device as they have now.</summary>
    public void CarryVolumes(IReadOnlyList<AppSnapshot> apps, string deviceId) =>
        Command("carry over the app volumes", () =>
        {
            foreach (AppSnapshot app in apps)
            {
                CarryVolume(app, deviceId);
            }
        });

    /// <summary>Makes every app pinned to the device follow the default again.</summary>
    public void ClearRoutesTo(string deviceId) =>
        Command("release the apps pinned to the device", () =>
        {
            IEnumerable<int> processIds = _devices.Values
                .SelectMany(device => device.Sessions.Values)
                .Where(session => session.App.CanRoute)
                .Select(session => session.ProcessId)
                .Distinct();
            foreach (int processId in processIds.Where(id => _policyConfig.GetRoute(id) == deviceId))
            {
                _policyConfig.ClearRoute(processId);
            }
        });

    private void Run()
    {
        _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        _deviceNotifications = new DeviceNotifications(RequestRefresh);
        _enumerator.RegisterEndpointNotificationCallback(_deviceNotifications);
        _policyConfig = new AudioPolicyConfig();
        RequestRefresh();

        foreach (Action work in _work.GetConsumingEnumerable())
        {
            work();
        }
    }

    private void Command(string description, Action action)
    {
        int revision = ++RequestedRevision;
        Enqueue(description, action);
        _work.Add(() =>
        {
            _appliedRevision = revision;
            RequestRefresh();
        });
    }

    private void Enqueue(string description, Action action) => _work.Add(() =>
    {
        try
        {
            action();
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            Failed?.Invoke($"Windows couldn't {description} (0x{exception.HResult:X8}).");
        }
    });

    // The runtime maps well-known HRESULTs (E_INVALIDARG, E_ACCESSDENIED, "not found") to these types.
    private static bool IsComFailure(Exception exception) =>
        exception is COMException or ArgumentException or UnauthorizedAccessException or IOException;

    /// <summary>Safe from any thread. Bursts of notifications collapse into one refresh.</summary>
    private void RequestRefresh()
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) == 0)
        {
            _refreshTimer.Change(RefreshDelayMs, Timeout.Infinite);
        }
    }

    private void Refresh()
    {
        Interlocked.Exchange(ref _refreshPending, 0);
        try
        {
            SyncDevices();
            foreach (Device device in _devices.Values.ToList())
            {
                SyncDevice(device);
            }

            SnapshotPublished?.Invoke(BuildSnapshot());
        }
        catch (COMException exception) when (exception.HResult == DeviceInvalidated)
        {
            // A device was unplugged or reconfigured mid-read; the next pass sees its new state.
            RequestRefresh();
        }
    }

    private void SyncDevices()
    {
        IMMDeviceCollection endpoints = _enumerator.EnumAudioEndpoints(DataFlow.Render, ActiveDevices);
        var present = new HashSet<string>();
        for (int index = 0; index < endpoints.GetCount(); index++)
        {
            IMMDevice endpoint = endpoints.Item(index);
            string id = endpoint.GetId();
            present.Add(id);
            if (!_devices.ContainsKey(id))
            {
                _devices.Add(id, OpenDevice(id, endpoint));
            }
        }

        foreach (string id in _devices.Keys.Where(id => !present.Contains(id)).ToList())
        {
            // The endpoint is gone, so there is nothing left to unregister from.
            _devices.Remove(id);
        }
    }

    private Device OpenDevice(string id, IMMDevice endpoint)
    {
        var volume = (IAudioEndpointVolume)endpoint.Activate(typeof(IAudioEndpointVolume).GUID, ClassContextAll, IntPtr.Zero);
        var manager = (IAudioSessionManager2)endpoint.Activate(typeof(IAudioSessionManager2).GUID, ClassContextAll, IntPtr.Zero);
        var volumeNotifications = new VolumeNotifications(RequestRefresh);
        var sessionNotifications = new SessionCreatedNotifications(RequestRefresh);
        volume.RegisterControlChangeNotify(volumeNotifications);
        manager.RegisterSessionNotification(sessionNotifications);
        return new Device(id, endpoint, volume, manager, volumeNotifications, sessionNotifications, []);
    }

    /// <summary>
    /// Reconfiguring a device (FxSound does when it changes output) permanently kills every object
    /// opened on it, although Windows keeps listing the device as active. It has to be opened again.
    /// </summary>
    private void SyncDevice(Device device)
    {
        try
        {
            device.Volume.GetMute();
            SyncSessions(device);
        }
        catch (COMException exception) when (exception.HResult == DeviceInvalidated)
        {
            Device reopened = OpenDevice(device.Id, _enumerator.GetDevice(device.Id));
            _devices[device.Id] = reopened;
            SyncSessions(reopened);
        }
    }

    private void SyncSessions(Device device)
    {
        IAudioSessionEnumerator sessions = device.Manager.GetSessionEnumerator();
        var present = new HashSet<string>();
        for (int index = 0; index < sessions.GetCount(); index++)
        {
            IAudioSessionControl2 control = sessions.GetSession(index);
            string id = control.GetSessionInstanceIdentifier();
            // Asked through the held object when there is one, which also proves it is still alive.
            Session? known = device.Sessions.GetValueOrDefault(id);
            Marshal.ThrowExceptionForHR((known?.Control ?? control).GetState(out SessionState state));
            if (state == SessionState.Expired)
            {
                continue;
            }

            if (known is not null)
            {
                device.Sessions[id] = known with { State = state };
            }
            else
            {
                int processId = control.GetProcessId();
                AppIdentity? app = control.IsSystemSoundsSession() == 0 ? AppIdentityReader.SystemSounds : AppIdentityReader.Read(processId);
                if (app is null)
                {
                    continue;
                }

                var events = new SessionEvents(RequestRefresh);
                control.RegisterAudioSessionNotification(events);
                ApplyCarriedVolume(app, device.Id, (ISimpleAudioVolume)control);
                device.Sessions.Add(id, new Session(id, device.Id, processId, app, control, (ISimpleAudioVolume)control, events, state));
            }
            present.Add(id);
        }

        foreach (Session session in device.Sessions.Values.Where(session => !present.Contains(session.Id)).ToList())
        {
            session.Control.UnregisterAudioSessionNotification(session.Events);
            device.Sessions.Remove(session.Id);
        }
    }

    /// <summary>
    /// Windows stores app volumes separately per device, so an app that moves would otherwise jump to
    /// whatever level it last had there. Called before the move, to avoid a loud moment.
    /// </summary>
    private void CarryVolume(AppSnapshot app, string deviceId)
    {
        // Read live: the snapshot can be older than the user's last slider movement.
        List<Session> sources = FindSessions(app);
        float volume = sources.Count > 0 ? sources[0].Volume.GetMasterVolume() : app.Volume;
        bool isMuted = sources.Count > 0 ? sources.All(session => session.Volume.GetMute()) : app.IsMuted;

        List<Session> targets = FindDevice(deviceId)?.Sessions.Values.Where(session => session.App.Key == app.App.Key).ToList() ?? [];
        foreach (Session session in targets)
        {
            session.Volume.SetMasterVolume(volume, Guid.Empty);
            session.Volume.SetMute(isMuted, Guid.Empty);
        }

        // The move usually opens new sessions as well; a silent app may open its first one much later.
        long? expiresAt = targets.Count > 0 ? Environment.TickCount64 + CarryWindowMs : null;
        _carriedVolumes[(app.App.Key, deviceId)] = new CarriedVolume(volume, isMuted, expiresAt);
    }

    private void ApplyCarriedVolume(AppIdentity app, string deviceId, ISimpleAudioVolume target)
    {
        (string, string) key = (app.Key, deviceId);
        if (!_carriedVolumes.TryGetValue(key, out CarriedVolume? carried))
        {
            return;
        }

        if (carried.ExpiresAt < Environment.TickCount64)
        {
            _carriedVolumes.Remove(key);
            return;
        }

        _carriedVolumes[key] = carried with { ExpiresAt = carried.ExpiresAt ?? Environment.TickCount64 + CarryWindowMs };
        target.SetMasterVolume(carried.Volume, Guid.Empty);
        target.SetMute(carried.IsMuted, Guid.Empty);
    }

    private void ForgetCarriedVolumes(string appKey)
    {
        foreach ((string AppKey, string DeviceId) key in _carriedVolumes.Keys.Where(key => key.AppKey == appKey).ToList())
        {
            _carriedVolumes.Remove(key);
        }
    }

    private AudioSnapshot BuildSnapshot()
    {
        string? defaultId = ReadDefaultDeviceId();
        ILookup<string, AppSnapshot> appsByDevice = _devices.Values
            .SelectMany(device => device.Sessions.Values)
            .GroupBy(session => session.App.Key)
            .SelectMany(sessions => PlaceApp(sessions.ToList(), defaultId))
            .ToLookup(placed => placed.DeviceId, placed => placed.App);

        List<DeviceSnapshot> devices = _devices.Values
            .Select(device => new DeviceSnapshot(
                device.Id,
                ReadDeviceName(device.Endpoint),
                device.Id == defaultId,
                device.Volume.GetMasterVolumeLevelScalar(),
                device.Volume.GetMute(),
                appsByDevice[device.Id].OrderBy(app => app.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .OrderByDescending(device => device.IsDefault)
            .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new AudioSnapshot(_appliedRevision, devices);
    }

    /// <summary>
    /// Windows keeps an app's old, silent session on the previous device after a move. A playing app
    /// is listed where it plays; a silent one where it will play next.
    /// </summary>
    private IEnumerable<(string DeviceId, AppSnapshot App)> PlaceApp(IReadOnlyList<Session> sessions, string? defaultId)
    {
        List<string> placements = sessions
            .Where(session => session.State == SessionState.Active)
            .Select(session => session.DeviceId)
            .Distinct()
            .ToList();
        if (placements.Count == 0)
        {
            placements.Add(PredictDevice(sessions, defaultId));
        }

        foreach (string deviceId in placements)
        {
            List<Session> local = sessions.Where(session => session.DeviceId == deviceId).ToList();
            IReadOnlyList<Session> controlled = local.Count > 0 ? local : sessions;
            yield return (deviceId, new AppSnapshot(
                sessions[0].App,
                controlled.Select(session => session.Id).ToList(),
                sessions.Select(session => session.ProcessId).Distinct().ToList(),
                controlled[0].Volume.GetMasterVolume(),
                controlled.All(session => session.Volume.GetMute()),
                local.Any(session => session.State == SessionState.Active)));
        }
    }

    private string PredictDevice(IReadOnlyList<Session> sessions, string? defaultId)
    {
        AppIdentity app = sessions[0].App;
        string? route = app.CanRoute
            ? sessions
                .Select(session => session.ProcessId)
                .Distinct()
                .Select(_policyConfig.GetRoute)
                .FirstOrDefault(id => id is not null && _devices.ContainsKey(id))
            : null;
        if (route is not null)
        {
            return route;
        }

        bool followsDefault = _resetApps.Contains(app.Key) || sessions.Any(session => session.DeviceId == defaultId);
        return followsDefault && defaultId is not null ? defaultId : sessions[0].DeviceId;
    }

    /// <summary>
    /// Windows accepts a route even for apps that open a specific device themselves, so the only way
    /// to notice that it had no effect is to look at where the app is playing a moment later.
    /// </summary>
    private void ScheduleRouteCheck(AppIdentity app, string targetId)
    {
        Timer? timer = null;
        timer = new Timer(_ =>
        {
            timer!.Dispose();
            Enqueue($"check the output of {app.Name}", () => CheckRoute(app, targetId));
        });
        timer.Change(RouteCheckDelayMs, Timeout.Infinite);
    }

    private void CheckRoute(AppIdentity app, string targetId)
    {
        List<Session> playing = _devices.Values
            .SelectMany(device => device.Sessions.Values)
            .Where(session => session.App.Key == app.Key && session.State == SessionState.Active)
            .ToList();
        // The app may have been moved again or reset since this check was scheduled.
        bool isStillWanted = playing.Any(session => _policyConfig.GetRoute(session.ProcessId) == targetId);
        if (isStillWanted && playing.All(session => session.DeviceId != targetId))
        {
            string current = ReadDeviceName(_devices[playing[0].DeviceId].Endpoint);
            Failed?.Invoke($"{app.Name} is still playing on {current}. It may choose its own output device; check its settings or restart playback.");
        }
    }

    private string? ReadDefaultDeviceId()
    {
        int result = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out IMMDevice? device);
        if (result == NotFound)
        {
            return null;
        }
        Marshal.ThrowExceptionForHR(result);
        return device!.GetId();
    }

    private static string ReadDeviceName(IMMDevice endpoint)
    {
        PropVariant value = endpoint.OpenPropertyStore(0).GetValue(FriendlyNameKey);
        try
        {
            return Marshal.PtrToStringUni(value.Value) ?? throw new COMException("Audio device has no friendly name", NotFound);
        }
        finally
        {
            Marshal.ThrowExceptionForHR(PropVariantClear(ref value));
        }
    }

    // Commands can arrive just after their device or session vanished; the next snapshot removes the row.
    private Device? FindDevice(string id) => _devices.GetValueOrDefault(id);

    private List<Session> FindSessions(AppSnapshot app) => _devices.Values
        .SelectMany(device => device.Sessions.Values)
        .Where(session => app.SessionIds.Contains(session.Id))
        .ToList();

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    /// <param name="ExpiresAt">Tick count, or null until the app opens its first session on the device.</param>
    private sealed record CarriedVolume(float Volume, bool IsMuted, long? ExpiresAt);

    // The callback objects are held here so they live as long as their registration.
    private sealed record Device(
        string Id,
        IMMDevice Endpoint,
        IAudioEndpointVolume Volume,
        IAudioSessionManager2 Manager,
        VolumeNotifications VolumeNotifications,
        SessionCreatedNotifications SessionNotifications,
        Dictionary<string, Session> Sessions);

    private sealed record Session(
        string Id,
        string DeviceId,
        int ProcessId,
        AppIdentity App,
        IAudioSessionControl2 Control,
        ISimpleAudioVolume Volume,
        SessionEvents Events,
        SessionState State);
}
