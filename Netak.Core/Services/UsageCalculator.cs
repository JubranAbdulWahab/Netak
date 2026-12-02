using Netak.Core.Models;

namespace Netak.Core.Services;

public static class UsageCalculator
{
    /// <summary>
    /// Safely calculates byte delta between two interface counter snapshots.
    /// Returns 0 if the network adapter reset or reconnected (current < previous).
    /// </summary>
    public static long SafeDelta(long previousCounter, long currentCounter)
    {
        if (previousCounter < 0 || currentCounter < 0) return 0;
        if (currentCounter < previousCounter) return 0;
        return currentCounter - previousCounter;
    }

    /// <summary>
    /// Estimates how many days the active package will last based on average daily consumption.
    /// Returns null if there is not enough usage data yet.
    /// </summary>
    public static double? EstimateDaysRemaining(DataPackage? package, long weekBytes, int activeDaysCount = 7)
    {
        if (package == null || !package.IsActive || package.RemainingBytes <= 0)
            return 0;

        int days = Math.Max(1, activeDaysCount);
        double avgDailyBytes = (double)weekBytes / days;

        if (avgDailyBytes < ByteFormatter.BytesPerMB)
            return null;

        return Math.Round(package.RemainingBytes / avgDailyBytes, 1);
    }
}
