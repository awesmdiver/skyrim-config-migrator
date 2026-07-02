using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SkyrimConfigMigrator.Models;
using SkyrimConfigMigrator.Services;

namespace SkyrimConfigMigrator;

file static class DiffColors
{
    // Red/green reads as "no difference" to anyone with red-green color blindness (deuteranopia/
    // protanopia -- the most common form, ~8% of men), so we use blue/orange instead: one of the
    // few color pairs that stays distinguishable across every common form of color blindness.
    // Lines are also prefixed with -/+ (see FillRichTextBox) so the diff never depends on color alone.
    public static readonly SolidColorBrush Removed = new(Color.FromRgb(204, 224, 255)); // light blue
    public static readonly SolidColorBrush Added = new(Color.FromRgb(255, 224, 178));   // light orange
}

public partial class MainWindow : Window
{
    private readonly ObservableCollection<FileEntry> _conflicts = new();
    private readonly ObservableCollection<FileEntry> _copied = new();
    private readonly ObservableCollection<FileEntry> _skipped = new();
    private readonly ChangeLogService _changeLog = new();

    private DateTime _scanSessionTimestamp = DateTime.Now;
    private string? _backupSessionDir;
    private FileEntry? _selectedConflict;

    public MainWindow()
    {
        InitializeComponent();

        var config = ConfigService.Load();
        OldDirTextBox.Text = config.OldDir;
        NewDirTextBox.Text = config.NewDir;
        foreach (var ext in config.Extensions) ExtensionsListBox.Items.Add(ext);
        foreach (var excl in config.Exclusions) ExclusionsListBox.Items.Add(excl);
        UpdateListHeaders();

        ConflictsDataGrid.ItemsSource = _conflicts;
        CopiedDataGrid.ItemsSource = _copied;
        SkippedDataGrid.ItemsSource = _skipped;

        RefreshSummary();

        Closing += (_, _) => SaveCurrentConfig();
    }

    // ----- Directory pickers -----

    private void BrowseOldDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select OLD Skyrim directory" };
        if (Directory.Exists(OldDirTextBox.Text)) dlg.InitialDirectory = OldDirTextBox.Text;
        if (dlg.ShowDialog() == true) OldDirTextBox.Text = dlg.FolderName;
    }

    private void BrowseNewDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select NEW Skyrim directory" };
        if (Directory.Exists(NewDirTextBox.Text)) dlg.InitialDirectory = NewDirTextBox.Text;
        if (dlg.ShowDialog() == true) NewDirTextBox.Text = dlg.FolderName;
    }

    // ----- Extensions / exclusions list editing -----

    private void AddExtension_Click(object sender, RoutedEventArgs e)
    {
        var text = NewExtensionTextBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (!text.StartsWith('.')) text = "." + text;
        if (!ExtensionsListBox.Items.Cast<string>().Any(x => x.Equals(text, StringComparison.OrdinalIgnoreCase)))
            ExtensionsListBox.Items.Add(text);
        NewExtensionTextBox.Clear();
        UpdateListHeaders();
    }

    private void RemoveExtension_Click(object sender, RoutedEventArgs e)
    {
        if (ExtensionsListBox.SelectedItem != null) ExtensionsListBox.Items.Remove(ExtensionsListBox.SelectedItem);
        UpdateListHeaders();
    }

    private void AddExclusion_Click(object sender, RoutedEventArgs e)
    {
        var text = NewExclusionTextBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (!ExclusionsListBox.Items.Cast<string>().Any(x => x.Equals(text, StringComparison.OrdinalIgnoreCase)))
            ExclusionsListBox.Items.Add(text);
        NewExclusionTextBox.Clear();
        UpdateListHeaders();
    }

    private void RemoveExclusion_Click(object sender, RoutedEventArgs e)
    {
        if (ExclusionsListBox.SelectedItem != null) ExclusionsListBox.Items.Remove(ExclusionsListBox.SelectedItem);
        UpdateListHeaders();
    }

    // Lets the user pick any folder under Old (not just a top-level name) -- e.g. Data\Textures --
    // and adds it as a path relative to Old, which ScanService matches at whatever depth it occurs.
    private void BrowseExclusion_Click(object sender, RoutedEventArgs e)
    {
        var oldDir = OldDirTextBox.Text.Trim();
        if (!Directory.Exists(oldDir))
        {
            MessageBox.Show(this, "Set the Old Skyrim Directory first, then browse to pick a folder under it to exclude.", "Skyrim Config Migrator");
            return;
        }

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select a folder under the Old directory to exclude",
            InitialDirectory = oldDir
        };
        if (dlg.ShowDialog() != true) return;

        var relPath = Path.GetRelativePath(oldDir, dlg.FolderName);
        if (relPath.StartsWith("..") || relPath == ".")
        {
            MessageBox.Show(this, "Please select a folder that's inside the Old Skyrim Directory.", "Skyrim Config Migrator");
            return;
        }

        if (!ExclusionsListBox.Items.Cast<string>().Any(x => x.Equals(relPath, StringComparison.OrdinalIgnoreCase)))
            ExclusionsListBox.Items.Add(relPath);
        UpdateListHeaders();
    }

    private void UpdateListHeaders()
    {
        ExtensionsHeaderText.Text = $"File extensions to search for ({ExtensionsListBox.Items.Count})";
        ExclusionsHeaderText.Text = $"Folders to skip (relative to Old dir) ({ExclusionsListBox.Items.Count})";
    }

    // ----- Scan -----

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        var oldDir = OldDirTextBox.Text.Trim();
        var newDir = NewDirTextBox.Text.Trim();

        if (!Directory.Exists(oldDir)) { MessageBox.Show(this, "Old directory not found.", "Skyrim Config Migrator"); return; }
        if (!Directory.Exists(newDir)) { MessageBox.Show(this, "New directory not found.", "Skyrim Config Migrator"); return; }
        if (string.Equals(Path.GetFullPath(oldDir), Path.GetFullPath(newDir), StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Old and new directories are the same path.", "Skyrim Config Migrator");
            return;
        }

        ScanButton.IsEnabled = false;
        _conflicts.Clear();
        _copied.Clear();
        _skipped.Clear();
        _changeLog.Entries.Clear();
        _backupSessionDir = null;
        _scanSessionTimestamp = DateTime.Now;
        OldContentBox.Document.Blocks.Clear();
        NewContentBox.Document.Blocks.Clear();
        _selectedConflict = null;

        StatusTextBlock.Text = "Scanning...";
        ScanProgressBar.IsIndeterminate = true;

        var extensions = ExtensionsListBox.Items.Cast<string>().ToList();
        var exclusions = ExclusionsListBox.Items.Cast<string>().ToList();
        var progress = new Progress<string>(msg => StatusTextBlock.Text = msg);

        List<FileEntry> results;
        try
        {
            results = await Task.Run(() => ScanService.Scan(oldDir, newDir, extensions, exclusions, progress));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Scan failed: {ex.Message}", "Skyrim Config Migrator");
            ScanButton.IsEnabled = true;
            ScanProgressBar.IsIndeterminate = false;
            return;
        }

        ScanProgressBar.IsIndeterminate = false;

        int copiedCount = 0, errorCount = 0;
        foreach (var entry in results)
        {
            switch (entry.Status)
            {
                case FileStatus.Copied:
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(entry.NewFullPath)!);
                        File.Copy(entry.OldFullPath, entry.NewFullPath, overwrite: false);
                        _copied.Add(entry);
                        _changeLog.Add("Copied (new file)", entry.RelativePath);
                        copiedCount++;
                    }
                    catch (Exception ex)
                    {
                        entry.Status = FileStatus.Error;
                        _changeLog.Add("Error copying", entry.RelativePath, ex.Message);
                        errorCount++;
                    }
                    break;

                case FileStatus.SkippedIdentical:
                    _skipped.Add(entry);
                    _changeLog.Add("Skipped (identical)", entry.RelativePath);
                    break;

                case FileStatus.ConflictUnresolved:
                    _conflicts.Add(entry);
                    _changeLog.Add("Conflict found", entry.RelativePath, "needs review");
                    break;

                case FileStatus.Error:
                    _changeLog.Add("Error reading/comparing", entry.RelativePath, entry.Note);
                    errorCount++;
                    break;
            }
        }

        RefreshSummary();
        StatusTextBlock.Text = $"Scan complete. {copiedCount} copied, {_skipped.Count} identical, {_conflicts.Count} conflicts"
            + (errorCount > 0 ? $", {errorCount} errors" : "") + ".";
        ScanButton.IsEnabled = true;

        SaveCurrentConfig();
    }

    // ----- Conflict viewer -----

    private void ConflictsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = ConflictsDataGrid.SelectedItems.Cast<FileEntry>().ToList();
        if (selected.Count == 1)
        {
            _selectedConflict = selected[0];
            LoadConflictIntoViewer(_selectedConflict);
        }
        else
        {
            _selectedConflict = null;
            ShowMultiSelectHint(selected.Count);
        }
    }

    private void ShowMultiSelectHint(int selectedCount)
    {
        OldContentBox.Document.Blocks.Clear();
        NewContentBox.Document.Blocks.Clear();
        NewContentBox.IsReadOnly = true;
        var msg = selectedCount == 0
            ? "(No file selected. Select a row to view/edit its diff here, or select multiple rows for a bulk action above.)"
            : $"({selectedCount} files selected. Use \"Copy Old -> New for Selected\" or \"Leave Selected As-Is\" above, " +
              "or select exactly one file to view/edit its diff here.)";
        OldContentBox.Document.Blocks.Add(new Paragraph(new Run(msg)));
    }

    private void LoadConflictIntoViewer(FileEntry? entry)
    {
        OldContentBox.Document.Blocks.Clear();
        NewContentBox.Document.Blocks.Clear();
        NewContentBox.IsReadOnly = false;
        if (entry == null) return;

        bool oldReadable = TryReadText(entry.OldFullPath, out var oldText);
        bool newReadable = TryReadText(entry.NewFullPath, out var newText);
        if (!oldReadable || !newReadable)
        {
            OldContentBox.Document.Blocks.Add(new Paragraph(new Run(
                "(Cannot display as text -- file is binary or larger than 3 MB. " +
                "Use \"Copy Old Content -> New Editor\" to stage a full replacement, then Save.)")));
            NewContentBox.IsReadOnly = true;
            return;
        }

        entry.OriginalOldText = oldText;
        entry.OriginalNewText = newText;
        RenderDiff(oldText, newText);
    }

    private void RenderDiff(string oldText, string newText)
    {
        var (oldLines, newLines) = DiffService.ComputeDiff(oldText, newText);
        // Old is read-only, so it can safely carry a "- "/"+ " text prefix alongside the color --
        // color-blind users get an unambiguous signal there. New is the editable Save target, so
        // it stays color-only: baking prefix characters into editable text would corrupt the file
        // if the user hits Save without first replacing the content via "Copy Old -> New Editor".
        FillRichTextBox(OldContentBox, oldLines, includePrefix: true);
        FillRichTextBox(NewContentBox, newLines, includePrefix: false);
    }

    private static void FillRichTextBox(RichTextBox box, List<DiffService.DiffLine> lines, bool includePrefix)
    {
        box.Document.Blocks.Clear();
        var para = new Paragraph { Margin = new Thickness(0) };
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var (prefix, background) = line.Status switch
            {
                DiffService.DiffStatus.Removed => ("- ", (Brush)DiffColors.Removed),
                DiffService.DiffStatus.Added => ("+ ", (Brush)DiffColors.Added),
                _ => ("  ", Brushes.Transparent)
            };
            var text = includePrefix ? prefix + line.Text : line.Text;
            var run = new Run(text) { Background = background };
            para.Inlines.Add(run);
            if (i < lines.Count - 1) para.Inlines.Add(new LineBreak());
        }
        box.Document.Blocks.Add(para);
    }

    private void CopyOldToNewEditor_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedConflict == null) return;
        if (!TryReadText(_selectedConflict.OldFullPath, out var oldText))
        {
            MessageBox.Show(this, "Old file cannot be read as text.", "Skyrim Config Migrator");
            return;
        }
        NewContentBox.IsReadOnly = false;
        SetPlainText(NewContentBox, oldText);
    }

    private void RefreshHighlighting_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedConflict?.OriginalOldText == null) return;
        var currentNewText = GetPlainText(NewContentBox);
        RenderDiff(_selectedConflict.OriginalOldText, currentNewText);
    }

    private void SaveConflict_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedConflict == null) return;
        var entry = _selectedConflict;
        var newDir = NewDirTextBox.Text.Trim();

        try
        {
            var backupDir = GetOrCreateBackupSessionDir();
            var backupPath = BackupService.BackupFile(entry.NewFullPath, newDir, backupDir);

            var newText = GetPlainText(NewContentBox);
            File.WriteAllText(entry.NewFullPath, newText);

            entry.Status = FileStatus.ConflictResolved;
            entry.BackupPath = backupPath;
            _changeLog.Add("Conflict resolved (saved)", entry.RelativePath, $"backup: {backupPath}");

            RefreshSummary();
            StatusTextBlock.Text = $"Saved {entry.RelativePath}. Original backed up to {backupPath}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to save: {ex.Message}", "Skyrim Config Migrator");
        }
    }

    private void SkipConflict_Click(object sender, RoutedEventArgs e)
    {
        var selected = ConflictsDataGrid.SelectedItems.Cast<FileEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Select one or more files first.", "Skyrim Config Migrator");
            return;
        }

        foreach (var entry in selected)
        {
            entry.Status = FileStatus.ConflictLeftAsIs;
            _changeLog.Add("Conflict left as-is", entry.RelativePath);
        }

        RefreshSummary();
        StatusTextBlock.Text = $"Left {selected.Count} file(s) as-is.";
    }

    // Bulk action: for every selected conflict, back up the current New file (once per file per
    // session) then overwrite it with the Old file's bytes directly -- no editor/diff review per
    // file. For "I already know I want to take the old version of these N files" cases.
    private void BulkCopyOldToNewSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = ConflictsDataGrid.SelectedItems.Cast<FileEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Select one or more files first.", "Skyrim Config Migrator");
            return;
        }

        var newDir = NewDirTextBox.Text.Trim();
        int ok = 0, failed = 0;

        foreach (var entry in selected)
        {
            try
            {
                var backupDir = GetOrCreateBackupSessionDir();
                var backupPath = BackupService.BackupFile(entry.NewFullPath, newDir, backupDir);

                File.Copy(entry.OldFullPath, entry.NewFullPath, overwrite: true);

                var newInfo = new FileInfo(entry.NewFullPath);
                entry.NewSize = newInfo.Length;
                entry.NewModified = newInfo.LastWriteTime;
                entry.Status = FileStatus.ConflictResolved;
                entry.BackupPath = backupPath;
                _changeLog.Add("Conflict resolved (bulk copy old -> new)", entry.RelativePath, $"backup: {backupPath}");
                ok++;
            }
            catch (Exception ex)
            {
                _changeLog.Add("Error saving (bulk)", entry.RelativePath, ex.Message);
                failed++;
            }
        }

        RefreshSummary();
        StatusTextBlock.Text = $"Bulk copy: {ok} file(s) overwritten with the old version" + (failed > 0 ? $", {failed} failed (see changelog)" : "") + ".";
    }

    private string GetOrCreateBackupSessionDir()
    {
        if (_backupSessionDir == null)
        {
            _backupSessionDir = Path.Combine(AppContext.BaseDirectory, "Backups", _scanSessionTimestamp.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(_backupSessionDir);
        }
        return _backupSessionDir;
    }

    // ----- Text helpers -----

    private static bool TryReadText(string path, out string text)
    {
        text = "";
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 3 * 1024 * 1024) return false;

            var bytes = File.ReadAllBytes(path);
            int checkLen = Math.Min(8000, bytes.Length);
            for (int i = 0; i < checkLen; i++)
                if (bytes[i] == 0) return false; // crude binary sniff

            text = System.Text.Encoding.UTF8.GetString(bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void SetPlainText(RichTextBox box, string text)
    {
        box.Document.Blocks.Clear();
        box.Document.Blocks.Add(new Paragraph(new Run(text)));
    }

    private static string GetPlainText(RichTextBox box)
    {
        var range = new TextRange(box.Document.ContentStart, box.Document.ContentEnd);
        var text = range.Text;
        if (text.EndsWith(Environment.NewLine)) text = text[..^Environment.NewLine.Length];
        else if (text.EndsWith("\n")) text = text[..^1];
        return text;
    }

    // ----- Summary / changelog -----

    private void RefreshSummary()
    {
        ConflictsTab.Header = $"Conflicts ({_conflicts.Count(c => c.Status == FileStatus.ConflictUnresolved)} pending / {_conflicts.Count} total)";
        CopiedTab.Header = $"Copied ({_copied.Count})";
        SkippedTab.Header = $"Skipped - Identical ({_skipped.Count})";
        SummaryTextBox.Text = _changeLog.BuildSummaryText(OldDirTextBox.Text.Trim(), NewDirTextBox.Text.Trim());
    }

    private void SaveChangelog_Click(object sender, RoutedEventArgs e)
    {
        var logsDir = Path.Combine(AppContext.BaseDirectory, "Logs");
        var path = _changeLog.SaveToDisk(logsDir, OldDirTextBox.Text.Trim(), NewDirTextBox.Text.Trim());
        ChangelogSavedTextBlock.Text = $"Saved to {path}";
    }

    private void OpenBackupsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(Path.Combine(AppContext.BaseDirectory, "Backups"));

    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(Path.Combine(AppContext.BaseDirectory, "Logs"));

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }

    // ----- Config persistence -----

    private void SaveCurrentConfig()
    {
        var cfg = new AppConfig
        {
            OldDir = OldDirTextBox.Text.Trim(),
            NewDir = NewDirTextBox.Text.Trim(),
            Extensions = ExtensionsListBox.Items.Cast<string>().ToList(),
            Exclusions = ExclusionsListBox.Items.Cast<string>().ToList()
        };
        ConfigService.Save(cfg);
    }
}
