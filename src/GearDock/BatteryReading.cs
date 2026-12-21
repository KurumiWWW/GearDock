namespace GearDock;

internal enum BatteryState { Connecting, Wired, Wireless, Disconnected, HeadsetOffline, NoResponse, Unavailable }

internal sealed record BatteryReading(BatteryState State, int? Percent = null, bool? Charging = null);
