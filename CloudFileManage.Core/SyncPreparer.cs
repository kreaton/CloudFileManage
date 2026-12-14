namespace CloudFileManage;

/// <summary>Everything a sync run is told, shared by the command line and the window.</summary>
public sealed record SyncSettings
{
    public required string SourceRoot { get; init; }
    public required string MirrorRoot { get; init; }
    public bool Recursive { get; init; } = true;
    public IReadOnlyList<string> Patterns { get; init; } = [];
    public bool SizeOnly { get; init; }

    /// <summary>Copy only files the mirror doesn't have yet; never overwrite a file already in the mirror.</summary>
    public bool NewOnly { get; init; }

    /// <summary>Copy only files already downloaded to this PC; cloud-only files are skipped, so nothing is downloaded.</summary>
    public bool DownloadedOnly { get; init; }

    /// <summary>Remove mirror files that are no longer in the cloud folder (they go to the mirror's trash).</summary>
    public bool Delete { get; init; }

    /// <summary>Remove nothing if more than this many files would be removed. Null: no limit.</summary>
    public int? MaxDelete { get; init; } = 50;

    /// <summary>Copy at most this many files in one run. Null: no limit.</summary>
    public int? Limit { get; init; }

    /// <summary>Download at most this many bytes of cloud-only files in one run. Null: no limit.</summary>
    public long? MaxDownload { get; init; } = 5L << 30;

    /// <summary>Keep downloaded files on this PC after copying them, instead of freeing them again.</summary>
    public bool KeepLocal { get; init; }

    public long MinFreeBytes { get; init; } = 1L << 30;
    /// <summary>Sync even when the cloud folder's provider reports that it isn't connected.</summary>
    public bool SkipProviderCheck { get; init; }

    public SyncRunOptions RunOptions => new(SourceRoot, MirrorRoot, FreeAfterCopy: !KeepLocal, MinFreeBytes: MinFreeBytes);
}

/// <summary>A sync plan with this run's limits and safety checks applied.</summary>
public sealed record PreparedSync(
    SyncSettings Settings,
    SyncPlan Plan,
    IReadOnlyList<SyncItem> Copies,
    int SourceCount,
    int MirrorCount,
    int Placeholders,
    int LeftByLimit,
    int LeftByDownloadCap,
    bool DeleteBlocked,
    string? SafetyStop)
{
    /// <summary>Files that would be copied but are skipped because they are cloud-only and only downloaded files are wanted.</summary>
    public int SkippedCloudOnly { get; init; }

    /// <summary>Whether this run removes files from the mirror.</summary>
    public bool WillDelete => Settings.Delete && !DeleteBlocked && SafetyStop is null;

    public long BytesToCopy => Copies.Sum(c => c.Length);

    public long BytesToDownload => Copies.Where(c => c.Source!.IsCloudOnly).Sum(c => c.Length);

    /// <summary>The plan to hand to <see cref="SyncRunner"/>.</summary>
    public SyncPlan RunPlan => Plan with { Copies = Copies };
}

/// <summary>Checks the settings, scans both folders and applies the safety rules before anything is copied.</summary>
public static class SyncPreparer
{
    /// <summary>Throws <see cref="ArgumentException"/> when the folders can't be used for a sync.</summary>
    public static void Validate(SyncSettings settings)
    {
        var source = Path.GetFullPath(settings.SourceRoot);
        var mirror = Path.GetFullPath(settings.MirrorRoot);

        if (!Directory.Exists(source))
        {
            throw new ArgumentException($"The cloud folder '{source}' does not exist.");
        }

        if (IsSameOrInside(mirror, source) || IsSameOrInside(source, mirror))
        {
            throw new ArgumentException("The mirror folder must not be the cloud folder, nor be inside it or contain it.");
        }

        var mirrorDrive = Path.GetPathRoot(mirror);
        if (string.IsNullOrEmpty(mirrorDrive) || !Directory.Exists(mirrorDrive))
        {
            throw new ArgumentException($"The drive of the mirror folder ({mirrorDrive}) is not available. Is the disk connected?");
        }

        if (File.Exists(mirror))
        {
            throw new ArgumentException($"The mirror '{mirror}' is a file, not a folder.");
        }
    }

    /// <summary>Validates, scans both folders and prepares the run.</summary>
    public static PreparedSync Prepare(SyncSettings settings)
    {
        Validate(settings);
        var source = FileScanner.Scan(settings.SourceRoot, settings.Recursive);
        var mirror = Directory.Exists(settings.MirrorRoot) ? FileScanner.Scan(settings.MirrorRoot, settings.Recursive) : [];
        var provider = OperatingSystem.IsWindows() ? SyncRoots.GetProvider(settings.SourceRoot) : null;
        return Prepare(settings, source, mirror, provider);
    }

    /// <summary>Prepares the run from already scanned folders. Touches no files.</summary>
    public static PreparedSync Prepare(
        SyncSettings settings, IEnumerable<FileEntry> sourceFiles, IEnumerable<FileEntry> mirrorFiles, ProviderInfo? provider)
    {
        var source = sourceFiles.Where(f => FileFilter.MatchesAny(settings.Patterns, f)).ToList();
        var mirror = mirrorFiles.Where(f => FileFilter.MatchesAny(settings.Patterns, f)).ToList();
        var placeholders = source.Count(f => f.State != FileState.NotCloudFile);
        var plan = SyncPlanner.Plan(source, mirror, new SyncCompareOptions(CompareDates: !settings.SizeOnly, NewOnly: settings.NewOnly));

        // Safety: an empty or unreadable cloud folder would otherwise look like "everything was deleted".
        string? safetyStop = null;
        if (source.Count == 0)
        {
            safetyStop = $"The cloud folder holds no files{(settings.Patterns.Count > 0 ? " that match the pattern" : "")}. "
                         + "Nothing is synced, to avoid emptying the mirror. Check that the cloud app is signed in and has "
                         + "finished listing your files.";
        }
        else if (placeholders > 0 && !settings.SkipProviderCheck && provider is { IsConnected: false })
        {
            // A folder whose provider can't be read (null) isn't blocked: copies of cloud-only files then fail
            // on their own, and 10 failures in a row stop the run.
            safetyStop = $"The cloud provider of this folder ({provider.Name}) is {provider.StatusText}, so cloud-only "
                         + "files cannot be downloaded and the folder listing may be out of date. Start its app first.";
        }

        // Skip cloud-only files here, not in the scan: left out of the scan they would look deleted from the cloud,
        // and --delete would remove their copies from the mirror.
        var wanted = settings.DownloadedOnly ? plan.Copies.Where(c => !c.Source!.IsCloudOnly).ToList() : plan.Copies.ToList();
        var skippedCloudOnly = plan.Copies.Count - wanted.Count;

        var copies = settings.Limit is { } limit ? wanted.Take(limit).ToList() : wanted;
        var leftByLimit = wanted.Count - copies.Count;

        var leftByCap = 0;
        if (settings.MaxDownload is { } cap)
        {
            // Downloading the whole library by accident is the costly mistake: cap what one run may download.
            var downloaded = 0L;
            var kept = new List<SyncItem>(copies.Count);
            foreach (var item in copies)
            {
                if (item.Source!.IsCloudOnly)
                {
                    if (downloaded + item.Length > cap)
                    {
                        leftByCap++;
                        continue;
                    }

                    downloaded += item.Length;
                }

                kept.Add(item);
            }

            copies = kept;
        }

        var deleteBlocked = settings.Delete && settings.MaxDelete is { } max && plan.Deletes.Count > max;

        return new PreparedSync(
            settings,
            plan,
            safetyStop is null ? copies : [],
            source.Count,
            mirror.Count,
            placeholders,
            leftByLimit,
            leftByCap,
            deleteBlocked,
            safetyStop)
        {
            SkippedCloudOnly = skippedCloudOnly,
        };
    }

    private static bool IsSameOrInside(string path, string folder) =>
        (path.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
