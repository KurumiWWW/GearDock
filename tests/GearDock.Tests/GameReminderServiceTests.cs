using Xunit;
using System.Diagnostics;

namespace GearDock.Tests;

public sealed class GameReminderServiceTests
{
    private static readonly TimeOnly Reset = new(4, 0);
    private static readonly TimeOnly Reminder = new(20, 0);

    [Fact]
    public void MatchPathsPrefersExactPathAndFallsBackOnlyForUniqueFilename()
    {
        var configured = new[]
        {
            @"C:\Games\Endfield.exe",
            @"D:\Games\Arknights.exe",
            @"E:\Games\Arknights.exe"
        };
        var running = new[]
        {
            new RunningGame("ENDfield.exe", @"c:\games\endfield.exe"),
            new RunningGame("Arknights.exe", null),
            new RunningGame("Other.exe", @"C:\Games\Other.exe")
        };

        Assert.Equal([configured[0]], GameMonitor.MatchPaths(configured, running));
    }

    [Fact]
    public void MatchPathsFallsBackToUniqueFilenameIgnoringCase()
    {
        string configured = @"D:\Games\Arknights.exe";
        var running = new[] { new RunningGame("ARKNIGHTS.EXE", null) };

        Assert.Equal([configured], GameMonitor.MatchPaths([configured], running));
        Assert.Empty(GameMonitor.MatchPaths([configured], [new("Arknights.exe", @"E:\Other\Arknights.exe")]));
        Assert.Equal(["Arknights.exe"], GameMonitor.MatchPaths(["Arknights.exe"], [new("Arknights.exe", configured)]));
    }

    [Fact]
    public void MonitorFindsAnActualRunningExecutable()
    {
        string path = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        using var process = Process.Start(new ProcessStartInfo(path, "/D /Q")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true
        })!;
        try
        {
            var games = GameMonitor.RunningProcesses(new(StringComparer.OrdinalIgnoreCase) { "cmd" });
            Assert.Contains(games, g => string.Equals(path, g.Path, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(3000)) process.Kill();
        }
    }

    [Fact]
    public void EarlyMorningReminderBelongsToPreviousCalendarDay()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            DateTime now = new(2026, 12, 20, 23, 59, 0);
            var service = new GameReminderService(file, () => now);
            service.Update(new(true, Reset, new(1, 0), [new("A", "a.exe"), new("B", "b.exe")]));
            Assert.Empty(service.Check([]));
            now = now.AddHours(2);
            Assert.Equal(["B"], service.Check(["a.exe"]));
            now = now.Date.AddHours(4);
            Assert.Empty(service.Check(["a.exe"]));
            Assert.Equal(["B"], service.Pending);
            service.Update(service.Config with { Enabled = false });
            Assert.Empty(service.Check(["b.exe"]));
            Assert.False(service.IsDone(service.Config.Games[1]));
            Assert.Empty(service.Pending);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void LaunchIsPersistedAcrossServiceRestart()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            var game = new GameEntry("Game", @"C:\Games\game.exe");
            var service = new GameReminderService(file, () => new DateTime(2026, 12, 20, 12, 0, 0));
            service.Update(new GameConfig(true, Reset, Reminder, [game]));
            service.Check([@"c:\games\GAME.exe"]);

            var restarted = new GameReminderService(file, () => new DateTime(2026, 12, 20, 13, 0, 0));
            Assert.True(restarted.IsDone(restarted.Config.Games[0]));
            Assert.Empty(restarted.Pending);
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    [Fact]
    public void DailyResetStartsNewCycleAndReminderOnlyFiresOnce()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            DateTime now = new(2026, 12, 20, 20, 1, 0);
            var game = new GameEntry("Game", @"C:\Games\game.exe");
            var service = new GameReminderService(file, () => now);
            service.Update(new GameConfig(true, Reset, Reminder, [game]));
            Assert.Equal(["Game"], service.Check([]));
            Assert.Empty(service.Check([]));
            service = new GameReminderService(file, () => now);
            Assert.Empty(service.Check([]));
            now = new DateTime(2026, 12, 21, 4, 1, 0);
            Assert.False(service.IsDone(service.Config.Games[0]));
            Assert.Empty(service.Check([]));
            now = new DateTime(2026, 12, 21, 20, 0, 0);
            Assert.Equal(["Game"], service.Check([]));
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    [Fact]
    public void DisabledGamesAreNotDetectedAndPathsMustMatchExactlyIgnoringCase()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            var target = new GameEntry("Game", @"C:\Games\game.exe");
            var disabled = new GameEntry("Off", @"C:\Games\off.exe", false);
            var service = new GameReminderService(file, () => new DateTime(2026, 12, 20, 12, 0, 0));
            service.Update(new GameConfig(true, Reset, Reminder, [target, disabled]));
            service.Check([@"C:\Games\game.exe.backup", @"D:\Games\game.exe", @"C:\Games\off.exe"]);
            Assert.False(service.IsDone(service.Config.Games[0]));
            service.Check([@"c:\games\GAME.exe"]);
            Assert.True(service.IsDone(service.Config.Games[0]));
            Assert.False(service.IsDone(service.Config.Games[1]));
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    [Fact]
    public void ManualCompletionPersists()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            var game = new GameEntry("Game", @"C:\Games\game.exe");
            var service = new GameReminderService(file, () => new DateTime(2026, 12, 20, 12, 0, 0));
            service.Update(new GameConfig(true, Reset, Reminder, [game]));
            service.Complete(game);
            var restarted = new GameReminderService(file, () => new DateTime(2026, 12, 20, 13, 0, 0));
            Assert.True(restarted.IsDone(Assert.Single(restarted.Config.Games)));
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
}
