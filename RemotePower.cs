using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;

// Shut down or restart a Windows computer, as the Hyper-V server list does it: first
// Win32_OperatingSystem.Win32ShutdownTracker over CIM/WinRM, then Stop-/Restart-Computer via
// Invoke-Command. Needs WinRM on the target and an administrator account there.
static class RemotePower
{
    // null = done, otherwise a message for the user.
    internal static async Task<string?> RunAsync(Device device, bool restart)
    {
        string host = device.Host.Trim();
        if (host.Length == 0)
            return UiText.Get($"Für {device.Name} ist kein Host / keine IP eingetragen.", $"No host / IP is set for {device.Name}.");
        if (!Regex.IsMatch(host, @"^[A-Za-z0-9._-]+$"))
            return UiText.Get("Ungültiger Host-Name.", "Invalid host name.");
        if (IsThisComputer(host))
            return UiText.Get("Das ist dieser PC.", "This is this PC.");

        string flags = restart ? "6" : "12"; // 6 = forced restart, 12 = forced power off
        string script =
            "$ErrorActionPreference='Stop';$ok=$false;" +
            $"try{{$r=Invoke-CimMethod -ComputerName '{host}' -ClassName Win32_OperatingSystem -MethodName Win32ShutdownTracker " +
            "-Arguments @{Timeout=[uint32]0;Comment='Wake on LAN Widget (' + $env:COMPUTERNAME + ')';ReasonCode=[uint32]0;Flags=[int32]" + flags + "} -OperationTimeoutSec 30;" +
            "if($r.ReturnValue -eq 0){$ok=$true}}catch{};" +
            $"if(-not $ok){{try{{Invoke-Command -ComputerName '{host}' -ScriptBlock {{{(restart ? "Restart-Computer -Force" : "Stop-Computer -Force")}}}}}" +
            "catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}}";

        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start)!;
            var errorText = process.StandardError.ReadToEndAsync();
            _ = process.StandardOutput.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                return UiText.Get($"{device.Name} antwortet nicht (Zeitüberschreitung).", $"{device.Name} does not respond (timeout).");
            }
            if (process.ExitCode == 0) return null;
            string detail = (await errorText).Trim();
            return UiText.Get($"{device.Name} ließ sich nicht steuern. WinRM und Administratorrechte nötig.",
                $"Could not control {device.Name}. WinRM and administrator rights are needed.")
                + (detail.Length != 0 ? " " + detail.Split('\n')[0].Trim() : "");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return error.Message;
        }
    }

    static bool IsThisComputer(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
            || host.StartsWith(Environment.MachineName + ".", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Any(unicast => unicast.Address.Equals(address));
        }
        catch (NetworkInformationException) { return false; }
    }
}
