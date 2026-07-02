using System.IO;
using SkyrimConfigMigrator.Models;

namespace SkyrimConfigMigrator.Services;

// Classifies files under the old install by extension against their counterpart in the new
// install. Does NOT write anything to disk -- copying missing files is the caller's job, so the
// UI thread controls exactly when disk I/O happens.
public static class ScanService
{
    public static List<FileEntry> Scan(
        string oldDir,
        string newDir,
        List<string> extensions,
        List<string> exclusions,
        IProgress<string>? progress = null)
    {
        var extSet = new HashSet<string>(
            extensions.Select(e => e.StartsWith('.') ? e : "." + e),
            StringComparer.OrdinalIgnoreCase);
        var exclSet = new HashSet<string>(exclusions, StringComparer.OrdinalIgnoreCase);

        var results = new List<FileEntry>();
        int scanned = 0;

        foreach (var file in EnumerateFiles(oldDir, exclSet))
        {
            scanned++;
            if (scanned % 500 == 0) progress?.Report($"Scanned {scanned} files...");

            var ext = Path.GetExtension(file);
            if (!extSet.Contains(ext)) continue;

            var relPath = Path.GetRelativePath(oldDir, file);
            var newPath = Path.Combine(newDir, relPath);

            FileInfo oldInfo;
            try { oldInfo = new FileInfo(file); }
            catch { continue; }

            var entry = new FileEntry
            {
                RelativePath = relPath,
                OldFullPath = file,
                NewFullPath = newPath,
                OldSize = oldInfo.Length,
                OldModified = oldInfo.LastWriteTime
            };

            if (!File.Exists(newPath))
            {
                entry.Status = FileStatus.Copied;
            }
            else
            {
                try
                {
                    var newInfo = new FileInfo(newPath);
                    entry.NewSize = newInfo.Length;
                    entry.NewModified = newInfo.LastWriteTime;
                    entry.Status = FilesAreIdentical(file, newPath)
                        ? FileStatus.SkippedIdentical
                        : FileStatus.ConflictUnresolved;
                }
                catch (Exception ex)
                {
                    entry.Status = FileStatus.Error;
                    entry.Note = ex.Message;
                }
            }

            results.Add(entry);
        }

        progress?.Report($"Scan finished: {results.Count} matching files.");
        return results;
    }

    private static bool FilesAreIdentical(string a, string b)
    {
        var infoA = new FileInfo(a);
        var infoB = new FileInfo(b);
        if (infoA.Length != infoB.Length) return false;
        var ba = File.ReadAllBytes(a);
        var bb = File.ReadAllBytes(b);
        return ba.AsSpan().SequenceEqual(bb);
    }

    // Iterative traversal (no recursion depth limit). Exclusions only apply to folders
    // immediately under the root -- e.g. "tools" skips old-root\tools\**, not a folder
    // named "tools" nested somewhere inside Data\.
    private static IEnumerable<string> EnumerateFiles(string root, HashSet<string> topLevelExclusions)
    {
        var dirs = new Stack<string>();
        dirs.Push(root);

        while (dirs.Count > 0)
        {
            var dir = dirs.Pop();
            string[] subDirs;
            string[] files;
            try
            {
                subDirs = Directory.GetDirectories(dir);
                files = Directory.GetFiles(dir);
            }
            catch
            {
                continue;
            }

            foreach (var f in files) yield return f;

            foreach (var sd in subDirs)
            {
                if (dir == root && topLevelExclusions.Contains(Path.GetFileName(sd)))
                    continue;
                dirs.Push(sd);
            }
        }
    }
}
