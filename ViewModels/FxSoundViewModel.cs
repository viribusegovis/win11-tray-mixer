using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mixer.FxSound;

namespace Mixer.ViewModels;

/// <summary>State behind the FxSound bar.</summary>
/// <param name="beforePowerChange">
/// Called with the new power state right before this app changes it, or as soon as a change made elsewhere is noticed.
/// </param>
/// <param name="handOver">
/// Called once FxSound has turned off, with the name of the device it was playing through.
/// </param>
internal sealed class FxSoundViewModel(FxSoundClient client, Action<bool> beforePowerChange, Action<string> handOver, Action<string> reportProblem) : ObservableObject
{
    private int _latestRequest;
    private FxSoundStatus? _status;
    private bool _isPowered;
    private IReadOnlyList<string> _presets = [];
    private string? _selectedPreset;

    /// <summary>The user chose a preset, as opposed to <see cref="SwitchPresetAsync"/>.</summary>
    public event Action? PresetPicked;

    /// <summary>Last state FxSound reported, or null while it cannot be controlled.</summary>
    public FxSoundStatus? Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsPowered
    {
        get => _isPowered;
        set
        {
            if (Set(ref _isPowered, value))
            {
                beforePowerChange(value);
                _ = ExecuteAsync(value ? () => client.SetPowerAsync(true) : TurnOffAsync, status => status.IsPowered == value, value ? "turn on" : "turn off");
            }
        }
    }

    public IReadOnlyList<string> Presets
    {
        get => _presets;
        private set => Set(ref _presets, value);
    }

    public string? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            // The ComboBox writes null while its item list is being replaced; that is not a user choice.
            if (value is not null && Set(ref _selectedPreset, value))
            {
                PresetPicked?.Invoke();
                _ = SwitchPresetAsync(value);
            }
        }
    }

    public Task RefreshAsync() => ExecuteAsync(() => Task.CompletedTask, _ => true, "report its status");

    public Task SwitchPresetAsync(string preset) =>
        ExecuteAsync(() => client.SetPresetAsync(preset), status => status.SelectedPreset == preset, $"switch to preset {preset}");

    public Task SetOutputAsync(string deviceName) =>
        ExecuteAsync(() => client.SetOutputAsync(deviceName), status => status.SelectedOutput == deviceName, $"switch to {deviceName}");

    /// <summary>
    /// While turning off, FxSound sets the Windows default to a device it remembers, which need not be
    /// the one it was playing through. The handover therefore has to come after FxSound is done.
    /// </summary>
    private async Task TurnOffAsync()
    {
        string? output = Status?.SelectedOutput;
        await client.SetPowerAsync(false);
        FxSoundStatus status = await client.ReadStatusAsync();
        // The user may have turned it back on in the meantime.
        if (output is not null && !status.IsPowered && !IsPowered)
        {
            handOver(output);
        }
    }

    /// <summary>
    /// Runs a command, then shows the state FxSound actually ended up in. FxSound reports no errors,
    /// so a failed command is only visible as an unchanged status.
    /// </summary>
    private async Task ExecuteAsync(Func<Task> command, Func<FxSoundStatus, bool> succeeded, string description)
    {
        int request = ++_latestRequest;
        try
        {
            await command();
            FxSoundStatus status = await client.ReadStatusAsync();
            if (request != _latestRequest)
            {
                return;
            }

            Show(status);
            if (!succeeded(status))
            {
                reportProblem($"FxSound didn't {description}.");
            }
        }
        catch (FxSoundUnavailableException) when (request != _latestRequest)
        {
            // A newer request is already finding out the current state.
        }
        catch (FxSoundUnavailableException)
        {
            Status = null;
        }
    }

    private void Show(FxSoundStatus status)
    {
        // Differs when FxSound was switched in its own window or by hotkey.
        if (Set(ref _isPowered, status.IsPowered, nameof(IsPowered)) && Status is not null)
        {
            beforePowerChange(status.IsPowered);
        }

        List<string> presets = status.Presets.BuiltIn.Concat(status.Presets.UserDefined).Select(preset => preset.Name).ToList();
        if (!presets.SequenceEqual(Presets))
        {
            Presets = presets;
            // Forces the notification below: the ComboBox dropped its selection with the old list.
            _selectedPreset = null;
        }
        Set(ref _selectedPreset, status.SelectedPreset, nameof(SelectedPreset));

        Status = status;
    }
}
