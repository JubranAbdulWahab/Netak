namespace Netak.Core.Models;

public class BlockedAppItem
{
    public long Id { get; set; }
    public string AppName { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string FirewallRuleName { get; set; } = string.Empty;
    public bool IsBlocked { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
