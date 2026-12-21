using System;

namespace GearDock.Razer;

internal static class ViperProtocol
{
    public const byte Level = 0x80;
    public const byte Charging = 0x84;
    public const int ReportSize = 91; // Windows prefixes the 90-byte report with its report ID.

    public static byte[] Request(byte command)
    {
        if (command is not (Level or Charging))
            throw new ArgumentOutOfRangeException(nameof(command));

        var report = new byte[ReportSize];
        report[2] = 0x1F; // transaction
        report[6] = 2;    // argument count
        report[7] = 0x07; // power
        report[8] = command;
        report[89] = Checksum(report);
        return report;
    }

    public static byte? Parse(ReadOnlySpan<byte> report, byte command)
    {
        if (report.Length != ReportSize || command is not (Level or Charging)
            || report[0] != 0 || report[1] != 2 || report[2] != 0x1F
            || report[6] != 2 || report[7] != 0x07 || report[8] != command
            || report[89] != Checksum(report))
            return null;

        return report[10];
    }

    public static int ToPercent(byte raw) => (raw * 100 + 127) / 255;

    private static byte Checksum(ReadOnlySpan<byte> report)
    {
        byte result = 0;
        foreach (byte value in report[3..89])
            result ^= value;
        return result;
    }
}
