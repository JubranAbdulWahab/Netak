using System.Diagnostics;
using System.Net.NetworkInformation;

namespace Netak.Desktop.Services;

public record TrafficSample(long DeltaBytes, long DownloadBytesPerSec, long UploadBytesPerSec, string AdapterName);

public class AccurateTrafficReader
{
    private readonly Dictionary<string, (long Rx, long Tx)> _lastCounters = new();
    private DateTime _lastSampleTime = DateTime.UtcNow;

    private static readonly string[] IgnoredAdapterKeywords =
    {
        "vmware", "virtualbox", "vbox", "hyper-v", "vethernet",
        "loopback", "teredo", "isatap", "bluetooth", "pseudo", "wsl"
    };

    public TrafficSample ReadDelta()
    {
        var now = DateTime.UtcNow;
        double elapsedSeconds = Math.Max(0.1, (now - _lastSampleTime).TotalSeconds);
        _lastSampleTime = now;

        long totalDeltaRx = 0;
        long totalDeltaTx = 0;
        string activeAdapterName = "ط؛ظٹط± ظ…طھطµظ„";

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (!IsPhysicalActiveAdapter(ni))
                continue;

            var stats = ni.GetIPStatistics();
            long currentRx = stats.BytesReceived;
            long currentTx = stats.BytesSent;

            if (_lastCounters.TryGetValue(ni.Id, out var prev))
            {
                long deltaRx = currentRx >= prev.Rx ? currentRx - prev.Rx : 0;
                long deltaTx = currentTx >= prev.Tx ? currentTx - prev.Tx : 0;

                totalDeltaRx += deltaRx;
                totalDeltaTx += deltaTx;
            }

            _lastCounters[ni.Id] = (currentRx, currentTx);
            activeAdapterName = ni.Name;
        }

        long totalDelta = totalDeltaRx + totalDeltaTx;
        long downSpeed = (long)(totalDeltaRx / elapsedSeconds);
        long upSpeed = (long)(totalDeltaTx / elapsedSeconds);

        return new TrafficSample(totalDelta, downSpeed, upSpeed, activeAdapterName);
    }

    private static bool IsPhysicalActiveAdapter(NetworkInterface ni)
    {
        if (ni.OperationalStatus != OperationalStatus.Up)
            return false;

        if (ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
            ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet)
            return false;

        string desc = $"{ni.Name} {ni.Description}".ToLowerInvariant();
        foreach (var keyword in IgnoredAdapterKeywords)
        {
            if (desc.Contains(keyword))
                return false;
        }

        return true;
    }
}

public class WindowsNetworkService
{
    private readonly AccurateTrafficReader _reader = new();

    public TrafficSample GetCurrentSample() => _reader.ReadDelta();

    public string GetActiveWifiSsid()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show interfaces",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return string.Empty;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(1500);

            foreach (var line in output.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = trimmed.IndexOf(':');
                    if (idx > 0 && idx + 1 < trimmed.Length)
                        return trimmed[(idx + 1)..].Trim();
                }
            }
        }
        catch { }
        return string.Empty;
    }
}