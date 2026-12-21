using System;
using System.Windows;
using System.Windows.Input;

namespace GearDock;

public partial class SettingsWindow : Window
{
    private readonly DeviceSettings _settings;
    private readonly GameReminderService _games;

    internal SettingsWindow(DeviceSettings settings, GameReminderService games)
    {
        InitializeComponent();
        _settings = settings;
        _games = games;
        settings.Startup.Reload();
        DataContext = settings;
        _ = settings.RefreshAsync();
    }

    internal void ShowInForeground()
    {
        // The desktop widget uses WS_EX_NOACTIVATE, so Show alone can leave us behind other windows.
        Topmost = true;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        if (!Activate()) Topmost = false;
    }

    protected override void OnDeactivated(EventArgs e)
    {
        Topmost = false;
        base.OnDeactivated(e);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (IsLoaded) _settings.Startup.Reload();
    }

    private void ChangeStartup(object sender, RoutedEventArgs e) =>
        _settings.Startup.SetEnabled(StartupToggle.IsChecked == true);

    private void RefreshDevices(object sender, RoutedEventArgs e) => _ = _settings.RefreshAsync();

    private void OpenGameSettings(object sender, RoutedEventArgs e)
    {
        var window = new GameSettingsWindow(_games) { Owner = this };
        window.UseSettingsStyles(this);
        window.ShowDialog();
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Close();
    }
}
