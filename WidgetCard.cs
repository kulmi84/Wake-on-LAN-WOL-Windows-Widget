using System.Text.Json;

// Builds the Adaptive Card shown in the Windows widget board. All user text goes through Bind,
// so names that contain "${" can never be read as template expressions. Symbols are rendered
// twice, for the dark and the light board, and the host shows the one matching its theme.
sealed class WidgetCard(bool compact)
{
    const string DarkTheme = "${$host.hostTheme == 'dark'}";
    const string LightTheme = "${$host.hostTheme != 'dark'}";
    readonly List<object> body = [];
    readonly Dictionary<string, string> data = [];
    object? settings;

    internal string Template => JsonSerializer.Serialize(new
    {
        type = "AdaptiveCard",
        version = "1.5",
        body = settings == null ? body : new List<object>
        {
            new Dictionary<string, object>
            {
                ["type"] = "Container", ["items"] = body, ["$when"] = "${!$host.isSettingsPayload}"
            },
            settings
        }
    });

    internal string Data => JsonSerializer.Serialize(data);

    // "1 of 3 online". Symbol and name are already shown by the widget board in its own title bar.
    internal void Header(int online, int total)
    {
        if (total == 0) return;
        body.Add(new
        {
            type = "TextBlock", text = Bind(UiText.Get($"{online} von {total} online", $"{online} of {total} online")),
            size = "Small", isSubtle = true, wrap = false, spacing = "None"
        });
    }

    internal void Message(string text) => body.Add(new
    {
        type = "TextBlock", text = Bind(text), wrap = true, size = "Small", isSubtle = true
    });

    internal void Button(string title, string verb) => body.Add(new
    {
        type = "ActionSet", actions = new[] { Execute(title, verb, null) }
    });

    // One device as a tile: symbol with status badge, name, status and a standard button with icon.
    internal void AddDevice(Device device, DeviceStatus status, bool power = false, bool label = true, bool? confirm = null)
    {
        int iconSize = compact ? 24 : 32;
        var text = new List<object>
        {
            new { type = "TextBlock", text = Bind(device.Name), weight = "Bolder", size = compact ? "Small" : "Default",
                wrap = true, maxLines = 1 }
        };
        if (!compact && confirm == null)
        {
            string color = status switch
            {
                DeviceStatus.Online => "Good",
                DeviceStatus.Waking => "Warning",
                _ => "Default"
            };
            text.Add(new { type = "TextBlock", text = Bind(Reachability.Describe(status)), size = "Small", color,
                isSubtle = status is DeviceStatus.Offline or DeviceStatus.Unknown, spacing = "None", wrap = true, maxLines = 1 });
        }

        var columns = new List<object>
        {
            new { type = "Column", width = "auto", verticalContentAlignment = "Center",
                items = ThemedImages(dark => DeviceIcons.DeviceUri(device.Kind, status, iconSize, dark), iconSize) },
            new { type = "Column", width = "stretch", verticalContentAlignment = "Center", items = text }
        };
        if (confirm is bool restart)
        {
            // Asked in the row itself: the widget board cannot open a dialog.
            text.Add(new { type = "TextBlock", text = Bind(restart ? UiText.Get("Wirklich neu starten?", "Restart now?")
                : UiText.Get("Wirklich herunterfahren?", "Shut down now?")), size = "Small", color = "Warning",
                spacing = "None", wrap = true, maxLines = 2 });
            columns.Add(ActionColumn(
                Execute(UiText.Get("Ja", "Yes"), "power-confirm", new { device = device.Id, restart }),
                Execute(UiText.Get("Nein", "No"), "power-cancel", null)));
        }
        else if (status != DeviceStatus.Online)
        {
            bool retry = status == DeviceStatus.Waking;
            string glyph = retry ? DeviceIcons.GlyphRefresh : DeviceIcons.GlyphPower;
            string title = retry ? UiText.Get("Erneut", "Retry") : UiText.Get("Starten", "Start");
            columns.Add(label ? LabeledColumn(glyph, title, "wake", new { device = device.Id })
                : IconColumn(glyph, title, "wake", new { device = device.Id }));
        }
        else if (power)
        {
            columns.Add(IconColumn(DeviceIcons.GlyphRestart, UiText.Get("Neu starten", "Restart"), "power-ask",
                new { device = device.Id, restart = true }));
            columns.Add(IconColumn(DeviceIcons.GlyphPower, UiText.Get("Herunterfahren", "Shut down"), "power-ask",
                new { device = device.Id, restart = false }));
        }

        // Keeps "Starten" and the symbols off the tile edge.
        if (columns.Count > 2) columns.Add(new { type = "Column", width = "4px", items = Array.Empty<object>() });
        // Leading gap inside the tile, so icon and name do not touch its edge.
        columns.Insert(0, new { type = "Column", width = "4px", items = Array.Empty<object>() });
        var row = new { type = "ColumnSet", columns };
        if (compact) body.Add(new { type = "ColumnSet", spacing = "Small", columns });
        else body.Add(new Dictionary<string, object>
        {
            // No extra row height: the small widget has room for exactly two rows.
            ["type"] = "Container", ["style"] = "emphasis", ["spacing"] = "Small",
            ["verticalContentAlignment"] = "Center", ["items"] = new object[] { row }
        });
    }

    // The settings view of the widget (the "Customize" entry in its menu).
    internal void DeviceSettings(IReadOnlyList<Device> devices, ISet<string> selected, bool power, bool label = true, int capacity = 0)
    {
        var items = new List<object>();
        if (devices.Count != 0)
        {
            // A line splits the list where the widget runs out of room (capacity = size on the board):
            // ticked devices above it are shown, ticked devices below it do not fit.
            int cut = devices.Count, ticked = 0;
            for (int i = 0; i < devices.Count && capacity > 0; i++)
                if (selected.Contains(devices[i].Id) && ++ticked == capacity) { cut = i + 1; break; }
            bool split = cut < devices.Count && devices.Skip(cut).Any(device => selected.Contains(device.Id));
            if (!split) cut = devices.Count;
            object Choices(string id, string caption, IEnumerable<Device> part)
            {
                var set = new Dictionary<string, object>
                {
                    ["type"] = "Input.ChoiceSet", ["id"] = id, ["isMultiSelect"] = true, ["style"] = "expanded",
                    ["value"] = string.Join(",", part.Where(device => selected.Contains(device.Id)).Select(device => device.Id)),
                    ["choices"] = part.Select(device => new { title = Bind(device.Name), value = device.Id }).ToArray()
                };
                if (caption.Length != 0) set["label"] = caption;
                return set;
            }
            items.Add(Choices("devices", split ? UiText.Get("Sichtbar im Widget", "Visible in the widget")
                : UiText.Get("Angezeigte Geräte", "Devices shown"), devices.Take(cut)));
            if (split)
            {
                string size = capacity <= 2 ? UiText.Get("kleine", "small") : UiText.Get("mittlere", "medium");
                items.Add(new { type = "TextBlock", separator = true, spacing = "Medium", color = "Warning", weight = "Bolder",
                    size = "Small", wrap = true, text = Bind(UiText.Get(
                        $"Nicht sichtbar – passt nicht mehr ins {size} Widget",
                        $"Not visible – does not fit into the {size} widget")) });
                items.Add(Choices("devicesMore", "", devices.Skip(cut)));
            }
            items.Add(new { type = "TextBlock", text = Bind(UiText.Get(
                "Klein zeigt bis zu 2 Geräte, mittel bis zu 4, groß bis zu 8. Die Größe stellst du im Menü „…“ des Widgets ein.",
                "Small shows up to 2 devices, medium up to 4, large up to 8. Set the size in the widget’s “…” menu.")),
                size = "Small", isSubtle = true, wrap = true, spacing = "Small" });
            items.Add(new
            {
                type = "Input.Toggle", id = "label", valueOn = "true", valueOff = "false", value = label ? "true" : "false",
                title = UiText.Get("Text bei „Starten“ anzeigen", "Show text on “Start”"), wrap = true
            });
            items.Add(new
            {
                type = "Input.Toggle", id = "power", valueOn = "true", valueOff = "false", value = power ? "true" : "false",
                title = UiText.Get("Herunterfahren und Neu starten anzeigen", "Show shut down and restart"), wrap = true
            });
            items.Add(new { type = "TextBlock", text = Bind(UiText.Get(
                "Nur für Windows-Rechner mit WinRM, auf denen du Administrator bist.",
                "Only for Windows computers with WinRM where you are an administrator.")), size = "Small", isSubtle = true,
                wrap = true, spacing = "None" });
        }
        else items.Add(new { type = "TextBlock", text = Bind(UiText.Get(
            "Noch keine Geräte angelegt.", "No devices yet.")), wrap = true });

        var actions = new List<object>();
        if (devices.Count != 0) actions.Add(Execute(UiText.Get("Übernehmen", "Apply"), "select-devices", null));
        actions.Add(Execute(UiText.Get("Geräte verwalten…", "Manage devices…"), "open-settings", null));
        items.Add(new { type = "ActionSet", actions });
        settings = new Dictionary<string, object>
        {
            ["type"] = "Container", ["$when"] = "${$host.isSettingsPayload}", ["items"] = items
        };
    }

    object[] ThemedImages(Func<bool, string> uri, int size) =>
    [
        new Dictionary<string, object>
        {
            ["type"] = "Image", ["url"] = Bind(uri(true)), ["width"] = $"{size}px", ["height"] = $"{size}px", ["$when"] = DarkTheme
        },
        new Dictionary<string, object>
        {
            ["type"] = "Image", ["url"] = Bind(uri(false)), ["width"] = $"{size}px", ["height"] = $"{size}px", ["$when"] = LightTheme
        }
    ];

    // A clickable symbol without a button frame: a card button keeps room for its title even
    // when that is empty, so a symbol alone sits off-centre in it.
    object IconColumn(string glyph, string tooltip, string verb, object payload)
    {
        const int size = 20;
        var images = new[] { true, false }.Select(dark => new Dictionary<string, object>
        {
            ["type"] = "Image", ["url"] = Bind(DeviceIcons.GlyphUri(glyph, size, dark)),
            ["width"] = $"{size}px", ["height"] = $"{size}px", ["altText"] = Bind(tooltip),
            ["$when"] = dark ? DarkTheme : LightTheme
        }).ToArray();
        // The whole column is the button, with room around the symbol like "Starten",
        // so the hover highlight does not sit tight on the symbol.
        return new Dictionary<string, object>
        {
            ["type"] = "Column", ["width"] = "auto", ["verticalContentAlignment"] = "Center", ["spacing"] = "Small",
            ["minHeight"] = "32px", ["$when"] = "${$host.isUserContextAuthenticated}",
            ["selectAction"] = new Dictionary<string, object>
            {
                ["type"] = "Action.Execute", ["verb"] = verb, ["data"] = payload, ["tooltip"] = Bind(tooltip)
            },
            ["items"] = new object[]
            {
                new { type = "ColumnSet", columns = new object[]
                {
                    new { type = "Column", width = "6px", items = Array.Empty<object>() },
                    new { type = "Column", width = "auto", verticalContentAlignment = "Center", spacing = "None", items = images },
                    new { type = "Column", width = "6px", spacing = "None", items = Array.Empty<object>() }
                } }
            }
        };
    }

    // A slim Windows 11 style text button: accent symbol and text, no frame, the whole column clickable.
    object LabeledColumn(string glyph, string title, string verb, object payload)
    {
        const int size = 16;
        var symbol = new[] { true, false }.Select(dark => new Dictionary<string, object>
        {
            ["type"] = "Image", ["url"] = Bind(DeviceIcons.GlyphUri(glyph, size, dark, accent: true)),
            ["width"] = $"{size}px", ["height"] = $"{size}px", ["$when"] = dark ? DarkTheme : LightTheme
        }).ToArray();
        return new Dictionary<string, object>
        {
            ["type"] = "Column", ["width"] = "auto", ["verticalContentAlignment"] = "Center", ["spacing"] = "Medium",
            ["minHeight"] = "32px", ["$when"] = "${$host.isUserContextAuthenticated}",
            ["selectAction"] = new Dictionary<string, object>
            {
                ["type"] = "Action.Execute", ["verb"] = verb, ["data"] = payload, ["tooltip"] = Bind(title)
            },
            ["items"] = new object[]
            {
                // Inner padding left and right, so the hover highlight frames symbol and text with room.
                new { type = "ColumnSet", columns = new object[]
                {
                    new { type = "Column", width = "10px", items = Array.Empty<object>() },
                    new { type = "Column", width = "auto", verticalContentAlignment = "Center", spacing = "None", items = symbol },
                    new { type = "Column", width = "auto", verticalContentAlignment = "Center", spacing = "Small", items = new object[]
                    {
                        new { type = "TextBlock", text = Bind(title), color = "Accent", weight = "Bolder", size = "Small", wrap = false }
                    } },
                    new { type = "Column", width = "10px", spacing = "None", items = Array.Empty<object>() }
                } }
            }
        };
    }

    static object ActionColumn(params Dictionary<string, object>[] actions) =>
        new { type = "Column", width = "auto", verticalContentAlignment = "Center", items = new object[] { new { type = "ActionSet", actions } } };

    static Dictionary<string, object> Execute(string title, string verb, object? payload)
    {
        var action = new Dictionary<string, object>
        {
            ["type"] = "Action.Execute", ["verb"] = verb, ["title"] = title,
            ["$when"] = "${$host.isUserContextAuthenticated}"
        };
        if (payload != null) action["data"] = payload;
        return action;
    }

    string Bind(string value)
    {
        string key = "text" + data.Count;
        data.Add(key, value);
        return "${" + key + "}";
    }
}
