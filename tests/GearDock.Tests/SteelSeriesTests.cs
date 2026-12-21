using System;
using System.IO;
using System.Linq;
using GearDock.SteelSeries;
using GearDock.Sony;
using Xunit;

namespace GearDock.Tests;

public sealed class SteelSeriesTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 13)]
    [InlineData(2, 25)]
    [InlineData(3, 38)]
    [InlineData(4, 50)]
    [InlineData(5, 63)]
    [InlineData(6, 75)]
    [InlineData(7, 88)]
    [InlineData(8, 100)]
    public void ParseMapsBatteryLevelForOnlineHeadset(byte raw, int percent)
    {
        var report = HeadsetReport(raw, 8);

        var reading = NovaProtocol.Parse(report);

        Assert.NotNull(reading);
        Assert.Equal(BatteryState.Wireless, reading.State);
        Assert.Equal(percent, reading.Percent);
        Assert.False(reading.Charging);
    }

    [Fact]
    public void ParseMarksChargingStatus()
    {
        var reading = NovaProtocol.Parse(HeadsetReport(4, 2));

        Assert.NotNull(reading);
        Assert.Equal(BatteryState.Wireless, reading.State);
        Assert.Equal(50, reading.Percent);
        Assert.True(reading.Charging);
    }

    [Fact]
    public void ParseAcceptsRealOfflinePacketAndIgnoresResidualBatteryData()
    {
        byte[] report = [
            0x06, 0xB0, 0x00, 0x00, 0x01, 0x00, 0x00, 0x08,
            0x08, 0x00, 0x00, 0x0A, 0x05, 0x00, 0x04, 0x01,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        ];

        var reading = NovaProtocol.Parse(report);

        Assert.NotNull(reading);
        Assert.Equal(BatteryState.HeadsetOffline, reading.State);
        Assert.Null(reading.Percent);
        Assert.Null(reading.Charging);
    }

    [Fact]
    public void ParseRecognizesOfflineEvenWhenBatteryFieldIsOutOfRange()
    {
        var report = HeadsetReport(9, 1);

        var reading = NovaProtocol.Parse(report);

        Assert.NotNull(reading);
        Assert.Equal(BatteryState.HeadsetOffline, reading.State);
        Assert.Null(reading.Percent);
        Assert.Null(reading.Charging);
    }

    [Theory]
    [InlineData(0x00, 4, 8)]
    [InlineData(0x06, 9, 8)]
    [InlineData(0x06, 4, 0)]
    public void ParseRejectsInvalidHeaderStateOrBattery(byte header, byte raw, byte status)
    {
        var report = HeadsetReport(raw, status);
        report[0] = header;

        Assert.Null(NovaProtocol.Parse(report));
    }

    [Fact]
    public void ParseRejectsIncorrectSecondHeaderByte()
    {
        var report = HeadsetReport(4, 8);
        report[1] = 0x00;

        Assert.Null(NovaProtocol.Parse(report));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void ParseRejectsShortReports(int length)
    {
        Assert.Null(NovaProtocol.Parse(new byte[length]));
    }

    [Fact]
    public void GroupsAlwaysReturnsRazerAndSteelSeriesGroupsIncludingEmptyOnes()
    {
        var groups = DeviceCatalog.Groups([
            Choice("viper", "VIPER V3 PRO"),
            Choice("razer:0555:receiver", "BlackShark V2 Pro"),
            Choice("steelseries:headset:nova7", "Arctis Nova 7"),
            Choice("sony:0CE6:abc", "DualSense Wireless Controller")
        ]);

        Assert.Equal(3, groups.Length);
        Assert.Equal("RAZER", groups[0].Name);
        Assert.Equal("STEELSERIES", groups[1].Name);
        Assert.Equal("PLAYSTATION", groups[2].Name);
        Assert.Equal(new[] { "viper", "razer:0555:receiver" }, groups[0].Devices.Select(d => d.Info.Id));
        Assert.Equal(new[] { "steelseries:headset:nova7" }, groups[1].Devices.Select(d => d.Info.Id));
        Assert.Equal(new[] { "sony:0CE6:abc" }, groups[2].Devices.Select(d => d.Info.Id));
        Assert.IsType<DeviceChoice[]>(groups[0].Devices);
        Assert.IsType<DeviceChoice[]>(groups[1].Devices);
    }

    [Fact]
    public void GroupsKeepEmptyBrandGroups()
    {
        var groups = DeviceCatalog.Groups([]);

        Assert.Equal(3, groups.Length);
        Assert.Equal("RAZER", groups[0].Name);
        Assert.Empty(groups[0].Devices);
        Assert.Equal("STEELSERIES", groups[1].Name);
        Assert.Empty(groups[1].Devices);
        Assert.Equal("PLAYSTATION", groups[2].Name);
        Assert.Empty(groups[2].Devices);
    }

    [Fact]
    public void NovaBatteryRequiresKnownSteelSeriesProduct()
    {
        Assert.NotNull(NovaAdapter.ForDevice("steelseries:12E0:base"));
        Assert.NotNull(NovaAdapter.ForDevice("steelseries:12e5:base"));
        Assert.Null(NovaAdapter.ForDevice("razer:12E0:base"));
        Assert.Null(NovaAdapter.ForDevice("steelseries:9999:unknown"));
    }

    [Fact]
    public async System.Threading.Tasks.Task MissingBaseAndPoweredOffHeadsetHaveDistinctLabels()
    {
        var reading = new BatteryReading(BatteryState.Disconnected);
        var battery = new BatteryViewModel(() => reading, isHeadset: true);
        await battery.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("基站未接入", battery.Summary);
        reading = new(BatteryState.HeadsetOffline);
        await battery.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("耳机离线", battery.Summary);
        Assert.Equal(0, battery.Fill);
    }

    [Fact]
    public void LegacySelectionFileKeepsOfflineBrandOwnershipAndCanBeSavedAgain()
    {
        var file = Path.Combine(AppContext.BaseDirectory, $"device-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(file,
                "[{\"Id\":\"razer:0555:headset\",\"Name\":\"BlackShark V2 Pro\"},{\"Id\":\"steelseries:headset:nova7\",\"Name\":\"Arctis Nova 7\"}]");

            var settings = new DeviceSettings(file);
            Assert.Contains(settings.Devices, d => d.Info.Id == "razer:0555:headset" && d.Name == "BlackShark V2 Pro" && d.IsSelected);
            Assert.Contains(settings.Devices, d => d.Info.Id == "steelseries:headset:nova7" && d.Name == "Arctis Nova 7" && d.IsSelected);

            var selectedRazer = settings.Devices.Single(d => d.Info.Id == "razer:0555:headset");
            selectedRazer.IsSelected = false;
            Assert.False(selectedRazer.IsSelected, settings.DeviceStatus);

            var reloaded = new DeviceSettings(file);
            Assert.DoesNotContain(reloaded.Devices, d => d.Info.Id == "razer:0555:headset");
            Assert.Contains(reloaded.Devices, d => d.Info.Id == "steelseries:headset:nova7" && d.IsSelected);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            if (File.Exists(file + ".tmp")) File.Delete(file + ".tmp");
        }
    }

    private static byte[] HeadsetReport(byte raw, byte status)
    {
        var report = new byte[16];
        report[0] = 0x06;
        report[1] = 0xB0;
        report[6] = raw;
        report[15] = status;
        return report;
    }

    private static DeviceChoice Choice(string id, string name) =>
        new(new DeviceInfo(id, name), connected: false, selected: true, static (_, _) => { });
}
