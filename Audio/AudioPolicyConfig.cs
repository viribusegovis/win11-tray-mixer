using System;
using System.Runtime.InteropServices;

namespace Mixer.Audio;

/// <summary>
/// Per-app output routing through the undocumented Windows.Media.Internal.AudioPolicyConfig
/// WinRT factory, the same store the Settings "Volume mixer" page writes to.
/// </summary>
internal sealed class AudioPolicyConfig
{
    private const string RuntimeClassName = "Windows.Media.Internal.AudioPolicyConfig";
    private const string DevicePrefix = @"\\?\SWD#MMDEVAPI#";
    private const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";

    private readonly IAudioPolicyConfigFactory _factory = CreateFactory();

    /// <summary>Returns the device the process is pinned to, or null when it follows the default.</summary>
    public string? GetRoute(int processId)
    {
        int result = _factory.GetPersistedDefaultAudioEndpoint(processId, DataFlow.Render, Role.Multimedia, out IntPtr handle);
        // Windows rejects the query for processes it does not track (protected or just exited);
        // those cannot be pinned, so they follow the default.
        if (result < 0)
        {
            return null;
        }

        string path = ReadAndDeleteString(handle);
        return path.StartsWith(DevicePrefix, StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(RenderSuffix, StringComparison.OrdinalIgnoreCase)
                ? path[DevicePrefix.Length..^RenderSuffix.Length]
                : null;
    }

    public void SetRoute(int processId, string deviceId)
    {
        string path = DevicePrefix + deviceId + RenderSuffix;
        Marshal.ThrowExceptionForHR(WindowsCreateString(path, path.Length, out IntPtr handle));
        try
        {
            WriteRoute(processId, handle);
        }
        finally
        {
            Marshal.ThrowExceptionForHR(WindowsDeleteString(handle));
        }
    }

    /// <summary>A null HSTRING clears the pin, so the process follows the default device again.</summary>
    public void ClearRoute(int processId) => WriteRoute(processId, IntPtr.Zero);

    private void WriteRoute(int processId, IntPtr devicePath)
    {
        foreach (Role role in (Role[])[Role.Console, Role.Multimedia])
        {
            int result = _factory.SetPersistedDefaultAudioEndpoint(processId, DataFlow.Render, role, devicePath);
            if (result < 0)
            {
                throw new COMException($"SetPersistedDefaultAudioEndpoint failed for process {processId}, role {role}", result);
            }
        }
    }

    private static IAudioPolicyConfigFactory CreateFactory()
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(RuntimeClassName, RuntimeClassName.Length, out IntPtr className));
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(className, typeof(IAudioPolicyConfigFactory).GUID, out object factory));
            return (IAudioPolicyConfigFactory)factory;
        }
        finally
        {
            Marshal.ThrowExceptionForHR(WindowsDeleteString(className));
        }
    }

    private static string ReadAndDeleteString(IntPtr handle)
    {
        string text = Marshal.PtrToStringUni(WindowsGetStringRawBuffer(handle, out int length), length);
        Marshal.ThrowExceptionForHR(WindowsDeleteString(handle));
        return text;
    }

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr className, in Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr handle);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr handle);

    [DllImport("combase.dll")]
    private static extern IntPtr WindowsGetStringRawBuffer(IntPtr handle, out int length);

    // IID for Windows 10 21H2 and later, including Windows 11. Declared as IUnknown with the three
    // IInspectable slots padded by hand because .NET no longer marshals WinRT interfaces.
    [ComImport, Guid("AB3D4648-E242-459F-B02F-541C70306324"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioPolicyConfigFactory
    {
        void GetIidsSlot();
        void GetRuntimeClassNameSlot();
        void GetTrustLevelSlot();
        void AddContextVolumeChangedSlot();
        void RemoveContextVolumeChangedSlot();
        void AddRingerVibrateStateChangedSlot();
        void RemoveRingerVibrateStateChangedSlot();
        void SetVolumeGroupGainForIdSlot();
        void GetVolumeGroupGainForIdSlot();
        void GetActiveVolumeGroupForEndpointIdSlot();
        void GetVolumeGroupsForEndpointSlot();
        void GetCurrentVolumeContextSlot();
        void SetVolumeGroupMuteForIdSlot();
        void GetVolumeGroupMuteForIdSlot();
        void SetRingerVibrateStateSlot();
        void GetRingerVibrateStateSlot();
        void SetPreferredChatApplicationSlot();
        void ResetPreferredChatApplicationSlot();
        void GetPreferredChatApplicationSlot();
        void GetCurrentChatApplicationsSlot();
        void AddChatContextChangedSlot();
        void RemoveChatContextChangedSlot();
        [PreserveSig] int SetPersistedDefaultAudioEndpoint(int processId, DataFlow flow, Role role, IntPtr devicePath);
        [PreserveSig] int GetPersistedDefaultAudioEndpoint(int processId, DataFlow flow, Role role, out IntPtr devicePath);
    }
}
