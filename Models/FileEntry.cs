using System.ComponentModel;

namespace SkyrimConfigMigrator.Models;

public enum FileStatus
{
    Copied,
    SkippedIdentical,
    ConflictUnresolved,
    ConflictResolved,
    ConflictLeftAsIs,
    Error
}

public class FileEntry : INotifyPropertyChanged
{
    public string RelativePath { get; set; } = "";
    public string OldFullPath { get; set; } = "";
    public string NewFullPath { get; set; } = "";
    public long OldSize { get; set; }
    public DateTime OldModified { get; set; }
    public string Note { get; set; } = "";
    public string? BackupPath { get; set; }

    // Cached text content, set when a conflict is loaded into the viewer. Lets
    // "Refresh Highlighting" re-diff against the original old/new text without re-reading disk.
    public string? OriginalOldText { get; set; }
    public string? OriginalNewText { get; set; }

    private FileStatus _status;
    public FileStatus Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(StatusDisplay)); }
    }

    private long _newSize;
    public long NewSize
    {
        get => _newSize;
        set { _newSize = value; OnPropertyChanged(nameof(NewSize)); }
    }

    private DateTime _newModified;
    public DateTime NewModified
    {
        get => _newModified;
        set { _newModified = value; OnPropertyChanged(nameof(NewModified)); }
    }

    public string StatusDisplay => Status switch
    {
        FileStatus.ConflictUnresolved => "Needs review",
        FileStatus.ConflictResolved => "Resolved (saved)",
        FileStatus.ConflictLeftAsIs => "Left as-is",
        FileStatus.Copied => "Copied",
        FileStatus.SkippedIdentical => "Identical",
        FileStatus.Error => "Error",
        _ => Status.ToString()
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
