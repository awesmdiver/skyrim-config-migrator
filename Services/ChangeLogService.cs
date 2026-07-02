using System.IO;
using System.Text;
using SkyrimConfigMigrator.Models;

namespace SkyrimConfigMigrator.Services;

public class ChangeLogService
{
    public List<ChangeLogEntry> Entries { get; } = new();

    public void Add(string action, string relativePath, string detail = "")
        => Entries.Add(new ChangeLogEntry { Action = action, RelativePath = relativePath, Detail = detail });

    public string BuildSummaryText(string oldDir, string newDir)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Skyrim Config Migrator - Changelog");
        sb.AppendLine($"Run: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Old dir: {oldDir}");
        sb.AppendLine($"New dir: {newDir}");
        sb.AppendLine(new string('-', 60));

        if (Entries.Count == 0)
        {
            sb.AppendLine();
            sb.AppendLine("(No actions yet -- run a scan first.)");
            return sb.ToString();
        }

        foreach (var group in Entries.GroupBy(e => e.Action))
        {
            sb.AppendLine();
            sb.AppendLine($"{group.Key} ({group.Count()}):");
            foreach (var e in group.OrderBy(e => e.RelativePath))
            {
                sb.AppendLine($"  {e.RelativePath}" + (string.IsNullOrEmpty(e.Detail) ? "" : $"   [{e.Detail}]"));
            }
        }

        return sb.ToString();
    }

    public string SaveToDisk(string logsDir, string oldDir, string newDir)
    {
        Directory.CreateDirectory(logsDir);
        var path = Path.Combine(logsDir, $"changelog_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        File.WriteAllText(path, BuildSummaryText(oldDir, newDir));
        return path;
    }
}
