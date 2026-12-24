using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// WakeOnLanWidget.exe --render-preview <folder>: draws the widget picker screenshots
// (PickerPreview-Dark.png, PickerPreview-Light.png) with the same symbols the widget uses.
static class PreviewImage
{
    sealed record Look(Color Card, Color Border, Color Tile, Color Text, Color Subtle, Color Good, Color Warning,
        Color AccentFill, Color AccentText, Color ButtonFill, Color ButtonBorder, DeviceIcons.Palette Icons);

    static readonly Look DarkLook = new(
        Color.FromArgb(0x2C, 0x2C, 0x2C), Color.FromArgb(0x3A, 0x3A, 0x3A), Color.FromArgb(0x38, 0x38, 0x38),
        Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0xC5, 0xC5, 0xC5), Color.FromArgb(0x6C, 0xCB, 0x5F),
        Color.FromArgb(0xFC, 0xE1, 0x00), Color.FromArgb(0x60, 0xCD, 0xFF), Color.FromArgb(0x00, 0x00, 0x00),
        Color.FromArgb(0x45, 0x45, 0x45), Color.FromArgb(0x52, 0x52, 0x52), DeviceIcons.Dark);

    static readonly Look LightLook = new(
        Color.FromArgb(0xFB, 0xFB, 0xFB), Color.FromArgb(0xE5, 0xE5, 0xE5), Color.FromArgb(0xF0, 0xF0, 0xF0),
        Color.FromArgb(0x1B, 0x1B, 0x1B), Color.FromArgb(0x5E, 0x5E, 0x5E), Color.FromArgb(0x0F, 0x7B, 0x0F),
        Color.FromArgb(0x9D, 0x5D, 0x00), Color.FromArgb(0x00, 0x5F, 0xB8), Color.FromArgb(0xFF, 0xFF, 0xFF),
        Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0xD9, 0xD9, 0xD9), DeviceIcons.Light);

    internal static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        Render(DarkLook, Path.Combine(folder, "PickerPreview-Dark.png"));
        Render(LightLook, Path.Combine(folder, "PickerPreview-Light.png"));
        // Plain power symbol for the widget board title bar, like the line icons of other widgets:
        // white on the dark board, dark grey on the light board, grey for the provider list.
        RenderSymbol(Color.FromArgb(0xFF, 0xFF, 0xFF), Path.Combine(folder, "WidgetIcon-Dark.png"));
        RenderSymbol(Color.FromArgb(0x1B, 0x1B, 0x1B), Path.Combine(folder, "WidgetIcon-Light.png"));
        RenderSymbol(Color.FromArgb(0x80, 0x80, 0x80), Path.Combine(folder, "ProviderIcon.png"));
        if (Environment.GetEnvironmentVariable("WOL_MOCKUP") is string mockup)
        {
            Render(DarkLook, Path.Combine(mockup, "Mockup-Power-Dark.png"), power: true);
            Render(LightLook, Path.Combine(mockup, "Mockup-Power-Light.png"), power: true);
        }
        return 0;
    }

    static void RenderSymbol(Color color, string path)
    {
        using var bitmap = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            DeviceIcons.DrawPower(g, new RectangleF(0, 0, 64, 64), color);
        }
        bitmap.Save(path, ImageFormat.Png);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static FontFamily Family(string preferred)
    {
        using var installed = new InstalledFontCollection();
        return installed.Families.FirstOrDefault(f => f.Name == preferred)
            ?? installed.Families.First(f => f.Name == "Segoe UI");
    }

    static void Render(Look look, string path, bool power = false)
    {
        const float s = 2f; // the picker shows 300 × 304, drawn at twice the size
        using var bitmap = new Bitmap(600, 608, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var display = Family("Segoe UI Variable Display");
        var text = Family("Segoe UI Variable Text");
        using var nameFont = new Font(text, 14 * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var smallFont = new Font(text, 12 * s, FontStyle.Regular, GraphicsUnit.Pixel);
        using var buttonFont = new Font(text, 13 * s, FontStyle.Regular, GraphicsUnit.Pixel);
        var symbols = Family("Segoe Fluent Icons");
        if (symbols.Name != "Segoe Fluent Icons") symbols = Family("Segoe MDL2 Assets");
        using var iconFont = new Font(symbols, 14 * s, FontStyle.Regular, GraphicsUnit.Pixel);

        var card = new RectangleF(0.5f, 0.5f, bitmap.Width - 1, bitmap.Height - 1);
        using (var shape = Rounded(card, 8 * s))
        using (var fill = new SolidBrush(look.Card))
        using (var border = new Pen(look.Border, 1))
        {
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
        }

        float pad = 16 * s;
        // Title bar as the widget board draws it (app symbol, name, "…" menu); the card itself
        // only adds the online count below it.
        DeviceIcons.DrawPower(g, new RectangleF(pad - 1 * s, 13 * s, 18 * s, 18 * s), look.Text);
        using (var boardTitle = new Font(text, 14 * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(look.Text))
        {
            g.DrawString("Wake on LAN", boardTitle, brush, pad + 24 * s, 12 * s);
            var right = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString("•••", boardTitle, brush, new RectangleF(pad, 10 * s, bitmap.Width - 2 * pad, 20 * s), right);
        }
        using (var brush = new SolidBrush(look.Subtle))
            g.DrawString(power ? UiText.Get("2 von 3 online", "2 of 3 online") : UiText.Get("1 von 3 online", "1 of 3 online"), smallFont, brush, pad, 40 * s);

        var rows = new (string Name, string Kind, DeviceStatus Status, string Detail, string? Button)[]
        {
            (UiText.Get("Büro-PC", "Office PC"), "computer", DeviceStatus.Online, "Online", null),
            ("NAS", "nas", DeviceStatus.Offline, "Offline", UiText.Get("Starten", "Start")),
            ("Gaming-PC", "computer", DeviceStatus.Waking, UiText.Get("Wird gestartet …", "Starting …"), UiText.Get("Erneut", "Retry"))
        };
        if (power)
            rows = [(UiText.Get("Büro-PC", "Office PC"), "computer", DeviceStatus.Online, "Online", null),
                ("Server", "server", DeviceStatus.Online, "Online", null),
                ("NAS", "nas", DeviceStatus.Offline, "Offline", UiText.Get("Starten", "Start"))];
        float y = 66 * s;
        float tileHeight = 66 * s;
        foreach (var row in rows)
        {
            var tile = new RectangleF(pad, y, bitmap.Width - 2 * pad, tileHeight);
            using (var shape = Rounded(tile, 6 * s))
            using (var fill = new SolidBrush(look.Tile))
                g.FillPath(fill, shape);

            // Like in the widget, the symbol is its own transparent image, so the badge cut-out stays clear.
            using (var icon = new Bitmap((int)(32 * s), (int)(32 * s), PixelFormat.Format32bppArgb))
            {
                using (var ig = Graphics.FromImage(icon))
                {
                    ig.Clear(Color.Transparent);
                    DeviceIcons.DrawDevice(ig, row.Kind, new RectangleF(0, 0, icon.Width, icon.Height), row.Status, look.Icons);
                }
                g.DrawImage(icon, tile.X + 14 * s, tile.Y + (tileHeight - icon.Height) / 2);
            }

            float textLeft = tile.X + 60 * s;
            using (var brush = new SolidBrush(look.Text))
                g.DrawString(row.Name, nameFont, brush, textLeft, tile.Y + 13 * s);
            Color statusColor = row.Status switch
            {
                DeviceStatus.Online => look.Good,
                DeviceStatus.Waking => look.Warning,
                _ => look.Subtle
            };
            using (var brush = new SolidBrush(statusColor))
                g.DrawString(row.Detail, smallFont, brush, textLeft + 1 * s, tile.Y + 35 * s);

            // Frameless symbols as in the widget: power to start, refresh to retry,
            // restart and power for online devices when the switch is on.
            var glyphs = new List<string>();
            if (row.Button != null)
            {
                // Slim text button: accent symbol and text, no frame.
                string glyph = row.Status == DeviceStatus.Waking ? DeviceIcons.GlyphRefresh : DeviceIcons.GlyphPower;
                using var accent = new SolidBrush(look.Icons.Accent);
                using var label = new Font(buttonFont.FontFamily, 13 * s, FontStyle.Bold, GraphicsUnit.Pixel);
                SizeF size = g.MeasureString(row.Button, label, PointF.Empty, StringFormat.GenericTypographic);
                float glyphSize = 16 * s, between = 8 * s;
                float left = tile.Right - 18 * s - size.Width - between - glyphSize;
                DeviceIcons.DrawGlyph(g, glyph, new RectangleF(left, tile.Y + (tileHeight - glyphSize) / 2, glyphSize, glyphSize), look.Icons.Accent);
                var middle = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center };
                g.DrawString(row.Button, label, accent, new RectangleF(left + glyphSize + between, tile.Y, size.Width + 4 * s, tileHeight), middle);
            }
            else if (power && row.Status == DeviceStatus.Online) glyphs.AddRange([DeviceIcons.GlyphRestart, DeviceIcons.GlyphPower]);
            float symbol = 20 * s, gapBetween = 16 * s;
            for (int i = 0; i < glyphs.Count; i++)
            {
                float x = tile.Right - 18 * s - symbol - (glyphs.Count - 1 - i) * (symbol + gapBetween);
                DeviceIcons.DrawGlyph(g, glyphs[i], new RectangleF(x, tile.Y + (tileHeight - symbol) / 2, symbol, symbol), look.Text);
            }
            y += tileHeight + 8 * s;
        }
        bitmap.Save(path, ImageFormat.Png);
    }
}
