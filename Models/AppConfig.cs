namespace SkyrimConfigMigrator.Models;

public class AppConfig
{
    public string OldDir { get; set; } = "";
    public string NewDir { get; set; } = "";
    public List<string> Extensions { get; set; } = new() { ".json", ".xml", ".ini", ".nlset" };
    public List<string> Exclusions { get; set; } = new();
}
