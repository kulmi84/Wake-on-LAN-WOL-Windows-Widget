using System.Text.Json;

// WakeOnLanWidget.exe --self-test [result file]: checks packet, MAC parsing, selection and card JSON
// without touching the network or the widget service. Exit code 0 means every check passed.
static class SelfTest
{
    internal static int Run()
    {
        var failures = new List<string>();
        void Check(bool condition, string name) { if (!condition) failures.Add(name); }

        var packet = WakeOnLan.MagicPacket("aa-bb-cc-dd-ee-ff");
        Check(packet.Length == 102, "packet length");
        Check(packet.Take(6).All(b => b == 0xFF), "packet header");
        Check(packet[6] == 0xAA && packet[11] == 0xFF && packet[96] == 0xAA && packet[101] == 0xFF, "packet body");

        Check(WakeOnLan.TryNormalizeMac("aabb.ccdd.eeff", out string mac) && mac == "AA:BB:CC:DD:EE:FF", "mac dotted");
        Check(!WakeOnLan.TryNormalizeMac("AA:BB:CC:DD:EE:FG", out _), "mac invalid char");
        Check(!WakeOnLan.TryNormalizeMac("AA:BB:CC", out _), "mac too short");
        Check(WakeOnLan.TryNormalizeMacList("aa-bb-cc-dd-ee-ff; 11:22:33:44:55:66, AA:BB:CC:DD:EE:FF", out string list) && list == "AA:BB:CC:DD:EE:FF, 11:22:33:44:55:66", "mac list");
        Check(!WakeOnLan.TryNormalizeMacList("AA:BB:CC:DD:EE:FF, kaputt", out _), "mac list invalid");

        var devices = new List<Device>
        {
            new() { Id = "a1", Name = "Büro-PC ${evil}", Mac = "AA:BB:CC:DD:EE:01" },
            new() { Id = "b2", Name = "NAS", Mac = "AA:BB:CC:DD:EE:02", Host = "nas.local" }
        };
        Check(WidgetProvider.Selection("", devices).SetEquals(["a1", "b2"]), "selection default");
        Check(WidgetProvider.Selection("none", devices).Count == 0, "selection none");
        Check(WidgetProvider.Selection("ids:b2", devices).SetEquals(["b2"]), "selection ids");
        Check(WidgetProvider.Selection("hide:a1|power", devices).SetEquals(["b2"]) && WidgetProvider.Selection("hide:", devices).Count == 2, "selection hide, new devices shown");

        foreach (bool compact in new[] { true, false })
        {
            var card = new WidgetCard(compact);
            card.Header(1, 2);
            card.AddDevice(devices[0], DeviceStatus.Offline);
            card.AddDevice(devices[1], DeviceStatus.Online);
            card.DeviceSettings(devices, new HashSet<string> { "a1" }, false);
            using var template = JsonDocument.Parse(card.Template);
            using var data = JsonDocument.Parse(card.Data);
            Check(template.RootElement.GetProperty("type").GetString() == "AdaptiveCard", "card type");
            Check(!card.Template.Contains("evil"), "card binds user text");
            Check(card.Data.Contains("${evil}") || card.Data.Contains("\\u0024{evil}"), "card data keeps name");
            Check(card.Template.Contains("\"verb\":\"wake\"") && card.Template.Contains("\"device\":\"a1\""), "wake action");
            Check(!card.Template.Contains("\"device\":\"b2\""), "no wake action for online device");
            Check(card.Template.Contains("selectAction") && card.Template.Contains("hostTheme"), "themed symbol buttons");
        }

        var both = new HashSet<string> { "a1", "b2" };
        var splitCard = new WidgetCard(false);
        splitCard.DeviceSettings(devices, both, false, capacity: 1);
        var wholeCard = new WidgetCard(false);
        wholeCard.DeviceSettings(devices, both, false, capacity: 2);
        Check(splitCard.Template.Contains("devicesMore") && !wholeCard.Template.Contains("devicesMore"), "settings line between visible and not visible");

        Check(WidgetProvider.Selection("ids:b2|power|notext", devices).SetEquals(["b2"]) && WidgetProvider.PowerEnabled("ids:b2|power|notext")
            && !WidgetProvider.LabelEnabled("ids:b2|power|notext") && WidgetProvider.LabelEnabled("ids:b2|power") && WidgetProvider.LabelEnabled("")
            && !WidgetProvider.PowerEnabled("ids:b2"), "power switch state");
        var powerCard = new WidgetCard(false);
        powerCard.AddDevice(devices[1], DeviceStatus.Online, power: true);
        Check(powerCard.Template.Contains("\"verb\":\"power-ask\"") && powerCard.Template.Contains("\"restart\":true"), "power buttons");
        var askCard = new WidgetCard(false);
        askCard.AddDevice(devices[1], DeviceStatus.Online, power: true, confirm: false);
        Check(askCard.Template.Contains("\"verb\":\"power-confirm\"") && askCard.Template.Contains("\"verb\":\"power-cancel\"")
            && !askCard.Template.Contains("power-ask"), "power confirmation");
        var offCard = new WidgetCard(false);
        offCard.AddDevice(devices[1], DeviceStatus.Online);
        Check(!offCard.Template.Contains("power-ask"), "power buttons off by default");

        Check(NetworkScanner.TryParseNetwork("192.168.10.77/24", out string net) && net == "192.168.10.0/24"
            && NetworkScanner.TryParseNetwork("10.0.0.5", out string single) && single == "10.0.0.0/24"
            && !NetworkScanner.TryParseNetwork("10.0.0.0/16", out _) && !NetworkScanner.TryParseNetwork("abc", out _), "scan networks");
        string backupFile = Path.Combine(Path.GetTempPath(), $"wol-backup-test-{Guid.NewGuid():N}.json");
        try
        {
            var original = new List<Device> { new() { Id = "c3", Name = "Server", Mac = "aa-bb-cc-dd-ee-03; 11:22:33:44:55:66", Host = "srv", Port = 7 } };
            DeviceBackup.Write(backupFile, original);
            var back = DeviceBackup.Read(backupFile);
            Check(back.Count == 1 && back[0].Id == "c3" && back[0].Mac == "AA:BB:CC:DD:EE:03, 11:22:33:44:55:66" && back[0].Port == 7, "backup round trip");
            File.WriteAllText(backupFile, "[{\"Id\":\"d4\",\"Name\":\"PC\",\"Mac\":\"AA:BB:CC:DD:EE:04\"}]");
            Check(DeviceBackup.Read(backupFile).Single().Id == "d4", "restore plain device list");
        }
        finally { File.Delete(backupFile); }

        string result = failures.Count == 0 ? "self-test passed" : "self-test failed: " + string.Join(", ", failures);
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "--self-test");
        if (index >= 0 && index + 1 < args.Length) File.WriteAllText(args[index + 1], result);
        Console.WriteLine(result);
        return failures.Count == 0 ? 0 : 1;
    }
}
