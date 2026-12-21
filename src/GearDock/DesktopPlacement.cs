using System;
using System.Drawing;
using System.IO;
using System.Text.Json;

namespace GearDock;

internal readonly record struct DesktopPlacement(int X, int Y, bool Locked = true)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GearDock", "placement.json");

    public static DesktopPlacement Fit(DesktopPlacement? saved, int width, int height, Rectangle[] workAreas)
    {
        var area = saved is { } p
            ? Array.Find(workAreas, a => a.Contains(p.X, p.Y))
            : Rectangle.Empty;
        if (area.IsEmpty)
        {
            area = workAreas[0];
            saved = new(area.Right - width - 24, area.Top + 24, saved?.Locked ?? true);
        }
        var position = saved!.Value;
        return position with
        {
            X = Math.Clamp(position.X, area.Left, Math.Max(area.Left, area.Right - width)),
            Y = Math.Clamp(position.Y, area.Top, Math.Max(area.Top, area.Bottom - height))
        };
    }

    public static DesktopPlacement? Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<DesktopPlacement>(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable position should not prevent the widget from starting.
        }
        return null;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot save widget position: {0}", ex.Message);
        }
    }
}
