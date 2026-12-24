using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

// One computer: all its network cards (addresses and MAC addresses) and whether it answered.
// Computers from the Hyper-V server list are listed even when they are switched off.
sealed record ScanResult(List<IPAddress> Addresses, List<string> Macs, string? HostName, IPAddress? Broadcast, bool Online, bool FromHyperV)
{
    internal string DisplayName => HostName ?? Addresses.FirstOrDefault()?.ToString() ?? "?";
    internal IPAddress? Address => Addresses.FirstOrDefault();
}

// Finds devices that are switched on in the local networks: pings every address of each
// connected IPv4 network (at most a /24 around this computer) and then reads the ARP table.
// Computers that block ping still answer ARP, so they are found as well.
static class NetworkScanner
{
    sealed record Subnet(uint Local, uint Network, uint Broadcast);

    static List<Subnet> Subnets()
    {
        var subnets = new List<Subnet>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var properties = nic.GetIPProperties();
            // Adapters without a gateway are usually virtual switches (Hyper-V, WSL, VPN).
            if (!properties.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork)) continue;
            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                byte[] bytes = unicast.Address.GetAddressBytes();
                if (bytes[0] == 169 && bytes[1] == 254) continue;
                int prefix = Math.Max(24, unicast.PrefixLength);
                if (prefix > 30) continue;
                uint local = ToUInt(unicast.Address);
                uint mask = uint.MaxValue << (32 - prefix);
                if (subnets.All(subnet => subnet.Network != (local & mask)))
                    subnets.Add(new Subnet(local, local & mask, (local & mask) | ~mask));
            }
        }
        return subnets;
    }

    // "192.168.9.0/24" for every network this computer is in; the default when nothing is set.
    internal static List<string> CurrentNetworks() => Demo.Folder != null ? ["192.168.1.0/24"] :
        Subnets().Select(subnet => $"{FromUInt(subnet.Network)}/{32 - (int)Math.Log2(subnet.Broadcast - subnet.Network + 1)}").ToList();

    // Networks typed by the user, "192.168.10.0/24" or a single address "192.168.10.5"
    // (= its /24). At most a /22 (1022 addresses) per network, so a scan stays quick.
    internal static bool TryParseNetwork(string text, out string normalized)
    {
        normalized = "";
        string[] parts = text.Trim().Split('/');
        if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var address) || address.AddressFamily != AddressFamily.InterNetwork) return false;
        int prefix = 24;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) || prefix is < 22 or > 30)) return false;
        uint mask = uint.MaxValue << (32 - prefix);
        normalized = $"{FromUInt(ToUInt(address) & mask)}/{prefix}";
        return true;
    }

    static List<Subnet> Parse(IEnumerable<string> networks)
    {
        var result = new List<Subnet>();
        foreach (string text in networks)
        {
            if (!TryParseNetwork(text, out string network)) continue;
            string[] parts = network.Split('/');
            uint mask = uint.MaxValue << (32 - int.Parse(parts[1]));
            uint start = ToUInt(IPAddress.Parse(parts[0]));
            if (result.All(subnet => subnet.Network != start)) result.Add(new Subnet(0, start, start | ~mask));
        }
        return result;
    }

    internal static async Task<List<ScanResult>> ScanAsync(IReadOnlyList<string> networks, IProgress<(int Phase, int Done, int Total)>? progress,
        CancellationToken cancel, IProgress<ScanResult>? live = null)
    {
        if (Demo.Folder != null) return await DemoScanAsync(progress, cancel, live);
        var subnets = networks.Count != 0 ? Parse(networks) : Subnets();
        var own = LocalAddresses();
        var targets = subnets.SelectMany(subnet => Enumerable.Range(1, (int)(subnet.Broadcast - subnet.Network - 1))
            .Select(offset => (Ip: subnet.Network + (uint)offset, Net: subnet))
            .Where(target => !own.Contains(target.Ip))).ToList();
        int pinged = 0, asked = 0, total = targets.Count;
        var answered = new ConcurrentDictionary<uint, byte>();
        using var gate = new SemaphoreSlim(128);

        // Pass 1: ping every address; this also fills the ARP table.
        await Task.WhenAll(targets.Select(async target =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(FromUInt(target.Ip), 800);
                if (reply.Status == IPStatus.Success)
                {
                    answered[target.Ip] = 0;
                    // Shown at once: the ping has just put its MAC address into the ARP cache.
                    if (live != null && Arp(target.Ip) is string mac)
                        live.Report(new ScanResult([FromUInt(target.Ip)], [mac], null, FromUInt(target.Net.Broadcast), true, false));
                }
            }
            catch (PingException) { }
            finally
            {
                gate.Release();
                progress?.Report((1, Interlocked.Increment(ref pinged), total));
            }
        }));
        cancel.ThrowIfCancellationRequested();

        // Pass 2: ask every address that is still unknown directly by ARP. Computers whose
        // firewall drops ping still answer ARP, and a single missed reply no longer hides them.
        var macs = new ConcurrentDictionary<uint, string>(ReadArpTable());
        await Task.WhenAll(targets.Select(async target =>
        {
            if (macs.ContainsKey(target.Ip)) { progress?.Report((2, Interlocked.Increment(ref asked), total)); return; }
            await gate.WaitAsync(cancel);
            try
            {
                if (await Task.Run(() => Arp(target.Ip), cancel) is string mac)
                {
                    macs[target.Ip] = mac;
                    live?.Report(new ScanResult([FromUInt(target.Ip)], [mac], null, FromUInt(target.Net.Broadcast), true, false));
                }
            }
            finally
            {
                gate.Release();
                progress?.Report((2, Interlocked.Increment(ref asked), total));
            }
        }));
        cancel.ThrowIfCancellationRequested();

        // A router that answers ARP for VPN clients (proxy ARP) gives them its own MAC address:
        // those are not devices of their own, so only the gateway itself keeps that address.
        var gateways = Gateways();
        var routerMacs = gateways.Select(ip => macs.GetValueOrDefault(ip)).OfType<string>().ToHashSet();
        var found = targets.Where(target => macs.ContainsKey(target.Ip)
                && (!routerMacs.Contains(macs[target.Ip]) || gateways.Contains(target.Ip)))
            .Select(target => (Ip: FromUInt(target.Ip), Mac: macs[target.Ip], Broadcast: FromUInt(target.Net.Broadcast))).ToList();
        int named = 0;
        progress?.Report((3, 0, found.Count));
        var names = await Task.WhenAll(found.Select(async entry =>
        {
            string? name = await NameAsync(entry.Ip);
            if (name != null) live?.Report(new ScanResult([entry.Ip], [entry.Mac], name, entry.Broadcast, true, false));
            progress?.Report((3, Interlocked.Increment(ref named), found.Count));
            return name;
        }));

        // Network cards with the same name belong to one computer.
        var groups = new List<ScanResult>();
        for (int i = 0; i < found.Count; i++)
        {
            var group = names[i] == null ? null
                : groups.FirstOrDefault(g => string.Equals(g.HostName, names[i], StringComparison.OrdinalIgnoreCase));
            if (group == null) groups.Add(new ScanResult([found[i].Ip], [found[i].Mac], names[i], found[i].Broadcast, true, false));
            else
            {
                group.Addresses.Add(found[i].Ip);
                if (!group.Macs.Contains(found[i].Mac)) group.Macs.Add(found[i].Mac);
            }
        }

        // Servers known to the Hyper-V server list, with all their MAC addresses, also when off.
        foreach (var (name, known) in HyperVList.Load())
        {
            var match = groups.FirstOrDefault(g => g.Macs.Intersect(known).Any()
                || string.Equals(g.HostName, name, StringComparison.OrdinalIgnoreCase)
                || g.Addresses.Any(address => address.ToString() == name));
            if (match != null)
            {
                int index = groups.IndexOf(match);
                var merged = match.Macs.Concat(known).Distinct().ToList();
                groups[index] = match with
                {
                    Macs = merged, FromHyperV = true,
                    HostName = match.HostName ?? (IPAddress.TryParse(name, out _) ? null : name)
                };
                continue;
            }
            IPAddress? address = IPAddress.TryParse(name, out var parsed) ? parsed : await ResolveAsync(name);
            uint? broadcast = address == null ? null
                : subnets.Where(subnet => (ToUInt(address) & ~(subnet.Broadcast - subnet.Network)) == subnet.Network)
                    .Select(subnet => (uint?)subnet.Broadcast).FirstOrDefault();
            groups.Add(new ScanResult(address == null ? [] : [address], known,
                IPAddress.TryParse(name, out _) ? null : name,
                broadcast is uint b ? FromUInt(b) : null, false, true));
        }
        return groups;
    }

    // Made-up devices for screenshots (WOL_DEMO), found one after another like a real search.
    static async Task<List<ScanResult>> DemoScanAsync(IProgress<(int Phase, int Done, int Total)>? progress,
        CancellationToken cancel, IProgress<ScanResult>? live)
    {
        var broadcast = IPAddress.Parse("192.168.1.255");
        var results = new List<ScanResult>
        {
            new([IPAddress.Parse("192.168.1.1")], ["AA:BB:CC:00:00:01"], "router", broadcast, true, false),
            new([IPAddress.Parse("192.168.1.20")], ["AA:BB:CC:00:00:20"], UiText.Get("Büro-PC", "Office-PC"), broadcast, true, false),
            new([IPAddress.Parse("192.168.1.30"), IPAddress.Parse("192.168.1.31")], ["AA:BB:CC:00:00:30", "AA:BB:CC:00:00:31"], "NAS", broadcast, true, false),
            new([IPAddress.Parse("192.168.1.40")], ["AA:BB:CC:00:00:40"], UiText.Get("Drucker", "Printer"), broadcast, true, false),
            new([IPAddress.Parse("192.168.1.50")], ["AA:BB:CC:00:00:50"], "Laptop", broadcast, true, false),
            new([IPAddress.Parse("192.168.1.60")], ["AA:BB:CC:00:00:60"], "Mediaserver", broadcast, true, false),
            new([IPAddress.Parse("192.168.1.70")], ["AA:BB:CC:00:00:70", "AA:BB:CC:00:00:71"], "SRV-HOST01", broadcast, false, true)
        };
        for (int i = 0; i < results.Count; i++)
        {
            await Task.Delay(300, cancel);
            if (results[i].Online) live?.Report(results[i] with { Addresses = [results[i].Address!], Macs = [results[i].Macs[0]] });
            progress?.Report((1, (i + 1) * 254 / results.Count, 254));
        }
        return results;
    }

    // All IPv4 addresses of this computer, so none of its own network cards is listed.
    static HashSet<uint> LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces()
        .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
        .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(unicast => ToUInt(unicast.Address)).ToHashSet();

    static HashSet<uint> Gateways() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
        .SelectMany(nic => nic.GetIPProperties().GatewayAddresses)
        .Where(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(gateway => ToUInt(gateway.Address)).ToHashSet();

    static string? Arp(uint ip)
    {
        var mac = new byte[6];
        int length = mac.Length;
        uint destination = BitConverter.ToUInt32(FromUInt(ip).GetAddressBytes(), 0);
        if (SendARP(destination, 0, mac, ref length) != 0 || length != 6) return null;
        if (mac.All(b => b == 0) || (mac[0] & 1) == 1) return null;
        return string.Join(":", mac.Select(b => b.ToString("X2")));
    }

    static async Task<IPAddress?> ResolveAsync(string name)
    {
        try
        {
            var lookup = Dns.GetHostAddressesAsync(name);
            if (await Task.WhenAny(lookup, Task.Delay(1500)) != lookup) return null;
            return (await lookup).FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (Exception error) when (error is SocketException or ArgumentException) { return null; }
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    static extern int SendARP(uint destination, uint source, byte[] mac, ref int length);

    // DNS first (with a second try), the name the device gives itself (NetBIOS) only when DNS has
    // none. At most 8 lookups run at once, so slow answers are not cut off by the timeout.
    static readonly SemaphoreSlim NameGate = new(8);

    static async Task<string?> NameAsync(IPAddress address)
    {
        await NameGate.WaitAsync();
        try { return await ReverseLookupAsync(address) ?? await ReverseLookupAsync(address) ?? await NetBiosNameAsync(address); }
        finally { NameGate.Release(); }
    }

    static async Task<string?> ReverseLookupAsync(IPAddress address)
    {
        try
        {
            var lookup = Dns.GetHostEntryAsync(address);
            if (await Task.WhenAny(lookup, Task.Delay(3000)) != lookup) return null;
            string name = (await lookup).HostName;
            if (string.IsNullOrWhiteSpace(name) || name == address.ToString()) return null;
            return name.Split('.')[0];
        }
        catch (Exception error) when (error is SocketException or ArgumentException) { return null; }
    }

    // NetBIOS node status request (UDP 137): Windows computers, NAS and Samba servers answer
    // with their own computer name.
    static async Task<string?> NetBiosNameAsync(IPAddress address)
    {
        byte[] request =
        [
            0x13, 0x37, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x20, 0x43, 0x4B, .. Enumerable.Repeat((byte)0x41, 30), 0x00, 0x00, 0x21, 0x00, 0x01
        ];
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            await udp.SendAsync(request, request.Length, new IPEndPoint(address, 137));
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(1200)) != receive) return null;
            byte[] reply = (await receive).Buffer;
            if (reply.Length < 57) return null;
            int count = reply[56];
            for (int i = 0; i < count && 57 + i * 18 + 18 <= reply.Length; i++)
            {
                int offset = 57 + i * 18;
                bool group = (reply[offset + 16] & 0x80) != 0;
                if (reply[offset + 15] != 0x00 || group) continue; // workstation name, not a group
                string name = System.Text.Encoding.ASCII.GetString(reply, offset, 15).Trim();
                if (name.Length != 0) return name;
            }
            return null;
        }
        catch (SocketException) { return null; }
    }

    static Dictionary<uint, string> ReadArpTable()
    {
        var result = new Dictionary<uint, string>();
        int size = 0;
        GetIpNetTable(IntPtr.Zero, ref size, false);
        if (size <= 0) return result;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpNetTable(buffer, ref size, false) != 0) return result;
            int count = Marshal.ReadInt32(buffer);
            int rowSize = Marshal.SizeOf<MibIpNetRow>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MibIpNetRow>(buffer + 4 + i * rowSize);
                if (row.Type != 3 || row.PhysAddrLength != 6) continue; // 3 = dynamic entry
                byte[] mac = row.PhysAddr.Take(6).ToArray();
                if (mac.All(b => b == 0) || (mac[0] & 1) == 1) continue; // empty, broadcast or multicast
                uint ip = ToUInt(new IPAddress(BitConverter.GetBytes(row.Address)));
                result[ip] = string.Join(":", mac.Select(b => b.ToString("X2")));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    static uint ToUInt(IPAddress address)
    {
        byte[] b = address.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    static IPAddress FromUInt(uint value) =>
        new([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

    internal static uint SortKey(IPAddress address) => ToUInt(address);

    [StructLayout(LayoutKind.Sequential)]
    struct MibIpNetRow
    {
        public int Index;
        public int PhysAddrLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] PhysAddr;
        public uint Address;
        public int Type;
    }

    [DllImport("iphlpapi.dll")]
    static extern int GetIpNetTable(IntPtr table, ref int size, bool order);
}

sealed class NetworkScanForm : Form
{
    readonly Func<IReadOnlyList<Device>> devices;
    readonly Action<Device> add;
    readonly ListBox list;
    readonly Label status;
    readonly Button rescan;
    readonly TextBox networks;
    CancellationTokenSource? cancel;

    internal NetworkScanForm(Func<IReadOnlyList<Device>> devices, Action<Device> add)
    {
        this.devices = devices;
        this.add = add;
        Text = UiText.Get("Netzwerk durchsuchen", "Search network");
        Theme.Apply(this);

        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = ShowInTaskbar = false;
        ClientSize = new Size(680, 480);
        MinimumSize = new Size(560, 360);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(18, 14, 18, 12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = UiText.Get("Geräte im Netzwerk", "Devices on the network"), AutoSize = true,
            Font = Theme.TitleFont, Margin = new Padding(0, 0, 0, 2)
        };
        var hint = Theme.Label(UiText.Get(
            "Eingeschaltete Geräte und Server aus der Hyper-V-Liste, ein Eintrag je Rechner.",
            "Devices that are on and servers from the Hyper-V list, one entry per computer."), subtle: true);
        hint.Margin = new Padding(0, 0, 0, 16);

        // Networks to search: empty = the network this computer is in.
        var networkRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 14) };
        networkRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        networkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var networkLabel = Theme.Label(UiText.Get("Netze:", "Networks:"));
        networkLabel.Anchor = AnchorStyles.Left;
        networkLabel.Margin = new Padding(0, 0, 12, 0);
        networks = Theme.TextBox();
        networks.PlaceholderText = UiText.Get($"Automatisch: {string.Join(", ", NetworkScanner.CurrentNetworks())}",
            $"Automatic: {string.Join(", ", NetworkScanner.CurrentNetworks())}");
        networks.Text = string.Join(", ", ScanNetworks.Load());
        networks.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ScanAsync(); } };
        networkRow.Controls.Add(networkLabel, 0, 0);
        networkRow.Controls.Add(new FluentField(networks) { Dock = DockStyle.Fill }, 1, 0);

        list = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text,
            DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, SelectionMode = SelectionMode.One
        };
        list.ItemHeight = LogicalToDeviceUnits(52);
        list.DrawItem += DrawResult;
        list.DoubleClick += (_, _) => AddSelected();
        list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) AddSelected(); };
        DeviceRow.SelectOnRightClick(list);
        list.ContextMenuStrip = BuildMenu();
        var frame = new Card { Dock = DockStyle.Fill, Padding = new Padding(LogicalToDeviceUnits(4)), Margin = new Padding(0) };
        frame.Controls.Add(list);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0)
        };
        var addButton = Theme.Button(this, UiText.Get("Zum Widget hinzufügen", "Add to widget"), DeviceIcons.GlyphAdd, primary: true);
        rescan = Theme.Button(this, UiText.Get("Erneut suchen", "Search again"), DeviceIcons.GlyphRefresh);
        var close = Theme.Button(this, UiText.Get("Schließen", "Close"));
        close.DialogResult = DialogResult.Cancel;
        addButton.Click += (_, _) => AddSelected();
        rescan.Click += async (_, _) => await ScanAsync();
        buttons.Controls.AddRange([addButton, rescan, close]);
        CancelButton = close;

        status = Theme.Label("", subtle: true);
        status.Margin = new Padding(0, 10, 0, 0);

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(hint, 0, 1);
        layout.Controls.Add(networkRow, 0, 2);
        layout.Controls.Add(frame, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        layout.Controls.Add(status, 0, 5);
        Controls.Add(layout);

        Shown += async (_, _) => { ActiveControl = list; await ScanAsync(); };
        FormClosing += (_, _) => cancel?.Cancel();
    }

    ContextMenuStrip BuildMenu()
    {
        var menu = Theme.Menu();
        var addItem = Theme.MenuItem(this, UiText.Get("Zum Widget hinzufügen …", "Add to widget …"), DeviceIcons.GlyphAdd, (_, _) => AddSelected());
        var copyIp = Theme.MenuItem(this, UiText.Get("IP-Adresse kopieren", "Copy IP address"), DeviceIcons.GlyphCopy,
            (_, _) => { if (Selected is ScanResult r && r.Addresses.Count != 0) Clipboard.SetText(string.Join(", ", r.Addresses)); });
        var copyMac = Theme.MenuItem(this, UiText.Get("MAC-Adresse kopieren", "Copy MAC address"), DeviceIcons.GlyphCopy,
            (_, _) => { if (Selected is ScanResult r) Clipboard.SetText(string.Join(", ", r.Macs)); });
        menu.Items.AddRange([addItem, new ToolStripSeparator(), copyIp, copyMac]);
        menu.Opening += (_, e) =>
        {
            if (Selected is not ScanResult result) { e.Cancel = true; return; }
            addItem.Enabled = !IsAdded(result);
        };
        return menu;
    }

    ScanResult? Selected => list.SelectedItem as ScanResult;

    bool IsAdded(ScanResult result) =>
        devices().Any(device => WakeOnLan.Macs(device.Mac).Intersect(result.Macs, StringComparer.OrdinalIgnoreCase).Any());

    void DrawResult(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var result = (ScanResult)list.Items[e.Index];
        string detail = string.Join("  ·  ", new[] { string.Join(", ", result.Addresses),
            result.Macs.Count == 1 ? result.Macs[0] : UiText.Get($"{result.Macs.Count} Netzwerkkarten", $"{result.Macs.Count} network cards"),
            result.Online ? "Online" : "Offline", result.FromHyperV ? UiText.Get("aus Hyper-V-Liste", "from Hyper-V list") : "" }
            .Where(part => part.Length != 0));
        DeviceRow.Draw(this, e, result.FromHyperV ? "server" : DeviceIcons.GuessKind(result.HostName),
            result.Online ? DeviceStatus.Online : DeviceStatus.Offline, result.DisplayName, detail,
            IsAdded(result) ? UiText.Get("Im Widget", "In widget") : null);
    }

    async Task ScanAsync()
    {
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        rescan.Enabled = false;
        list.Items.Clear();
        int shown = 0;
        status.Text = UiText.Get("Suche läuft …", "Searching …");
        // Saved and checked before the search; empty = this computer's network.
        var wanted = networks.Text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).ToList();
        var invalid = wanted.Where(text => !NetworkScanner.TryParseNetwork(text, out _)).ToList();
        if (invalid.Count != 0)
        {
            status.Text = UiText.Get($"Ungültiges Netz: {invalid[0]} – Format 192.168.10.0/24 (/22 bis /30).",
                $"Invalid network: {invalid[0]} – format 192.168.10.0/24 (/22 to /30).");
            rescan.Enabled = true;
            return;
        }
        try { ScanNetworks.Save(wanted); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        // Devices appear as soon as they answer; names are filled in when they arrive.
        var live = new Progress<ScanResult>(found =>
        {
            if (token.IsCancellationRequested || IsDisposed || found.Address is not IPAddress address) return;
            for (int i = 0; i < list.Items.Count; i++)
                if (((ScanResult)list.Items[i]).Address?.Equals(address) == true)
                {
                    var known = (ScanResult)list.Items[i];
                    if (found.HostName != null && known.HostName != found.HostName) list.Items[i] = known with { HostName = found.HostName };
                    return;
                }
            uint key = NetworkScanner.SortKey(address);
            int at = 0;
            while (at < list.Items.Count && ((ScanResult)list.Items[at]).Address is IPAddress other && NetworkScanner.SortKey(other) < key) at++;
            list.Items.Insert(at, found);
            shown++;
        });
        var progress = new Progress<(int Phase, int Done, int Total)>(p =>
        {
            if (!token.IsCancellationRequested)
                status.Text = (shown == 0 ? "" : UiText.Get($"{shown} Geräte gefunden · ", $"{shown} devices found · ")) + p.Phase switch
                {
                    1 => UiText.Get($"Schritt 1 von 3 (Ping): {p.Done} von {p.Total} Adressen", $"Step 1 of 3 (ping): {p.Done} of {p.Total} addresses"),
                    2 => UiText.Get($"Schritt 2 von 3 (ARP): {p.Done} von {p.Total} Adressen", $"Step 2 of 3 (ARP): {p.Done} of {p.Total} addresses"),
                    _ => UiText.Get($"Schritt 3 von 3 (Namen): {p.Done} von {p.Total} Geräten", $"Step 3 of 3 (names): {p.Done} of {p.Total} devices")
                };
        });
        try
        {
            var results = await Task.Run(() => NetworkScanner.ScanAsync(wanted, progress, token, live), token);
            if (token.IsCancellationRequested || IsDisposed) return;
            // Final list: network cards grouped per computer, servers from the Hyper-V list added.
            var selected = (Selected as ScanResult)?.Address;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var result in results.OrderBy(r => r.Address is IPAddress a ? NetworkScanner.SortKey(a) : uint.MaxValue)) list.Items.Add(result);
            if (selected != null)
                for (int i = 0; i < list.Items.Count; i++)
                    if (((ScanResult)list.Items[i]).Addresses.Contains(selected)) { list.SelectedIndex = i; break; }
            list.EndUpdate();
            status.Text = results.Count == 0
                ? UiText.Get("Keine Geräte gefunden.", "No devices found.")
                : UiText.Get($"{results.Count} Geräte gefunden.", $"{results.Count} devices found.");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is NetworkInformationException or SocketException)
        {
            if (!IsDisposed) status.Text = UiText.Get("Suche fehlgeschlagen: ", "Search failed: ") + error.Message;
        }
        finally { if (!IsDisposed) rescan.Enabled = true; }
    }

    void AddSelected()
    {
        if (Selected is not ScanResult result) return;
        if (IsAdded(result))
        {
            status.Text = UiText.Get($"{result.DisplayName} ist schon im Widget.", $"{result.DisplayName} is already in the widget.");
            return;
        }
        var proposal = new Device
        {
            Name = result.DisplayName, Host = result.HostName ?? result.Address?.ToString() ?? "", Mac = string.Join(", ", result.Macs),
            Broadcast = result.Broadcast?.ToString() ?? "255.255.255.255",
            Kind = result.FromHyperV ? "server" : DeviceIcons.GuessKind(result.HostName)
        };
        using var dialog = new DeviceDialog(proposal, isNew: true);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
        add(dialog.Result);
        list.Invalidate();
        status.Text = UiText.Get($"{dialog.Result.Name} wurde zum Widget hinzugefügt.", $"{dialog.Result.Name} was added to the widget.");
    }
}

// Reads the Wake-on-LAN addresses saved by the Hyper-V server list ("SERVER=AA-BB-..., CC-DD-...").
static class HyperVList
{
    internal static List<(string Name, List<string> Macs)> Load()
    {
        var result = new List<(string, List<string>)>();
        if (Demo.Folder != null) return result;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string folder in new[] { "Hyper-V Serverliste", "Hyper-V Serverliste Beta" })
        {
            string path = Path.Combine(local, folder, "MAC-Adressen.txt");
            try
            {
                if (!File.Exists(path)) continue;
                foreach (string line in File.ReadAllLines(path))
                {
                    int split = line.IndexOf('=');
                    if (split <= 0 || line.TrimStart().StartsWith('#')) continue;
                    string name = line[..split].Trim();
                    var macs = WakeOnLan.Macs(line[(split + 1)..].Replace(' ', ','));
                    if (name.Length != 0 && macs.Count != 0 &&
                        !result.Any(entry => string.Equals(entry.Item1, name, StringComparison.OrdinalIgnoreCase)))
                        result.Add((name, macs));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return result;
    }
}

// Networks the search covers, one per line in scan-networks.txt next to the device list.
// No file or an empty list = only the network this computer is in.
static class ScanNetworks
{
    static string FilePath => Path.Combine(DeviceStore.Folder, "scan-networks.txt");

    internal static List<string> Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? File.ReadAllLines(FilePath).Select(line => line.Trim()).Where(line => line.Length != 0).ToList()
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static void Save(IEnumerable<string> networks)
    {
        Directory.CreateDirectory(DeviceStore.Folder);
        File.WriteAllLines(FilePath, networks.Select(network => NetworkScanner.TryParseNetwork(network, out string n) ? n : network));
    }
}
