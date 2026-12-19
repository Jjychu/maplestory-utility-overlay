using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MapleOverlay.App.Tray;

/// <summary>
/// The notification-area icon (WinForms <see cref="NotifyIcon"/>; WPF has none). The menu is rebuilt from
/// <see cref="TrayMenu"/> each time it opens. A left click on the icon opens the window.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private Icon _icon;
    private IntPtr _iconHandle;
    private readonly Func<IReadOnlyList<TrayMenuItem>> _buildMenu;

    public TrayIcon(Func<IReadOnlyList<TrayMenuItem>> buildMenu, Action onClick)
    {
        _buildMenu = buildMenu ?? throw new ArgumentNullException(nameof(buildMenu));
        ArgumentNullException.ThrowIfNull(onClick);

        _menu = new ContextMenuStrip
        {
            Renderer = new ThemedMenuRenderer(),
        };
        _menu.Opening += (_, e) =>
        {
            // The menu takes the UI theme in use when it opens (flat: the hover is a plain fill, no outline).
            _menu.Renderer = new ThemedMenuRenderer();
            _menu.ForeColor = ThemedMenuRenderer.Text;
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
        Theme.AccentColor.Changed += Redraw;
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                onClick();
            }
        };
    }

    // The highlight colour changed.
    private void Redraw()
    {
        var (old, oldHandle) = (_icon, _iconHandle);
        _iconHandle = CreateIconHandle();
        _icon = Icon.FromHandle(_iconHandle);
        _notifyIcon.Icon = _icon;
        old.Dispose();
        DestroyIcon(oldHandle);
    }

    public void Dispose()
    {
        Theme.AccentColor.Changed -= Redraw;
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
            if (item.IsDefault)
            {
                menuItem.Font = new Font(menuItem.Font, System.Drawing.FontStyle.Bold);
            }
            if (item.Children is { } children)
            {
                if (children.Count == 0)
                {
                    menuItem.DropDownItems.Add(new ToolStripMenuItem("(none)") { Enabled = false });
                }
                Fill(menuItem.DropDownItems, children);
                menuItem.DropDown.ForeColor = Color.FromArgb(0xE8, 0xE9, 0xEC);
            }
            else if (item.OnClick is { } onClick)
            {
                menuItem.Click += (_, _) => onClick();
            }
            target.Add(menuItem);
        }
    }

    /// <summary>
    /// Draws the icon at runtime (a rounded square in the highlight colour with an "M"), so there is no image file to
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
            using var fill = new SolidBrush(Color.FromArgb(Theme.AccentColor.Color.R, Theme.AccentColor.Color.G, Theme.AccentColor.Color.B));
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

    /// <summary>The UI theme's colours (Dark, Light or Warm) for the WinForms menu, read when the renderer is made.</summary>
    internal sealed class ThemedMenuRenderer() : ToolStripProfessionalRenderer(new ThemedColors())
    {
        private static Color Of(string key)
        {
            var c = Theme.AppTheme.Palette(Theme.AppTheme.Kind)[key];
            return Color.FromArgb(c.R, c.G, c.B);
        }

        public static Color Text => Of("Theme.Text");

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Of("Theme.Muted");
            base.OnRenderArrow(e);
        }

        internal sealed class ThemedColors : ProfessionalColorTable
        {
            private readonly Color _panel = Of("Theme.Panel");
            private readonly Color _line = Of("Theme.Line");
            private readonly Color _hover = Of("Theme.Hover");

            public override Color ToolStripDropDownBackground => _panel;
            public override Color ImageMarginGradientBegin => _panel;
            public override Color ImageMarginGradientMiddle => _panel;
            public override Color ImageMarginGradientEnd => _panel;
            public override Color MenuBorder => _line;
            public override Color MenuItemBorder => _hover;
            public override Color MenuItemSelected => _hover;
            public override Color MenuItemSelectedGradientBegin => _hover;
            public override Color MenuItemSelectedGradientEnd => _hover;
            public override Color MenuItemPressedGradientBegin => _hover;
            public override Color MenuItemPressedGradientEnd => _hover;
            public override Color SeparatorDark => _line;
            public override Color SeparatorLight => _panel;
            public override Color CheckBackground => _hover;
            public override Color CheckSelectedBackground => _hover;
            public override Color CheckPressedBackground => _hover;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
