using System.Drawing;
using System.Windows.Forms;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace NetCenter;

internal enum TrayCommand
{
    Dashboard, Mini, History, Accounts, Vpn, Settings, Bluetooth, Hotspot, ClearOverride, ClearCache, Log, Exit
}

// Retain Windows menu navigation, outside-click handling and screen-edge placement.
internal sealed class TrayMenu : ContextMenuStrip
{
    private readonly ToolStripMenuItem maintenance;
    private readonly Font menuFont = new("Microsoft YaHei UI", 10.5f);

    public TrayMenu(MainWindow window, Action<TrayCommand> invoke)
    {
        Font = menuFont;
        ShowImageMargin = true;
        ShowItemToolTips = false;
        ToolStripMenuItem Entry(string label, string glyph, TrayCommand? command = null)
        {
            var item = new ToolStripMenuItem(label)
            {
                AccessibleName = label, Tag = glyph, Padding = new Padding(4, 6, 8, 6)
            };
            if (command.HasValue) item.Click += (_, _) => invoke(command.Value);
            return item;
        }

        Items.Add(Entry("打开网络中心", "\uE80F", TrayCommand.Dashboard));
        Items.Add(Entry("网速小窗", "\uE73F", TrayCommand.Mini));
        Items.Add(Entry("连接记录", "\uE81C", TrayCommand.History));
        Items.Add(new ToolStripSeparator());
        Items.Add(Entry("校园网账号", "\uE77B", TrayCommand.Accounts));
        Items.Add(Entry("校园 VPN · EasyConnect", "\uE72E", TrayCommand.Vpn));
        Items.Add(Entry("蓝牙音频", "\uE702", TrayCommand.Bluetooth));
        Items.Add(Entry("偏好与诊断", "\uE713", TrayCommand.Settings));
        maintenance = Entry("维护工具", "\uE90F");
        maintenance.DropDownItems.Add(Entry("应用热点策略", "\uE88A", TrayCommand.Hotspot));
        maintenance.DropDownItems.Add(Entry("清除热点手动覆盖", "\uE777", TrayCommand.ClearOverride));
        maintenance.DropDownItems.Add(new ToolStripSeparator());
        maintenance.DropDownItems.Add(Entry("打开认证日志", "\uE8A5", TrayCommand.Log));
        maintenance.DropDownItems.Add(Entry("清理旧缓存", "\uE74D", TrayCommand.ClearCache));
        Items.Add(maintenance);
        Items.Add(new ToolStripSeparator());
        Items.Add(Entry("退出", "\uE7E8", TrayCommand.Exit));
        ApplyPalette(window);
    }

    internal void ApplyPalette(MainWindow window)
    {
        Color ColorOf(string key)
        {
            var color = ((SolidColorBrush)window.FindResource(key)).Color;
            return Color.FromArgb(color.R, color.G, color.B);
        }

        var system = SystemInformation.HighContrast;
        ToolStripRenderer renderer = system ? new ToolStripSystemRenderer() :
            new MenuRenderer(ColorOf("Surface"), ColorOf("Ink"), ColorOf("Accent"), ColorOf("Selected"), ColorOf("Line"));
        foreach (var strip in new ToolStrip[] { this, maintenance.DropDown })
        {
            strip.Renderer = renderer;
            strip.BackColor = system ? SystemColors.Menu : ColorOf("Surface");
            strip.ForeColor = system ? SystemColors.MenuText : ColorOf("Ink");
            strip.Invalidate();
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) menuFont.Dispose();
    }

    private sealed class MenuRenderer(Color surface, Color ink, Color accent, Color selected, Color line) : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(surface);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(line);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && !e.Item.Pressed) return;
            using var brush = new SolidBrush(selected);
            e.Graphics.FillRectangle(brush, 2, 1, e.Item.Width - 4, e.Item.Height - 2);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected || e.Item.Pressed ? accent : ink;
            var text = e.TextRectangle;
            e.TextRectangle = new Rectangle(text.X, 0, text.Width, e.Item.Height);
            e.TextFormat |= TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            base.OnRenderItemText(e);
            if (e.Item.Tag is not string glyph) return;
            using var font = new Font("Segoe MDL2 Assets", 10f);
            var bounds = new Rectangle(0, 0, e.TextRectangle.Left, e.Item.Height);
            TextRenderer.DrawText(e.Graphics, glyph, font, bounds, accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item?.Selected == true ? accent : ink;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(line);
            e.Graphics.DrawLine(pen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2);
        }
    }
}
