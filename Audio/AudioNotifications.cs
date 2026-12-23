using System;

namespace Mixer.Audio;

// Core Audio forbids blocking or calling back into its API from these callbacks, so they only signal.

internal sealed class DeviceNotifications(Action onChanged) : IMMNotificationClient
{
    public void OnDeviceStateChanged(string deviceId, int newState) => onChanged();
    public void OnDeviceAdded(string deviceId) => onChanged();
    public void OnDeviceRemoved(string deviceId) => onChanged();
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string? deviceId) => onChanged();
    public void OnPropertyValueChanged(string deviceId, PropertyKey key) => onChanged();
}

internal sealed class VolumeNotifications(Action onChanged) : IAudioEndpointVolumeCallback
{
    public void OnNotify(IntPtr notificationData) => onChanged();
}

internal sealed class SessionCreatedNotifications(Action onChanged) : IAudioSessionNotification
{
    public void OnSessionCreated(IntPtr newSession) => onChanged();
}

internal sealed class SessionEvents(Action onChanged) : IAudioSessionEvents
{
    public void OnDisplayNameChanged(string name, in Guid context) { }
    public void OnIconPathChanged(string path, in Guid context) { }
    public void OnSimpleVolumeChanged(float volume, bool isMuted, in Guid context) => onChanged();
    public void OnChannelVolumeChanged(int channelCount, IntPtr volumes, int changedChannel, in Guid context) { }
    public void OnGroupingParamChanged(in Guid groupingParam, in Guid context) { }
    public void OnStateChanged(SessionState state) => onChanged();
    public void OnSessionDisconnected(int reason) => onChanged();
}
