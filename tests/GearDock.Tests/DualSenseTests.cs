using GearDock.Sony;
using Xunit;

namespace GearDock.Tests;

public sealed class DualSenseTests
{
    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 15)]
    [InlineData(5, 55)]
    [InlineData(9, 95)]
    [InlineData(10, 100)]

    public void ParsesUsbBattery(byte level, int percent)
    {
        var packet = new byte[64]; packet[0] = 1; packet[53] = level;
        var reading = DualSenseProtocol.Parse(packet);
        Assert.NotNull(reading); Assert.Equal(percent, reading.Percent);
        Assert.Equal(BatteryState.Wired, reading.State);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(10, 100)]
    public void ParsesBluetoothBattery(byte level, int percent)
    {
        var packet = new byte[78]; packet[0] = 0x31; packet[54] = level;
        var reading = DualSenseProtocol.Parse(packet);
        Assert.NotNull(reading); Assert.Equal(percent, reading.Percent);
        Assert.Equal(BatteryState.Wireless, reading.State);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void ParsesChargingNibble(byte status, bool charging)
    {
        var packet = new byte[64]; packet[0] = 1; packet[53] = (byte)((status << 4) | 5);
        var reading = DualSenseProtocol.Parse(packet);
        Assert.NotNull(reading); Assert.Equal(charging, reading.Charging);
        Assert.Equal(status == 2 ? 100 : 55, reading.Percent);
    }

    [Theory]
    [InlineData(0, 53)]
    [InlineData(1, 77)]
    [InlineData(0x31, 54)]
    public void RejectsShortAndUnsupportedReports(byte id, int length)
    {
        var shortPacket = new byte[length]; shortPacket[0] = id;
        Assert.Null(DualSenseProtocol.Parse(shortPacket));
        Assert.Null(DualSenseProtocol.Parse(new byte[78]));
    }
}
