using System;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace GearDock;

internal static class SettingsMigration
{
    internal const string LegacyName = "DeviceControlCenter";

    internal static void CopyLegacyFiles(string localAppData)
    {
        string legacy = Path.Combine(localAppData, LegacyName);
        string current = Path.Combine(localAppData, "GearDock");
        string marker = Path.Combine(current, ".settings-imported");
        if (!Directory.Exists(legacy) || File.Exists(marker)) return;

        bool complete = true;
        foreach (string name in new[] { "devices.json", "placement.json", "game-reminders.json" })
        {
            string source = Path.Combine(legacy, name);
            string target = Path.Combine(current, name);
            if (!File.Exists(source) || File.Exists(target)) continue;
            try
            {
                Directory.CreateDirectory(current);
                File.Copy(source, target, overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                complete = false;
                Trace.TraceWarning("Could not migrate {0}: {1}", name, ex.Message);
            }
        }

        // Once imported, deleting a single setting should reset it, not restore an old backup.
        if (!complete || !Directory.Exists(current)) return;
        try
        {
            using var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning("Could not mark settings as imported: {0}", ex.Message);
        }
    }
}
