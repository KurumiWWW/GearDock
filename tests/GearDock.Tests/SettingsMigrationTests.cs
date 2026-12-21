using Xunit;

namespace GearDock.Tests;

public sealed class SettingsMigrationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("GearDock-").FullName;
    private string Legacy => Path.Combine(_root, "DeviceControlCenter");
    private string Current => Path.Combine(_root, "GearDock");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void FreshInstallHasNothingToImport()
    {
        SettingsMigration.CopyLegacyFiles(_root);

        Assert.False(Directory.Exists(Current));
    }

    [Fact]
    public void ImportsOnlySettingsAndLeavesBothOldAndNewChangesAlone()
    {
        Directory.CreateDirectory(Legacy);
        Directory.CreateDirectory(Current);
        File.WriteAllText(Path.Combine(Legacy, "devices.json"), "[]");
        File.WriteAllText(Path.Combine(Legacy, "placement.json"), "old position");
        File.WriteAllText(Path.Combine(Legacy, "game-reminders.json"), "old reminders");
        File.WriteAllText(Path.Combine(Legacy, "other.json"), "unrelated");
        File.WriteAllText(Path.Combine(Current, "placement.json"), "new position");

        SettingsMigration.CopyLegacyFiles(_root);
        string devices = Path.Combine(Current, "devices.json");
        Assert.Empty(new DeviceSettings(devices).Devices);
        File.WriteAllText(devices, "new selection");
        SettingsMigration.CopyLegacyFiles(_root);

        Assert.Equal("new selection", File.ReadAllText(devices));
        Assert.Equal("new position", File.ReadAllText(Path.Combine(Current, "placement.json")));
        Assert.Equal("old reminders", File.ReadAllText(Path.Combine(Current, "game-reminders.json")));
        Assert.False(File.Exists(Path.Combine(Current, "other.json")));
        Assert.Equal("[]", File.ReadAllText(Path.Combine(Legacy, "devices.json")));
        Assert.Equal("old position", File.ReadAllText(Path.Combine(Legacy, "placement.json")));
    }

    [Fact]
    public void RemovingAnImportedSettingDoesNotRestoreStaleData()
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Path.Combine(Legacy, "devices.json"), "[]");
        string devices = Path.Combine(Current, "devices.json");
        SettingsMigration.CopyLegacyFiles(_root);
        Assert.True(File.Exists(devices));
        File.Delete(devices);

        SettingsMigration.CopyLegacyFiles(_root);

        Assert.False(File.Exists(devices));
    }

    [Fact]
    public void BlockedDestinationDoesNotPreventOtherImportsAndCanBeRetried()
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Path.Combine(Legacy, "devices.json"), "[]");
        File.WriteAllText(Path.Combine(Legacy, "placement.json"), "{}");
        string blocked = Path.Combine(Current, "devices.json");
        Directory.CreateDirectory(blocked);

        SettingsMigration.CopyLegacyFiles(_root);
        Assert.Equal("{}", File.ReadAllText(Path.Combine(Current, "placement.json")));
        Directory.Delete(blocked);
        SettingsMigration.CopyLegacyFiles(_root);
        Assert.Equal("[]", File.ReadAllText(blocked));
    }
}
