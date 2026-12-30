using Timer = System.Threading.Timer;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;

sealed class WidgetProvider : IWidgetProvider, IWidgetProvider2
{
    // CustomState of a widget: empty = all devices, "hide:a,b" = all but these, so devices added later
    // show up right away. Older states: "none" = no device, "ids:a,b" = only these.
    const string SelectionPrefix = "ids:";
    const string HiddenPrefix = "hide:";
    // Appended when the widget shows shut down / restart buttons (off unless switched on in "Customize").
    const string PowerSuffix = "|power";
    // Appended when "Starten" shows only its symbol (text is on unless switched off in "Customize").
    const string NoTextSuffix = "|notext";
    // A shut down or restart asked for in a widget, waiting for "Yes" in the row.
    readonly ConcurrentDictionary<string, (string Device, bool Restart, DateTime Until)> confirming = new();
    readonly ConcurrentDictionary<string, WidgetSize> active = new();
    // The size the widget really has on the board. While its settings are open the host reports
    // "large" for a small widget, so only calls outside the settings view update this.
    readonly ConcurrentDictionary<string, WidgetSize> boardSizes = new();

    // Opening the settings view makes the host report a context change to "large", closing it one
    // back to the real size. While the view is open such changes are ignored; the change back to the
    // remembered size ends that state. lastChange keeps the size before a change that came just
    // before the customization request.
    readonly ConcurrentDictionary<string, DateTime> customizing = new();
    readonly ConcurrentDictionary<string, (WidgetSize Before, DateTime At)> lastChange = new();

    void RememberSize(WidgetContext context, string source)
    {
        string id = context.Id;
        bool known = boardSizes.TryGetValue(id, out var old);
        if (customizing.TryGetValue(id, out var since) && DateTime.UtcNow - since < TimeSpan.FromMinutes(15))
        {
            if (known && context.Size == old) customizing.TryRemove(id, out _);
            WidgetDiagnostics.Record($"Size {context.Size} ({source}, settings open, kept {old})");
            return;
        }
        customizing.TryRemove(id, out _);
        if (!known || old != context.Size)
        {
            WidgetDiagnostics.Record($"Size {context.Size} ({source})");
            if (known) lastChange[id] = (old, DateTime.UtcNow);
        }
        boardSizes[id] = context.Size;
    }

    void StartCustomizing(string id)
    {
        customizing[id] = DateTime.UtcNow;
        // A change to "large" right before the request belongs to the settings view: undo it.
        if (lastChange.TryGetValue(id, out var change) && DateTime.UtcNow - change.At < TimeSpan.FromSeconds(5))
        {
            boardSizes[id] = change.Before;
            WidgetDiagnostics.Record($"Size back to {change.Before} (settings opened)");
        }
        else WidgetDiagnostics.Record("Settings opened");
    }
    readonly ConcurrentDictionary<string, SemaphoreSlim> widgetUpdates = new();
    // CustomState of each widget as last known, so updates do not query the widget service.
    readonly ConcurrentDictionary<string, string> states = new();
    readonly ConcurrentDictionary<string, DateTime> wakingUntil = new();
    readonly Timer refresh;
    readonly Timer reload;
    readonly FileSystemWatcher? watcher;
    int ticks;

    internal WidgetProvider()
    {
        // Every 5 s while a device is starting, otherwise every 15 s.
        refresh = new Timer(_ =>
        {
            bool waking = wakingUntil.Values.Any(until => until > DateTime.UtcNow);
            if (waking || ++ticks % 3 == 0) RefreshAll(skipIfBusy: true);
        }, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));

        // Changes made in the settings window show up on the board right away.
        reload = new Timer(_ => RefreshAll(skipIfBusy: false), null, Timeout.Infinite, Timeout.Infinite);
        try
        {
            Directory.CreateDirectory(DeviceStore.Folder);
            watcher = new FileSystemWatcher(DeviceStore.Folder, DeviceStore.FileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            FileSystemEventHandler changed = (_, _) => reload.Change(400, Timeout.Infinite);
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Renamed += (_, _) => reload.Change(400, Timeout.Infinite);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) { WidgetDiagnostics.Record("File watcher failed", error); }
    }

    // After a provider restart the host does not repeat CreateWidget for widgets it already shows.
    // Call only after the COM class is registered, or the widget service may stall.
    internal void StartRecovery() => _ = Task.Run(() =>
    {
        try
        {
            var widgets = WidgetManager.GetDefault().GetWidgetInfos() ?? [];
            WidgetDiagnostics.Record($"Recovering {widgets.Length} widgets");
            foreach (var info in widgets)
            {
                states.TryAdd(info.WidgetContext.Id, info.CustomState ?? "");
                active[info.WidgetContext.Id] = info.WidgetContext.Size;
                RememberSize(info.WidgetContext, "recover");
                QueueUpdate(info.WidgetContext.Id);
            }
        }
        catch (Exception error) { WidgetDiagnostics.Record("Widget recovery failed", error); }
    });

    public void CreateWidget(WidgetContext context)
    {
        WidgetDiagnostics.Record("CreateWidget");
        // A new widget has no state yet. Asking the widget service for it while the host is still
        // adding the widget can stall the board, so nothing here calls back into the service.
        states[context.Id] = "";
        active[context.Id] = context.Size;
        RememberSize(context, "create");
        // First card right away, without waiting for the reachability checks; the full one follows.
        Schedule(context.Id, () => UpdateAsync(context.Id, probe: false));
        QueueUpdate(context.Id);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        states.TryRemove(widgetId, out _);
        active.TryRemove(widgetId, out _);
        boardSizes.TryRemove(widgetId, out _);
        widgetUpdates.TryRemove(widgetId, out _);
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs)
    {
        var context = contextChangedArgs.WidgetContext;
        active[context.Id] = context.Size;
        RememberSize(context, "context");
        QueueUpdate(context.Id);
    }

    public void Activate(WidgetContext widgetContext)
    {
        active[widgetContext.Id] = widgetContext.Size;
        RememberSize(widgetContext, "activate");
        QueueUpdate(widgetContext.Id);
    }

    public void Deactivate(string widgetId) => active.TryRemove(widgetId, out _);

    public void OnCustomizationRequested(WidgetCustomizationRequestedArgs customizationRequestedArgs)
    {
        var context = customizationRequestedArgs.WidgetContext;
        active[context.Id] = context.Size;
        StartCustomizing(context.Id);
        QueueUpdate(context.Id);
    }

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs)
    {
        string verb = actionInvokedArgs.Verb;
        string id = actionInvokedArgs.WidgetContext.Id;
        string data = actionInvokedArgs.Data;
        active[id] = actionInvokedArgs.WidgetContext.Size;
        switch (verb)
        {
            case "wake":
                Schedule(id, async () =>
                {
                    string? error = await WakeAsync(ReadString(data, "device"));
                    await UpdateAsync(id, error: error);
                });
                break;
            case "select-devices":
                customizing.TryRemove(id, out _);
                // The settings list may be split into visible and not visible devices.
                string? chosen = ReadString(data, "devices") + "," + ReadString(data, "devicesMore");
                var shownIds = (chosen ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
                string state = HiddenPrefix + string.Join(",", DeviceStore.Load().Select(device => device.Id).Where(device => !shownIds.Contains(device)))
                    + (ReadString(data, "power") == "true" ? PowerSuffix : "")
                    + (ReadString(data, "label") == "false" ? NoTextSuffix : "");
                Schedule(id, () => UpdateAsync(id, newState: state));
                break;
            case "power-ask":
                if (ReadString(data, "device") is string asked)
                    confirming[id] = (asked, ReadBool(data, "restart"), DateTime.UtcNow.AddSeconds(20));
                Schedule(id, () => UpdateAsync(id));
                break;
            case "power-cancel":
                confirming.TryRemove(id, out _);
                Schedule(id, () => UpdateAsync(id));
                break;
            case "power-confirm":
                confirming.TryRemove(id, out _);
                Schedule(id, async () =>
                {
                    var device = DeviceStore.Load().FirstOrDefault(candidate => candidate.Id == ReadString(data, "device"));
                    if (device == null) { await UpdateAsync(id, error: UiText.Get("Gerät nicht gefunden.", "Device not found.")); return; }
                    bool restart = ReadBool(data, "restart");
                    string? failure = await RemotePower.RunAsync(device, restart);
                    WidgetDiagnostics.Record(failure == null ? (restart ? "Restart sent" : "Shutdown sent") : "Remote power failed: " + failure);
                    await UpdateAsync(id, error: failure ?? (restart
                        ? UiText.Get($"{device.Name} wird neu gestartet.", $"{device.Name} is restarting.")
                        : UiText.Get($"{device.Name} wird heruntergefahren.", $"{device.Name} is shutting down.")));
                });
                break;
            case "open-settings":
                OpenSettings();
                break;
        }
    }

    async Task<string?> WakeAsync(string? deviceId)
    {
        var device = DeviceStore.Load().FirstOrDefault(candidate => candidate.Id == deviceId);
        if (device == null) return UiText.Get("Gerät nicht gefunden.", "Device not found.");
        try
        {
            await WakeOnLan.SendAsync(device);
            wakingUntil[device.Id] = DateTime.UtcNow + Reachability.WakeWindow;
            WidgetDiagnostics.Record("Magic packet sent");
            return null;
        }
        catch (Exception error)
        {
            WidgetDiagnostics.Record("Magic packet failed", error);
            return UiText.Get($"{device.Name} konnte nicht gestartet werden.", $"Could not start {device.Name}.");
        }
    }

    static void OpenSettings()
    {
        try
        {
            // Started through the package's app entry, so the window gets package identity and
            // reads the same device list; a plain child process would run without it.
            if (PackageInfo.FamilyName() is string family)
                Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{family}!WakeOnLanWidget")
                    { UseShellExecute = false })?.Dispose();
            else if (Environment.ProcessPath is string path)
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception error) { WidgetDiagnostics.Record("Opening settings failed", error); }
    }

    void RefreshAll(bool skipIfBusy)
    {
        foreach (string id in active.Keys) Schedule(id, () => UpdateAsync(id), skipIfBusy);
    }

    void QueueUpdate(string id) => Schedule(id, () => UpdateAsync(id));

    void Schedule(string id, Func<Task> update, bool skipIfBusy = false)
    {
        var gate = widgetUpdates.GetOrAdd(id, _ => new SemaphoreSlim(1));
        _ = Task.Run(async () =>
        {
            if (!await gate.WaitAsync(skipIfBusy ? 0 : Timeout.Infinite)) return;
            try { await update(); }
            catch (Exception error) { WidgetDiagnostics.Record("Widget update failed", error); }
            finally { gate.Release(); }
        });
    }

    async Task UpdateAsync(string id, string? newState = null, string? error = null, bool probe = true)
    {
        if (!active.TryGetValue(id, out var size)) return;
        if (boardSizes.TryGetValue(id, out var board)) size = board;
        // One look for every size: the host does not always report the same size for the same widget,
        // so a size-dependent layout made the card switch between two looks. Only the capacity differs.
        int capacity = size switch { WidgetSize.Small => 2, WidgetSize.Medium => 4, _ => 8 };
        var devices = DeviceStore.Load();
        string customState = newState ?? ReadCustomState(id);
        var selected = Selection(customState, devices);
        bool power = PowerEnabled(customState);
        bool label = LabelEnabled(customState);
        (string Device, bool Restart, DateTime Until)? pending =
            confirming.TryGetValue(id, out var ask) && ask.Until > DateTime.UtcNow && power ? ask : null;
        if (pending == null) confirming.TryRemove(id, out _);
        var shown = devices.Where(device => selected.Contains(device.Id)).ToList();

        foreach (var expired in wakingUntil.Where(entry => entry.Value <= DateTime.UtcNow).ToArray())
            wakingUntil.TryRemove(expired);
        var statuses = probe
            ? await Task.WhenAll(shown.Take(capacity).Select(device =>
                Reachability.StatusAsync(device, wakingUntil.TryGetValue(device.Id, out var until) ? until : null)))
            : shown.Take(capacity).Select(_ => DeviceStatus.Unknown).ToArray();
        foreach (var (device, status) in shown.Zip(statuses))
            if (status == DeviceStatus.Online) wakingUntil.TryRemove(device.Id, out _);

        var card = new WidgetCard(compact: false);
        // No online count on the first card: nothing has been checked yet.
        card.Header(statuses.Count(status => status == DeviceStatus.Online), probe ? statuses.Length : 0);
        if (devices.Count == 0)
        {
            card.Message(UiText.Get("Noch keine Geräte angelegt.", "No devices yet."));
            card.Button(UiText.Get("Geräte hinzufügen", "Add devices"), "open-settings");
        }
        else if (shown.Count == 0)
            card.Message(UiText.Get("Keine Geräte ausgewählt. Über „Anpassen“ im Widget-Menü auswählen.",
                "No devices selected. Choose them via “Customize” in the widget menu."));
        else
        {
            for (int i = 0; i < statuses.Length; i++)
                card.AddDevice(shown[i], statuses[i], power, label,
                    pending is { } p && p.Device == shown[i].Id && statuses[i] == DeviceStatus.Online ? p.Restart : null);
            if (shown.Count > capacity)
                card.Message(UiText.Get($"+{shown.Count - capacity} weitere – größere Widgetgröße wählen",
                    $"+{shown.Count - capacity} more – choose a larger size"));
        }
        if (error != null) card.Message(error);
        card.DeviceSettings(devices, selected, power, label, capacity);

        var request = new WidgetUpdateRequestOptions(id) { Template = card.Template, Data = card.Data };
        if (newState != null) request.CustomState = newState;
        WidgetManager.GetDefault().UpdateWidget(request);
        if (newState != null) states[id] = newState;
    }

    string ReadCustomState(string id)
    {
        if (states.TryGetValue(id, out var known)) return known;
        try
        {
            string state = WidgetManager.GetDefault().GetWidgetInfo(id)?.CustomState ?? "";
            states.TryAdd(id, state);
            return states[id];
        }
        catch (Exception error)
        {
            WidgetDiagnostics.Record("Reading widget state failed", error);
            return "";
        }
    }

    // Switches follow the selection, each starting with "|".
    internal static bool PowerEnabled(string state) => Flags(state).Contains(PowerSuffix);
    internal static bool LabelEnabled(string state) => !Flags(state).Contains(NoTextSuffix);
    static string[] Flags(string state) => state.Split('|').Skip(1).Select(flag => "|" + flag).ToArray();

    internal static HashSet<string> Selection(string state, IEnumerable<Device> devices)
    {
        int flags = state.IndexOf('|');
        if (flags >= 0) state = state[..flags];
        if (state == "none") return [];
        if (state.StartsWith(HiddenPrefix, StringComparison.Ordinal))
        {
            var hidden = state[HiddenPrefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            return devices.Select(device => device.Id).Where(device => !hidden.Contains(device)).ToHashSet(StringComparer.Ordinal);
        }
        if (!state.StartsWith(SelectionPrefix, StringComparison.Ordinal))
            return devices.Select(device => device.Id).ToHashSet(StringComparer.Ordinal);
        return state[SelectionPrefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);
    }

    static bool ReadBool(string json, string property)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(property, out var value)
                && (value.ValueKind == JsonValueKind.True || (value.ValueKind == JsonValueKind.String && value.GetString() == "true"));
        }
        catch (JsonException) { return false; }
    }

    static string? ReadString(string json, string property)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
