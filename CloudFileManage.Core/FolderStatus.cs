using System.IO.Enumeration;

namespace CloudFileManage;

/// <summary>A number of files and their total size.</summary>
public readonly record struct Tally(int Count, long Bytes)
{
    public static Tally Of(IEnumerable<FileEntry> files)
    {
        int count = 0;
        long bytes = 0;
        foreach (var file in files)
        {
            count++;
            bytes += file.Length;
        }

        return new Tally(count, bytes);
    }

    public override string ToString() => $"{Count:N0} files, {CloudFileManage.Bytes.Format(Bytes)}";
}

/// <summary>How the files of a cloud folder divide between cloud-only and on this PC.</summary>
public sealed class FolderStatus
{
    private readonly HashSet<FileEntry> notUploaded;

    private FolderStatus(IReadOnlyList<FileEntry> files, HashSet<FileEntry> notUploaded)
    {
        Files = files;
        this.notUploaded = notUploaded;
        All = Tally.Of(files);
        CloudOnly = Tally.Of(files.Where(f => f.State == FileState.CloudOnly));
        Local = Tally.Of(files.Where(f => f.State == FileState.Local));
        Pinned = Tally.Of(files.Where(f => f.State == FileState.Local && f.IsPinned));
        Unpinned = Tally.Of(files.Where(f => f.State == FileState.Local && f.IsUnpinned));
        NotUploaded = Tally.Of(notUploaded);
        NotCloud = Tally.Of(files.Where(f => f.State == FileState.NotCloudFile));
    }

    public IReadOnlyList<FileEntry> Files { get; }

    public Tally All { get; }
    public Tally CloudOnly { get; }
    public Tally Local { get; }
    public Tally Pinned { get; }
    public Tally Unpinned { get; }
    public Tally NotUploaded { get; }
    public Tally NotCloud { get; }

    /// <summary>True when there are files but none is a cloud placeholder: not a cloud folder.</summary>
    public bool LooksLikePlainFolder => All.Count > 0 && CloudOnly.Count + Local.Count == 0;

    /// <summary>
    /// Works out the status of scanned files. With <paramref name="checkUploads"/>, each file on this PC is opened
    /// (attributes only, never its contents) to see whether it has been uploaded yet.
    /// </summary>
    public static FolderStatus Compute(IReadOnlyList<FileEntry> files, bool checkUploads = true)
    {
        var notUploaded = new HashSet<FileEntry>();
        if (checkUploads && OperatingSystem.IsWindows())
        {
            foreach (var file in files.Where(f => f.State == FileState.Local))
            {
                if (CloudFiles.TryGetPlaceholderInfo(file.FullPath) is { InSyncState: InSyncState.NotInSync })
                {
                    notUploaded.Add(file);
                }
            }
        }

        return new FolderStatus(files, notUploaded);
    }

    public bool IsNotUploaded(FileEntry file) => notUploaded.Contains(file);

    /// <summary>A one-word state: cloud, local, local-pinned, freeing, uploading or not-cloud.</summary>
    public string Describe(FileEntry file) => file.State switch
    {
        FileState.CloudOnly => "cloud",
        FileState.Local when notUploaded.Contains(file) => "uploading",
        FileState.Local when file.IsPinned => "local-pinned",
        FileState.Local when file.IsUnpinned => "freeing",
        FileState.Local => "local",
        _ => "not-cloud",
    };
}

/// <summary>File-name wildcards such as "*.mov,*.mp4".</summary>
public static class FileFilter
{
    public static List<string> ParsePatterns(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>True when there are no patterns, or the file's name matches one of them (ignoring case).</summary>
    public static bool MatchesAny(IReadOnlyCollection<string> patterns, FileEntry file) =>
        patterns.Count == 0
        || patterns.Any(p => FileSystemName.MatchesSimpleExpression(p, Path.GetFileName(file.RelativePath)));

    /// <summary>
    /// Picks the files on this PC that a "free up space" run would free. Pinned files ("Always keep on this
    /// device") are left out unless <paramref name="includePinned"/>; how many were left out is returned too.
    /// </summary>
    public static (List<FileEntry> Candidates, int SkippedPinned) SelectToFree(
        IEnumerable<FileEntry> files,
        IReadOnlyCollection<string> patterns,
        TimeSpan? olderThan = null,
        long minSize = 0,
        bool includePinned = false)
    {
        var cutoff = olderThan is null ? (DateTime?)null : DateTime.UtcNow - olderThan.Value;
        var matching = files
            .Where(f => f.State == FileState.Local)
            .Where(f => MatchesAny(patterns, f))
            .Where(f => cutoff is null || f.LastWriteTimeUtc < cutoff)
            .Where(f => f.Length >= minSize)
            .ToList();

        return includePinned
            ? (matching, 0)
            : (matching.Where(f => !f.IsPinned).ToList(), matching.Count(f => f.IsPinned));
    }
}
