using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Mixer.FxSound;

/// <summary>
/// Controls the running FxSound instance through its command line. Options need the "--name=value"
/// form; FxSound silently ignores "--name value".
/// </summary>
internal sealed class FxSoundClient
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(25);

    private static readonly string _executable = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FxSound LLC", "FxSound", "FxSound.exe");

    private static readonly string _statusFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FxSound", "status.json");

    // The interface name comes from the driver, so it survives the user renaming the device.
    public static bool IsFxSoundDevice(string deviceName) =>
        deviceName.Contains("FxSound Audio Enhancer", StringComparison.OrdinalIgnoreCase);

    /// <summary>FxSound's own stream to the physical device, as opposed to an app the user listens to.</summary>
    public static bool IsFxSoundApp(string appKey) => string.Equals(appKey, _executable, StringComparison.OrdinalIgnoreCase);

    public Task SetPowerAsync(bool isPowered) => ChangeAsync($"--power={(isPowered ? 1 : 0)}");

    public Task SetPresetAsync(string preset) => ChangeAsync($"--preset=\"{preset}\"");

    public Task SetOutputAsync(string deviceName) => ChangeAsync($"--output=\"{deviceName}\"");

    /// <exception cref="FxSoundUnavailableException">
    /// FxSound is not installed, not running, or too old to know --status (added in 1.2.11).
    /// </exception>
    public async Task<FxSoundStatus> ReadStatusAsync()
    {
        DateTime requested = DateTime.UtcNow;
        await RunAsync("--status");

        // The command only forwards the request; the running instance writes the file afterwards. A
        // file older than the request is left over from an earlier query.
        using var timeout = new CancellationTokenSource(_timeout);
        while (File.GetLastWriteTimeUtc(_statusFile) < requested)
        {
            if (timeout.IsCancellationRequested)
            {
                throw new FxSoundUnavailableException("FxSound did not answer --status", null);
            }
            await Task.Delay(_pollInterval);
        }

        try
        {
            string json = await File.ReadAllTextAsync(_statusFile);
            return JsonSerializer.Deserialize<FxSoundStatus>(json)
                ?? throw new FxSoundUnavailableException($"{_statusFile} is empty", null);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            throw new FxSoundUnavailableException($"Could not read {_statusFile}: {exception.Message}", exception);
        }
    }

    // FxSound brings its main window to the front after every change unless told to stay minimized.
    private static Task ChangeAsync(string option) => RunAsync($"{option} --run_minimized");

    private static async Task RunAsync(string arguments)
    {
        // Without a running instance to forward to, the command would launch the FxSound app itself.
        if (!File.Exists(_executable) || !IsRunning())
        {
            throw new FxSoundUnavailableException("FxSound is not installed or not running", null);
        }

        try
        {
            using Process process = Process.Start(new ProcessStartInfo(_executable, arguments) { UseShellExecute = false })!;
            using var timeout = new CancellationTokenSource(_timeout);
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (Exception exception) when (exception is Win32Exception or OperationCanceledException)
        {
            throw new FxSoundUnavailableException($"FxSound {arguments} failed: {exception.Message}", exception);
        }
    }

    private static bool IsRunning()
    {
        Process[] processes = Process.GetProcessesByName("FxSound");
        foreach (Process process in processes)
        {
            process.Dispose();
        }
        return processes.Length > 0;
    }
}
