using System.Globalization;
using System.Reflection;
using System.Text;
using ICloudManage;

const int ExitOk = 0;
const int ExitFailures = 1;
const int ExitUsage = 2;
const int ExitSafetyStop = 3;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0 || args[0] is "help" or "--help" or "-h" or "/?")
{
    PrintHelp();
    return args.Length == 0 ? ExitUsage : ExitOk;
}

if (args[0] is "--version" or "version")
{
    Console.WriteLine(Assembly.GetExecutingAssembly().GetName().Version?.ToString(3));
    return ExitOk;
}

if (!OperatingSystem.IsWindows())
{
    return Fail("iCloudManage runs on Windows only.");
}

var command = args[0].ToLowerInvariant();
var commandLine = new CommandLine(args.Skip(1));

try
{
    return command switch
    {
        "status" => Status(commandLine),
        "free" => FreeUp(commandLine),
        "sync" => Sync(commandLine),
        _ => Fail($"Unknown command '{args[0]}'. Run iCloudManage --help."),
    };
}
catch (UsageException ex)
{
    return Fail(ex.Message);
}

// ---------------------------------------------------------------- status

int Status(CommandLine cl)
{
    var list = cl.Flag("list") ? (cl.Value("list") ?? "all").ToLowerInvariant() : null;
    var csvPath = cl.Value("csv");
    var recursive = !cl.Flag("no-recursive");
    var root = RequireDirectory(cl, 0, "iCloud folder");
    CheckUnknown(cl, expectedPositional: 1);

    if (list is not (null or "all" or "cloud" or "local"))
    {
        throw new UsageException("--list takes all, cloud or local.");
    }

    var files = FileScanner.Scan(root, recursive);
    var cloud = files.Where(f => f.State == FileState.CloudOnly).ToList();
    var local = files.Where(f => f.State == FileState.Local).ToList();
    var plain = files.Where(f => f.State == FileState.NotCloudFile).ToList();
    var notInSync = local
        .Where(f => CloudFiles.TryGetPlaceholderInfo(f.FullPath) is { InSyncState: InSyncState.NotInSync })
        .ToHashSet();

    Console.WriteLine($"Folder: {root}");
    Console.WriteLine();
    Row("Files", files.Count, files.Sum(f => f.Length));
    Row("  Cloud only (not on this PC)", cloud.Count, cloud.Sum(f => f.Length));
    Row("  On this PC", local.Count, local.Sum(f => f.Length));
    Row("    always keep (pinned)", local.Count(f => f.IsPinned), local.Where(f => f.IsPinned).Sum(f => f.Length));
    Row("    being freed (unpinned)", local.Count(f => f.IsUnpinned), local.Where(f => f.IsUnpinned).Sum(f => f.Length));
    Row("    not uploaded yet", notInSync.Count, notInSync.Sum(f => f.Length));
    if (plain.Count > 0)
    {
        Row("  Not cloud files", plain.Count, plain.Sum(f => f.Length));
    }

    if (files.Count > 0 && cloud.Count + local.Count == 0)
    {
        Console.WriteLine();
        Console.WriteLine("No file here is a cloud placeholder: this does not look like an iCloud folder.");
    }

    if (list is not null)
    {
        Console.WriteLine();
        foreach (var file in files.Where(f => Matches(f, list)))
        {
            Console.WriteLine($"{Describe(f: file, notInSync.Contains(file)),-12} {Bytes.Format(file.Length),9}  "
                              + $"{file.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {file.RelativePath}");
        }
    }

    if (csvPath is not null)
    {
        using var csv = new CsvWriter(csvPath, "Path", "State", "Bytes", "LastWritten", "Pinned", "Unpinned", "NotUploaded", "Attributes");
        foreach (var file in files)
        {
            csv.Row(file.RelativePath, file.State.ToString(), file.Length.ToString(CultureInfo.InvariantCulture),
                file.LastWriteTimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Bool(file.IsPinned), Bool(file.IsUnpinned), Bool(notInSync.Contains(file)), $"0x{(int)file.Attributes:X}");
        }

        Console.WriteLine();
        Console.WriteLine($"Wrote {files.Count:N0} rows to {Path.GetFullPath(csvPath)}");
    }

    return ExitOk;

    static bool Matches(FileEntry f, string list) => list switch
    {
        "cloud" => f.State == FileState.CloudOnly,
        "local" => f.State != FileState.CloudOnly,
        _ => true,
    };

    static string Describe(FileEntry f, bool notUploaded) => f.State switch
    {
        FileState.CloudOnly => "cloud",
        FileState.Local when notUploaded => "uploading",
        FileState.Local when f.IsPinned => "local-pinned",
        FileState.Local when f.IsUnpinned => "freeing",
        FileState.Local => "local",
        _ => "not-cloud",
    };

    static void Row(string label, int count, long bytes) =>
        Console.WriteLine($"{label,-32}{count,8:N0}  {Bytes.Format(bytes),10}");
}

// ---------------------------------------------------------------- free

int FreeUp(CommandLine cl)
{
    var apply = cl.Flag("apply");
    var includePinned = cl.Flag("include-pinned");
    var recursive = !cl.Flag("no-recursive");
    var patterns = ParsePatterns(cl.Value("pattern"));
    var olderThan = ParseDays(cl.Value("older-than"), "--older-than");
    var minSize = ParseBytes(cl.Value("min-size"), "--min-size") ?? 0;
    var logPath = cl.Value("log");
    var root = RequireDirectory(cl, 0, "iCloud folder");
    CheckUnknown(cl, expectedPositional: 1);

    var cutoff = olderThan is null ? (DateTime?)null : DateTime.UtcNow - olderThan.Value;
    var local = FileScanner.Scan(root, recursive).Where(f => f.State == FileState.Local).ToList();
    var candidates = local
        .Where(f => MatchesAny(patterns, f))
        .Where(f => cutoff is null || f.LastWriteTimeUtc < cutoff)
        .Where(f => f.Length >= minSize)
        .ToList();
    var skippedPinned = includePinned ? 0 : candidates.Count(f => f.IsPinned);
    if (!includePinned)
    {
        candidates = candidates.Where(f => !f.IsPinned).ToList();
    }

    Console.WriteLine($"Folder: {root}");
    Console.WriteLine($"{local.Count:N0} files are on this PC; {candidates.Count:N0} match ({Bytes.Format(candidates.Sum(f => f.Length))}).");
    if (skippedPinned > 0)
    {
        Console.WriteLine($"{skippedPinned:N0} matching files are set to \"always keep on this device\" and are left alone (--include-pinned frees them too).");
    }

    if (!apply)
    {
        foreach (var file in candidates.Take(20))
        {
            Console.WriteLine($"  would free {Bytes.Format(file.Length),9}  {file.RelativePath}");
        }

        if (candidates.Count > 20)
        {
            Console.WriteLine($"  ... and {candidates.Count - 20:N0} more");
        }

        Console.WriteLine();
        Console.WriteLine("Dry run: nothing was changed. Add --apply to free up the space.");
        return ExitOk;
    }

    using var cancel = HookCtrlC();
    using var log = logPath is null ? null : new CsvWriter(logPath, "Time", "Path", "Bytes", "Result", "Detail");
    int freed = 0, queued = 0, failed = 0;
    long freedBytes = 0;

    foreach (var file in candidates)
    {
        if (cancel.IsCancellationRequested)
        {
            Console.WriteLine("Stopped by Ctrl+C.");
            break;
        }

        var result = CloudFiles.Free(file.FullPath);
        switch (result.Outcome)
        {
            case FreeOutcome.Freed or FreeOutcome.AlreadyCloudOnly:
                freed++;
                freedBytes += file.Length;
                break;
            case FreeOutcome.Queued:
                queued++;
                break;
            default:
                failed++;
                Console.WriteLine($"  could not free {file.RelativePath}: {result.Detail}");
                break;
        }

        log?.Row(Now(), file.RelativePath, file.Length.ToString(CultureInfo.InvariantCulture), result.Outcome.ToString(), result.Detail ?? "");
    }

    Console.WriteLine($"Freed {freed:N0} files ({Bytes.Format(freedBytes)}).");
    if (queued > 0)
    {
        Console.WriteLine($"{queued:N0} files are marked \"free up space\"; iCloud will remove their local copies shortly.");
    }

    if (failed > 0)
    {
        Console.WriteLine($"{failed:N0} files could not be freed.");
    }

    return failed > 0 ? ExitFailures : ExitOk;
}

// ---------------------------------------------------------------- sync

int Sync(CommandLine cl)
{
    var apply = cl.Flag("apply");
    var delete = cl.Flag("delete");
    var sizeOnly = cl.Flag("size-only");
    var keepLocal = cl.Flag("keep-local");
    var listAll = cl.Flag("list");
    var recursive = !cl.Flag("no-recursive");
    var skipICloudCheck = cl.Flag("skip-icloud-check");
    var maxDeleteText = cl.Value("max-delete") ?? "50";
    var limit = ParseInt(cl.Value("limit"), "--limit");
    var maxDownloadText = cl.Value("max-download") ?? "5GB";
    var minFree = ParseBytes(cl.Value("min-free"), "--min-free") ?? 1L << 30;
    var logPath = cl.Value("log");
    var patterns = ParsePatterns(cl.Value("pattern"));
    var source = RequireDirectory(cl, 0, "iCloud folder");
    if (cl.Positional.Count < 2)
    {
        throw new UsageException("Name the mirror folder: iCloudManage sync <icloud-folder> <mirror-folder>");
    }

    var mirror = Path.GetFullPath(cl.Positional[1]);
    CheckUnknown(cl, expectedPositional: 2);

    int? maxDelete = maxDeleteText.Equals("all", StringComparison.OrdinalIgnoreCase)
        ? null
        : int.TryParse(maxDeleteText, out var m) && m >= 0 ? m : throw new UsageException("--max-delete takes a number or 'all'.");

    long? maxDownload = maxDownloadText.Equals("all", StringComparison.OrdinalIgnoreCase)
        ? null
        : Bytes.TryParse(maxDownloadText, out var md) ? md : throw new UsageException("--max-download takes a size such as 5GB, or 'all'.");

    if (IsSameOrInside(mirror, source) || IsSameOrInside(source, mirror))
    {
        throw new UsageException("The mirror folder must not be the iCloud folder, nor be inside it or contain it.");
    }

    if (File.Exists(mirror))
    {
        throw new UsageException($"The mirror '{mirror}' is a file, not a folder.");
    }

    Console.WriteLine($"iCloud folder: {source}");
    Console.WriteLine($"Mirror folder: {mirror}");

    var sourceFiles = FileScanner.Scan(source, recursive).Where(f => MatchesAny(patterns, f)).ToList();
    var mirrorFiles = Directory.Exists(mirror) ? FileScanner.Scan(mirror, recursive).Where(f => MatchesAny(patterns, f)).ToList() : [];
    var placeholders = sourceFiles.Count(f => f.State != FileState.NotCloudFile);

    // Safety: an empty or unreadable iCloud folder would otherwise look like "everything was deleted".
    if (sourceFiles.Count == 0)
    {
        return SafetyStop($"The iCloud folder holds no files{(patterns.Count > 0 ? " that match --pattern" : "")}. Nothing is synced, to avoid emptying the mirror. "
                          + "Check that iCloud is signed in and has finished listing your files.");
    }

    if (placeholders > 0 && !skipICloudCheck && !CloudFiles.IsICloudRunning())
    {
        return SafetyStop("iCloud for Windows is not running, so cloud-only files cannot be downloaded and the "
                          + "folder listing may be out of date. Start iCloud, or add --skip-icloud-check.");
    }

    var plan = SyncPlanner.Plan(sourceFiles, mirrorFiles, new SyncCompareOptions(CompareDates: !sizeOnly));
    var copies = limit is null ? plan.Copies : plan.Copies.Take(limit.Value).ToList();
    var copiesBeforeCap = copies.Count;
    if (maxDownload is not null)
    {
        // Downloading the whole library by accident is the costly mistake: cap what one run may download.
        var downloaded = 0L;
        copies = copies.Where(c =>
        {
            if (!c.Source!.IsCloudOnly)
            {
                return true;
            }

            if (downloaded + c.Length > maxDownload)
            {
                return false;
            }

            downloaded += c.Length;
            return true;
        }).ToList();
    }

    Console.WriteLine();
    Console.WriteLine($"{sourceFiles.Count:N0} files in iCloud ({placeholders:N0} cloud placeholders), {mirrorFiles.Count:N0} in the mirror.");
    Console.WriteLine($"  Unchanged:   {plan.Unchanged,8:N0}");
    Console.WriteLine($"  To add:      {plan.Copies.Count(c => c.Action == SyncAction.Add),8:N0}");
    Console.WriteLine($"  To update:   {plan.Copies.Count(c => c.Action == SyncAction.Update),8:N0}");
    Console.WriteLine($"  Not in iCloud any more: {plan.Deletes.Count,8:N0}{(delete ? "" : "  (kept; add --delete to remove them from the mirror)")}");
    Console.WriteLine($"  To copy:     {Bytes.Format(copies.Sum(c => c.Length)),8}, of which {Bytes.Format(copies.Where(c => c.Source!.IsCloudOnly).Sum(c => c.Length))} must be downloaded first");
    if (limit is not null && limit < plan.Copies.Count)
    {
        Console.WriteLine($"  --limit={limit}: only the first {limit:N0} of {plan.Copies.Count:N0} copies are done in this run.");
    }

    if (copies.Count < copiesBeforeCap)
    {
        Console.WriteLine($"  --max-download={maxDownloadText}: {copiesBeforeCap - copies.Count:N0} cloud-only files are left for a later run, "
                          + "so this run downloads at most that much (--max-download=all lifts the cap).");
    }

    var deleteBlocked = delete && maxDelete is not null && plan.Deletes.Count > maxDelete;
    if (deleteBlocked)
    {
        Console.WriteLine();
        Console.WriteLine($"SAFETY STOP: {plan.Deletes.Count:N0} files would be removed from the mirror, more than --max-delete={maxDelete}.");
        Console.WriteLine("No files are removed in this run. Check that iCloud is complete, then raise --max-delete (or --max-delete=all).");
    }

    if (!apply)
    {
        Console.WriteLine();
        var shown = listAll ? int.MaxValue : 20;
        PrintItems(copies, shown);
        if (delete && !deleteBlocked)
        {
            PrintItems(plan.Deletes, shown);
        }

        Console.WriteLine();
        Console.WriteLine("Dry run: nothing was changed. Add --apply to sync.");
        return deleteBlocked ? ExitSafetyStop : ExitOk;
    }

    using var cancel = HookCtrlC();
    using var log = logPath is null ? null : new CsvWriter(logPath, "Time", "Action", "Path", "Bytes", "Success", "Result", "Detail");
    var done = 0;
    var total = copies.Count + (delete && !deleteBlocked ? plan.Deletes.Count : 0);

    var runner = new SyncRunner(
        new SyncRunOptions(source, mirror, FreeAfterCopy: !keepLocal, MinFreeBytes: minFree),
        e =>
        {
            done++;
            var line = $"[{done}/{total}] {e.Action.ToString().ToLowerInvariant(),-6} {Bytes.Format(e.Length),9}  {e.RelativePath}: {e.Result}";
            Console.WriteLine(e.Detail is null ? line : $"{line} ({e.Detail})");
            log?.Row(Now(), e.Action.ToString(), e.RelativePath, e.Length.ToString(CultureInfo.InvariantCulture),
                Bool(e.Success), e.Result, e.Detail ?? "");
        });

    Console.WriteLine();
    var result = runner.Run(plan with { Copies = copies }, applyDeletes: delete && !deleteBlocked, cancel.Token);

    Console.WriteLine();
    Console.WriteLine($"Added {result.Added:N0}, updated {result.Updated:N0}, removed {result.Deleted:N0} ({Bytes.Format(result.BytesCopied)} copied).");
    if (result.Freed + result.FreeQueued > 0)
    {
        Console.WriteLine($"Freed the iCloud copy of {result.Freed:N0} files again{(result.FreeQueued > 0 ? $"; {result.FreeQueued:N0} more are queued for iCloud to free" : "")}.");
    }

    if (result.Deleted > 0 || result.Updated > 0)
    {
        Console.WriteLine($"Removed and replaced mirror files are in {Path.Combine(mirror, FileScanner.TrashFolderName)}.");
    }

    if (result.Failed > 0)
    {
        Console.WriteLine($"{result.Failed:N0} files failed.");
    }

    if (result.StopReason is not null)
    {
        Console.WriteLine($"Stopped early: {result.StopReason}.");
    }

    return deleteBlocked || (result.StopReason is not null && !cancel.IsCancellationRequested)
        ? ExitSafetyStop
        : result.Failed > 0 ? ExitFailures : ExitOk;

    static void PrintItems(IReadOnlyList<SyncItem> items, int shown)
    {
        foreach (var item in items.Take(shown))
        {
            var action = item.Action switch
            {
                SyncAction.Add => "add",
                SyncAction.Update => "update",
                _ => "remove",
            };
            var where = item.Source is { IsCloudOnly: true } ? " [cloud only]" : "";
            Console.WriteLine($"  {action,-6} {Bytes.Format(item.Length),9}  {item.RelativePath}{where}  ({item.Reason})");
        }

        if (items.Count > shown)
        {
            Console.WriteLine($"  ... and {items.Count - shown:N0} more (--list shows all)");
        }
    }

    static bool IsSameOrInside(string path, string folder)
    {
        var p = path.TrimEnd('\\') + "\\";
        var f = folder.TrimEnd('\\') + "\\";
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }
}

// ---------------------------------------------------------------- helpers

static string RequireDirectory(CommandLine cl, int index, string what)
{
    if (cl.Positional.Count <= index)
    {
        throw new UsageException($"Name the {what}.");
    }

    var path = Path.GetFullPath(cl.Positional[index]);
    if (!Directory.Exists(path))
    {
        throw new UsageException($"The {what} '{path}' does not exist.");
    }

    return path;
}

static void CheckUnknown(CommandLine cl, int expectedPositional)
{
    var unknown = cl.Unknown.ToList();
    if (unknown.Count > 0)
    {
        throw new UsageException($"Unknown option: --{unknown[0]}. Run iCloudManage --help.");
    }

    if (cl.Positional.Count > expectedPositional)
    {
        throw new UsageException($"Unexpected argument '{cl.Positional[expectedPositional]}'. Put paths with spaces in quotes.");
    }
}

static List<string> ParsePatterns(string? text) =>
    text is null ? [] : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

static bool MatchesAny(List<string> patterns, FileEntry file) =>
    patterns.Count == 0
    || patterns.Any(p => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(p, Path.GetFileName(file.RelativePath)));

static TimeSpan? ParseDays(string? text, string name) =>
    text is null ? null
    : int.TryParse(text, out var days) && days >= 0 ? TimeSpan.FromDays(days)
    : throw new UsageException($"{name} takes a number of days.");

static int? ParseInt(string? text, string name) =>
    text is null ? null
    : int.TryParse(text, out var value) && value > 0 ? value
    : throw new UsageException($"{name} takes a positive number.");

static long? ParseBytes(string? text, string name) =>
    text is null ? null
    : Bytes.TryParse(text, out var value) ? value
    : throw new UsageException($"{name} takes a size such as 500MB or 2GB.");

static string Bool(bool value) => value ? "yes" : "";

static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

static CancellationTokenSource HookCtrlC()
{
    var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        if (!cts.IsCancellationRequested)
        {
            e.Cancel = true;
            Console.WriteLine("Ctrl+C: stopping after the current file (press again to stop at once).");
            cts.Cancel();
        }
    };
    return cts;
}

static int SafetyStop(string message)
{
    Console.WriteLine();
    Console.WriteLine("SAFETY STOP: " + message);
    return ExitSafetyStop;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return ExitUsage;
}

static void PrintHelp()
{
    Console.WriteLine("""
        iCloudManage - see and manage which iCloud files are on this PC, and mirror them to another folder.

        iCloudManage status <icloud-folder> [--list[=all|cloud|local]] [--csv=<file>] [--no-recursive]
            Count which files are cloud-only and which are on this PC. Downloads nothing.

        iCloudManage free <icloud-folder> [--apply] [--pattern=*.mov,*.mp4] [--older-than=<days>]
                          [--min-size=<size>] [--include-pinned] [--log=<file.csv>] [--no-recursive]
            Remove local copies and keep only the cloud link ("Free up space").

        iCloudManage sync <icloud-folder> <mirror-folder> [--apply] [--delete] [--max-delete=<n>|all]
                          [--pattern=*.jpg,*.heic] [--size-only] [--limit=<n>] [--max-download=<size>|all]
                          [--keep-local] [--min-free=<size>] [--list] [--log=<file.csv>]
                          [--no-recursive] [--skip-icloud-check]
            Copy new and changed files to the mirror, downloading cloud-only files and freeing them again.

        Nothing is changed without --apply. See README.md for details.
        Exit codes: 0 done, 1 some files failed, 2 usage error, 3 safety stop.
        """);
}

internal sealed class UsageException(string message) : Exception(message);

/// <summary>Writes a CSV file as UTF-8 with BOM, so Excel opens it with the right letters.</summary>
internal sealed class CsvWriter : IDisposable
{
    private readonly StreamWriter writer;

    public CsvWriter(string path, params string[] header)
    {
        writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Row(header);
    }

    public void Row(params string[] values)
    {
        writer.WriteLine(string.Join(",", values.Select(Escape)));
        writer.Flush();
    }

    public void Dispose() => writer.Dispose();

    private static string Escape(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
}
