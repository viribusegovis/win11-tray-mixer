using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Mixer.ViewModels;
using Forms = System.Windows.Forms;

namespace Mixer;

public partial class FlyoutWindow : Window
{
    private const double ScreenMargin = 12;
    private const double SlideDistance = 18;
    private const int WmWindowPosChanging = 0x0046;
    private const int WmStyleChanging = 0x007C;
    private const int ExtendedStyle = -20;
    private const int LayeredStyle = 0x80000;
    private const int DwmCornerPreference = 33;
    private const int DwmSystemBackdropType = 38;
    private const int RoundCorners = 2;
    private const int MicaBackdrop = 2;

    private static readonly Duration _slideDuration = TimeSpan.FromMilliseconds(170);

    private static readonly DependencyProperty _slideProgressProperty = DependencyProperty.Register(
        "SlideProgress", typeof(double), typeof(FlyoutWindow), new PropertyMetadata(1.0, (window, _) => ((FlyoutWindow)window).ApplySlide()));

    private readonly MixerViewModel _viewModel;
    private readonly IntPtr _handle;
    private System.Drawing.Rectangle _workArea = Forms.Screen.PrimaryScreen!.WorkingArea;
    private System.Drawing.Point _dragStart;
    private AppViewModel? _pressedApp;

    internal FlyoutWindow(MixerViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        IsVisibleChanged += OnIsVisibleChanged;

        _handle = new WindowInteropHelper(this).EnsureHandle();
        HwndSource source = HwndSource.FromHwnd(_handle);
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        source.AddHook(OnWindowMessage);
        SetWindowLongPtr(_handle, ExtendedStyle, GetWindowLongPtr(_handle, ExtendedStyle) | LayeredStyle);
        SetWindowAttribute(DwmCornerPreference, RoundCorners);
        SetWindowAttribute(DwmSystemBackdropType, MicaBackdrop);
    }

    internal DateTime LastHidden { get; private set; }

    internal void ShowNearTaskbar()
    {
        // Picks up edits to preset-rules.json.
        _viewModel.AutoPreset.LoadRules();
        _workArea = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        MaxHeight = (_workArea.Height / VisualTreeHelper.GetDpi(this).DpiScaleY) - (2 * ScreenMargin);
        // Start values go in before the window appears, so no frame shows it at its final place.
        BeginAnimation(_slideProgressProperty, null);
        SetValue(_slideProgressProperty, SystemParameters.ClientAreaAnimation ? 0.0 : 1.0);
        ApplySlide();
        Show();
        Activate();
        SetForegroundWindow(_handle);
        BeginAnimation(_slideProgressProperty, new DoubleAnimation(1, _slideDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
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
    /// Moves and fades the window itself rather than its content: the backdrop comes along, and mouse
    /// and drop hit-testing always match what is on screen.
    /// </summary>
    private void ApplySlide()
    {
        const uint noSizeMoveOrderOrActivation = 0x17;
        const uint useAlpha = 0x2;
        double progress = (double)GetValue(_slideProgressProperty);
        if (!SetLayeredWindowAttributes(_handle, 0, (byte)(255 * progress), useAlpha))
        {
            throw new Win32Exception();
        }
        // The message hook below fills in the actual position.
        SetWindowPos(_handle, IntPtr.Zero, 0, 0, 0, 0, noSizeMoveOrderOrActivation);
    }

    /// <summary>
    /// Pins the bottom-right corner next to the taskbar on every move or resize, so the flyout grows
    /// upwards without first flashing at the wrong place.
    /// </summary>
    private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmStyleChanging && (int)wParam == ExtendedStyle)
        {
            // WPF strips the layered style from windows without AllowsTransparency, but the fade needs
            // it, and AllowsTransparency would rule out the backdrop.
            StyleChange change = Marshal.PtrToStructure<StyleChange>(lParam);
            change.NewStyle |= LayeredStyle;
            Marshal.StructureToPtr(change, lParam, false);
            handled = true;
        }
        else if (message == WmWindowPosChanging)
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

            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int margin = (int)(ScreenMargin * scale);
            int slide = (int)Math.Round(SlideDistance * scale * (1 - (double)GetValue(_slideProgressProperty)));
            position.X = _workArea.Right - margin - position.Width;
            position.Y = _workArea.Bottom - margin - position.Height + slide;
            position.Flags &= ~noMove;
            Marshal.StructureToPtr(position, lParam, false);
        }
        return IntPtr.Zero;
    }

    // Problems can come up while the flyout is hidden, so a message stays until it has been on screen.
    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible)
        {
            _viewModel.Message = null;
        }
    }

    private void OnSetDefaultClick(object sender, RoutedEventArgs e) => _viewModel.SetDefault(GetDevice(sender));

    private void OnResetRouteClick(object sender, RoutedEventArgs e)
    {
        _viewModel.Message = null;
        GetApp(sender).ResetRoute();
    }

    // Sliders and buttons mark the press as handled, so only the rest of the row starts a drag.
    private void OnAppMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = Forms.Cursor.Position;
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
        // Screen coordinates: the window can move under a resting cursor while it slides or grows.
        System.Drawing.Point cursor = Forms.Cursor.Position;
        System.Drawing.Size threshold = Forms.SystemInformation.DragSize;
        bool isDrag = Math.Abs(cursor.X - _dragStart.X) >= threshold.Width || Math.Abs(cursor.Y - _dragStart.Y) >= threshold.Height;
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
            // Cancelling with Esc ends the drag while the cursor is still inside a card.
            foreach (DeviceViewModel device in _viewModel.Devices)
            {
                device.IsDropTarget = false;
            }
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

    private void OnDeviceDragLeave(object sender, DragEventArgs e)
    {
        // Also raised when the cursor moves between elements inside the card, where clearing the
        // highlight would make it blink.
        var card = (FrameworkElement)sender;
        System.Drawing.Point cursor = Forms.Cursor.Position;
        Point position = card.PointFromScreen(new Point(cursor.X, cursor.Y));
        if (!new Rect(card.RenderSize).Contains(position))
        {
            GetDevice(sender).IsDropTarget = false;
        }
    }

    private void OnDeviceDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        DeviceViewModel device = GetDevice(sender);
        device.IsDropTarget = false;
        if (_viewModel.DraggedApp is AppViewModel app && !device.Apps.Contains(app))
        {
            _viewModel.Message = null;
            _viewModel.Move(app, device);
        }
    }

    private static DeviceViewModel GetDevice(object element) => (DeviceViewModel)((FrameworkElement)element).DataContext;

    private static AppViewModel GetApp(object element) => (AppViewModel)((FrameworkElement)element).DataContext;

    private void SetWindowAttribute(int attribute, int value) =>
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(_handle, attribute, in value, sizeof(int)));

    [StructLayout(LayoutKind.Sequential)]
    private struct StyleChange
    {
        public int OldStyle;
        public int NewStyle;
    }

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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, int colorKey, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
}
