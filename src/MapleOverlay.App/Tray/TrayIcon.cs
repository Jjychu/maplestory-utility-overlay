using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MapleOverlay.App.Tray;

/// <summary>
/// The notification-area icon (WinForms <see cref="NotifyIcon"/>; WPF has none). The menu is rebuilt from
/// <see cref="TrayMenu"/> each time it opens. Double-clicking the icon opens Settings.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _icon;
    private readonly IntPtr _iconHandle;
    private readonly Func<IReadOnlyList<TrayMenuItem>> _buildMenu;

    public TrayIcon(Func<IReadOnlyList<TrayMenuItem>> buildMenu, Action onDoubleClick)
    {
        _buildMenu = buildMenu ?? throw new ArgumentNullException(nameof(buildMenu));
        ArgumentNullException.ThrowIfNull(onDoubleClick);

        _menu = new ContextMenuStrip();
        _menu.Opening += (_, e) =>
        {
            Fill(_menu.Items, _buildMenu());
            e.Cancel = false;
        };
        // ContextMenuStrip needs at least one item or it won't open.
        _menu.Items.Add(new ToolStripMenuItem("MapleOverlay"));

        _iconHandle = CreateIconHandle();
        _icon = Icon.FromHandle(_iconHandle);
        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "MapleOverlay",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => onDoubleClick();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
        DestroyIcon(_iconHandle); // Icon.FromHandle doesn't own the handle
    }

    private static void Fill(ToolStripItemCollection target, IReadOnlyList<TrayMenuItem> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                target.Add(new ToolStripSeparator());
                continue;
            }
            var menuItem = new ToolStripMenuItem(item.Text.Replace("&", "&&")) { Checked = item.IsChecked };
            if (item.Children is { } children)
            {
                if (children.Count == 0)
                {
                    menuItem.DropDownItems.Add(new ToolStripMenuItem("(none)") { Enabled = false });
                }
                Fill(menuItem.DropDownItems, children);
            }
            else if (item.OnClick is { } onClick)
            {
                menuItem.Click += (_, _) => onClick();
            }
            target.Add(menuItem);
        }
    }

    /// <summary>
    /// Draws the icon at runtime (a maple-orange rounded square with an "M"), so there is no image file to
    /// ship and the single-file exe stays one file.
    /// </summary>
    private static IntPtr CreateIconHandle()
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            using var path = RoundedSquare(1, 1, size - 2, 7);
            using var fill = new SolidBrush(Color.FromArgb(0xF2, 0x8C, 0x28));
            g.FillPath(fill, path);
            using var font = new Font("Segoe UI", 17, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("M", font, Brushes.White, new RectangleF(0, 1, size, size), format);
        }
        return bitmap.GetHicon();
    }

    private static GraphicsPath RoundedSquare(int x, int y, int size, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + size - d, y, d, d, 270, 90);
        path.AddArc(x + size - d, y + size - d, d, d, 0, 90);
        path.AddArc(x, y + size - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
