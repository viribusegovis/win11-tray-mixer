using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mixer.FxSound;

namespace Mixer.ViewModels;

/// <summary>Inline FxSound controls; hidden while <see cref="IsAvailable"/> is false.</summary>
internal sealed class FxSoundViewModel(FxSoundClient client, Action<string> reportProblem) : ObservableObject
{
    private int _latestRequest;
    private bool _isAvailable;
    private bool _isPowered;
    private IReadOnlyList<string> _presets = [];
    private IReadOnlyList<string> _outputs = [];
    private string? _selectedPreset;
    private string? _selectedOutput;

    public bool IsAvailable
    {
        get => _isAvailable;
        private set => Set(ref _isAvailable, value);
    }

    public bool IsPowered
    {
        get => _isPowered;
        set
        {
            if (Set(ref _isPowered, value))
            {
                _ = ExecuteAsync(() => client.SetPowerAsync(value), status => status.IsPowered == value, value ? "turn on" : "turn off");
            }
        }
    }

    public IReadOnlyList<string> Presets
    {
        get => _presets;
        private set => Set(ref _presets, value);
    }

    public IReadOnlyList<string> Outputs
    {
        get => _outputs;
        private set => Set(ref _outputs, value);
    }

    // The ComboBox writes null while its item list is being replaced; that is not a user choice.
    public string? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is not null && Set(ref _selectedPreset, value))
            {
                _ = ExecuteAsync(() => client.SetPresetAsync(value), status => status.SelectedPreset == value, $"switch to preset {value}");
            }
        }
    }

    public string? SelectedOutput
    {
        get => _selectedOutput;
        set
        {
            if (value is not null && Set(ref _selectedOutput, value))
            {
                _ = ExecuteAsync(() => client.SetOutputAsync(value), status => status.SelectedOutput == value, $"switch to {value}");
            }
        }
    }

    public Task RefreshAsync() => ExecuteAsync(() => Task.CompletedTask, _ => true, "report its status");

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
            IsAvailable = false;
        }
    }

    private void Show(FxSoundStatus status)
    {
        Set(ref _isPowered, status.IsPowered, nameof(IsPowered));

        List<string> presets = status.Presets.BuiltIn.Concat(status.Presets.UserDefined).Select(preset => preset.Name).ToList();
        if (!presets.SequenceEqual(Presets))
        {
            Presets = presets;
            // Forces the notification below: the ComboBox dropped its selection with the old list.
            _selectedPreset = null;
        }
        Set(ref _selectedPreset, status.SelectedPreset, nameof(SelectedPreset));

        if (!status.Outputs.SequenceEqual(Outputs))
        {
            Outputs = status.Outputs;
            _selectedOutput = null;
        }
        Set(ref _selectedOutput, status.SelectedOutput, nameof(SelectedOutput));

        IsAvailable = true;
    }
}
