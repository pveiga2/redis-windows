using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using RedisService;

namespace RedisManager.UI;

/// <summary>The dark title band: icon, name, this PC, and the versions of this program and of the Redis it came with.</summary>
internal sealed class HeaderPanel : Panel
{
    private readonly bool _isAdmin;
    private readonly Icon? _icon;

    public HeaderPanel(bool isAdmin)
    {
        _isAdmin = isAdmin;
        Dock = DockStyle.Top;
        Height = Theme.S(64);
        BackColor = Theme.HeaderBack;
        DoubleBuffered = true;
        ResizeRedraw = true;
        _icon = Theme.LoadIcon(Theme.S(32));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var left = Theme.S(18);
        var iconSize = Theme.S(32);
        if (_icon != null)
            g.DrawIcon(_icon, new Rectangle(left, (Height - iconSize) / 2, iconSize, iconSize));
        var textLeft = left + iconSize + Theme.S(12);

        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, "Redis Manager", Theme.TitleFont, new Point(textLeft, Theme.S(9)), Theme.HeaderText, flags);
        var subtitle = $"Redis services on {Environment.MachineName}";
        TextRenderer.DrawText(g, subtitle, Theme.SubtitleFont, new Point(textLeft, Theme.S(37)), Theme.HeaderSubText, flags);

        // Right side: version, and a warning when changes aren't possible.
        var right = _isAdmin
            ? $"Version {BuildInfo.Version}, shipped with Redis {BuildInfo.RedisVersion}"
            : "Read only: not running as administrator";
        // Measured without EndEllipsis: with no width to fit in, that would shorten the result.
        var size = TextRenderer.MeasureText(g, right, Theme.SubtitleFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var pill = new Rectangle(Width - size.Width - Theme.S(40), (Height - size.Height - Theme.S(8)) / 2, size.Width + Theme.S(20), size.Height + Theme.S(8));
        if (pill.Left > textLeft + Theme.S(260))
        {
            using var path = RoundedRectangle(pill, Theme.S(6));
            using var brush = new SolidBrush(_isAdmin ? Color.FromArgb(48, 52, 58) : Theme.Failed);
            g.FillPath(brush, path);
            TextRenderer.DrawText(g, right, Theme.SubtitleFont, new Point(pill.Left + Theme.S(10), pill.Top + Theme.S(4)),
                _isAdmin ? Theme.HeaderSubText : Color.White, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        // A thin Redis-red line along the bottom.
        using var accent = new SolidBrush(Theme.Accent);
        g.FillRectangle(accent, 0, Height - Theme.S(3), Width, Theme.S(3));
    }

    private static GraphicsPath RoundedRectangle(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _icon?.Dispose();
        base.Dispose(disposing);
    }
}
