using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GearDock;

internal sealed class TrayIcon : IDisposable
{
    private const int TooltipLimit = 63;

    // Each digit has three columns and five rows. The masks start at the top row.
    private static readonly byte[][] Digits =
    [
        [7, 5, 5, 5, 7], [2, 6, 2, 2, 7], [7, 1, 7, 4, 7],
        [7, 1, 7, 1, 7], [5, 5, 7, 1, 1], [7, 4, 7, 1, 7],
        [7, 4, 7, 5, 7], [7, 1, 1, 1, 1], [7, 5, 7, 5, 7],
        [7, 5, 7, 1, 7]
    ];

    private readonly ContextMenuStrip _menu = new();
    private readonly NotifyIcon _notification;
    private Icon? _icon;
    private (int? Percent, bool Charging) _display;
    private bool _disposed;

    public TrayIcon(Action show, Action reset, Action refresh, Action settings, Action exit)
    {
        _menu.Items.Add("显示组件", null, (_, _) => show());
        _menu.Items.Add("重置到主屏", null, (_, _) => reset());
        _menu.Items.Add("刷新设备", null, (_, _) => refresh());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("设置", null, (_, _) => settings());
        _menu.Items.Add("退出", null, (_, _) => exit());

        _notification = new NotifyIcon { ContextMenuStrip = _menu };
        _notification.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                show();
        };
        Update(null, null, "检测中");
        _notification.Visible = true;
    }

    public void Update(int? percent, bool? charging, string status, string name = "Razer Viper V3 Pro")
    {
        if (_disposed)
            return;

        percent = percent is >= 0 and <= 100 ? percent : null;
        var display = (Percent: percent, Charging: percent.HasValue && charging == true);
        if (_icon is null || display != _display)
        {
            var next = Render(display.Percent, display.Charging);
            try
            {
                _notification.Icon = next;
            }
            catch
            {
                next.Dispose();
                throw;
            }
            _icon?.Dispose();
            _icon = next;
            _display = display;
        }

        string level = percent is int value ? $"{value}%" : "电量未知";
        string text = $"{name}  {level}  ·  {status}";
        if (text.Length > TooltipLimit)
        {
            int length = char.IsHighSurrogate(text[TooltipLimit - 2]) ? TooltipLimit - 2 : TooltipLimit - 1;
            text = text[..length] + "…";
        }
        _notification.Text = text;
    }

    internal void RemindGames(string[] names)
    {
        var message = string.Join("、", names);
        if (message.Length > 220)
            message = message[..(char.IsHighSurrogate(message[219]) ? 219 : 220)] + "…";
        _notification.ShowBalloonTip(10000, $"今日还有 {names.Length} 款游戏待启动", message, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _notification.Dispose();
        _menu.Dispose();
        _icon?.Dispose();
    }

    private static Icon Render(int? percent, bool charging)
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            using var outline = new SolidBrush(Color.FromArgb(125, 140, 156));
            using var background = new SolidBrush(Color.FromArgb(21, 28, 36));
            using var foreground = new SolidBrush(percent switch
            {
                null => Color.FromArgb(193, 205, 216),
                _ when charging => Color.FromArgb(126, 200, 255),
                <= 20 => Color.FromArgb(255, 175, 94),
                _ => Color.FromArgb(137, 247, 188)
            });
            graphics.FillRectangle(outline, 2, 0, 28, 32);
            graphics.FillRectangle(outline, 0, 2, 32, 28);
            graphics.FillRectangle(background, 2, 2, 28, 28);

            if (percent is int value)
                DrawDigits(graphics, foreground, value.ToString(CultureInfo.InvariantCulture));
            else
                graphics.FillRectangle(foreground, 10, 14, 12, 4);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void DrawDigits(Graphics graphics, Brush brush, string text)
    {
        int pixelWidth = text.Length == 3 ? 2 : 4;
        int step = 3 * pixelWidth + 2;
        // Keep edges on whole pixels when Windows displays the icon at 16×16.
        int left = (32 - (text.Length * step - 2)) / 4 * 2;
        for (int index = 0; index < text.Length; index++)
        {
            byte[] rows = Digits[text[index] - '0'];
            for (int row = 0; row < rows.Length; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    if ((rows[row] & (4 >> column)) != 0)
                        graphics.FillRectangle(brush, left + index * step + column * pixelWidth, 6 + row * 4, pixelWidth, 4);
                }
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
