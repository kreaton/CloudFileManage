namespace CloudFileManage;

public enum SyncAction
{
    /// <summary>In the cloud folder, not in the mirror.</summary>
    Add,

    /// <summary>In both, but the size or date differs.</summary>
    Update,

    /// <summary>In the mirror, no longer in the cloud folder.</summary>
    Delete,
}

public sealed record SyncItem(SyncAction Action, string RelativePath, FileEntry? Source, FileEntry? Mirror, string Reason)
{
    /// <summary>Bytes to copy for an add or update; bytes removed from the mirror for a delete.</summary>
    public long Length => Source?.Length ?? Mirror?.Length ?? 0;
}

public sealed record SyncPlan(IReadOnlyList<SyncItem> Copies, IReadOnlyList<SyncItem> Deletes, int Unchanged)
{
    public long BytesToCopy => Copies.Sum(c => c.Length);

    /// <summary>Bytes that must be downloaded from the cloud first, because the file is cloud-only.</summary>
    public long BytesToDownload => Copies.Where(c => c.Source!.IsCloudOnly).Sum(c => c.Length);
}

/// <param name="NewOnly">Copy only files the mirror doesn't have yet; files already there are left as they are, even if changed.</param>
public sealed record SyncCompareOptions(bool CompareDates = true, TimeSpan? DateTolerance = null, bool NewOnly = false)
{
    /// <summary>Default 2 seconds, so FAT and exFAT drives (2-second timestamps) compare equal.</summary>
    public TimeSpan Tolerance => DateTolerance ?? TimeSpan.FromSeconds(2);
}

/// <summary>Works out what a one-way sync from the cloud folder to the mirror must do. Touches no files.</summary>
public static class SyncPlanner
{
    public static SyncPlan Plan(IEnumerable<FileEntry> source, IEnumerable<FileEntry> mirror, SyncCompareOptions options)
    {
        var mirrorByPath = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in mirror)
        {
            mirrorByPath[entry.RelativePath] = entry;
        }

        var copies = new List<SyncItem>();
        var unchanged = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in source)
        {
            seen.Add(entry.RelativePath);
            if (!mirrorByPath.TryGetValue(entry.RelativePath, out var existing))
            {
                copies.Add(new SyncItem(SyncAction.Add, entry.RelativePath, entry, null, "new"));
            }
            else if (options.NewOnly)
            {
                unchanged++;
            }
            else if (existing.Length != entry.Length)
            {
                copies.Add(new SyncItem(SyncAction.Update, entry.RelativePath, entry, existing,
                    $"size {existing.Length:N0} -> {entry.Length:N0}"));
            }
            else if (options.CompareDates
                     && (existing.LastWriteTimeUtc - entry.LastWriteTimeUtc).Duration() > options.Tolerance)
            {
                copies.Add(new SyncItem(SyncAction.Update, entry.RelativePath, entry, existing,
                    $"date {existing.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} -> {entry.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"));
            }
            else
            {
                unchanged++;
            }
        }

        var deletes = mirrorByPath.Values
            .Where(m => !seen.Contains(m.RelativePath))
            .OrderBy(m => m.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(m => new SyncItem(SyncAction.Delete, m.RelativePath, null, m, "no longer in the cloud"))
            .ToList();

        return new SyncPlan(copies, deletes, unchanged);
    }
}
