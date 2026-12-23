using System;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Mixer;

/// <summary>Notification-area icon: left click toggles the flyout, right click opens the menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string EqualizerGlyph = "\uE9E9";
    private static readonly TimeSpan _clickDuration = TimeSpan.FromMilliseconds(300);

    private readonly FlyoutWindow _flyout;
    private readonly Forms.NotifyIcon _icon;
    private bool _pressClosedFlyout;

    public TrayIcon(FlyoutWindow flyout, Action exit)
    {
        _flyout = flyout;
        Forms.Application.SetColorMode(Forms.SystemColorMode.System);

        var menu = new Forms.ContextMenuStrip();
        var startWithWindows = new Forms.ToolStripMenuItem("Start with Windows");
        startWithWindows.Click += (_, _) => ToggleStartWithWindows();
        // Read each time, because the entry can also be changed outside the app.
        menu.Opening += (_, _) => startWithWindows.Checked = StartupRegistration.IsEnabled;
        menu.Items.Add(startWithWindows);
        menu.Items.Add("Exit", null, (_, _) => exit());
        _icon = new Forms.NotifyIcon { Text = "Mixer", ContextMenuStrip = menu, Icon = DrawIcon(), Visible = true };
        _icon.MouseDown += OnMouseDown;
        _icon.MouseClick += OnMouseClick;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _icon.Dispose();
    }

    // Pressing the icon takes focus from an open flyout and closes it before the click arrives, so
    // the click must not reopen it.
    private void OnMouseDown(object? sender, Forms.MouseEventArgs e) =>
        _pressClosedFlyout = _flyout.IsVisible || DateTime.UtcNow - _flyout.LastHidden < _clickDuration;

    private void OnMouseClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button != Forms.MouseButtons.Left)
        {
            return;
        }

        if (_pressClosedFlyout)
        {
            _flyout.Hide();
        }
        else
        {
            _flyout.ShowNearTaskbar();
        }
    }

    private static void ToggleStartWithWindows()
    {
        if (StartupRegistration.IsEnabled)
        {
            StartupRegistration.Disable();
        }
        else
        {
            StartupRegistration.Enable();
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            Icon? previous = _icon.Icon;
            _icon.Icon = DrawIcon();
            previous?.Dispose();
        }
    }

    // The taskbar has its own light/dark setting, separate from the one apps follow.
    private static Icon DrawIcon()
    {
        bool isLight = Registry.GetValue(PersonalizeKey, "SystemUsesLightTheme", 0) is 1;
        int size = Forms.SystemInformation.SmallIconSize.Width;
        using var bitmap = new Bitmap(size, size);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        using (var font = new Font("Segoe Fluent Icons", size, GraphicsUnit.Pixel))
        {
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(EqualizerGlyph, font, isLight ? Brushes.Black : Brushes.White, 0, 0, StringFormat.GenericTypographic);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using Icon borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
