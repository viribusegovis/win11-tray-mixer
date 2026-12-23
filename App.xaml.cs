using System.Threading;
using System.Windows;
using Mixer.Audio;
using Mixer.FxSound;
using Mixer.ViewModels;

namespace Mixer;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private TrayIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, "Mixer.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        StartupRegistration.UpdatePath();

        var audio = new AudioService();
        var viewModel = new MixerViewModel(audio, new FxSoundClient(), Dispatcher);
        audio.SnapshotPublished += snapshot => Dispatcher.BeginInvoke(() => viewModel.Apply(snapshot));
        audio.Failed += message => Dispatcher.BeginInvoke(() => viewModel.Message = message);

        var flyout = new FlyoutWindow(viewModel);
        _trayIcon = new TrayIcon(flyout, Shutdown);
        audio.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}
