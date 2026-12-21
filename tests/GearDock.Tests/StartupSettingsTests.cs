using Xunit;

namespace GearDock.Tests;

public sealed class StartupSettingsTests
{
    private const string Executable = @"C:\Program Files\GearDock\GearDock.exe";

    [Fact]
    public void UpgradePreservesDisabledStartup()
    {
        bool marked = false;
        var settings = new StartupSettings(() => null, _ => Assert.Fail("Unexpected startup write"), Executable);

        settings.Initialize(() => false, () => marked = true, () => true, () => null);

        Assert.True(marked);
        Assert.False(settings.StartWithWindows);
    }

    [Theory]
    [InlineData(@"""C:\Old Program\DeviceControlCenter.exe""")]
    [InlineData(@"D:\Applications\devicecontrolcenter.EXE")]
    public void UpgradeReplacesOnlyRecognizedStartupAfterWritingNewCommand(string old)
    {
        bool marked = false;
        string? value = null;
        string? legacy = old;
        var settings = new StartupSettings(() => value, next => value = next, Executable);
        settings.Initialize(() => false, () => marked = true, () => true, () => legacy, () =>
        {
            Assert.Equal($"\"{Executable}\"", value);
            legacy = null;
        });

        Assert.True(marked);
        Assert.Null(legacy);
        Assert.True(settings.StartWithWindows);
        settings.SetEnabled(false);
        settings.Initialize(() => marked, () => Assert.Fail(), () => true, () => old, () => Assert.Fail());
        Assert.Null(value);
    }

    [Theory]
    [InlineData(@"C:\Other\Application.exe")]
    [InlineData(@"C:\Other\DeviceControlCenter.exe --special")]
    [InlineData("DeviceControlCenter.exe")]
    public void UpgradeLeavesUnknownCommandsAlone(string command)
    {
        var settings = new StartupSettings(() => null, _ => Assert.Fail(), Executable);
        settings.Initialize(() => false, () => { }, () => true, () => command, () => Assert.Fail());
        Assert.False(settings.StartWithWindows);
    }

    [Fact]
    public void FailedRegistryOperationsAreRetriedWithoutLosingOldCommand()
    {
        bool marked = false;
        string? value = null;
        string? legacy = @"C:\Old\DeviceControlCenter.exe";
        int attempts = 0;
        var settings = new StartupSettings(() => value, next =>
        {
            if (++attempts == 1) throw new UnauthorizedAccessException();
            value = next;
        }, Executable);
        void Initialize(bool failRemoval) => settings.Initialize(() => marked, () => marked = true,
            () => true, () => legacy, () =>
            {
                if (failRemoval) throw new IOException();
                legacy = null;
            });

        Initialize(false);
        Assert.False(marked);
        Assert.Null(value);
        Assert.NotNull(legacy);
        Initialize(true);
        Assert.False(marked);
        Assert.NotNull(legacy);
        Assert.NotEmpty(settings.ErrorMessage);
        Initialize(false);
        Assert.True(marked);
        Assert.Null(legacy);
        Assert.Equal(2, attempts);
        Assert.Equal($"\"{Executable}\"", value);
    }

    [Fact]
    public void FirstInitializationEnablesStartupAndMarksInitialization()
    {
        string? value = null;
        bool initialized = false;
        var settings = new StartupSettings(() => value, next => value = next, Executable);

        settings.Initialize(() => initialized, () => initialized = true);

        Assert.True(initialized);
        Assert.Equal($"\"{Executable}\"", value);
        Assert.True(settings.StartWithWindows);
    }

    [Fact]
    public void LaterInitializationPreservesManualDisabledChoice()
    {
        string? value = null;
        bool initialized = false;
        var settings = new StartupSettings(() => value, next => value = next, Executable);
        settings.Initialize(() => initialized, () => initialized = true);
        settings.SetEnabled(false);

        settings.Initialize(() => initialized, () => initialized = true);

        Assert.Null(value);
        Assert.False(settings.StartWithWindows);
    }

    [Fact]
    public void FirstInitializationDoesNotOverwriteAnotherExecutablePath()
    {
        string? value = "\"C:\\Other\\Application.exe\"";
        bool initialized = false;
        var settings = new StartupSettings(() => value, next => value = next, Executable);

        settings.Initialize(() => initialized, () => initialized = true);

        Assert.True(initialized);
        Assert.Equal("\"C:\\Other\\Application.exe\"", value);
        Assert.False(settings.StartWithWindows);
    }

    [Fact]
    public void MissingValueStartsDisabledAndPersistsQuotedPath()
    {
        string? value = null;
        var settings = new StartupSettings(() => value, next => value = next, Executable);
        settings.Reload();
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.CanChangeStartup);

        settings.SetEnabled(true);
        Assert.Equal($"\"{Executable}\"", value);
        settings.Reload();
        Assert.True(settings.StartWithWindows);

        settings.SetEnabled(false);
        Assert.Null(value);
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\GearDock\\GearDock.exe\"")]
    [InlineData("C:\\Program Files\\GearDock\\GearDock.exe")]
    [InlineData("c:\\program files\\geardock\\geardock.exe")]
    public void CurrentExecutableIsRecognized(string value)
    {
        var settings = new StartupSettings(() => value, _ => { }, Executable);
        settings.Reload();
        Assert.True(settings.StartWithWindows);
    }

    [Fact]
    public void OldExecutableIsOffAndCanBeReplaced()
    {
        string? value = "\"C:\\Old\\GearDock.exe\"";
        var settings = new StartupSettings(() => value, next => value = next, Executable);
        settings.Reload();
        Assert.False(settings.StartWithWindows);
        settings.SetEnabled(true);
        Assert.Equal($"\"{Executable}\"", value);
    }

    [Fact]
    public void ReadFailureDisablesUntilReloadSucceeds()
    {
        bool fail = true;
        var settings = new StartupSettings(() => fail ? throw new IOException() : null, _ => { }, Executable);
        settings.Reload();
        Assert.False(settings.CanChangeStartup);
        Assert.NotEmpty(settings.ErrorMessage);
        fail = false;
        settings.Reload();
        Assert.True(settings.CanChangeStartup);
        Assert.Empty(settings.ErrorMessage);
    }

    [Fact]
    public void WriteFailureRollsBackAndReportsError()
    {
        var settings = new StartupSettings(() => null, _ => throw new IOException(), Executable);
        settings.Reload();
        settings.SetEnabled(true);
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.CanChangeStartup);
        Assert.NotEmpty(settings.ErrorMessage);
    }
}
