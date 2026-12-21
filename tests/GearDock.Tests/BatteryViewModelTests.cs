using Xunit;

namespace GearDock.Tests;

public sealed class BatteryViewModelTests
{
    [Fact]
    public async Task DisconnectClearsReadingAndNextPollRecovers()
    {
        Queue<BatteryReading> samples = new([
            new(BatteryState.Wireless, 65, false),
            new(BatteryState.NoResponse),
            new(BatteryState.Disconnected),
            new(BatteryState.Wired, 0, true)
        ]);
        var vm = new BatteryViewModel(samples.Dequeue);
        Assert.Equal("检测中", vm.Summary);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("65%", vm.Summary);
        Assert.Equal("65", vm.LevelText);
        Assert.Equal(0.65, vm.Fill);
        Assert.Contains("未充电", vm.Status);

        foreach (var state in new[] { BatteryState.NoResponse, BatteryState.Disconnected })
        {
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(state, vm.Reading.State);
            Assert.Equal(state == BatteryState.Disconnected ? "未连接" : "无响应", vm.Summary);
            Assert.Null(vm.Reading.Percent);
            Assert.Null(vm.Reading.Charging);
            Assert.Equal(0, vm.Fill);
            Assert.DoesNotContain("65", vm.LevelText);
        }

        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("0", vm.LevelText);
        Assert.Equal("充电中  0%", vm.Summary);
        Assert.Contains("充电中", vm.Status);
        Assert.Contains("有线", vm.Status);
    }

    [Fact]
    public async Task DriverFailureIsRecoverableAndMissingChargeFlagKeepsLevel()
    {
        int count = 0;
        var vm = new BatteryViewModel(() => count++ == 0
            ? throw new IOException()
            : new(BatteryState.Wireless, 14, null));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(BatteryState.Unavailable, vm.Reading.State);
        Assert.Equal("读取失败", vm.Summary);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("14", vm.LevelText);
        Assert.Contains("未知", vm.Status);
    }

    [Fact]
    public async Task BusyCommandDisablesRefreshUntilQueryCompletes()
    {
        using var release = new ManualResetEventSlim();
        var vm = new BatteryViewModel(() =>
        {
            release.Wait(TimeSpan.FromSeconds(5));
            return new(BatteryState.Wireless, 20, false);
        });
        var pending = vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.RefreshCommand.CanExecute(null));
        release.Set();
        await pending;
        Assert.True(vm.RefreshCommand.CanExecute(null));
        Assert.Contains("电量低", vm.Status);
    }
}
