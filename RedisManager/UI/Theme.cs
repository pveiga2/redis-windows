using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace RedisManager.UI;

/// <summary>Colours, fonts, icons and DPI scaling shared by the windows.</summary>
internal static class Theme
{
    public static readonly Color Accent = Color.FromArgb(220, 56, 45);          // Redis red
    public static readonly Color HeaderBack = Color.FromArgb(30, 32, 36);
    public static readonly Color HeaderText = Color.White;
    public static readonly Color HeaderSubText = Color.FromArgb(178, 184, 192);
    public static readonly Color WindowBack = Color.FromArgb(246, 247, 249);
    public static readonly Color Border = Color.FromArgb(222, 225, 230);
    public static readonly Color MutedText = Color.FromArgb(96, 103, 112);
    public static readonly Color IconColor = Color.FromArgb(52, 58, 64);

    public static readonly Color Running = Color.FromArgb(31, 156, 72);
    public static readonly Color Stopped = Color.FromArgb(140, 149, 159);
    public static readonly Color Pending = Color.FromArgb(214, 152, 22);
    public static readonly Color Failed = Color.FromArgb(207, 34, 46);

    public static readonly Color ErrorBack = Color.FromArgb(253, 236, 236);
    public static readonly Color WarningBack = Color.FromArgb(255, 246, 219);
    public static readonly Color OkBack = Color.FromArgb(230, 245, 234);

    public static Font UiFont { get; } = SystemFonts.MessageBoxFont ?? Control.DefaultFont;
    public static Font BoldFont { get; } = new(UiFont, FontStyle.Bold);
    public static Font TitleFont { get; } = new(SemiboldFamily(), 15f, FontStyle.Regular, GraphicsUnit.Point);
    public static Font SubtitleFont { get; } = new(UiFont.FontFamily, 9f);
    public static Font MonoFont { get; } = new(MonoFamily(), 9f);

    private static readonly float DpiScale = ReadDpiScale();

    /// <summary>A size in pixels at 96 DPI, scaled to this screen.</summary>
    public static int S(int pixels) => (int)Math.Round(pixels * DpiScale);

    /// <summary>
    /// Puts a grid into a panel that scrolls when the grid is higher than the
    /// space there is. The grid must not scroll by itself (AutoScroll): it then
    /// also lays its rows out in the scrolled size, keeps a size that was once
    /// too high, and scrolls into empty space or not far enough.
    /// </summary>
    public static Panel Scrolling(TableLayoutPanel grid)
    {
        grid.Dock = DockStyle.Top;
        grid.AutoSize = true;
        grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        scroll.Controls.Add(grid);
        return scroll;
    }

    /// <summary>
    /// Sets a window's client size and smallest size (both at 96 DPI), but never
    /// larger than the screen without the taskbar, so no button ends up out of reach.
    /// Set the border style first: it counts too.
    /// </summary>
    public static void SetSize(Form form, int width, int height, int minWidth, int minHeight)
    {
        var screen = Form.ActiveForm is { } active ? Screen.FromControl(active) : Screen.PrimaryScreen;
        var area = screen.WorkingArea.Size;
        form.ClientSize = new Size(S(width), S(height));
        form.Size = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
        form.MinimumSize = new Size(Math.Min(S(minWidth), area.Width), Math.Min(S(minHeight), area.Height));
    }

    private static float ReadDpiScale()
    {
        try
        {
            using var graphics = Graphics.FromHwnd(IntPtr.Zero);
            return Math.Max(1f, graphics.DpiX / 96f);
        }
        catch (Exception)
        {
            return 1f;
        }
    }

    private static string SemiboldFamily() => FontInstalled("Segoe UI Semibold") ? "Segoe UI Semibold" : UiFont.FontFamily.Name;

    private static string MonoFamily() => FontInstalled("Cascadia Mono") ? "Cascadia Mono" : FontInstalled("Consolas") ? "Consolas" : FontFamily.GenericMonospace.Name;

    private static bool FontInstalled(string name)
    {
        try
        {
            using var family = new FontFamily(name);
            return family.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // Icon font glyphs: Segoe Fluent Icons (Windows 11) or Segoe MDL2 Assets
    // (Windows 10 / Server 2016+). Without either, buttons show text only.
    private static readonly string? IconFamily =
        FontInstalled("Segoe Fluent Icons") ? "Segoe Fluent Icons" : FontInstalled("Segoe MDL2 Assets") ? "Segoe MDL2 Assets" : null;

    public const string GlyphStart = "\uE768";
    public const string GlyphStop = "\uE71A";
    public const string GlyphRestart = "\uE777";
    public const string GlyphAdd = "\uE710";
    public const string GlyphRemove = "\uE74D";
    public const string GlyphRefresh = "\uE72C";
    public const string GlyphFolder = "\uE838";
    public const string GlyphSettings = "\uE713";
    public const string GlyphInfo = "\uE946";
    public const string GlyphCopy = "\uE8C8";
    public const string GlyphEdit = "\uE70F";
    public const string GlyphAccess = "\uE8D7";

    public static Bitmap? Glyph(string glyph, Color color, int size = 16)
    {
        if (IconFamily == null)
            return null;
        var pixels = S(size);
        var bitmap = new Bitmap(pixels, pixels);
        using var graphics = Graphics.FromImage(bitmap);
        using var font = new Font(IconFamily, pixels * 0.72f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        graphics.DrawString(glyph, font, brush, new RectangleF(0, 0, pixels, pixels), format);
        return bitmap;
    }

    /// <summary>A round status dot, with a ring for "pending".</summary>
    public static Bitmap Dot(Color color, bool hollow = false)
    {
        var pixels = S(16);
        var bitmap = new Bitmap(pixels, pixels);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var diameter = S(10);
        var offset = (pixels - diameter) / 2f;
        var bounds = new RectangleF(offset, offset, diameter, diameter);
        if (hollow)
        {
            using var pen = new Pen(color, Math.Max(2f, S(2)));
            graphics.DrawEllipse(pen, bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2);
        }
        else
        {
            using var brush = new SolidBrush(color);
            graphics.FillEllipse(brush, bounds);
        }
        return bitmap;
    }

    public static Icon? AppIcon { get; } = LoadIcon(0);

    /// <summary>assets/redis-windows.ico, embedded in the exe; the size closest to <paramref name="pixels"/> (0: default).</summary>
    public static Icon? LoadIcon(int pixels)
    {
        try
        {
            using var stream = typeof(Theme).Assembly.GetManifestResourceStream("redis-windows.ico");
            if (stream == null)
                return null;
            return pixels > 0 ? new Icon(stream, pixels, pixels) : new Icon(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Light, flat toolbar colours.</summary>
    public sealed class FlatColors : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => Color.White;
        public override Color ToolStripGradientMiddle => Color.White;
        public override Color ToolStripGradientEnd => Color.White;
        public override Color ToolStripBorder => Border;
        public override Color ButtonSelectedHighlight => Color.FromArgb(232, 236, 241);
        public override Color ButtonSelectedGradientBegin => Color.FromArgb(232, 236, 241);
        public override Color ButtonSelectedGradientMiddle => Color.FromArgb(232, 236, 241);
        public override Color ButtonSelectedGradientEnd => Color.FromArgb(232, 236, 241);
        public override Color ButtonSelectedBorder => Color.FromArgb(205, 211, 219);
        public override Color ButtonPressedGradientBegin => Color.FromArgb(214, 220, 228);
        public override Color ButtonPressedGradientMiddle => Color.FromArgb(214, 220, 228);
        public override Color ButtonPressedGradientEnd => Color.FromArgb(214, 220, 228);
        public override Color ButtonPressedBorder => Color.FromArgb(190, 197, 207);
        public override Color MenuItemSelected => Color.FromArgb(232, 236, 241);
        public override Color MenuItemBorder => Color.FromArgb(205, 211, 219);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(232, 236, 241);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(232, 236, 241);
        public override Color MenuItemPressedGradientBegin => Color.White;
        public override Color MenuItemPressedGradientEnd => Color.White;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Color.White;
        public override Color ImageMarginGradientBegin => Color.White;
        public override Color ImageMarginGradientMiddle => Color.White;
        public override Color ImageMarginGradientEnd => Color.White;
        public override Color StatusStripGradientBegin => WindowBack;
        public override Color StatusStripGradientEnd => WindowBack;
    }

    public static ToolStripRenderer Renderer() => new ToolStripProfessionalRenderer(new FlatColors()) { RoundedEdges = false };
}
