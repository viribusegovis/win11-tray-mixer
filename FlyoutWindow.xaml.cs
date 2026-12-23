using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Mixer.ViewModels;
using Forms = System.Windows.Forms;

namespace Mixer;

public partial class FlyoutWindow : Window
{
    private const double ScreenMargin = 12;
    private const int WmWindowPosChanging = 0x0046;
    private const int DwmCornerPreference = 33;
    private const int DwmSystemBackdropType = 38;
    private const int RoundCorners = 2;
    private const int MicaBackdrop = 2;

    private readonly MixerViewModel _viewModel;
    private readonly IntPtr _handle;
    private System.Drawing.Rectangle _workArea = Forms.Screen.PrimaryScreen!.WorkingArea;
    private Point _dragStart;
    private AppViewModel? _pressedApp;

    internal FlyoutWindow(MixerViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        _handle = new WindowInteropHelper(this).EnsureHandle();
        HwndSource source = HwndSource.FromHwnd(_handle);
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        source.AddHook(OnWindowMessage);
        SetWindowAttribute(DwmCornerPreference, RoundCorners);
        SetWindowAttribute(DwmSystemBackdropType, MicaBackdrop);
    }

    internal DateTime LastHidden { get; private set; }

    internal void ShowNearTaskbar()
    {
        _viewModel.Message = null;
        _workArea = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        MaxHeight = (_workArea.Height / VisualTreeHelper.GetDpi(this).DpiScaleY) - (2 * ScreenMargin);
        Show();
        Activate();
        SetForegroundWindow(_handle);
        _ = _viewModel.FxSound.RefreshAsync();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        LastHidden = DateTime.UtcNow;
        Hide();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Hide();
        }
    }

    // Alt+F4 would destroy the window; the tray icon needs it for the next click.
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            Hide();
        }
    }

    /// <summary>
    /// Pins the bottom-right corner next to the taskbar on every move or resize, so the flyout grows
    /// upwards without first flashing at the wrong place.
    /// </summary>
    private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmWindowPosChanging)
        {
            const uint noSize = 0x1;
            const uint noMove = 0x2;
            WindowPosition position = Marshal.PtrToStructure<WindowPosition>(lParam);
            if ((position.Flags & noSize) != 0)
            {
                GetWindowRect(window, out NativeRect rect);
                position.Width = rect.Right - rect.Left;
                position.Height = rect.Bottom - rect.Top;
            }

            int margin = (int)(ScreenMargin * VisualTreeHelper.GetDpi(this).DpiScaleX);
            position.X = _workArea.Right - margin - position.Width;
            position.Y = _workArea.Bottom - margin - position.Height;
            position.Flags &= ~noMove;
            Marshal.StructureToPtr(position, lParam, false);
        }
        return IntPtr.Zero;
    }

    private void OnSetDefaultClick(object sender, RoutedEventArgs e) => GetDevice(sender).MakeDefault();

    private void OnResetRouteClick(object sender, RoutedEventArgs e)
    {
        _viewModel.Message = null;
        GetApp(sender).ResetRoute();
    }

    // Sliders and buttons mark the press as handled, so only the rest of the row starts a drag.
    private void OnAppMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _pressedApp = GetApp(sender);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _pressedApp = null;
    }

    // Handled for the whole window: a quick drag is already over another row by its first move event,
    // so the app has to be the one that was pressed, not the one under the cursor.
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Vector distance = e.GetPosition(this) - _dragStart;
        bool isDrag = Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (_pressedApp is not { CanRoute: true } app || e.LeftButton != MouseButtonState.Pressed || !isDrag)
        {
            return;
        }

        _pressedApp = null;

        _viewModel.DraggedApp = app;
        try
        {
            DragDrop.DoDragDrop(this, new DataObject(typeof(AppViewModel), app), DragDropEffects.Move);
        }
        finally
        {
            _viewModel.DraggedApp = null;
            DragLabel.Visibility = Visibility.Collapsed;
        }
    }

    private void OnDeviceDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        DeviceViewModel device = GetDevice(sender);
        if (_viewModel.DraggedApp is not AppViewModel app)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        bool isElsewhere = !device.Apps.Contains(app);
        device.IsDropTarget = isElsewhere;
        e.Effects = isElsewhere ? DragDropEffects.Move : DragDropEffects.None;

        Point cursor = e.GetPosition(Root);
        Canvas.SetLeft(DragLabel, cursor.X + 14);
        Canvas.SetTop(DragLabel, cursor.Y + 14);
        DragLabel.Visibility = Visibility.Visible;
    }

    private void OnDeviceDragLeave(object sender, DragEventArgs e) => GetDevice(sender).IsDropTarget = false;

    private void OnDeviceDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        DeviceViewModel device = GetDevice(sender);
        device.IsDropTarget = false;
        if (_viewModel.DraggedApp is AppViewModel app && !device.Apps.Contains(app))
        {
            _viewModel.Message = null;
            device.Receive(app);
        }
    }

    private static DeviceViewModel GetDevice(object element) => (DeviceViewModel)((FrameworkElement)element).DataContext;

    private static AppViewModel GetApp(object element) => (AppViewModel)((FrameworkElement)element).DataContext;

    private void SetWindowAttribute(int attribute, int value) =>
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(_handle, attribute, in value, sizeof(int)));

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPosition
    {
        public IntPtr Window;
        public IntPtr InsertAfter;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
}
