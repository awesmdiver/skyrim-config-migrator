namespace SkyrimConfigMigrator.Models;

public class ChangeLogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Action { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public string Detail { get; set; } = "";
}
