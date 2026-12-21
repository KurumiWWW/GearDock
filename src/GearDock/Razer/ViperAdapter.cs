using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using HidSharp;
using Microsoft.Win32.SafeHandles;

namespace GearDock.Razer;

internal sealed class ViperAdapter
{
    private const int RazerId = 0x1532;
    private const int Wired = 0x00C0;
    private const int Wireless = 0x00C1;

    public BatteryReading Read()
    {
        var failure = BatteryState.Disconnected;
        try
        {
            // A receiver may stay connected while the mouse is plugged in to charge.
            foreach (int pid in new[] { Wired, Wireless })
            {
                foreach (var device in DeviceList.Local.GetHidDevices(RazerId, pid))
                {
                    try
                    {
                        if (device.GetMaxFeatureReportLength() != ViperProtocol.ReportSize)
                            continue;

                        // Windows can deny normal read/write streams on mouse collections.
                        // Request access to feature reports only, sharing the device with Synapse.
                        using var handle = CreateFileW(device.DevicePath, 0, FileShare.ReadWrite,
                            IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
                        if (handle.IsInvalid)
                        {
                            failure = BatteryState.Unavailable;
                            continue;
                        }

                        if (Query(handle, ViperProtocol.Level) is not byte raw)
                        {
                            failure = BatteryState.NoResponse;
                            continue;
                        }

                        bool? charging = Query(handle, ViperProtocol.Charging) switch
                        {
                            0 => false,
                            1 => true,
                            _ => null
                        };
                        return new(pid == Wired ? BatteryState.Wired : BatteryState.Wireless,
                            ViperProtocol.ToPercent(raw), charging);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        failure = BatteryState.Unavailable;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = BatteryState.Unavailable;
        }

        return new(failure);
    }

    private static byte? Query(SafeFileHandle handle, byte command)
    {
        var request = ViperProtocol.Request(command);
        // A concurrent device query can replace a reply. Retry once with a fresh request.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!HidD_SetFeature(handle, request, request.Length))
                return null;
            Thread.Sleep(25);
            var reply = new byte[ViperProtocol.ReportSize];
            if (HidD_GetFeature(handle, reply, reply.Length)
                && ViperProtocol.Parse(reply, command) is byte value)
                return value;
        }
        return null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int size);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int size);
}
