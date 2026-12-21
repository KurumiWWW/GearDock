using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using HidSharp;

namespace GearDock.Sony;

internal static class DualSenseProtocol
{
    public static BatteryReading? Parse(ReadOnlySpan<byte> report)
    {
        bool wired = report.Length == 64 && report[0] == 1;
        if (!wired && (report.Length != 78 || report[0] != 0x31)) return null;
        int value = report[wired ? 53 : 54];
        int state = value >> 4;
        int level = value & 15;
        if (state > 2 || level > 10) return null;
        return new(wired ? BatteryState.Wired : BatteryState.Wireless,
            state == 2 ? 100 : Math.Min(100, level * 10 + 5), state == 1);
    }
}

internal static class DualSenseAdapter
{
    public static IEnumerable<DeviceInfo> Scan()
    {
        var devices = DeviceList.Local.GetHidDevices(0x054C)
            .Where(d => d.ProductID is 0x0CE6 or 0x0DF2)
            .OrderByDescending(d => d.DevicePath.Contains("&mi_", StringComparison.OrdinalIgnoreCase));
        foreach (var device in devices)
        {
            string id;
            try
            {
                if (device.GetMaxInputReportLength() is not (64 or 78)) continue;
                using var stream = device.Open();
                stream.ReadTimeout = 400;
                // Pairing information identifies the same controller on both transports.
                var feature = new byte[device.GetMaxFeatureReportLength()];
                if (feature.Length < 7) continue;
                feature[0] = 9;
                stream.GetFeature(feature);
                if (feature[0] != 9 || feature.AsSpan(1, 6).IndexOfAnyExcept((byte)0) < 0) continue;
                id = Convert.ToHexString(SHA256.HashData(feature.AsSpan(1, 6)))[..24];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
            {
                continue;
            }
            yield return new($"sony:{device.ProductID:X4}:{id}",
                device.ProductID == 0x0DF2 ? "DualSense Edge" : "DualSense") { Controller = device };
        }
    }

    public static BatteryReading Read(HidDevice? device)
    {
        if (device == null) return new(BatteryState.Disconnected);
        try
        {
            using var stream = device.Open();
            stream.ReadTimeout = 450;
            var report = stream.Read();
            if (report.Length == 78 && report[0] == 1)
            {
                // Reading the calibration feature enables full Bluetooth input reports.
                var calibration = new byte[device.GetMaxFeatureReportLength()];
                calibration[0] = 5;
                stream.GetFeature(calibration);
            }
            for (int i = 0; i < 12; i++)
            {
                if (DualSenseProtocol.Parse(report) is { } reading) return reading;
                report = stream.Read();
            }
        }
        catch (TimeoutException) { }
        return new(BatteryState.NoResponse);
    }
}
