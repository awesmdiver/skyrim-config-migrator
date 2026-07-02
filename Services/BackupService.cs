using System.IO;

namespace SkyrimConfigMigrator.Services;

// Backs up a NEW-install file before it gets overwritten by a conflict resolution. Preserves the
// same relative-path structure under the backup session folder, and only ever backs up the
// TRUE original -- if the same file is saved more than once in one run, the first backup wins.
public static class BackupService
{
    public static string BackupFile(string newFilePath, string newRootDir, string backupSessionDir)
    {
        var relPath = Path.GetRelativePath(newRootDir, newFilePath);
        var backupPath = Path.Combine(backupSessionDir, relPath);
        var backupDirPath = Path.GetDirectoryName(backupPath)!;
        Directory.CreateDirectory(backupDirPath);

        if (!File.Exists(backupPath))
        {
            File.Copy(newFilePath, backupPath, overwrite: false);
        }

        return backupPath;
    }
}
