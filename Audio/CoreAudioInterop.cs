using System;
using System.Runtime.InteropServices;

namespace Mixer.Audio;

// Vtable order matters in every interface below; members the app never calls are kept as
// placeholders so the ones it does call land in the right slot.

internal enum DataFlow { Render, Capture, All }

internal enum Role { Console, Multimedia, Communications }

internal enum SessionState { Inactive, Active, Expired }

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid FormatId;
    public int PropertyId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type;
    public ushort Reserved1;
    public ushort Reserved2;
    public ushort Reserved3;
    public IntPtr Value;
    public IntPtr Value2;
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorClass;

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    IMMDeviceCollection EnumAudioEndpoints(DataFlow flow, int stateMask);
    [PreserveSig] int GetDefaultAudioEndpoint(DataFlow flow, Role role, out IMMDevice? device);
    IMMDevice GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id);
    void RegisterEndpointNotificationCallback(IMMNotificationClient client);
    void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    int GetCount();
    IMMDevice Item(int index);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object Activate(in Guid interfaceId, int classContext, IntPtr activationParams);
    IPropertyStore OpenPropertyStore(int access);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetId();
    int GetState();
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    int GetCount();
    PropertyKey GetAt(int index);
    PropVariant GetValue(in PropertyKey key);
}

[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMNotificationClient
{
    void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);
    void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
    void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
    void OnDefaultDeviceChanged(DataFlow flow, Role role, [MarshalAs(UnmanagedType.LPWStr)] string? deviceId);
    void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PropertyKey key);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    void RegisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    int GetChannelCount();
    void SetMasterVolumeLevel(float levelDb, in Guid context);
    void SetMasterVolumeLevelScalar(float level, in Guid context);
    float GetMasterVolumeLevel();
    float GetMasterVolumeLevelScalar();
    void SetChannelVolumeLevel(int channel, float levelDb, in Guid context);
    void SetChannelVolumeLevelScalar(int channel, float level, in Guid context);
    float GetChannelVolumeLevel(int channel);
    float GetChannelVolumeLevelScalar(int channel);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, in Guid context);
    [return: MarshalAs(UnmanagedType.Bool)]
    bool GetMute();
}

[ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolumeCallback
{
    void OnNotify(IntPtr notificationData);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    void GetAudioSessionControlSlot();
    void GetSimpleAudioVolumeSlot();
    IAudioSessionEnumerator GetSessionEnumerator();
    void RegisterSessionNotification(IAudioSessionNotification notification);
    void UnregisterSessionNotification(IAudioSessionNotification notification);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    int GetCount();
    IAudioSessionControl2 GetSession(int index);
}

[ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionNotification
{
    void OnSessionCreated(IntPtr newSession);
}

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    [PreserveSig] int GetState(out SessionState state);
    void GetDisplayNameSlot();
    void SetDisplayNameSlot();
    void GetIconPathSlot();
    void SetIconPathSlot();
    void GetGroupingParamSlot();
    void SetGroupingParamSlot();
    void RegisterAudioSessionNotification(IAudioSessionEvents events);
    void UnregisterAudioSessionNotification(IAudioSessionEvents events);
    void GetSessionIdentifierSlot();
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetSessionInstanceIdentifier();
    int GetProcessId();
    /// <summary>S_OK (0) for the system sounds session, S_FALSE (1) otherwise.</summary>
    [PreserveSig] int IsSystemSoundsSession();
}

[ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEvents
{
    void OnDisplayNameChanged([MarshalAs(UnmanagedType.LPWStr)] string name, in Guid context);
    void OnIconPathChanged([MarshalAs(UnmanagedType.LPWStr)] string path, in Guid context);
    void OnSimpleVolumeChanged(float volume, [MarshalAs(UnmanagedType.Bool)] bool isMuted, in Guid context);
    void OnChannelVolumeChanged(int channelCount, IntPtr volumes, int changedChannel, in Guid context);
    void OnGroupingParamChanged(in Guid groupingParam, in Guid context);
    void OnStateChanged(SessionState state);
    void OnSessionDisconnected(int reason);
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    void SetMasterVolume(float level, in Guid context);
    float GetMasterVolume();
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, in Guid context);
    [return: MarshalAs(UnmanagedType.Bool)]
    bool GetMute();
}

[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
internal class PolicyConfigClass;

/// <summary>Undocumented; the only way to change the default device programmatically.</summary>
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    void Slot1();
    void Slot2();
    void Slot3();
    void Slot4();
    void Slot5();
    void Slot6();
    void Slot7();
    void Slot8();
    void GetPropertyValueSlot();
    void SetPropertyValueSlot();
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
}
