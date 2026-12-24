using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;

sealed class Device
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Mac { get; set; } = "";
    public string Host { get; set; } = "";
    public string Broadcast { get; set; } = "255.255.255.255";
    public int Port { get; set; } = 9;
    public string Kind { get; set; } = "computer";
}

enum DeviceStatus { Unknown, Online, Offline, Waking }

// The settings window and the widget provider share this folder. Inside the package Windows
// redirects %LOCALAPPDATA%\WakeOnLanWidget into the package's LocalCache; a copy started
// without package identity (straight from the build folder, or by a child process) is pointed
// at that same LocalCache folder, so both always read the same device list.
static class DeviceStore
{
    internal static readonly string Folder = ResolveFolder();

    static string ResolveFolder()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string plain = Path.Combine(local, "WakeOnLanWidget");
        if (Demo.Folder != null) return Demo.Folder;
        if (PackageInfo.FamilyName() != null) return plain;
        try
        {
            // Development package or the Store package.
            string packages = Path.Combine(local, "Packages");
            string? packaged = Directory.GetDirectories(packages, "WakeOnLanWidget_*")
                .Concat(Directory.GetDirectories(packages, "*.WakeonLANWOL-WindowsWidget_*"))
                .Select(package => Path.Combine(package, "LocalCache", "Local", "WakeOnLanWidget"))
                .FirstOrDefault(Directory.Exists);
            return packaged ?? plain;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return plain; }
    }
    internal const string FileName = "devices.json";
    internal static readonly string FilePath = Path.Combine(Folder, FileName);
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    internal static List<Device> Load()
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(FilePath)) return [];
                var devices = JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(FilePath)) ?? [];
                return devices.Where(device => WakeOnLan.Macs(device.Mac).Count > 0).ToList();
            }
            catch (IOException) when (attempt < 3) { Thread.Sleep(100); }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return []; }
        }
    }

    internal static DateTime LastChange()
    {
        try { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    internal static void Save(IEnumerable<Device> devices)
    {
        Directory.CreateDirectory(Folder);
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(devices.ToList(), Options));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

static class WakeOnLan
{
    internal static bool TryNormalizeMac(string? text, out string mac)
    {
        mac = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        string trimmed = text.Trim();
        if (trimmed.Any(c => !Uri.IsHexDigit(c) && c is not (':' or '-' or '.' or ' '))) return false;
        string hex = new(trimmed.Where(Uri.IsHexDigit).ToArray());
        if (hex.Length != 12) return false;
        mac = string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2).ToUpperInvariant()));
        return true;
    }

    internal static byte[] MagicPacket(string mac)
    {
        if (!TryNormalizeMac(mac, out string normalized)) throw new FormatException($"Invalid MAC address: {mac}");
        byte[] address = normalized.Split(':').Select(part => Convert.ToByte(part, 16)).ToArray();
        var packet = new byte[102];
        for (int i = 0; i < 6; i++) packet[i] = 0xFF;
        for (int i = 0; i < 16; i++) Buffer.BlockCopy(address, 0, packet, 6 + i * 6, 6);
        return packet;
    }

    // One device may list several MAC addresses ("AA:..., BB:..."), for example a LAN and a Wi-Fi adapter.
    internal static bool TryNormalizeMacList(string? text, out string list)
    {
        list = "";
        var parts = (text ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var macs = new List<string>();
        foreach (string part in parts)
        {
            if (!TryNormalizeMac(part, out string mac)) return false;
            if (!macs.Contains(mac)) macs.Add(mac);
        }
        list = string.Join(", ", macs);
        return macs.Count > 0;
    }

    internal static List<string> Macs(string? text) =>
        (text ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => TryNormalizeMac(part, out string mac) ? mac : "").Where(mac => mac.Length != 0).Distinct().ToList();

    // Same as the Hyper-V server list: three rounds to 255.255.255.255 and to the broadcast address
    // of every network this PC is in, on ports 9 and 7, plus the device's own broadcast and port.
    internal static async Task SendAsync(Device device)
    {
        var targets = new HashSet<IPAddress> { IPAddress.Broadcast };
        if (IPAddress.TryParse(device.Broadcast, out var broadcast)) targets.Add(broadcast);
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(unicast.Address)) continue;
                    byte[] a = unicast.Address.GetAddressBytes(), m = unicast.IPv4Mask.GetAddressBytes(), b = new byte[4];
                    for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
                    targets.Add(new IPAddress(b));
                }
            }
        }
        catch (NetworkInformationException) { }
        var ports = new HashSet<int> { 9, 7 };
        if (device.Port is > 0 and <= 65535) ports.Add(device.Port);

        var packets = Macs(device.Mac).Select(MagicPacket).ToList();
        if (packets.Count == 0) throw new FormatException($"Invalid MAC address: {device.Mac}");
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        int sent = 0;
        Exception? last = null;
        for (int round = 0; round < 3; round++)
        {
            foreach (var packet in packets)
                foreach (var target in targets)
                    foreach (int port in ports)
                    {
                        try { await udp.SendAsync(packet, packet.Length, new IPEndPoint(target, port)); sent++; }
                        catch (SocketException error) { last = error; }
                    }
            await Task.Delay(120);
        }
        if (sent == 0) throw last ?? new SocketException();
    }

    // Reads the MAC address of a host that is currently on, so it does not have to be typed.
    // MAC addresses of every IPv4 address the host name resolves to (one per network card).
    internal static async Task<List<string>> LookupMacsAsync(string host)
    {
        try
        {
            var addresses = (await Dns.GetHostAddressesAsync(host.Trim()))
                .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork).Distinct().ToList();
            var macs = await Task.WhenAll(addresses.Select(address => LookupMacAsync(address.ToString())));
            return macs.OfType<string>().Distinct().ToList();
        }
        catch (Exception error) when (error is SocketException or ArgumentException) { return []; }
    }

    internal static async Task<string?> LookupMacAsync(string host)
    {
        try
        {
            var address = (await Dns.GetHostAddressesAsync(host.Trim()))
                .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork);
            if (address == null) return null;
            return await Task.Run(() =>
            {
                var mac = new byte[6];
                int length = mac.Length;
                uint destination = BitConverter.ToUInt32(address.GetAddressBytes(), 0);
                if (SendARP(destination, 0, mac, ref length) != 0 || length != 6) return null;
                return string.Join(":", mac.Select(b => b.ToString("X2")));
            });
        }
        catch (Exception error) when (error is SocketException or ArgumentException) { return null; }
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    static extern int SendARP(uint destination, uint source, byte[] macAddress, ref int length);
}

// Demo mode for screenshots: WOL_DEMO=<folder> uses the devices in that folder and made-up
// network data, so no real device, address or MAC address appears in a picture.
static class Demo
{
    internal static readonly string? Folder = Environment.GetEnvironmentVariable("WOL_DEMO") is { Length: > 0 } folder ? folder : null;
    internal static readonly HashSet<string> OnlineHosts = new(StringComparer.OrdinalIgnoreCase) { "192.168.1.20", "192.168.1.30", "192.168.1.31" };
}

static class Reachability
{
    internal static readonly TimeSpan WakeWindow = TimeSpan.FromMinutes(3);

    // Windows blocks ping by default, so a host also counts as online when one of these ports
    // accepts or actively refuses a connection (a refusal can only come from a running machine).
    static readonly int[] ProbePorts = [445, 3389, 22, 80, 443, 139, 5000, 8006];

    // null when the device has no host to check.
    internal static async Task<bool?> IsOnlineAsync(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return null;
        host = host.Trim();
        if (Demo.Folder != null) return Demo.OnlineHosts.Contains(host);
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 1000);
            if (reply.Status == IPStatus.Success) return true;
        }
        catch (Exception error) when (error is PingException or SocketException or InvalidOperationException or ArgumentException)
        {
        }
        return await AnyPortAnswersAsync(host);
    }

    static async Task<bool> AnyPortAnswersAsync(string host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
        var probes = ProbePorts.Select(async port =>
        {
            using var client = new TcpClient();
            try
            {
                await client.ConnectAsync(host, port, timeout.Token);
                return true;
            }
            catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionRefused) { return true; }
            catch (Exception) { return false; }
        }).ToList();
        while (probes.Count > 0)
        {
            var finished = await Task.WhenAny(probes);
            if (await finished)
            {
                timeout.Cancel();
                return true;
            }
            probes.Remove(finished);
        }
        return false;
    }

    internal static async Task<DeviceStatus> StatusAsync(Device device, DateTime? wakingUntil)
    {
        bool? online = await IsOnlineAsync(device.Host);
        if (online == true) return DeviceStatus.Online;
        if (wakingUntil > DateTime.UtcNow) return DeviceStatus.Waking;
        return online == null ? DeviceStatus.Unknown : DeviceStatus.Offline;
    }

    internal static string Describe(DeviceStatus status) => status switch
    {
        DeviceStatus.Online => UiText.Get("Online", "Online"),
        DeviceStatus.Offline => UiText.Get("Offline", "Offline"),
        DeviceStatus.Waking => UiText.Get("Wird gestartet…", "Starting…"),
        _ => UiText.Get("Status unbekannt", "Status unknown")
    };
}

static class PackageInfo
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetCurrentPackageFamilyName(ref int length, System.Text.StringBuilder? name);

    // Package family name of this process, or null when it runs without package identity.
    internal static string? FamilyName()
    {
        int length = 0;
        if (GetCurrentPackageFamilyName(ref length, null) != 122) return null; // 122 = buffer too small
        var name = new System.Text.StringBuilder(length);
        return GetCurrentPackageFamilyName(ref length, name) == 0 ? name.ToString() : null;
    }
}

// Backup file: {"App":"WakeOnLanWidget","Version":1,"Created":...,"Devices":[...]}. Device ids are
// kept, so widgets that hide certain devices still recognise them after a restore.
static class DeviceBackup
{
    sealed class File_
    {
        public string App { get; set; } = "WakeOnLanWidget";
        public int Version { get; set; } = 1;
        public DateTime Created { get; set; } = DateTime.Now;
        public List<Device> Devices { get; set; } = [];
    }

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    internal static void Write(string path, IEnumerable<Device> devices) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new File_ { Devices = devices.ToList() }, Options));

    // Accepts a backup file or a plain device list such as devices.json.
    internal static List<Device> Read(string path)
    {
        string json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);
        List<Device>? devices = document.RootElement.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<Device>>(json)
            : JsonSerializer.Deserialize<File_>(json)?.Devices;
        var valid = (devices ?? []).Where(device => WakeOnLan.Macs(device.Mac).Count > 0 && device.Name.Trim().Length > 0).ToList();
        if (valid.Count == 0) throw new FormatException(UiText.Get("keine Geräte gefunden", "no devices found"));
        foreach (var device in valid)
        {
            if (string.IsNullOrWhiteSpace(device.Id)) device.Id = Guid.NewGuid().ToString("N")[..8];
            WakeOnLan.TryNormalizeMacList(device.Mac, out string macs);
            device.Mac = macs;
        }
        return valid;
    }
}
