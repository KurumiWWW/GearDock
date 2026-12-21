using System;
using GearDock.Razer;
using Xunit;

namespace GearDock.Tests;

public sealed class ViperProtocolTests
{
    [Theory]
    [InlineData(0x80)]
    [InlineData(0x84)]
    public void RequestBuildsExpectedHidFeatureReport(byte command)
    {
        var report = ViperProtocol.Request(command);

        Assert.Equal(91, report.Length);
        Assert.Equal(0, report[0]);
        Assert.Equal(0, report[1]);
        Assert.Equal(0x1f, report[2]);
        Assert.Equal(2, report[6]);
        Assert.Equal(0x07, report[7]);
        Assert.Equal(command, report[8]);
        Assert.Equal(0, report[90]);
        Assert.Equal(command == 0x80 ? 0x85 : 0x81, report[89]);
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x04)]
    [InlineData(0xFF)]
    public void RequestRejectsUnsupportedCommand(byte command)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ViperProtocol.Request(command));
    }

    [Fact]
    public void WirelessReportMatchesObservedSynapseLevel()
    {
        var report = new byte[91];
        Convert.FromHexString("00021F00000002078000A6").CopyTo(report, 0);
        report[89] = 0x23;
        var raw = ViperProtocol.Parse(report, 0x80);
        Assert.NotNull(raw);
        Assert.Equal(65, ViperProtocol.ToPercent(raw.Value));
    }

    [Theory]
    [InlineData(0x80, 0)]
    [InlineData(0x80, 87)]
    [InlineData(0x84, 1)]
    public void ParseReturnsValueForValidResponse(byte command, byte value)
    {
        var report = Response(command, value);

        Assert.Equal(value, ViperProtocol.Parse(report, command));
    }

    [Theory]
    [InlineData(0x80, 0x84)]
    [InlineData(0x84, 0x80)]
    public void ParseReturnsNullForMismatchedCommand(byte expectedCommand, byte responseCommand)
    {
        var report = Response(responseCommand, 42);

        Assert.Null(ViperProtocol.Parse(report, expectedCommand));
    }

    [Fact]
    public void ParseReturnsNullForMalformedResponses()
    {
        Assert.Null(ViperProtocol.Parse(ReadOnlySpan<byte>.Empty, 0x80));
        Assert.Null(ViperProtocol.Parse(new byte[90], 0x80));

        var badStatus = Response(0x80, 42);
        badStatus[1] = 1;
        FixChecksum(badStatus);
        Assert.Null(ViperProtocol.Parse(badStatus, 0x80));

        var badTransaction = Response(0x80, 42);
        badTransaction[2] = 0x3f;
        FixChecksum(badTransaction);
        Assert.Null(ViperProtocol.Parse(badTransaction, 0x80));

        var badLength = Response(0x80, 42);
        badLength[6] = 3;
        FixChecksum(badLength);
        Assert.Null(ViperProtocol.Parse(badLength, 0x80));

        var badChecksum = Response(0x80, 42);
        badChecksum[10]++;
        Assert.Null(ViperProtocol.Parse(badChecksum, 0x80));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(127, 50)]
    [InlineData(128, 50)]
    [InlineData(129, 51)]
    [InlineData(254, 100)]
    [InlineData(255, 100)]
    public void ToPercentScalesAndRoundsByteValues(byte raw, int expectedPercent)
    {
        Assert.Equal(expectedPercent, ViperProtocol.ToPercent(raw));
    }

    private static byte[] Response(byte command, byte value)
    {
        var report = new byte[91];
        report[1] = 2;
        report[2] = 0x1f;
        report[6] = 2;
        report[7] = 0x07;
        report[8] = command;
        report[10] = value;
        FixChecksum(report);
        return report;
    }

    private static void FixChecksum(byte[] report)
    {
        report[89] = report[3..89].Aggregate((byte)0, (sum, value) => (byte)(sum ^ value));
    }
}
