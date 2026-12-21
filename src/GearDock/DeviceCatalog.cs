using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using GearDock.Razer;
using GearDock.SteelSeries;

namespace GearDock;

internal sealed record DeviceInfo(string Id, string Name)
{
    internal HidSharp.HidDevice? Controller { get; init; }
    internal bool IsSony => Id.StartsWith("sony:", StringComparison.OrdinalIgnoreCase);
    internal bool IsSteelSeries => Id.StartsWith("steelseries:", StringComparison.OrdinalIgnoreCase);
}

internal sealed record DeviceGroup(string Name, bool IsSteelSeries, DeviceChoice[] Devices)
{
    public bool IsSony => Name == "PLAYSTATION";
}

internal static class DeviceCatalog
{
    public static DeviceInfo[] Merge(IEnumerable<DeviceInfo> detected, IEnumerable<DeviceInfo> selected) =>
        detected.Concat(selected).DistinctBy(d => d.Id).OrderBy(d => d.Id != "viper")
            .ThenBy(d => d.IsSony).ThenBy(d => d.IsSteelSeries).ThenBy(d => d.Name).ToArray();

    public static DeviceGroup[] Groups(IEnumerable<DeviceChoice> devices) =>
    [
        new("RAZER", false, devices.Where(d => !d.IsSteelSeries && !d.IsSony).ToArray()),
        new("STEELSERIES", true, devices.Where(d => d.IsSteelSeries).ToArray()),
        new("PLAYSTATION", false, devices.Where(d => d.IsSony).ToArray())
    ];
}

internal sealed class DeviceChoice(DeviceInfo info, bool connected, bool selected, Action<DeviceChoice, bool> change)
    : ObservableObject
{
    public DeviceInfo Info => info;
    public string Name => info.Name;
    public bool IsSony => info.IsSony;
    public bool IsSteelSeries => info.IsSteelSeries;
    public bool Connected => connected;
    public BatteryViewModel? Battery { get; init; }
    public string DisplayName => IsSteelSeries && Battery != null ? "ARCTIS NOVA PRO" : Name;
    public string Status => !connected ? "未接入" : IsSteelSeries && Battery != null ? "基站已接入"
        : info.Id.StartsWith("razer:0555:", StringComparison.OrdinalIgnoreCase)
        ? "接收器已接入" : "已接入";
    public string Description => Status + (Battery != null ? "  ·  电量和充电状态" : "  ·  仅显示接入状态");
    public bool IsSelected
    {
        get => selected;
        set
        {
            if (value == selected) return;
            change(this, value);
            OnPropertyChanged();
        }
    }

    public void Commit(bool value) => selected = value;
}

internal sealed partial class DeviceSettings : ObservableObject
{
    private readonly string _file;
    private DeviceInfo[] _selected = [new("viper", "VIPER V3 PRO")];
    private bool _scanning;

    public StartupSettings Startup { get; } = StartupSettings.ForCurrentUser();
    public BatteryViewModel ViperBattery { get; } = new(new ViperAdapter().Read);
    public DeviceChoice? TrayDevice => Devices.FirstOrDefault(d => d.IsSelected && d.Battery != null);
    public DeviceGroup[] Groups => DeviceCatalog.Groups(Devices);
    public event Action? Changed;
    [NotifyPropertyChangedFor(nameof(Groups))]
    [ObservableProperty] public partial DeviceChoice[] Devices { get; private set; } = [];
    [ObservableProperty] public partial string DeviceStatus { get; private set; } = "";

    public DeviceSettings(string? file = null)
    {
        _file = file ?? Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "GearDock", "devices.json");
        try
        {
            if (File.Exists(_file) && JsonSerializer.Deserialize<DeviceInfo[]>(File.ReadAllText(_file)) is { } saved)
                _selected = saved.Where(d => d is { Id.Length: > 0, Name.Length: > 0 }).DistinctBy(d => d.Id).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning("Device selection: {0}", ex.Message);
        }
        Populate([]);
    }

    public async Task RefreshAsync()
    {
        if (_scanning) return;
        _scanning = true;
        try
        {
            DeviceStatus = "正在检测设备…";
            Populate(await Task.Run(DeviceDiscovery.Scan));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("{0}", ex);
            DeviceStatus = "检测失败，已保留上次结果。请重试。";
        }
        finally { _scanning = false; }

        foreach (var choice in Devices.Where(d => d.IsSelected))
            RefreshBattery(choice.Battery);
        if (TrayDevice == null) RefreshBattery(ViperBattery);
    }

    private void Populate(IReadOnlyList<DeviceInfo> detected)
    {
        Devices = DeviceCatalog.Merge(detected, _selected.Select(d => d with { Controller = null })).Select(d =>
        {
            bool connected = detected.Any(x => x.Id == d.Id);
            return new DeviceChoice(d, connected, _selected.Any(x => x.Id == d.Id), SelectDevice)
            {
                Battery = GetBattery(d, connected)
            };
        }).ToArray();
        DeviceStatus = _selected.Length == 0 ? "未选择设备，桌面组件已隐藏" :
            detected.Count == 0 ? "未检测到受支持的设备" : $"已检测到 {detected.Count} 台设备";
        Changed?.Invoke();
    }

    private BatteryViewModel? GetBattery(DeviceInfo device, bool connected)
    {
        if (device.Id == "viper") return ViperBattery;
        if (!device.IsSteelSeries && !device.IsSony) return null;
        var previous = Devices.FirstOrDefault(d => d.Info.Id == device.Id && d.Connected == connected);
        if (previous != null && previous.Info.Controller?.DevicePath == device.Controller?.DevicePath)
            return previous.Battery;
        if (device.IsSony)
            return new BatteryViewModel(() => Sony.DualSenseAdapter.Read(device.Controller), isController: true);
        if (NovaAdapter.ForDevice(device.Id) is not { } adapter) return null;
        return new BatteryViewModel(connected ? adapter.Read : () => new(BatteryState.Disconnected), isHeadset: true);
    }

    private static void RefreshBattery(BatteryViewModel? battery)
    {
        if (battery != null && battery.RefreshCommand.CanExecute(null))
            battery.RefreshCommand.Execute(null);
    }

    private void SelectDevice(DeviceChoice choice, bool value)
    {
        DeviceInfo[] next = Devices.Where(d => d == choice ? value : d.IsSelected).Select(d => d.Info).ToArray();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(next));
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeviceStatus = "无法保存设备选择，请检查目录权限。";
            return;
        }
        choice.Commit(value);
        if (value) RefreshBattery(choice.Battery);
        else if (TrayDevice == null) RefreshBattery(ViperBattery);
        _selected = next;
        DeviceStatus = next.Length == 0 ? "未选择设备，桌面组件已隐藏" : $"已选择 {next.Length} 台设备";
        Changed?.Invoke();
    }
}
