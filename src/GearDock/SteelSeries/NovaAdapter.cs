using System;
using System.Linq;
using HidSharp;

namespace GearDock.SteelSeries;

internal static class NovaProtocol
{
    public const byte ReportId = 0x06;
    public const byte StatusCommand = 0xB0;

    public static BatteryReading? Parse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 16 || report[0] != ReportId || report[1] != StatusCommand)
            return null;

        // Headset power is independent of the spare battery in the base station.
        byte state = report[15];
        if (state == 1) return new(BatteryState.HeadsetOffline);
        int level = report[6];
        if (state is not (2 or 8) || level > 8) return null;
        return new(BatteryState.Wireless, (level * 100 + 4) / 8, state == 2);
    }
}

internal sealed class NovaAdapter(int product, Guid? container)
{
    public static NovaAdapter? ForDevice(string id)
    {
        string[] parts = id.Split(':', 3);
        if (parts.Length != 3 || !parts[0].Equals("steelseries", StringComparison.OrdinalIgnoreCase))
            return null;
        int pid = parts[1].ToUpperInvariant() switch { "12E0" => 0x12E0, "12E5" => 0x12E5, _ => 0 };
        return pid == 0 ? null : new NovaAdapter(pid, Guid.TryParse(parts[2], out var guid) ? guid : null);
    }

    public BatteryReading Read()
    {
        var candidates = DeviceList.Local.GetHidDevices(0x1038, product)
            .Where(d => d.DevicePath.Contains("&mi_04", StringComparison.OrdinalIgnoreCase)
                && d.GetMaxOutputReportLength() >= 31
                && d.GetReportDescriptor().OutputReports.Any(r => r.ReportID == NovaProtocol.ReportId))
            .ToArray();
        if (candidates.Length == 0) return new(BatteryState.Unavailable);
        var device = candidates.Length == 1 ? candidates[0] : candidates.FirstOrDefault(d =>
            container.HasValue && DeviceDiscovery.HidContainer(d.DevicePath) == container);
        if (device == null) return new(BatteryState.Unavailable);

        try
        {
            using var stream = device.Open();
            stream.ReadTimeout = stream.WriteTimeout = 450;
            var request = new byte[device.GetMaxOutputReportLength()];
            request[0] = NovaProtocol.ReportId;
            request[1] = NovaProtocol.StatusCommand;
            stream.Write(request);
            // Ignore unrelated reports, but bound each poll even on a busy interface.
            for (int attempt = 0; attempt < 4; attempt++)
                if (NovaProtocol.Parse(stream.Read()) is { } reading)
                    return reading;
        }
        catch (TimeoutException) { }
        return new(BatteryState.NoResponse);
    }
}
