using System;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GearDock;

internal sealed partial class BatteryViewModel(Func<BatteryReading> read, bool isHeadset = false, bool isController = false) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LevelText))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(Accent))]
    [NotifyPropertyChangedFor(nameof(Fill))]
    public partial BatteryReading Reading { get; private set; } = new(BatteryState.Connecting);

    [ObservableProperty]
    public partial string LastCheck { get; private set; } = "正在连接…";

    public string LevelText => Reading.Percent?.ToString() ?? "–";

    public string Summary => Reading switch
    {
        { State: BatteryState.Connecting } => "检测中",
        { State: BatteryState.Disconnected } => isHeadset ? "基站未接入" : "未连接",
        { State: BatteryState.HeadsetOffline } => "耳机离线",
        { State: BatteryState.NoResponse } => "无响应",
        { State: BatteryState.Unavailable } => "读取失败",
        { Percent: int percent, Charging: true } => $"充电中  {percent}%",
        { Percent: int percent } => $"{percent}%",
        _ => "读取失败"
    };

    public double Fill => Reading.Percent.GetValueOrDefault() / 100.0;
    public string Accent => Reading switch
    {
        { Percent: null } => "#AAFFFFFF",
        { Charging: true } => "#D6C2E5FB",
        { Percent: <= 20 } => "#E6FFD0A0",
        _ => "#CDFFFFFF"
    };

    public string Status => Reading.State switch
    {
        BatteryState.Connecting => "正在读取电量",
        BatteryState.HeadsetOffline => "基站已接入  ·  耳机离线",
        BatteryState.Disconnected => isHeadset ? "未检测到基站" : "未检测到设备",
        BatteryState.NoResponse when isController => "手柄无响应，请重新连接",
        BatteryState.NoResponse when isHeadset => "基站无响应",
        BatteryState.NoResponse => "无响应，请移动鼠标唤醒",
        BatteryState.Unavailable => "暂时无法访问设备",
        _ when isController => (Reading.State == BatteryState.Wired ? "USB" : "蓝牙") +
            "  ·  分档估算  ·  " + (Reading.Charging == true ? "充电中" : Reading.Percent == 100 ? "电量充足" : Reading.Percent <= 20 ? "电量低" : "未充电"),
        _ => (isHeadset ? "耳机电量按 8 档估算" : Reading.State == BatteryState.Wired ? "USB 有线" : "2.4 GHz 无线") + "  ·  " +
             (Reading.Charging switch
             {
                 true => "充电中",
                 null => "充电状态未知",
                 false when Reading.Percent <= 20 => "电量低",
                 false => "未充电"
             })
    };

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            Reading = await Task.Run(read);
        }
        catch (Exception ex)
        {
            // A failing driver must not stop future refreshes or leave a stale percentage.
            Trace.TraceError("{0}", ex);
            Reading = new(BatteryState.Unavailable);
        }
        LastCheck = $"上次检测  {DateTime.Now:HH:mm:ss}";
    }
}
