using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace GearDock;

public partial class App : Application
{
    private BatteryViewModel? _trayBattery;
    private string _trayName = "Razer Viper V3 Pro";
    private DeviceSettings _devices = null!;
    private GameReminderService _games = null!;
    private GameMonitor? _gameMonitor;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _visibilityTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly VisibilityGuard _visibility = new();
    private long _revealUntil;
    private TrayIcon? _tray;
    private SettingsWindow? _settings;
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\GearDock.ShowWidget", out bool first);
        if (!first)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }

        // Both services read their settings during construction.
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        SettingsMigration.CopyLegacyFiles(localAppData);
        _devices = new DeviceSettings();
        _games = new GameReminderService(Path.Combine(localAppData, "GearDock", "game-reminders.json"),
            () => DateTime.Now);
        _devices.Startup.InitializeForCurrentUser();
        _tray = new TrayIcon(() => Reveal(false), () => Reveal(true), Refresh, ShowSettings, Shutdown);
        CreateWidget();
        _games.Changed += () => ((MainWindow)MainWindow).DisplayGames(_games.Pending);
        _gameMonitor = new GameMonitor(_games, _tray.RemindGames);
        _gameMonitor.Start();
        _devices.Changed += () =>
        {
            ((MainWindow)MainWindow).Display(_devices.Devices);
            SelectTrayBattery();
        };
        SelectTrayBattery();
        _listener = ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.InvokeAsync(() => Reveal(false)), null, Timeout.Infinite, false);
        _visibilityTimer.Tick += (_, _) => CheckVisibility();
        _visibilityTimer.Start();
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    private void SelectTrayBattery()
    {
        var device = _devices.TrayDevice;
        var battery = device?.Battery ?? _devices.ViperBattery;
        string name = device is { IsSteelSeries: true } or { IsSony: true } ? device.Name : "Razer Viper V3 Pro";
        if (_trayBattery == battery && _trayName == name) return;
        if (_trayBattery != null) _trayBattery.PropertyChanged -= BatteryChanged;
        _trayBattery = battery;
        _trayName = name;
        battery.PropertyChanged += BatteryChanged;
        UpdateTray();
    }

    private void BatteryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BatteryViewModel.Reading)) UpdateTray();
    }

    private void UpdateTray()
    {
        if (_trayBattery is { } battery)
            _tray?.Update(battery.Reading.Percent, battery.Reading.Charging, battery.Status, _trayName);
    }

    internal void ShowSettings()
    {
        // The widget can be replaced on a virtual desktop switch, so it cannot own this window.
        if (_settings is null)
        {
            _settings = new SettingsWindow(_devices, _games);
            _settings.Closed += (_, _) => _settings = null;
        }
        _settings.ShowInForeground();
    }

    private MainWindow CreateWidget()
    {
        var previous = MainWindow;
        var widget = new MainWindow();
        MainWindow = widget;
        widget.Show();
        widget.Display(_devices.Devices);
        widget.DisplayGames(_games.Pending);
        widget.UpdateLayer(Environment.TickCount64 < _revealUntil);
        // Assign the new main window before closing the old one to keep the app alive.
        previous?.Close();
        return widget;
    }

    private void CheckVisibility()
    {
        if (MainWindow is not MainWindow { IsVisible: true } widget) return;
        long now = Environment.TickCount64;
        if (_visibility.ShouldRecreate(widget.ShellCloaked, now))
            CreateWidget();
        else
            widget.UpdateLayer(now < _revealUntil);
    }

    private void Reveal(bool reset)
    {
        _revealUntil = Environment.TickCount64 + 6000;
        var widget = (MainWindow)MainWindow;
        if (!widget.IsVisible)
        {
            ShowSettings();
            return;
        }
        if (widget.ShellCloaked) widget = CreateWidget();
        widget.RestorePosition(reset);
        widget.Show();
        widget.UpdateLayer(true);
        Refresh();
    }

    internal void Refresh() => _ = _devices.RefreshAsync();

    protected override void OnExit(ExitEventArgs e)
    {
        _timer.Stop();
        _gameMonitor?.Stop();
        _visibilityTimer.Stop();
        _tray?.Dispose();
        _listener?.Unregister(null);
        _showRequest?.Dispose();
        base.OnExit(e);
    }
}
