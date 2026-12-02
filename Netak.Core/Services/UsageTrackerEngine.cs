using Netak.Core.Data;

namespace Netak.Core.Services;

public record UsageTickResult(string? ActiveSsid, long DeltaRx, long DeltaTx, double DownloadBytesPerSec, double UploadBytesPerSec);

/// <summary>
/// Tracks network traffic ticks safely across SSID switches, disconnects, and adapter resets.
/// Guarantees zero cross-contamination between networks (e.g. Jub vs الاسطوره).
/// </summary>
public class UsageTrackerEngine
{
    private readonly NetakDatabase _db;
    private string? _lastSsid;
    private long _lastRx = -1;
    private long _lastTx = -1;
    private DateTime _lastTickTime = DateTime.MinValue;

    public UsageTrackerEngine(NetakDatabase db)
    {
        _db = db;
    }

    public UsageTickResult ProcessTick(string? currentSsid, long totalInterfaceRx, long totalInterfaceTx, DateTime timestamp)
    {
        if (string.IsNullOrWhiteSpace(currentSsid))
        {
            // Disconnected: reset baseline so reconnection won't cause a bogus spike
            _lastSsid = null;
            _lastRx = -1;
            _lastTx = -1;
            _lastTickTime = timestamp;
            return new UsageTickResult(null, 0, 0, 0, 0);
        }

        string cleanSsid = currentSsid.Trim();

        // First reading or switched to a different Wi-Fi network
        if (_lastSsid == null || !string.Equals(_lastSsid, cleanSsid, StringComparison.OrdinalIgnoreCase) || _lastRx < 0)
        {
            _lastSsid = cleanSsid;
            _lastRx = totalInterfaceRx;
            _lastTx = totalInterfaceTx;
            _lastTickTime = timestamp;
            _db.EnsureNetworkExists(cleanSsid);
            return new UsageTickResult(cleanSsid, 0, 0, 0, 0);
        }

        long deltaRx = UsageCalculator.SafeDelta(_lastRx, totalInterfaceRx);
        long deltaTx = UsageCalculator.SafeDelta(_lastTx, totalInterfaceTx);

        double elapsedSec = Math.Max(0.1, (timestamp - _lastTickTime).TotalSeconds);

        _lastRx = totalInterfaceRx;
        _lastTx = totalInterfaceTx;
        _lastTickTime = timestamp;

        if (deltaRx > 0 || deltaTx > 0)
        {
            _db.RecordUsage(cleanSsid, deltaRx, deltaTx, timestamp);
        }

        return new UsageTickResult(
            cleanSsid,
            deltaRx,
            deltaTx,
            deltaRx / elapsedSec,
            deltaTx / elapsedSec);
    }
}
