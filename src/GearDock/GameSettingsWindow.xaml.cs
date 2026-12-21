using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace GearDock;

public partial class GameSettingsWindow : Window
{
    private readonly GameReminderService _games;
    private readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private GameRow[] _rows = [];
    private TimeOnly? _shownResetTime;
    private TimeOnly? _shownReminderTime;
    private string? _feedback;
    private int _runningScan;
    private bool _open = true;
    private bool _updatingList;

    internal GameSettingsWindow(GameReminderService games)
    {
        InitializeComponent();
        _games = games;
        _games.Changed += Refresh;
        Refresh();
    }

    internal void UseSettingsStyles(Window settings)
    {
        ReminderToggle.Style = (Style)settings.FindResource("SettingToggleStyle");
        CloseButton.Style = (Style)settings.FindResource("CloseButtonStyle");
    }

    protected override void OnClosed(EventArgs e)
    {
        _open = false;
        _games.Changed -= Refresh;
        base.OnClosed(e);
    }

    private void Refresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.InvokeAsync(Refresh);
            return;
        }
        if (!_open) return;

        var config = _games.Config;
        ReminderToggle.IsChecked = config.Enabled;
        if (_shownResetTime != config.ResetTime)
        {
            ResetTimeInput.Text = FormatTime(config.ResetTime);
            _shownResetTime = config.ResetTime;
        }
        if (_shownReminderTime != config.ReminderTime)
        {
            ReminderTimeInput.Text = FormatTime(config.ReminderTime);
            _shownReminderTime = config.ReminderTime;
        }

        var rows = config.Games.Select(game => new GameRow(game, _games.IsDone(game), GetIcon(game.Path))).ToArray();
        if (!_rows.SequenceEqual(rows))
        {
            var previous = GamesList.SelectedItem as GameRow;
            _updatingList = true;
            _rows = rows;
            GamesList.ItemsSource = rows;
            GamesList.SelectedItem = rows.FirstOrDefault(row => SamePath(row.Path, previous?.Path));
            _updatingList = false;
            UpdateEditor(previous?.Game.Name != (GamesList.SelectedItem as GameRow)?.Game.Name);
        }
        EmptyList.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        DisplayFeedback();
    }

    private static string FormatTime(TimeOnly value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);

    private void UpdateEditor(bool updateName)
    {
        if (GamesList.SelectedItem is not GameRow row)
        {
            GameEditor.Visibility = Visibility.Collapsed;
            return;
        }

        if (updateName) GameName.Text = row.Name;
        SelectedPath.Text = row.Path;
        GameToggle.IsChecked = row.Game.Enabled;
        CompleteButton.IsEnabled = row.Game.Enabled && !row.Done;
        GameEditor.Visibility = Visibility.Visible;
    }

    private void GameSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingList) UpdateEditor(updateName: true);
    }

    private void SaveTimes(object sender, RoutedEventArgs e)
    {
        if (!TimeOnly.TryParseExact(ResetTimeInput.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var resetTime) ||
            !TimeOnly.TryParseExact(ReminderTimeInput.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var reminderTime))
        {
            SetFeedback("请输入有效的时间，格式为 HH:mm。");
            return;
        }

        UpdateConfig(_games.Config with { ResetTime = resetTime, ReminderTime = reminderTime });
    }

    private void ToggleReminder(object sender, RoutedEventArgs e) =>
        UpdateConfig(_games.Config with { Enabled = ReminderToggle.IsChecked == true });

    private void BrowseForGames(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择实际的游戏程序",
            Filter = "可执行程序 (*.exe)|*.exe",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true) AddGames(dialog.FileNames);
    }

    private async void ShowRunningPrograms(object sender, RoutedEventArgs e)
    {
        int scan = ++_runningScan;
        var configuredPaths = _games.Config.Games.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        RunningPanel.Visibility = Visibility.Visible;
        RunningPrograms.ItemsSource = null;
        RunningPrograms.IsEnabled = false;
        SetFeedback(null);
        RunningProgram[] programs;
        try
        {
            programs = await Task.Run(() => EnumerateRunningPrograms(configuredPaths));
        }
        catch (Win32Exception)
        {
            if (_open && scan == _runningScan) SetFeedback("无法读取正在运行的程序。可以通过 EXE 文件添加游戏。");
            return;
        }

        if (!_open || scan != _runningScan) return;
        RunningPrograms.ItemsSource = programs;
        RunningPrograms.IsEnabled = programs.Length != 0;
        if (programs.Length == 0)
        {
            SetFeedback("没有可添加的运行中程序。");
            return;
        }
        RunningPrograms.Focus();
        RunningPrograms.IsDropDownOpen = true;
    }

    private static RunningProgram[] EnumerateRunningPrograms(HashSet<string> configuredPaths)
    {
        return GameMonitor.RunningProcesses().Where(p => IsExecutable(p.FileName))
            .Select(p =>
            {
                var existing = GameMonitor.MatchPaths(configuredPaths, [p]).FirstOrDefault();
                var label = existing != null ? "（已添加）" : p.Path == null ? "（仅按进程名）" : "";
                var name = p.Path == null ? Path.GetFileNameWithoutExtension(p.FileName) : DefaultName(p.Path);
                if (!SamePath(name, Path.GetFileNameWithoutExtension(p.FileName))) name += $" · {p.FileName}";
                return new RunningProgram(name + label, existing ?? p.Path ?? p.FileName);
            })
            .OrderBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private void RunningSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AddRunningButton is not null)
            AddRunningButton.IsEnabled = RunningPrograms.SelectedItem is RunningProgram;
    }

    private void HideRunningPrograms(object sender, RoutedEventArgs e)
    {
        _runningScan++;
        RunningPanel.Visibility = Visibility.Collapsed;
        SetFeedback(null);
    }

    private void AddRunningProgram(object sender, RoutedEventArgs e)
    {
        if (RunningPrograms.SelectedItem is not RunningProgram program) return;
        HideRunningPrograms(sender, e);
        if (_rows.FirstOrDefault(row => SamePath(row.Path, program.Path)) is { } existing)
        {
            GamesList.SelectedItem = existing;
            GamesList.ScrollIntoView(existing);
            SetFeedback("此游戏已添加，已选中原记录。");
            return;
        }
        AddGames([program.Path], fromRunning: true);
    }

    private void AddGames(IEnumerable<string> paths, bool fromRunning = false)
    {
        var config = _games.Config;
        var existing = config.Games.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = paths.Where(path => IsExecutable(path) && (fromRunning || File.Exists(path)) && existing.Add(path))
            .Select(path => new GameEntry(Path.IsPathFullyQualified(path) ? DefaultName(path) :
                Path.GetFileNameWithoutExtension(path), path)).ToArray();
        if (added.Length == 0)
        {
            SetFeedback("所选游戏已添加，或程序文件不可用。");
            return;
        }

        UpdateConfig(config with { Games = [.. config.Games, .. added] });
        GamesList.SelectedItem = _rows.FirstOrDefault(row => SamePath(row.Path, added[0].Path));
        if (GamesList.SelectedItem is { } selected) GamesList.ScrollIntoView(selected);
    }

    private static bool IsExecutable(string path) => string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase);

    private static string DefaultName(string path)
    {
        try
        {
            string? description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrWhiteSpace(description)) return description;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return Path.GetFileNameWithoutExtension(path);
    }

    private ImageSource? GetIcon(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return null;
        if (_icons.TryGetValue(path, out var cached)) return cached;
        ImageSource? image = null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is not null)
            {
                image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(20, 20));
                image.Freeze();
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or Win32Exception or UnauthorizedAccessException or SecurityException)
        {
        }
        return _icons[path] = image;
    }

    private void RenameGame(object sender, RoutedEventArgs e)
    {
        string name = GameName.Text.Trim();
        if (name.Length == 0)
        {
            SetFeedback("请输入游戏显示名称。");
            return;
        }
        ChangeSelectedGame(game => game with { Name = name });
    }

    private void ToggleGame(object sender, RoutedEventArgs e) =>
        ChangeSelectedGame(game => game with { Enabled = GameToggle.IsChecked == true });

    private void RemoveGame(object sender, RoutedEventArgs e)
    {
        if (GamesList.SelectedItem is not GameRow row) return;
        var config = _games.Config;
        UpdateConfig(config with { Games = config.Games.Where(game => !SamePath(game.Path, row.Path)).ToArray() });
    }

    private void CompleteGame(object sender, RoutedEventArgs e)
    {
        if (GamesList.SelectedItem is not GameRow row) return;
        var current = _games.Config.Games.FirstOrDefault(game => SamePath(game.Path, row.Path));
        if (current is null) return;
        SetFeedback(null);
        _games.Complete(current);
        Refresh();
    }

    private void ChangeSelectedGame(Func<GameEntry, GameEntry> change)
    {
        if (GamesList.SelectedItem is not GameRow row) return;
        var config = _games.Config;
        UpdateConfig(config with
        {
            Games = config.Games.Select(game => SamePath(game.Path, row.Path) ? change(game) : game).ToArray()
        });
    }

    private void UpdateConfig(GameConfig config)
    {
        SetFeedback(null);
        _games.Update(config);
        Refresh();
        UpdateEditor(updateName: false);
    }

    private void SetFeedback(string? message)
    {
        _feedback = message;
        DisplayFeedback();
    }

    private void DisplayFeedback()
    {
        Feedback.Text = _feedback ?? _games.Error ?? "";
        Feedback.Visibility = Feedback.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private static bool SamePath(string path, string? other) =>
        string.Equals(path, other, StringComparison.OrdinalIgnoreCase);

    private sealed record RunningProgram(string Name, string Path);

    private sealed record GameRow(GameEntry Game, bool Done, ImageSource? Icon)
    {
        public string Path => Game.Path;
        public string Name => Game.Name;
        public string Status => !Game.Enabled ? "已停用" : Done ? "今日已完成" : "今日未启动";
    }
}
