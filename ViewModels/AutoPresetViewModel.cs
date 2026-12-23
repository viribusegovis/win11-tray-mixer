using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Mixer.Audio;
using Mixer.AutoPreset;

namespace Mixer.ViewModels;

/// <summary>
/// Switches the FxSound preset to match what is playing. Purely event-driven; the only timer is the
/// one-shot debounce, which runs just after a change.
/// </summary>
internal sealed class AutoPresetViewModel : ObservableObject
{
    private static readonly TimeSpan _debounce = TimeSpan.FromSeconds(2.5);

    private readonly FxSoundViewModel _fxSound;
    private readonly Action<string> _reportProblem;
    private readonly DispatcherTimer _timer;
    private readonly MediaSessionWatcher _watcher;
    private PresetRules? _rules;
    private IReadOnlyList<AppIdentity> _playingApps = [];
    private IReadOnlyList<MediaSession> _mediaSessions = [];
    private PlayingMedia? _settled;
    private PlayingMedia? _pending;
    private bool _isWatching;
    private bool _isOn;
    private bool _isPaused;
    private bool _wasReady;

    public AutoPresetViewModel(FxSoundViewModel fxSound, Dispatcher dispatcher, Action<string> reportProblem)
    {
        _fxSound = fxSound;
        _reportProblem = reportProblem;
        _timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = _debounce };
        _timer.Tick += (_, _) => Settle();
        _watcher = new MediaSessionWatcher(dispatcher, sessions =>
        {
            _mediaSessions = sessions;
            Evaluate();
        });
        _fxSound.PresetPicked += Pause;
        _fxSound.PropertyChanged += OnFxSoundChanged;
        LoadRules();
        IsOn = AppSettings.Load().IsAutoPresetOn;
    }

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (!Set(ref _isOn, value))
            {
                return;
            }

            new AppSettings(value).Save();
            IsPaused = false;
            _settled = null;
            if (value && !_isWatching)
            {
                _isWatching = true;
                _watcher.Start();
            }
            Evaluate();
        }
    }

    /// <summary>The user picked a preset; it stays until the current media stops or changes.</summary>
    public bool IsPaused
    {
        get => _isPaused;
        private set => Set(ref _isPaused, value);
    }

    public void LoadRules()
    {
        try
        {
            _rules = PresetRules.Load();
        }
        catch (InvalidDataException exception)
        {
            // Without readable rules nothing is switched; guessing would override the user's intent.
            _rules = null;
            _reportProblem($"Auto preset is off: {exception.Message}");
        }
        Evaluate();
    }

    public void ShowPlayingApps(IReadOnlyList<AppIdentity> apps)
    {
        _playingApps = apps;
        Evaluate();
    }

    private void Pause()
    {
        // The choice is for what is playing right now, including media whose switch was still pending.
        _settled = Detect();
        _pending = null;
        _timer.Stop();
        IsPaused = IsOn;
    }

    /// <summary>Starts the debounce when the playing media differs from what the preset was chosen for.</summary>
    private void Evaluate()
    {
        PlayingMedia? current = Detect();
        if (current is null || current == _settled)
        {
            _pending = null;
            _timer.Stop();
        }
        else if (current != _pending)
        {
            _pending = current;
            _timer.Stop();
            _timer.Start();
        }
    }

    private void Settle()
    {
        _timer.Stop();
        // Window titles raise no event here, and a browser may only have updated its title by now.
        PlayingMedia? current = Detect();
        if (current != _pending)
        {
            Evaluate();
            return;
        }

        _pending = null;
        _settled = current;
        IsPaused = false;
        ApplyPreset();
    }

    private PlayingMedia? Detect()
    {
        if (!IsOn || _rules is null)
        {
            return null;
        }

        IReadOnlyList<string> windowTitles = _mediaSessions.Count > 0 ? WindowTitles.Read() : [];
        return MediaDetector.Detect(_rules, _playingApps, _mediaSessions, windowTitles);
    }

    private void ApplyPreset()
    {
        if (_settled is null || _rules is null || IsPaused || _fxSound.Status is not { IsPowered: true })
        {
            return;
        }

        string wanted = _rules.PresetFor(_settled.Kind);
        string? preset = _fxSound.Presets.FirstOrDefault(name => string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase));
        if (preset is null)
        {
            _reportProblem($"FxSound has no preset called \"{wanted}\". Check preset-rules.json.");
        }
        else if (preset != _fxSound.SelectedPreset)
        {
            _ = _fxSound.SwitchPresetAsync(preset);
        }
    }

    // FxSound may only have become available, or been turned on, after the media settled.
    private void OnFxSoundChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FxSoundViewModel.Status))
        {
            bool isReady = _fxSound.Status is { IsPowered: true };
            if (isReady && !_wasReady)
            {
                ApplyPreset();
            }
            _wasReady = isReady;
        }
    }
}
