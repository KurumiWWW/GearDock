using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml.Linq;
using Forms = System.Windows.Forms;

namespace GearDock;

public partial class MainWindow : Window
{
    private DesktopHost _desktop = null!;
    private DesktopPlacement _position;
    private System.Drawing.Point? _dragOffset;
    private string[] _gameNames = [];

    public MainWindow() => InitializeComponent();

    public const double DeviceRowHeight = 44;
    public static Geometry? PlayStationLogo { get; } = LoadLogo("playstation");
    public static Geometry? RazerLogo { get; } = LoadLogo("razer");
    public static Geometry? SteelSeriesLogo { get; } = LoadLogo("steelseries");

    private static Geometry? LoadLogo(string brand)
    {
        try
        {
            // The bundled SVG contains a single path in WPF-compatible path syntax.
            var uri = new Uri($"/GearDock;component/Assets/Brands/{brand}.svg", UriKind.Relative);
            using var stream = Application.GetResourceStream(uri)?.Stream;
            if (stream == null) return null;
            var data = XElement.Load(stream).Element("{http://www.w3.org/2000/svg}path")?.Attribute("d")?.Value;
            if (string.IsNullOrWhiteSpace(data)) return null;
            var logo = Geometry.Parse("F1 " + data);
            logo.Freeze();
            return logo;
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Xml.XmlException or FormatException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot load {0} logo: {1}", brand, ex.Message);
            return null;
        }
    }

    internal void Display(DeviceChoice[] devices)
    {
        var selected = devices.Where(d => d.IsSelected).ToArray();
        DeviceRows.ItemsSource = selected;
        UpdateWidgetLayout(selected);
    }

    internal void DisplayGames(string[] names)
    {
        _gameNames = names;
        GameRows.ItemsSource = names;
        GamesPanel.Visibility = names.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var selected = DeviceRows.ItemsSource as DeviceChoice[] ?? [];
        UpdateWidgetLayout(selected);
    }

    private void UpdateWidgetLayout(DeviceChoice[] selected)
    {
        if (selected.Length == 0 && _gameNames.Length == 0)
        {
            Hide();
            return;
        }
        double width = selected.Length == 1 && selected[0].Info.Id == "viper" ? 204 : 262;
        int offset = (int)Math.Round((Width - width) * VisualTreeHelper.GetDpi(this).DpiScaleX);
        Width = width;
        GamesPanel.Measure(new Size(width - 26, double.PositiveInfinity));
        Height = WidgetToolbar.Height + selected.Length * DeviceRowHeight + GamesPanel.DesiredSize.Height
            + Card.BorderThickness.Top + Card.BorderThickness.Bottom;
        if (_position.Locked) _position = _position with { X = _position.X + offset };
        RestorePosition(false);
        if (!IsVisible) Show();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _desktop = new DesktopHost(new WindowInteropHelper(this).Handle);
        _desktop.Configure();
        _position = Fit(DesktopPlacement.Load());
        LockPosition.IsChecked = _position.Locked;
        _desktop.Move(_position);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
    }

    internal bool ShellCloaked => _desktop.ShellCloaked;

    internal void UpdateLayer(bool reveal) => _desktop.UpdateLayer(reveal);

    internal void RestorePosition(bool reset)
    {
        _position = Fit(reset ? null : _position);
        LockPosition.IsChecked = _position.Locked;
        if (reset) _position.Save();
        _desktop.Move(_position);
    }

    private DesktopPlacement Fit(DesktopPlacement? position)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var areas = Forms.Screen.AllScreens.OrderByDescending(s => s.Primary)
            .Select(s => s.WorkingArea).ToArray();
        return DesktopPlacement.Fit(position, (int)Math.Round(Width * dpi.DpiScaleX),
            (int)Math.Round(Height * dpi.DpiScaleY), areas);
    }

    private void DisplayChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() =>
    {
        _position = Fit(_position);
        _desktop.Move(_position);
    });

    private void ChangeLock(object sender, RoutedEventArgs e)
    {
        _position = _position with { Locked = LockPosition.IsChecked };
        _position.Save();
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (_position.Locked || !((UIElement)sender).CaptureMouse()) return;
        var cursor = Forms.Cursor.Position;
        _dragOffset = new(cursor.X - _position.X, cursor.Y - _position.Y);
    }

    private void MoveWidget(object sender, MouseEventArgs e)
    {
        if (_dragOffset is not { } offset || e.LeftButton != MouseButtonState.Pressed) return;
        var cursor = Forms.Cursor.Position;
        _position = new(cursor.X - offset.X, cursor.Y - offset.Y, false);
        _desktop.Move(_position);
    }

    private void EndDrag(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void FinishDrag(object sender, MouseEventArgs e)
    {
        if (_dragOffset == null) return;
        _dragOffset = null;
        // When released across the edge, keep the widget on the cursor's display.
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        _position = _position with
        {
            X = Math.Clamp(_position.X, area.Left, area.Right - 1),
            Y = Math.Clamp(_position.Y, area.Top, area.Bottom - 1)
        };
        _position = Fit(_position);
        _desktop.Move(_position);
        _position.Save();
    }

    private void RefreshDevices(object sender, RoutedEventArgs e) => ((App)Application.Current).Refresh();

    private void OpenSettings(object sender, RoutedEventArgs e) =>
        Dispatcher.InvokeAsync(((App)Application.Current).ShowSettings);

    private void ExitApp(object sender, RoutedEventArgs e)
    {
        // Let WPF finish tearing down the popup before destroying its owner.
        WidgetMenu.Closed += (_, _) => Dispatcher.InvokeAsync(Close);
        WidgetMenu.IsOpen = false;
    }
}
