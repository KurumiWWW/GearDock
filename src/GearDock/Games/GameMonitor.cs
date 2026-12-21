using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GearDock;

internal sealed record RunningGame(string FileName, string? Path);

internal sealed class GameMonitor(GameReminderService service, Action<string[]> notify)
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool _busy;

    public void Start()
    {
        _timer.Tick += Tick;
        _timer.Start();
        Scan();
    }

    public void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Tick;
    }

    private void Tick(object? sender, EventArgs e) => Scan();

    private async void Scan()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var config = service.Config;
            string[] paths = [];
            if (service.Pending.Length > 0)
            {
                var targets = config.Games.Where(g => g.Enabled && !service.IsDone(g))
                    .Select(g => Path.GetFileNameWithoutExtension(g.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                paths = await Task.Run(() => MatchPaths(config.Games.Select(g => g.Path), RunningProcesses(targets)));
            }
            if (!_timer.IsEnabled || config != service.Config) return;
            var names = service.Check(paths);
            if (names.Length > 0) notify(names);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // A failed process snapshot must not cause a false reminder.
            Trace.TraceWarning("Game scan: {0}", ex.Message);
        }
        finally { _busy = false; }
    }

    internal static string[] MatchPaths(IEnumerable<string> configuredPaths, IEnumerable<RunningGame> processes)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var running = processes.ToLookup(p => p.FileName, comparer);
        var configured = configuredPaths.ToLookup(path => Path.GetFileName(path), comparer);
        return configured.SelectMany(group => group.Where(path => running[group.Key].Any(p =>
            comparer.Equals(path, p.Path) || (group.Count() == 1 &&
            (p.Path == null || comparer.Equals(path, p.FileName)))))).ToArray();
    }

    internal static RunningGame[] RunningProcesses(HashSet<string>? targets = null)
    {
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        var games = new HashSet<RunningGame>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == current.Id || process.SessionId != session) continue;
                    var name = process.ProcessName;
                    if (targets != null && !targets.Contains(name)) continue;
                    var path = ImagePath(process.Id);
                    games.Add(new(path == null ? name + ".exe" : Path.GetFileName(path), path));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // The process exited or Windows restricted access to its path.
                }
            }
        }
        return [.. games];
    }

    // Query the image name without requesting access to the game's memory.
    private static string? ImagePath(int id)
    {
        const uint QueryLimitedInformation = 0x1000;
        using var handle = OpenProcess(QueryLimitedInformation, false, id);
        if (handle.IsInvalid) return null;
        int size = 32768;
        var path = new StringBuilder(size);
        return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
    }

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, int flags, StringBuilder path, ref int size);
}
