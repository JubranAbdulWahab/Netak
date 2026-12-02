using Netak.Core.Data;
using Netak.Core.Services;
using Xunit;

namespace Netak.Tests;

public class NetakCoreTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly NetakDatabase _db;

    public NetakCoreTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"netak_test_{Guid.NewGuid():N}.db");
        _db = new NetakDatabase(_tempDbPath);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_tempDbPath))
            File.Delete(_tempDbPath);
    }

    [Fact]
    public void SeedsDefaultNetworks_Jub_And_AlOstora()
    {
        var networks = _db.GetAllNetworks();
        Assert.Contains(networks, n => n.Ssid == "Jub" && n.IsYemen4G);
        Assert.Contains(networks, n => n.Ssid == "الاسطوره" && !n.IsYemen4G);
    }

    [Fact]
    public void NormalizeToEnglishDigits_ConvertsArabicIndicDigits()
    {
        string result = ByteFormatter.NormalizeToEnglishDigits("١٠٢٣٤٥٦٧٨");
        Assert.Equal("102345678", result);
    }

    [Fact]
    public void SafeDelta_HandlesCounterResetWithoutNegativeSpike()
    {
        Assert.Equal(500, UsageCalculator.SafeDelta(1000, 1500));
        Assert.Equal(0, UsageCalculator.SafeDelta(5000, 200)); // Adapter reset
    }

    [Fact]
    public void MultiNetworkIsolation_JubAndAlOstoraNeverMix()
    {
        var now = new DateTime(2026, 12, 2, 14, 0, 0);
        _db.RecordUsage("Jub", 500 * ByteFormatter.BytesPerMB, 0, now);
        _db.RecordUsage("الاسطوره", 200 * ByteFormatter.BytesPerMB, 0, now);

        var jubSummary = _db.GetUsageSummary("Jub", now);
        var ostoraSummary = _db.GetUsageSummary("الاسطوره", now);

        Assert.Equal(500 * ByteFormatter.BytesPerMB, jubSummary.TodayBytes);
        Assert.Equal(200 * ByteFormatter.BytesPerMB, ostoraSummary.TodayBytes);
    }

    [Fact]
    public void PackageTracking_15GB_DeductsAccuratelyAndArchivesOldPackage()
    {
        var pkg1 = _db.AddNewPackage("Jub", "باقة 15 غيغا", ByteFormatter.GigabytesToBytes(15));
        _db.RecordUsage("Jub", ByteFormatter.GigabytesToBytes(5.5), 0, DateTime.Now);

        var active = _db.GetActivePackage("Jub");
        Assert.NotNull(active);
        Assert.Equal(ByteFormatter.GigabytesToBytes(9.5), active!.RemainingBytes);

        // Adding a new package archives the previous one
        var pkg2 = _db.AddNewPackage("Jub", "باقة 25 غيغا", ByteFormatter.GigabytesToBytes(25));
        var history = _db.GetPackageHistory("Jub");
        Assert.Equal(2, history.Count);
        Assert.Single(history, p => p.IsActive);
        Assert.Equal(pkg2.Id, history.First(p => p.IsActive).Id);
    }

    [Fact]
    public void TrackerEngine_SwitchingNetworksDoesNotLeakBytes()
    {
        var tracker = new UsageTrackerEngine(_db);
        var t0 = new DateTime(2026, 12, 2, 10, 0, 0);

        // Baseline on Jub
        tracker.ProcessTick("Jub", 1000, 500, t0);
        // +4000 bytes on Jub
        var r1 = tracker.ProcessTick("Jub", 5000, 500, t0.AddSeconds(2));
        Assert.Equal(4000, r1.DeltaRx);

        // Switch to الاسطوره (baseline resets cleanly, 0 bytes leaked)
        var r2 = tracker.ProcessTick("الاسطوره", 9000, 1000, t0.AddSeconds(4));
        Assert.Equal(0, r2.DeltaRx);

        // +1500 bytes on الاسطوره
        var r3 = tracker.ProcessTick("الاسطوره", 10500, 1000, t0.AddSeconds(6));
        Assert.Equal(1500, r3.DeltaRx);

        Assert.Equal(4000, _db.GetUsageSummary("Jub", t0).TodayBytes);
        Assert.Equal(1500, _db.GetUsageSummary("الاسطوره", t0).TodayBytes);
    }

    [Fact]
    public void SyncActivePackageRemaining_UpdatesGaugeToOfficialBalance()
    {
        _db.AddNewPackage("Jub", "باقة 15 غيغا", ByteFormatter.GigabytesToBytes(15));
        _db.SyncActivePackageRemaining("Jub", ByteFormatter.GigabytesToBytes(9.4));

        var active = _db.GetActivePackage("Jub");
        Assert.NotNull(active);
        Assert.Equal(ByteFormatter.GigabytesToBytes(9.4), active!.RemainingBytes);
    }
}
