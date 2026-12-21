using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GearDock;

internal sealed record GameEntry(string Name, string Path, bool Enabled = true, DateTime? LastLaunch = null);
internal sealed record GameConfig(bool Enabled, TimeOnly ResetTime, TimeOnly ReminderTime,
    GameEntry[] Games, DateTime? LastReminder = null);

internal sealed class GameReminderService
{
    private readonly string _file;
    private readonly Func<DateTime> _clock;
    private DateTime _lastCycle;
    private bool _dirty;
    public GameConfig Config { get; private set; } = new(false, new(4, 0), new(20, 0), []);
    public string? Error { get; private set; }
    public event Action? Changed;

    public GameReminderService(string file, Func<DateTime> clock)
    {
        _file = file;
        _clock = clock;
        try
        {
            if (File.Exists(file))
            {
                var saved = JsonSerializer.Deserialize<GameConfig>(File.ReadAllText(file));
                if (saved?.Games == null || saved.Games.Any(g => g == null ||
                    string.IsNullOrWhiteSpace(g.Name) || string.IsNullOrWhiteSpace(g.Path)))
                    throw new JsonException();
                Config = saved;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Error = "游戏存档读取失败，修改设置将覆盖原存档。";
        }
        _lastCycle = CycleStart(clock());
    }

    private DateTime CycleStart(DateTime now)
    {
        var reset = now.Date + Config.ResetTime.ToTimeSpan();
        return now < reset ? reset.AddDays(-1) : reset;
    }

    private static bool Within(DateTime? time, DateTime start) =>
        time >= start && time < start.AddDays(1);

    public bool IsDone(GameEntry game) => Within(game.LastLaunch, CycleStart(_clock()));
    public string[] Pending => Config.Enabled
        ? Config.Games.Where(g => g.Enabled && !IsDone(g)).Select(g => g.Name).ToArray()
        : [];

    public void Complete(GameEntry game)
    {
        var now = _clock();
        Update(Config with { Games = Config.Games.Select(g => g == game ? g with { LastLaunch = now } : g).ToArray() });
    }

    public void Update(GameConfig config)
    {
        Config = config;
        Save();
        Changed?.Invoke();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(Config));
            File.Move(_file + ".tmp", _file, true);
            _dirty = false;
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dirty = true;
            Error = "游戏存档保存失败，将自动重试。";
        }
    }

    public string[] Check(IEnumerable<string> runningPaths)
    {
        var now = _clock();
        var start = CycleStart(now);
        bool refresh = start != _lastCycle;
        _lastCycle = start;
        var before = Error;
        if (_dirty) Save();
        refresh |= before != Error;
        string[] notification = [];
        var next = Config;
        if (Config.Enabled)
        {
            var running = runningPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var games = Config.Games.Select(g => g.Enabled && !Within(g.LastLaunch, start) && running.Contains(g.Path)
                ? g with { LastLaunch = now } : g).ToArray();
            if (!games.SequenceEqual(Config.Games)) next = next with { Games = games };

            // A reminder earlier than reset belongs to the following calendar morning.
            var due = start.Date + Config.ReminderTime.ToTimeSpan();
            if (due < start) due = due.AddDays(1);
            if (now >= due && !Within(Config.LastReminder, start))
            {
                notification = games.Where(g => g.Enabled && !Within(g.LastLaunch, start))
                    .Select(g => g.Name).ToArray();
                if (notification.Length > 0) next = next with { LastReminder = now };
            }
        }
        if (next != Config) Update(next);
        else if (refresh) Changed?.Invoke();
        return notification;
    }
}
