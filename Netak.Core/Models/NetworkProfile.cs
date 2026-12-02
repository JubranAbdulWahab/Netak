namespace Netak.Core.Models;

public class NetworkProfile
{
    public long Id { get; set; }
    public string Ssid { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool IsYemen4G { get; set; }
    public string? Yemen4GNumber { get; set; }
    public bool MeteredEnabled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
