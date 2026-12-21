using Xunit;

namespace GearDock.Tests;

public sealed class DeviceCatalogTests
{
    [Fact]
    public void MergeIncludesDetectedAndPreviouslySelectedOfflineDevices()
    {
        var detected = new[]
        {
            new DeviceInfo("viper", "VIPER V3 PRO"),
            new DeviceInfo("keyboard", "BlackWidow")
        };
        var selected = new[]
        {
            new DeviceInfo("viper", "旧名称"),
            new DeviceInfo("headset", "BlackShark")
        };

        var result = DeviceCatalog.Merge(detected, selected);

        Assert.Equal(3, result.Length);
        Assert.Contains(new DeviceInfo("viper", "VIPER V3 PRO"), result);
        Assert.Contains(new DeviceInfo("keyboard", "BlackWidow"), result);
        Assert.Contains(new DeviceInfo("headset", "BlackShark"), result);
    }

    [Fact]
    public void MergeDeduplicatesRepeatedDetectedAndSelectedIds()
    {
        var result = DeviceCatalog.Merge(
            [new("mouse", "Mouse"), new("mouse", "Mouse again")],
            [new("mouse", "Saved mouse"), new("keyboard", "Keyboard"), new("keyboard", "Old keyboard")]);

        Assert.Equal(2, result.Length);
        Assert.Single(result, device => device.Id == "mouse");
        Assert.Single(result, device => device.Id == "keyboard");
        Assert.Contains(new DeviceInfo("mouse", "Mouse"), result);
    }

    [Fact]
    public void MergeUsesDetectedNameForSelectedDevice()
    {
        var result = DeviceCatalog.Merge(
            [new("mouse", "Current name")],
            [new("mouse", "Saved name")]);

        Assert.Equal([new DeviceInfo("mouse", "Current name")], result);
    }

    [Fact]
    public void MergeWithNoDetectedDevicesPreservesSelectedDevices()
    {
        var selected = new[] { new DeviceInfo("offline", "Offline device") };

        Assert.Equal(selected, DeviceCatalog.Merge([], selected));
    }
}
