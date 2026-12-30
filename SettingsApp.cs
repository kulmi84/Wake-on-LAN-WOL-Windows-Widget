using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

static class SettingsApp
{
    internal static int Run()
    {
        using var mutex = new Mutex(true, @"Local\WakeOnLanWidget.Settings", out bool created);
        if (!created)
        {
            IntPtr existing = FindWindow(null, SettingsForm.WindowTitle);
            if (existing != IntPtr.Zero)
            {
                ShowWindow(existing, 9);
                SetForegroundWindow(existing);
            }
            return 0;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SettingsForm());
        return 0;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
}

// Windows 11 look of the Hyper-V server list: same colours (light or dark, following the
// Windows app mode), the Windows accent colour, Segoe UI Variable, rounded buttons with
// Segoe Fluent Icons glyphs and the list on a rounded card.
static class Theme
{
    internal static readonly bool Dark = ReadDarkMode();
    static readonly Color[]? Palette = ReadAccentPalette();

    internal static readonly Color Back = Dark ? C(0x20, 0x20, 0x20) : C(0xF3, 0xF3, 0xF3);
    internal static readonly Color Surface = Dark ? C(0x2B, 0x2B, 0x2B) : C(0xFB, 0xFB, 0xFB);
    internal static readonly Color Border = Dark ? C(0x3A, 0x3A, 0x3A) : C(0xE5, 0xE5, 0xE5);
    internal static readonly Color Control = Dark ? C(0x2D, 0x2D, 0x2D) : C(0xFF, 0xFF, 0xFF);
    internal static readonly Color ControlHover = Dark ? C(0x34, 0x34, 0x34) : C(0xF7, 0xF7, 0xF7);
    internal static readonly Color ControlPressed = Dark ? C(0x28, 0x28, 0x28) : C(0xF0, 0xF0, 0xF0);
    internal static readonly Color ControlBorder = Dark ? C(0x46, 0x46, 0x46) : C(0xE0, 0xE0, 0xE0);
    internal static readonly Color Selected = Dark ? C(0x39, 0x39, 0x39) : C(0xEA, 0xEA, 0xEA);
    internal static readonly Color Hover = Dark ? C(0x32, 0x32, 0x32) : C(0xF0, 0xF0, 0xF0);
    internal static readonly Color Text = Dark ? Color.White : C(0x1B, 0x1B, 0x1B);
    internal static readonly Color Subtle = Dark ? C(0xA8, 0xA8, 0xA8) : C(0x5F, 0x5F, 0x5F);
    internal static readonly Color Accent = Palette != null ? Palette[Dark ? 1 : 4] : Dark ? C(0x60, 0xCD, 0xFF) : C(0x00, 0x5F, 0xB8);
    internal static readonly Color OnAccent = Dark ? Color.Black : Color.White;
    internal static readonly Color MenuBack = Dark ? C(0x2C, 0x2C, 0x2C) : C(0xF9, 0xF9, 0xF9);
    internal static readonly Color Error = Dark ? C(0xFF, 0x99, 0xA4) : C(0xC4, 0x2B, 0x1C);
    internal static DeviceIcons.Palette Icons => Dark ? DeviceIcons.Dark : DeviceIcons.Light;

    static readonly string UiFamily = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    static readonly string TitleFamily = HasFont("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold";
    internal static Font UiFont => new(UiFamily, 9.75f);
    internal static Font TitleFont => new(TitleFamily, 13f);

    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    static bool HasFont(string name)
    {
        using var font = new Font(name, 10f);
        return string.Equals(font.Name, name, StringComparison.OrdinalIgnoreCase);
    }

    static bool ReadDarkMode()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int light || light == 0;
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException) { return true; }
    }

    // Accent colours from Windows (Settings > Personalisation > Colours), as in the Hyper-V list.
    static Color[]? ReadAccentPalette()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (key?.GetValue("AccentPalette") is not byte[] bytes || bytes.Length < 32) return null;
            return Enumerable.Range(0, 8).Select(i => C(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2])).ToArray();
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException) { return null; }
    }

    internal static Color Blend(Color a, Color b, double amountA) => Color.FromArgb(
        (int)(a.R * amountA + b.R * (1 - amountA)), (int)(a.G * amountA + b.G * (1 - amountA)), (int)(a.B * amountA + b.B * (1 - amountA)));

    internal static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static Button Button(Control owner, string text, string? glyph = null, bool primary = false) =>
        new FluentButton(text, glyph, primary) { Margin = new Padding(0, 0, owner.LogicalToDeviceUnits(8), 0) };

    internal static TextBox TextBox() => new()
    {
        BorderStyle = BorderStyle.FixedSingle, BackColor = Control, ForeColor = Text, Dock = DockStyle.Fill,
        Margin = new Padding(0, 3, 0, 3)
    };

    internal static Label Label(string text, bool subtle = false) => new()
    {
        Text = text, AutoSize = true, ForeColor = subtle ? Subtle : Text, Margin = new Padding(0, 6, 12, 0)
    };

    internal static ToolStripMenuItem MenuItem(Control owner, string text, string glyph, EventHandler click) =>
        new(text, DeviceIcons.GlyphBitmap(glyph, owner.LogicalToDeviceUnits(16), Text), click)
        {
            ForeColor = Text, ImageScaling = ToolStripItemImageScaling.None
        };

    internal static ContextMenuStrip Menu() => new()
    {
        Renderer = new DarkMenuRenderer(), BackColor = MenuBack, ForeColor = Text, ShowImageMargin = true,
        Font = UiFont
    };

    internal static void Apply(Form form)
    {
        form.BackColor = Back;
        form.ForeColor = Text;
        form.Font = UiFont;
        form.Icon = WindowIcon();
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.HandleCreated += (_, _) =>
        {
            int dark = Dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
            int round = 2;
            DwmSetWindowAttribute(form.Handle, 33, ref round, sizeof(int));
        };
    }

    // The plain power symbol of the widget, white on dark and dark grey on light title bars.
    static Icon? windowIcon;
    internal static Icon WindowIcon()
    {
        if (windowIcon != null) return windowIcon;
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            DeviceIcons.DrawPower(g, new RectangleF(2, 2, 28, 28), Text);
        }
        return windowIcon = Icon.FromHandle(bitmap.GetHicon());
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    sealed class DarkMenuRenderer() : ToolStripProfessionalRenderer(new DarkColors())
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : Subtle;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            if (e.Image == null) return;
            if (e.Item.Enabled) e.Graphics.DrawImage(e.Image, e.ImageRectangle);
            else ControlPaint.DrawImageDisabled(e.Graphics, e.Image, e.ImageRectangle.X, e.ImageRectangle.Y, Surface);
        }
    }

    sealed class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemBorder => Hover;
        public override Color MenuBorder => Dark ? C(0x4A, 0x4A, 0x4A) : C(0xE0, 0xE0, 0xE0);
        public override Color ToolStripDropDownBackground => MenuBack;
        public override Color ImageMarginGradientBegin => MenuBack;
        public override Color ImageMarginGradientMiddle => MenuBack;
        public override Color ImageMarginGradientEnd => MenuBack;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => MenuBack;
        public override Color MenuItemPressedGradientBegin => Selected;
        public override Color MenuItemPressedGradientEnd => Selected;
    }
}

// Shared drawing of a device row (settings list and network search).
static class DeviceRow
{
    internal static void Draw(Control owner, DrawItemEventArgs e, string kind, DeviceStatus status, string name,
        string detail, string? tag = null)
    {
        var g = e.Graphics;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        // Card background with a rounded highlight for the selected row, no separator lines.
        using (var background = new SolidBrush(Theme.Surface)) g.FillRectangle(background, e.Bounds);
        if (selected)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var highlight = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 3, e.Bounds.Height - 3);
            using (var shape = Theme.Round(highlight, owner.LogicalToDeviceUnits(4)))
            using (var fill = new SolidBrush(Theme.Selected))
                g.FillPath(fill, shape);
            // Accent bar on the left, like list selections in Windows 11.
            float bar = owner.LogicalToDeviceUnits(3), barHeight = e.Bounds.Height * 0.4f;
            using (var shape = Theme.Round(new RectangleF(e.Bounds.X + 2, e.Bounds.Y + (e.Bounds.Height - barHeight) / 2, bar, barHeight), bar / 2))
            using (var fill = new SolidBrush(Theme.Accent))
                g.FillPath(fill, shape);
            g.SmoothingMode = SmoothingMode.None;
        }

        int icon = owner.LogicalToDeviceUnits(28);
        int left = e.Bounds.Left + owner.LogicalToDeviceUnits(14);
        using (var symbol = DeviceIcons.DeviceBitmap(kind, status, icon, Theme.Icons))
            g.DrawImage(symbol, left, e.Bounds.Top + (e.Bounds.Height - icon) / 2);

        int textLeft = left + icon + owner.LogicalToDeviceUnits(14);
        int right = e.Bounds.Right - owner.LogicalToDeviceUnits(12);
        if (tag != null)
        {
            var tagSize = TextRenderer.MeasureText(tag, owner.Font);
            int tagLeft = right - tagSize.Width - owner.LogicalToDeviceUnits(12);
            var pill = new Rectangle(tagLeft, e.Bounds.Top + (e.Bounds.Height - tagSize.Height - owner.LogicalToDeviceUnits(6)) / 2,
                tagSize.Width + owner.LogicalToDeviceUnits(12), tagSize.Height + owner.LogicalToDeviceUnits(6));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Rounded(pill, owner.LogicalToDeviceUnits(4)))
            using (var fill = new SolidBrush(Theme.Dark ? Theme.ControlHover : Theme.Selected))
                g.FillPath(fill, path);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, tag, owner.Font, pill, Theme.Subtle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            right = tagLeft - owner.LogicalToDeviceUnits(8);
        }
        var nameBounds = new Rectangle(textLeft, e.Bounds.Top + owner.LogicalToDeviceUnits(7), right - textLeft, e.Bounds.Height / 2);
        Color back = selected ? Theme.Selected : Theme.Surface;
        using var bold = new Font(owner.Font, FontStyle.Bold);
        TextRenderer.DrawText(g, name, bold, nameBounds, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        var detailBounds = new Rectangle(textLeft, e.Bounds.Top + e.Bounds.Height / 2, right - textLeft,
            e.Bounds.Height / 2 - owner.LogicalToDeviceUnits(4));
        TextRenderer.DrawText(g, detail, owner.Font, detailBounds, Theme.Subtle,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Selects the row under the mouse before a context menu opens.
    internal static void SelectOnRightClick(ListBox list)
    {
        list.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            int index = list.IndexFromPoint(e.Location);
            if (index >= 0 && list.GetItemRectangle(index).Contains(e.Location)) list.SelectedIndex = index;
            else list.ClearSelected();
        };
    }
}

sealed class SettingsForm : Form
{
    internal const string WindowTitle = "Wake on LAN Widget";
    readonly List<Device> devices = DeviceStore.Load();
    DateTime loadedVersion = DeviceStore.LastChange();
    readonly Dictionary<string, DeviceStatus> states = [];
    readonly Dictionary<string, DateTime> wakingUntil = [];
    readonly ListBox list;
    readonly Label status;
    readonly System.Windows.Forms.Timer poll = new() { Interval = 10000 };
    bool polling;

    internal SettingsForm()
    {
        Text = WindowTitle;
        Theme.Apply(this);

        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(760, 480);
        MinimumSize = new Size(640, 380);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18, 14, 18, 12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = UiText.Get("Geräte", "Devices"), AutoSize = true, Font = Theme.TitleFont,
            Margin = new Padding(0, 0, 0, 2)
        };
        var hint = Theme.Label(UiText.Get(
            "Diese Rechner erscheinen im Wake-on-LAN-Widget im Windows-Widget-Board (Win + W). Rechtsklick für weitere Aktionen.",
            "These computers appear in the Wake on LAN widget on the Windows widget board (Win + W). Right-click for more actions."), subtle: true);
        hint.Margin = new Padding(0, 0, 0, 10);

        list = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text,
            DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, SelectionMode = SelectionMode.One
        };
        list.ItemHeight = LogicalToDeviceUnits(52);
        list.DrawItem += DrawDevice;
        list.DoubleClick += (_, _) => EditSelected();
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) _ = WakeSelectedAsync();
            else if (e.KeyCode == Keys.Delete) RemoveSelected();
            // Alt+Up / Alt+Down move the device; the widget shows the devices in this order.
            else if (e.Alt && e.KeyCode is Keys.Up or Keys.Down) { e.Handled = true; MoveSelected(e.KeyCode == Keys.Up ? -1 : 1); }
        };
        // Drag a device to another place in the list.
        list.AllowDrop = true;
        Point dragStart = Point.Empty;
        list.MouseDown += (_, e) => dragStart = e.Button == MouseButtons.Left ? e.Location : Point.Empty;
        list.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || dragStart == Point.Empty || SelectedDevice is not Device dragged) return;
            var area = SystemInformation.DragSize;
            if (Math.Abs(e.X - dragStart.X) < area.Width && Math.Abs(e.Y - dragStart.Y) < area.Height) return;
            dragStart = Point.Empty;
            list.DoDragDrop(dragged, DragDropEffects.Move);
        };
        list.DragOver += (_, e) => e.Effect = e.Data?.GetDataPresent(typeof(Device)) == true ? DragDropEffects.Move : DragDropEffects.None;
        list.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(typeof(Device)) is not Device dragged) return;
            int target = list.IndexFromPoint(list.PointToClient(new Point(e.X, e.Y)));
            if (target < 0) target = devices.Count - 1;
            MoveTo(dragged, target);
        };
        DeviceRow.SelectOnRightClick(list);
        list.ContextMenuStrip = BuildMenu();
        var frame = new Card { Dock = DockStyle.Fill, Padding = new Padding(LogicalToDeviceUnits(4)), Margin = new Padding(0) };
        frame.Controls.Add(list);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0)
        };
        var add = Theme.Button(this, UiText.Get("Hinzufügen", "Add"), DeviceIcons.GlyphAdd);
        var scan = Theme.Button(this, UiText.Get("Netzwerk durchsuchen", "Search network"), DeviceIcons.GlyphSearch);
        var edit = Theme.Button(this, UiText.Get("Bearbeiten", "Edit"), DeviceIcons.GlyphEdit);
        var remove = Theme.Button(this, UiText.Get("Entfernen", "Remove"), DeviceIcons.GlyphDelete);
        var wake = Theme.Button(this, UiText.Get("Jetzt starten", "Start now"), DeviceIcons.GlyphPower, primary: true);
        add.Click += (_, _) => AddDevice();
        scan.Click += (_, _) => SearchNetwork();
        edit.Click += (_, _) => EditSelected();
        remove.Click += (_, _) => RemoveSelected();
        wake.Click += async (_, _) => await WakeSelectedAsync();
        buttons.Controls.AddRange([add, scan, edit, remove, wake]);

        status = Theme.Label("", subtle: true);
        status.Margin = new Padding(0, 10, 0, 0);

        // Title on the left, backup and restore on the right.
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var backupButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var backup = Theme.Button(this, UiText.Get("Sichern …", "Back up …"), DeviceIcons.GlyphSave);
        var restore = Theme.Button(this, UiText.Get("Wiederherstellen …", "Restore …"), DeviceIcons.GlyphOpen);
        backup.Click += (_, _) => BackupDevices();
        restore.Click += (_, _) => RestoreDevices();
        backupButtons.Controls.AddRange([backup, restore]);
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(backupButtons, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(hint, 0, 1);
        layout.Controls.Add(frame, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        // Status on the left, version on the right.
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var version = Theme.Label(AppVersion.Display, subtle: true);
        version.Margin = new Padding(12, 10, 0, 0);
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(version, 1, 0);
        layout.Controls.Add(footer, 0, 4);
        Controls.Add(layout);

        ReloadList();
        poll.Tick += async (_, _) => await RefreshStatusAsync();
        Shown += async (_, _) =>
        {
            poll.Start();
            await RefreshStatusAsync();
        };
        FormClosed += (_, _) => poll.Stop();
        // The window may have been open for a while, for example when "Manage devices" in the widget
        // brings an existing window to the front: show what is saved now.
        Activated += (_, _) => ReloadIfChanged();
    }

    void ReloadIfChanged()
    {
        if (DeviceStore.LastChange() == loadedVersion || OwnedForms.Length != 0) return;
        devices.Clear();
        devices.AddRange(DeviceStore.Load());
        loadedVersion = DeviceStore.LastChange();
        ReloadList();
        _ = RefreshStatusAsync();
    }

    ContextMenuStrip BuildMenu()
    {
        var menu = Theme.Menu();
        var wake = Theme.MenuItem(this, UiText.Get("Jetzt starten", "Start now"), DeviceIcons.GlyphPower, async (_, _) => await WakeSelectedAsync());
        var edit = Theme.MenuItem(this, UiText.Get("Bearbeiten …", "Edit …"), DeviceIcons.GlyphEdit, (_, _) => EditSelected());
        var remove = Theme.MenuItem(this, UiText.Get("Entfernen", "Remove"), DeviceIcons.GlyphDelete, (_, _) => RemoveSelected());
        var add = Theme.MenuItem(this, UiText.Get("Gerät hinzufügen …", "Add device …"), DeviceIcons.GlyphAdd, (_, _) => AddDevice());
        var scan = Theme.MenuItem(this, UiText.Get("Netzwerk durchsuchen …", "Search network …"), DeviceIcons.GlyphSearch, (_, _) => SearchNetwork());
        var restart = Theme.MenuItem(this, UiText.Get("Neu starten", "Restart"), DeviceIcons.GlyphRestart, async (_, _) => await PowerSelectedAsync(true));
        var shutdown = Theme.MenuItem(this, UiText.Get("Herunterfahren", "Shut down"), DeviceIcons.GlyphPower, async (_, _) => await PowerSelectedAsync(false));
        var up = Theme.MenuItem(this, UiText.Get("Nach oben", "Move up"), DeviceIcons.GlyphUp, (_, _) => MoveSelected(-1));
        var down = Theme.MenuItem(this, UiText.Get("Nach unten", "Move down"), DeviceIcons.GlyphDown, (_, _) => MoveSelected(1));
        up.ShortcutKeyDisplayString = "Alt+↑";
        down.ShortcutKeyDisplayString = "Alt+↓";
        menu.Items.AddRange([wake, restart, shutdown, new ToolStripSeparator(), edit, remove, new ToolStripSeparator(), up, down,
            new ToolStripSeparator(), add, scan]);
        menu.Opening += (_, _) =>
        {
            bool hasDevice = SelectedDevice != null;
            bool online = hasDevice && states.GetValueOrDefault(SelectedDevice!.Id) == DeviceStatus.Online;
            edit.Enabled = remove.Enabled = hasDevice;
            up.Enabled = hasDevice && devices.IndexOf(SelectedDevice!) > 0;
            down.Enabled = hasDevice && devices.IndexOf(SelectedDevice!) < devices.Count - 1;
            wake.Enabled = hasDevice && !online;
            restart.Enabled = shutdown.Enabled = online && !string.IsNullOrWhiteSpace(SelectedDevice!.Host);
        };
        return menu;
    }

    Device? SelectedDevice => list.SelectedItem as Device;

    void ReloadList(Device? select = null)
    {
        var current = select ?? SelectedDevice;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var device in devices) list.Items.Add(device);
        list.EndUpdate();
        if (current != null && devices.Contains(current)) list.SelectedItem = current;
        else if (list.Items.Count > 0) list.SelectedIndex = 0;
        status.Text = devices.Count == 0
            ? UiText.Get("Noch keine Geräte – mit „Hinzufügen“ oder „Netzwerk durchsuchen“ anlegen.",
                "No devices yet – use “Add” or “Search network”.")
            : "";
    }

    void DrawDevice(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var device = (Device)list.Items[e.Index];
        var state = states.GetValueOrDefault(device.Id, DeviceStatus.Unknown);
        string detail = string.Join("  ·  ", new[] { DeviceIcons.KindName(device.Kind), device.Mac, device.Host,
            Reachability.Describe(state) }.Where(part => !string.IsNullOrWhiteSpace(part)));
        DeviceRow.Draw(this, e, device.Kind, state, device.Name, detail);
    }

    void AddDevice()
    {
        using var dialog = new DeviceDialog(null, isNew: true);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result != null) AddResult(dialog.Result);
    }

    void AddResult(Device device)
    {
        devices.Add(device);
        if (Save()) ReloadList(device);
        _ = RefreshStatusAsync();
    }

    void SearchNetwork()
    {
        using var scan = new NetworkScanForm(() => devices, AddResult);
        scan.ShowDialog(this);
    }

    void EditSelected()
    {
        if (SelectedDevice is not Device device) return;
        using var dialog = new DeviceDialog(device, isNew: false);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
        devices[devices.IndexOf(device)] = dialog.Result;
        states.Remove(device.Id);
        if (Save()) ReloadList(dialog.Result);
        _ = RefreshStatusAsync();
    }

    void MoveSelected(int step)
    {
        if (SelectedDevice is Device device) MoveTo(device, devices.IndexOf(device) + step);
    }

    // The order is saved, so the widget lists the devices the same way.
    void MoveTo(Device device, int target)
    {
        int from = devices.IndexOf(device);
        target = Math.Clamp(target, 0, devices.Count - 1);
        if (from < 0 || from == target) return;
        devices.RemoveAt(from);
        devices.Insert(target, device);
        if (Save()) ReloadList(device);
    }

    void RemoveSelected()
    {
        if (SelectedDevice is not Device device) return;
        if (MessageBox.Show(this, UiText.Get($"„{device.Name}“ entfernen?", $"Remove “{device.Name}”?"), WindowTitle,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        devices.Remove(device);
        if (Save()) ReloadList();
    }

    async Task PowerSelectedAsync(bool restart)
    {
        if (SelectedDevice is not Device device) return;
        string question = restart
            ? UiText.Get($"„{device.Name}“ jetzt neu starten? Nicht gespeicherte Arbeit dort geht verloren.",
                $"Restart “{device.Name}” now? Unsaved work on it is lost.")
            : UiText.Get($"„{device.Name}“ jetzt herunterfahren? Nicht gespeicherte Arbeit dort geht verloren.",
                $"Shut down “{device.Name}” now? Unsaved work on it is lost.");
        if (MessageBox.Show(this, question, WindowTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        status.Text = restart ? UiText.Get($"{device.Name} wird neu gestartet …", $"Restarting {device.Name} …")
            : UiText.Get($"{device.Name} wird heruntergefahren …", $"Shutting down {device.Name} …");
        string? failure = await RemotePower.RunAsync(device, restart);
        status.Text = failure ?? (restart
            ? UiText.Get($"Neustart an {device.Name} gesendet ({DateTime.Now:HH:mm:ss}).", $"Restart sent to {device.Name} ({DateTime.Now:HH:mm:ss}).")
            : UiText.Get($"Herunterfahren an {device.Name} gesendet ({DateTime.Now:HH:mm:ss}).", $"Shutdown sent to {device.Name} ({DateTime.Now:HH:mm:ss})."));
    }

    async Task WakeSelectedAsync()
    {
        if (SelectedDevice is not Device device)
        {
            status.Text = UiText.Get("Bitte zuerst ein Gerät auswählen.", "Select a device first.");
            return;
        }
        try
        {
            await WakeOnLan.SendAsync(device);
            wakingUntil[device.Id] = DateTime.UtcNow + Reachability.WakeWindow;
            states[device.Id] = DeviceStatus.Waking;
            list.Invalidate();
            status.Text = UiText.Get($"Magic Packet an {device.Name} gesendet ({DateTime.Now:HH:mm:ss}).",
                $"Magic packet sent to {device.Name} ({DateTime.Now:HH:mm:ss}).");
        }
        catch (Exception error) when (error is SocketException or FormatException)
        {
            status.Text = UiText.Get($"Senden fehlgeschlagen: {error.Message}", $"Sending failed: {error.Message}");
        }
    }

    // Writes every device (name, host, all MAC addresses, broadcast, port, type) to a file the user picks.
    void BackupDevices()
    {
        using var dialog = new SaveFileDialog
        {
            Title = UiText.Get("Geräte sichern", "Back up devices"),
            Filter = UiText.Get("Wake-on-LAN-Sicherung (*.json)|*.json", "Wake on LAN backup (*.json)|*.json"),
            FileName = $"Wake on LAN Geräte {DateTime.Now:yyyy-MM-dd}.json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            DeviceBackup.Write(dialog.FileName, devices);
            status.Text = UiText.Get($"{devices.Count} Geräte gesichert: {dialog.FileName}", $"{devices.Count} devices backed up: {dialog.FileName}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, UiText.Get("Sichern fehlgeschlagen: ", "Backup failed: ") + error.Message,
                WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void RestoreDevices()
    {
        using var dialog = new OpenFileDialog
        {
            Title = UiText.Get("Geräte wiederherstellen", "Restore devices"),
            Filter = UiText.Get("Wake-on-LAN-Sicherung (*.json)|*.json|Alle Dateien (*.*)|*.*", "Wake on LAN backup (*.json)|*.json|All files (*.*)|*.*")
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        List<Device> restored;
        try { restored = DeviceBackup.Read(dialog.FileName); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException)
        {
            MessageBox.Show(this, UiText.Get("Die Datei ist keine gültige Sicherung: ", "The file is not a valid backup: ") + error.Message,
                WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var answer = devices.Count == 0 ? DialogResult.Yes : MessageBox.Show(this, UiText.Get(
                $"Die Sicherung enthält {restored.Count} Geräte.\n\nJa: Liste ersetzen (die jetzigen {devices.Count} Geräte werden entfernt).\nNein: Nur fehlende Geräte ergänzen.",
                $"The backup holds {restored.Count} devices.\n\nYes: replace the list (the current {devices.Count} devices are removed).\nNo: only add missing devices."),
            WindowTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer == DialogResult.Cancel) return;
        int added = 0;
        if (answer == DialogResult.Yes)
        {
            devices.Clear();
            devices.AddRange(restored);
            added = restored.Count;
        }
        else
        {
            foreach (var device in restored)
            {
                bool known = devices.Any(existing => existing.Id == device.Id
                    || WakeOnLan.Macs(existing.Mac).Intersect(WakeOnLan.Macs(device.Mac)).Any());
                if (known) continue;
                devices.Add(device);
                added++;
            }
        }
        if (!Save()) return;
        ReloadList();
        _ = RefreshStatusAsync();
        status.Text = UiText.Get($"{added} Geräte wiederhergestellt.", $"{added} devices restored.");
    }

    bool Save()
    {
        try
        {
            DeviceStore.Save(devices);
            loadedVersion = DeviceStore.LastChange();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, UiText.Get("Speichern fehlgeschlagen: ", "Saving failed: ") + error.Message,
                WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    async Task RefreshStatusAsync()
    {
        if (polling) return;
        polling = true;
        try
        {
            var snapshot = devices.ToArray();
            var results = await Task.WhenAll(snapshot.Select(device => Reachability.StatusAsync(device,
                wakingUntil.TryGetValue(device.Id, out var until) ? until : null)));
            for (int i = 0; i < snapshot.Length; i++)
            {
                states[snapshot[i].Id] = results[i];
                if (results[i] == DeviceStatus.Online) wakingUntil.Remove(snapshot[i].Id);
            }
            if (!IsDisposed) list.Invalidate();
        }
        finally { polling = false; }
    }
}

sealed class DeviceDialog : Form
{
    internal Device? Result { get; private set; }
    readonly TextBox name = Theme.TextBox();
    readonly ComboBox kind = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, BackColor = Theme.Control,
        ForeColor = Theme.Text, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 3)
    };
    readonly TextBox mac = Theme.TextBox();
    readonly TextBox host = Theme.TextBox();
    readonly TextBox broadcast = Theme.TextBox();
    readonly TextBox port = Theme.TextBox();
    readonly Label error;
    readonly string id;

    // isNew with a device: a new entry pre-filled, for example from the network search.
    internal DeviceDialog(Device? device, bool isNew)
    {
        id = device?.Id ?? new Device().Id;
        Text = isNew ? UiText.Get("Gerät hinzufügen", "Add device") : UiText.Get("Gerät bearbeiten", "Edit device");
        Theme.Apply(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        name.Text = device?.Name ?? "";
        mac.Text = device?.Mac ?? "";
        host.Text = device?.Host ?? "";
        broadcast.Text = device?.Broadcast ?? "255.255.255.255";
        port.Text = (device?.Port ?? 9).ToString();
        // Dark drop-down arrow and list, as in the Windows 11 file dialogs.
        kind.HandleCreated += (_, _) => SetWindowTheme(kind.Handle, Theme.Dark ? "DarkMode_CFD" : "Explorer", null);
        foreach (string k in DeviceIcons.Kinds) kind.Items.Add(DeviceIcons.KindName(k));
        kind.SelectedIndex = Math.Max(0, Array.IndexOf(DeviceIcons.Kinds, device?.Kind ?? "computer"));

        var grid = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3,
            Padding = new Padding(LogicalToDeviceUnits(20), LogicalToDeviceUnits(18), LogicalToDeviceUnits(20), LogicalToDeviceUnits(18)),
            Location = Point.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(240)));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lookup = Theme.Button(this, UiText.Get("MAC ermitteln", "Find MAC"), DeviceIcons.GlyphSearch);
        lookup.Margin = new Padding(8, 0, 0, 0);
        lookup.Click += async (_, _) => await LookupMacAsync(lookup);

        AddRow(grid, 0, UiText.Get("Name", "Name"), name);
        AddRow(grid, 1, UiText.Get("Typ", "Type"), kind);
        AddRow(grid, 2, UiText.Get("Host / IP", "Host / IP"), host, lookup);
        AddRow(grid, 3, UiText.Get("MAC-Adresse", "MAC address"), mac);
        AddRow(grid, 4, UiText.Get("Broadcast-Adresse", "Broadcast address"), broadcast);
        AddRow(grid, 5, UiText.Get("UDP-Port", "UDP port"), port);

        var note = Theme.Label(UiText.Get(
            "Host / IP ist optional und dient der Online-Anzeige. Ist der Rechner an,\nfüllt „MAC ermitteln“ die MAC-Adresse aus.",
            "Host / IP is optional and used for the online status. While the computer is on,\n“Find MAC” fills in the MAC address."), subtle: true);
        note.Margin = new Padding(0, 12, 0, 0);
        grid.Controls.Add(note, 0, 6);
        grid.SetColumnSpan(note, 3);

        error = Theme.Label("");
        error.ForeColor = Theme.Error;
        error.Margin = new Padding(0, 8, 0, 0);
        grid.Controls.Add(error, 0, 7);
        grid.SetColumnSpan(error, 3);

        // Save and Cancel right-aligned with a gap, inside the dialog padding.
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right,
            Margin = new Padding(0, LogicalToDeviceUnits(16), 0, 0), Padding = Padding.Empty
        };
        var cancel = Theme.Button(this, UiText.Get("Abbrechen", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Margin = new Padding(0);
        cancel.MinimumSize = new Size(LogicalToDeviceUnits(104), cancel.MinimumSize.Height);
        var save = Theme.Button(this, UiText.Get("Speichern", "Save"), primary: true);
        save.Margin = new Padding(0, 0, LogicalToDeviceUnits(8), 0);
        save.MinimumSize = new Size(LogicalToDeviceUnits(104), save.MinimumSize.Height);
        save.Click += (_, _) => Accept();
        buttons.Controls.AddRange([save, cancel]);
        grid.Controls.Add(buttons, 0, 8);
        grid.SetColumnSpan(buttons, 3);

        // The window is sized from the finished layout, so nothing is cut off at the edges.
        Controls.Add(grid);
        Load += (_, _) => ClientSize = grid.GetPreferredSize(Size.Empty);
        AcceptButton = save;
        CancelButton = cancel;
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window, string appName, string? idList);

    static void AddRow(TableLayoutPanel grid, int row, string caption, Control input, Control? extra = null)
    {
        var label = Theme.Label(caption);
        label.Anchor = AnchorStyles.Left;
        label.Margin = new Padding(0, 0, 16, 0);
        grid.Controls.Add(label, 0, row);
        if (input is TextBox box) input = new FluentField(box) { Dock = DockStyle.Fill };
        input.Margin = new Padding(0, 4, 0, 4);
        if (input is ComboBox) input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        grid.Controls.Add(input, 1, row);
        if (extra != null) grid.Controls.Add(extra, 2, row);
    }

    async Task LookupMacAsync(Button button)
    {
        if (string.IsNullOrWhiteSpace(host.Text))
        {
            error.Text = UiText.Get("Zuerst Host oder IP eintragen.", "Enter a host or IP first.");
            return;
        }
        button.Enabled = false;
        error.Text = "";
        try
        {
            // All network cards reachable under this name (and those the Hyper-V list knows), kept with
            // addresses already typed in, so a computer with several cards is woken as one device.
            var found = await WakeOnLan.LookupMacsAsync(host.Text);
            var known = HyperVList.Load().FirstOrDefault(entry => string.Equals(entry.Name, host.Text.Trim(), StringComparison.OrdinalIgnoreCase)).Macs ?? [];
            var all = WakeOnLan.Macs(mac.Text).Concat(found).Concat(known).Distinct().ToList();
            if (found.Count + known.Count != 0) mac.Text = string.Join(", ", all);
            else error.Text = UiText.Get("Keine MAC gefunden – ist der Rechner an und im selben Netz?",
                "No MAC found – is the computer on and in the same network?");
        }
        finally { button.Enabled = true; }
    }

    void Accept()
    {
        string message = "";
        if (string.IsNullOrWhiteSpace(name.Text)) message = UiText.Get("Bitte einen Namen eingeben.", "Enter a name.");
        else if (!WakeOnLan.TryNormalizeMacList(mac.Text, out _))
            message = UiText.Get("Die MAC-Adresse hat nicht das Format AA:BB:CC:DD:EE:FF (mehrere durch Komma trennen).", "The MAC address is not in the form AA:BB:CC:DD:EE:FF (separate several with commas).");
        else if (!IPAddress.TryParse(broadcast.Text.Trim(), out var address) || address.AddressFamily != AddressFamily.InterNetwork)
            message = UiText.Get("Die Broadcast-Adresse muss eine IPv4-Adresse sein.", "The broadcast address must be an IPv4 address.");
        else if (!int.TryParse(port.Text.Trim(), out int number) || number is < 1 or > 65535)
            message = UiText.Get("Der Port muss zwischen 1 und 65535 liegen.", "The port must be between 1 and 65535.");
        if (message.Length != 0)
        {
            error.Text = message;
            return;
        }
        WakeOnLan.TryNormalizeMacList(mac.Text, out string normalized);
        Result = new Device
        {
            Id = id, Name = name.Text.Trim(), Mac = normalized, Host = host.Text.Trim(),
            Broadcast = broadcast.Text.Trim(), Port = int.Parse(port.Text.Trim()),
            Kind = DeviceIcons.Kinds[Math.Max(0, kind.SelectedIndex)]
        };
        DialogResult = DialogResult.OK;
    }
}

// Windows 11 button as in the Hyper-V server list: rounded, standard (neutral with a fine border)
// or accent (filled with the Windows accent colour), glyph and text centred, hover and pressed states.
sealed class FluentButton : Button
{
    readonly string? glyph;
    readonly bool accent;
    bool hover, pressed;

    internal FluentButton(string text, string? glyph, bool accent)
    {
        this.glyph = glyph;
        this.accent = accent;
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        AutoSize = true;
        FlatStyle = FlatStyle.Flat;
        Font = Theme.UiFont;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        int symbol = glyph != null ? LogicalToDeviceUnits(16) + (Text.Length != 0 ? LogicalToDeviceUnits(8) : 0) : 0;
        // MinimumSize counts too, otherwise a layout places the next button over this one.
        return new Size(Math.Max(MinimumSize.Width, text + symbol + LogicalToDeviceUnits(24)),
            Math.Max(MinimumSize.Height, LogicalToDeviceUnits(32)));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color parent = Parent?.BackColor ?? Theme.Back;
        g.Clear(parent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill, border, fore = Theme.Text;
        if (accent && Enabled)
        {
            fill = pressed ? Theme.Blend(Theme.Accent, Theme.Back, 0.8) : hover ? Theme.Blend(Theme.Accent, Theme.Back, 0.9) : Theme.Accent;
            border = fill;
            fore = Theme.OnAccent;
        }
        else
        {
            fill = pressed ? Theme.ControlPressed : hover && Enabled ? Theme.ControlHover : Theme.Control;
            border = Theme.ControlBorder;
        }
        if (!Enabled) fore = Theme.Subtle;
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var shape = Theme.Round(bounds, LogicalToDeviceUnits(4)))
        {
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
            if (border != fill) using (var pen = new Pen(border)) g.DrawPath(pen, shape);
        }
        if (Focused && ShowFocusCues)
            using (var shape = Theme.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), LogicalToDeviceUnits(4)))
            using (var pen = new Pen(Theme.Text, 1.5f))
                g.DrawPath(pen, shape);

        int symbol = glyph != null ? LogicalToDeviceUnits(16) : 0;
        int gap = glyph != null && Text.Length != 0 ? LogicalToDeviceUnits(8) : 0;
        int text = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        int x = (Width - symbol - gap - text) / 2;
        if (glyph != null)
            DeviceIcons.DrawGlyph(g, glyph, new RectangleF(x, (Height - symbol) / 2f, symbol, symbol), fore);
        g.SmoothingMode = SmoothingMode.None;
        if (Text.Length != 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + symbol + gap, 0, text + 2, Height), fore, fill,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

// Rounded card behind the device lists, as in the Hyper-V server list.
sealed class Card : Panel
{
    internal Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), LogicalToDeviceUnits(8));
        using (var brush = new SolidBrush(Theme.Surface)) g.FillPath(brush, shape);
        using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, shape);
    }
}

// Text field in the Windows 11 style of the Hyper-V server list: 32 px high, rounded 4 px, inner padding,
// accent line at the bottom while it has the focus.
sealed class FluentField : Panel
{
    internal readonly TextBox Box;
    bool hover;

    internal FluentField(TextBox box)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw, true);
        Box = box;
        box.BorderStyle = BorderStyle.None;
        box.Dock = DockStyle.None;
        box.Margin = Padding.Empty;
        box.BackColor = Theme.Control;
        Controls.Add(box);
        Cursor = Cursors.IBeam;
        Margin = Padding.Empty;
        Click += (_, _) => box.Focus();
        box.GotFocus += (_, _) => Invalidate();
        box.LostFocus += (_, _) => Invalidate();
        foreach (Control c in new Control[] { this, box })
        {
            c.MouseEnter += (_, _) => { hover = true; Invalidate(); };
            c.MouseLeave += (_, _) => { hover = ClientRectangle.Contains(PointToClient(MousePosition)); Invalidate(); };
        }
    }

    public override Size GetPreferredSize(Size proposed) =>
        new(Math.Max(LogicalToDeviceUnits(120), proposed.Width), LogicalToDeviceUnits(32));

    // A docked panel keeps its own height in a table row (default 100 px), so it is set to 32 px here.
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        Height = LogicalToDeviceUnits(32);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Height = LogicalToDeviceUnits(32);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = LogicalToDeviceUnits(10);
        Box.SetBounds(pad, (Height - Box.Height) / 2, Math.Max(0, Width - 2 * pad), Box.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool focused = Box.Focused;
        var fill = hover && !focused ? Theme.ControlHover : Theme.Control;
        Box.BackColor = fill;
        using var shape = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), LogicalToDeviceUnits(4));
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
        using (var pen = new Pen(Theme.ControlBorder)) g.DrawPath(pen, shape);
        // Bottom line: thin and subtle at rest, 2 px accent while typing.
        int line = focused ? LogicalToDeviceUnits(2) : 1;
        var state = g.Save();
        g.SetClip(shape);
        using (var brush = new SolidBrush(focused ? Theme.Accent : Theme.Subtle))
            g.FillRectangle(brush, 0, Height - line, Width, line);
        g.Restore(state);
    }
}
