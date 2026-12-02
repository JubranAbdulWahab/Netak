namespace Netak.Core.Models;

public class DailyUsagePoint
{
    public DateTime Date { get; set; }
    public long BytesReceived { get; set; }
    public long BytesSent { get; set; }
    public long TotalBytes => BytesReceived + BytesSent;
}

public class UsageSummary
{
    public string NetworkSsid { get; set; } = string.Empty;
    public long TodayBytes { get; set; }
    public long WeekBytes { get; set; }
    public long MonthBytes { get; set; }
    public long AllTimeBytes { get; set; }
    public List<DailyUsagePoint> Last7Days { get; set; } = new();
}
