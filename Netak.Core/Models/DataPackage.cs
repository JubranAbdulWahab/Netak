namespace Netak.Core.Models;

public class DataPackage
{
    public long Id { get; set; }
    public string NetworkSsid { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long TotalBytes { get; set; }
    public long ConsumedBytes { get; set; }
    public DateTime StartDate { get; set; } = DateTime.Now;
    public DateTime? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }

    public long RemainingBytes => Math.Max(0, TotalBytes - ConsumedBytes);

    public double UsedPercentage =>
        TotalBytes <= 0 ? 0 : Math.Clamp((double)ConsumedBytes / TotalBytes * 100.0, 0.0, 100.0);

    public double RemainingPercentage =>
        TotalBytes <= 0 ? 0 : Math.Clamp((double)RemainingBytes / TotalBytes * 100.0, 0.0, 100.0);
}
