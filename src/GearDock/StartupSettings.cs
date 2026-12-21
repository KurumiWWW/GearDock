using System;
using System.IO;
using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;

namespace GearDock;

internal sealed partial class StartupSettings(Func<string?> read, Action<string?> write, string executablePath)
    : ObservableObject
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GearDock";
    private const string PreferencesKey = @"Software\GearDock";
    private const string LegacyName = SettingsMigration.LegacyName;

    public void InitializeForCurrentUser() => Initialize(
        () => Registry.GetValue(@"HKEY_CURRENT_USER\" + PreferencesKey, "StartupInitialized", null) is 1,
        () => Registry.SetValue(@"HKEY_CURRENT_USER\" + PreferencesKey, "StartupInitialized", 1),
        () => Registry.GetValue(@"HKEY_CURRENT_USER\Software\" + LegacyName, "StartupInitialized", null) is 1,
        () => ReadCommand(LegacyName),
        () => WriteCommand(LegacyName, null));

    public void Initialize(Func<bool> initialized, Action markInitialized,
        Func<bool>? legacyInitialized = null, Func<string?>? readLegacy = null, Action? removeLegacy = null)
    {
        Reload();
        if (!CanChangeStartup) return;
        try
        {
            if (initialized()) return;
            string? previous = readLegacy?.Invoke()?.Trim();
            bool migrating = IsLegacyCommand(previous);
            bool freshInstall = string.IsNullOrWhiteSpace(previous) && legacyInitialized?.Invoke() != true;
            if (string.IsNullOrWhiteSpace(read()) && (migrating || freshInstall))
            {
                SetEnabled(true);
                if (!StartWithWindows) return;
            }
            // A failed write must never strand the user without the old startup entry.
            // If removal failed last time the new entry already exists, so retry just that step.
            if (migrating && StartWithWindows) removeLegacy?.Invoke();
            markInitialized();
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            ErrorMessage = "无法保存启动偏好，请检查注册表权限。";
        }
    }

    private static bool IsLegacyCommand(string? command)
    {
        if (string.IsNullOrEmpty(command)) return false;
        string path = command.Length >= 2 && command[0] == '"' && command[^1] == '"'
            ? command[1..^1] : command;
        return Path.IsPathFullyQualified(path) && !path.Contains('"')
            && string.Equals(Path.GetFileName(path), LegacyName + ".exe", StringComparison.OrdinalIgnoreCase);
    }

    [ObservableProperty]
    public partial bool StartWithWindows { get; private set; }

    [ObservableProperty]
    public partial bool CanChangeStartup { get; private set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    public static StartupSettings ForCurrentUser()
    {
        // When launched via dotnet, register the app host beside the DLL, never dotnet.exe itself.
        string? path = Environment.ProcessPath;
        if (path is null || Path.GetFileName(path).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            path = Path.ChangeExtension(typeof(App).Assembly.Location, ".exe");
        return new(() => ReadCommand(ValueName), command => WriteCommand(ValueName, command),
            File.Exists(path) ? path : "");
    }

    private static string? ReadCommand(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(name) as string;
    }

    private static void WriteCommand(string name, string? command)
    {
        if (command is null)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        run.SetValue(name, command, RegistryValueKind.String);
    }

    public void Reload()
    {
        if (executablePath.Length == 0)
        {
            CanChangeStartup = false;
            ErrorMessage = "未找到程序文件，请从发布目录运行 GearDock.exe。";
            return;
        }

        try
        {
            string? value = read()?.Trim();
            StartWithWindows = string.Equals(value, executablePath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, $"\"{executablePath}\"", StringComparison.OrdinalIgnoreCase);
            CanChangeStartup = true;
            ErrorMessage = "";
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            CanChangeStartup = false;
            ErrorMessage = "无法读取 Windows 启动项，请检查权限后重新打开设置。";
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (!CanChangeStartup || enabled == StartWithWindows) return;

        try
        {
            write(enabled ? $"\"{executablePath}\"" : null);
            StartWithWindows = enabled;
            ErrorMessage = "";
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            ErrorMessage = "无法更新 Windows 启动项，请检查权限后重试。";
            OnPropertyChanged(nameof(StartWithWindows));
        }
    }

    private static bool IsAccessError(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or SecurityException;
}
