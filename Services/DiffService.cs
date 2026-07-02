namespace SkyrimConfigMigrator.Services;

// Simple line-based diff (classic LCS/dynamic-programming approach). Each side gets back its own
// list of lines tagged Same/Added/Removed for highlighting -- this is a split view, not an
// aligned/padded side-by-side diff, which is enough to spot differences at a glance without the
// complexity of row alignment.
public static class DiffService
{
    public enum DiffStatus { Same, Added, Removed }
    public record DiffLine(string Text, DiffStatus Status);

    // Above this many lines on either side, skip the O(n*m) DP (memory/time) and just show
    // both files unhighlighted -- still fully viewable, just no line-level color coding.
    private const int MaxLinesForDiff = 2000;

    public static (List<DiffLine> oldLines, List<DiffLine> newLines) ComputeDiff(string oldText, string newText)
    {
        var a = SplitLines(oldText);
        var b = SplitLines(newText);

        if (a.Length > MaxLinesForDiff || b.Length > MaxLinesForDiff)
        {
            return (
                a.Select(l => new DiffLine(l, DiffStatus.Same)).ToList(),
                b.Select(l => new DiffLine(l, DiffStatus.Same)).ToList());
        }

        int n = a.Length, m = b.Length;
        var dp = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);

        var oldResult = new List<DiffLine>();
        var newResult = new List<DiffLine>();
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[x] == b[y])
            {
                oldResult.Add(new DiffLine(a[x], DiffStatus.Same));
                newResult.Add(new DiffLine(b[y], DiffStatus.Same));
                x++; y++;
            }
            else if (dp[x + 1, y] >= dp[x, y + 1])
            {
                oldResult.Add(new DiffLine(a[x], DiffStatus.Removed));
                x++;
            }
            else
            {
                newResult.Add(new DiffLine(b[y], DiffStatus.Added));
                y++;
            }
        }
        while (x < n) { oldResult.Add(new DiffLine(a[x], DiffStatus.Removed)); x++; }
        while (y < m) { newResult.Add(new DiffLine(b[y], DiffStatus.Added)); y++; }

        return (oldResult, newResult);
    }

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n');
}
