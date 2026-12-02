using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;

namespace Netak.Desktop.Services;

public record NetworkSnapshot(string? ActiveSsid, long TotalRxBytes, long TotalTxBytes, bool IsConnected);

public class WindowsNetworkService
{
    private static readonly Regex SsidRegex = new(@"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline | RegexOptions.Compiled);

    public NetworkSnapshot CaptureSnapshot()
    {
        string? ssid = GetConnectedWifiSsid();
        long rx = 0;
        long tx = 0;
        bool connected = false;

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                continue;

            bool isWifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            bool isEthernet = nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet;

            if (!isWifi && !isEthernet) continue;

            // If Wi-Fi SSID is detected, prioritize Wireless80211 counters
            if (!string.IsNullOrEmpty(ssid) && !isWifi) continue;

            var stats = nic.GetIPv4Statistics();
            rx += stats.BytesReceived;
            tx += stats.BytesSent;
            connected = true;

            if (string.IsNullOrEmpty(ssid) && isEthernet)
                ssid = "Ethernet (كيبل)";
        }

        return new NetworkSnapshot(connected ? ssid : null, rx, tx, connected);
    }

    public string? GetConnectedWifiSsid()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show interfaces",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            using var process = Process.Start(psi);
            if (process == null) return null;

            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(1500);

            // Check that state is connected
            if (!output.Contains("connected", StringComparison.OrdinalIgnoreCase) &&
                !output.Contains("متصل", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            foreach (Match m in SsidRegex.Matches(output))
            {
                string line = m.Value;
                if (line.Contains("BSSID", StringComparison.OrdinalIgnoreCase)) continue;
                string value = m.Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }
        catch
        {
            // Ignore transient wlan query errors
        }
        return null;
    }
}
