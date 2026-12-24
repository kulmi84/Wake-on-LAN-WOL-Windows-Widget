using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Device symbols with a status badge, drawn directly at the final pixel size with anti-aliasing.
static class DeviceIcons
{
    // Material Design Icons by Pictogrammers (Apache License 2.0, see MDI-NOTICE.txt).
    // "nas" is drawn for this app in the same 24×24 grid.
    static readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal)
    {
        ["computer"] = "M21,16H3V4H21M21,2H3C1.89,2 1,2.89 1,4V16A2,2 0 0,0 3,18H10V20H8V22H16V20H14V18H21A2,2 0 0,0 23,16V4C23,2.89 22.1,2 21,2Z",
        ["laptop"] = "M4,6H20V16H4M20,18A2,2 0 0,0 22,16V6C22,4.89 21.1,4 20,4H4C2.89,4 2,4.89 2,6V16A2,2 0 0,0 4,18H0V20H24V18H20Z",
        ["server"] = "M4,1H20A1,1 0 0,1 21,2V6A1,1 0 0,1 20,7H4A1,1 0 0,1 3,6V2A1,1 0 0,1 4,1M4,9H20A1,1 0 0,1 21,10V14A1,1 0 0,1 20,15H4A1,1 0 0,1 3,14V10A1,1 0 0,1 4,9M4,17H20A1,1 0 0,1 21,18V22A1,1 0 0,1 20,23H4A1,1 0 0,1 3,22V18A1,1 0 0,1 4,17M9,5H10V3H9V5M9,13H10V11H9V13M9,21H10V19H9V21M5,3V5H7V3H5M5,11V13H7V11H5M5,19V21H7V19H5Z",
        ["nas"] = "M6,2H18A2,2 0 0,1 20,4V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V4A2,2 0 0,1 6,2M6,4V20H18V4H6M8,6H16V8.5H8V6M8,10.5H16V13H8V10.5M14.5,16A1.5,1.5 0 0,1 16,17.5A1.5,1.5 0 0,1 14.5,19A1.5,1.5 0 0,1 13,17.5A1.5,1.5 0 0,1 14.5,16Z",
        ["power"] = "M16.56,5.44L15.11,6.89C16.84,7.94 18,9.83 18,12A6,6 0 0,1 12,18A6,6 0 0,1 6,12C6,9.83 7.16,7.94 8.88,6.88L7.44,5.44C5.36,6.88 4,9.28 4,12A8,8 0 0,0 12,20A8,8 0 0,0 20,12C20,9.28 18.64,6.88 16.56,5.44M13,3H11V13H13"
    };

    internal static readonly string[] Kinds = ["computer", "laptop", "server", "nas"];

    internal static string KindName(string kind) => kind switch
    {
        "laptop" => UiText.Get("Laptop", "Laptop"),
        "server" => UiText.Get("Server", "Server"),
        "nas" => UiText.Get("NAS", "NAS"),
        _ => UiText.Get("Computer", "Computer")
    };

    internal static string GuessKind(string? name)
    {
        string text = (name ?? "").ToLowerInvariant();
        if (new[] { "nas", "synology", "diskstation", "qnap", "truenas", "unas" }.Any(text.Contains)) return "nas";
        if (new[] { "server", "srv", "proxmox", "pve", "esxi", "unraid", "nuc" }.Any(text.Contains)) return "server";
        if (new[] { "laptop", "notebook", "book", "surface", "thinkpad" }.Any(text.Contains)) return "laptop";
        return "computer";
    }

    internal sealed record Palette(Color Icon, Color Good, Color Warning, Color Offline, Color Accent);

    internal static readonly Palette Dark = new(Color.FromArgb(0xF3, 0xF3, 0xF3), Color.FromArgb(0x6C, 0xCB, 0x5F),
        Color.FromArgb(0xFC, 0xE1, 0x00), Color.FromArgb(0x9E, 0x9E, 0x9E), Color.FromArgb(0x60, 0xCD, 0xFF));

    internal static readonly Palette Light = new(Color.FromArgb(0x1B, 0x1B, 0x1B), Color.FromArgb(0x0F, 0x7B, 0x0F),
        Color.FromArgb(0x9D, 0x5D, 0x00), Color.FromArgb(0x70, 0x70, 0x70), Color.FromArgb(0x00, 0x5F, 0xB8));

    static GraphicsPath Shape(string name, RectangleF bounds)
    {
        var shape = new GraphicsPath(FillMode.Alternate);
        var geometry = System.Windows.Media.Geometry.Parse(Paths[name])
            .GetFlattenedPathGeometry(0.02, System.Windows.Media.ToleranceType.Absolute);
        float scale = bounds.Width / 24f;
        foreach (var figure in geometry.Figures)
        {
            var points = new[] { figure.StartPoint }.Concat(figure.Segments.SelectMany(segment => segment switch
            {
                System.Windows.Media.PolyLineSegment line => line.Points.AsEnumerable(),
                System.Windows.Media.LineSegment line => [line.Point],
                _ => []
            }));
            shape.AddPolygon(points.Select(point => new PointF(bounds.X + (float)point.X * scale,
                bounds.Y + (float)point.Y * scale)).ToArray());
        }
        return shape;
    }

    // Device symbol plus a round status badge in the lower right. The badge is cut out of the
    // symbol with a transparent gap, so it reads cleanly on any background colour.
    internal static void DrawDevice(Graphics g, string kind, RectangleF bounds, DeviceStatus status, Palette palette)
    {
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // The symbol is drawn slightly smaller and up-left, so the badge fits inside the image.
        var symbol = new RectangleF(bounds.X, bounds.Y, bounds.Width * 0.88f, bounds.Height * 0.88f);
        using (var shape = Shape(Paths.ContainsKey(kind) && kind != "power" ? kind : "computer", symbol))
        using (var brush = new SolidBrush(palette.Icon))
            g.FillPath(brush, shape);

        if (status != DeviceStatus.Unknown)
        {
            float size = bounds.Width * 0.44f;
            float gap = Math.Max(1f, bounds.Width * 0.07f);
            var badge = new RectangleF(bounds.Right - size, bounds.Bottom - size, size, size);
            var cutout = RectangleF.Inflate(badge, gap, gap);
            var mode = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var clear = new SolidBrush(Color.Transparent)) g.FillEllipse(clear, cutout);
            g.CompositingMode = mode;
            Color color = status switch
            {
                DeviceStatus.Online => palette.Good,
                DeviceStatus.Waking => palette.Warning,
                _ => palette.Offline
            };
            if (status == DeviceStatus.Offline)
            {
                float stroke = Math.Max(1f, size * 0.2f);
                using var pen = new Pen(color, stroke);
                g.DrawEllipse(pen, RectangleF.Inflate(badge, -stroke / 2, -stroke / 2));
            }
            else
            {
                using var fill = new SolidBrush(color);
                g.FillEllipse(fill, badge);
            }
        }
        g.SmoothingMode = smoothing;
    }

    internal static void DrawPower(Graphics g, RectangleF bounds, Color color)
    {
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var shape = Shape("power", bounds))
        using (var brush = new SolidBrush(color))
            g.FillPath(brush, shape);
        g.SmoothingMode = smoothing;
    }

    // Glyphs from Segoe Fluent Icons, as in the Hyper-V server list.
    internal const string GlyphPower = "\uE7E8";
    internal const string GlyphRefresh = "\uE72C";
    internal const string GlyphRestart = "\uE777";
    internal const string GlyphAdd = "\uE710";
    internal const string GlyphEdit = "\uE70F";
    internal const string GlyphDelete = "\uE74D";
    internal const string GlyphSearch = "\uE721";
    internal const string GlyphCopy = "\uE8C8";
    internal const string GlyphSave = "\uE74E";
    internal const string GlyphOpen = "\uE8E5";
    internal const string GlyphUp = "\uE74A";
    internal const string GlyphDown = "\uE74B";

    static string? symbolFont;

    internal static string SymbolFont => symbolFont ??= new System.Drawing.Text.InstalledFontCollection().Families
        .Any(family => family.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    internal static void DrawGlyph(Graphics g, string glyph, RectangleF bounds, Color color)
    {
        // Drawn as a path and centred on its visible shape: text layout centres the font's line
        // box instead, which leaves symbols visibly off-centre.
        using var family = new FontFamily(SymbolFont);
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddString(glyph, family, (int)FontStyle.Regular, bounds.Height * 0.875f, PointF.Empty, StringFormat.GenericTypographic);
        var ink = path.GetBounds();
        if (ink.Width <= 0 || ink.Height <= 0) return;
        using (var move = new System.Drawing.Drawing2D.Matrix())
        {
            move.Translate(bounds.X + (bounds.Width - ink.Width) / 2 - ink.X, bounds.Y + (bounds.Height - ink.Height) / 2 - ink.Y);
            path.Transform(move);
        }
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
        g.SmoothingMode = smoothing;
    }

    internal static Bitmap GlyphBitmap(string glyph, int pixels, Color color)
    {
        var bitmap = new Bitmap(pixels, pixels, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        DrawGlyph(g, glyph, new RectangleF(0, 0, pixels, pixels), color);
        return bitmap;
    }

    internal static Bitmap DeviceBitmap(string kind, DeviceStatus status, int pixels, Palette palette)
    {
        var bitmap = new Bitmap(pixels, pixels, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        DrawDevice(g, kind, new RectangleF(0, 0, pixels, pixels), status, palette);
        return bitmap;
    }

    internal static string GlyphUri(string glyph, int size, bool dark, bool accent = false) =>
        Render($"glyph|{glyph}|{size}|{dark}|{accent}", size, (g, bounds) =>
            DrawGlyph(g, glyph, bounds, accent ? (dark ? Dark : Light).Accent : (dark ? Dark : Light).Icon));

    static readonly Dictionary<string, string> Cache = [];
    static readonly object CacheGate = new();

    internal static string DeviceUri(string kind, DeviceStatus status, int size, bool dark) =>
        Render($"{kind}|{status}|{size}|{dark}", size,
            (g, bounds) => DrawDevice(g, kind, bounds, status, dark ? Dark : Light));

    internal static string PowerUri(int size, bool dark) =>
        Render($"power|{size}|{dark}", size, (g, bounds) => DrawPower(g, bounds, (dark ? Dark : Light).Accent));

    // Rendered at least twice the logical size, so the board can scale it down sharply at 100–200 %.
    static string Render(string key, int size, Action<Graphics, RectangleF> draw)
    {
        float scale = Math.Max(2f, GetDpiForSystem() / 96f);
        key += "|" + scale;
        lock (CacheGate)
        {
            if (Cache.TryGetValue(key, out string? cached)) return cached;
            int pixels = (int)Math.Ceiling(size * scale);
            using var bitmap = new Bitmap(pixels, pixels, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                draw(g, new RectangleF(0, 0, pixels, pixels));
            }
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            string uri = "data:image/png;base64," + Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
            Cache[key] = uri;
            return uri;
        }
    }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
}
