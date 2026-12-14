using System.Globalization;
using System.Reflection;
using System.Text;
using CloudFileManage;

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
    return Fail("CloudFileManage runs on Windows only.");
}

var command = args[0].ToLowerInvariant();
var commandLine = new CommandLine(args.Skip(1));

try
{
    return command switch
    {
        "folders" => Folders(commandLine),
        "status" => Status(commandLine),
        "free" => FreeUp(commandLine),
        "sync" => Sync(commandLine),
        _ => Fail($"Unknown command '{args[0]}'. Run CloudFileManage --help."),
    };
}
catch (Exception ex) when (ex is UsageException or ArgumentException)
{
    return Fail(ex.Message);
}

// ---------------------------------------------------------------- folders

int Folders(CommandLine cl)
{
    CheckUnknown(cl, expectedPositional: 0);
    var roots = SyncRoots.List();
    if (roots.Count == 0)
    {
        Console.WriteLine("No cloud folders are registered for you on this PC.");
        return ExitOk;
    }

    Console.WriteLine("Cloud folders registered on this PC:");
    Console.WriteLine();
    foreach (var root in roots)
    {
        var provider = SyncRoots.GetProvider(root.Path);
        Console.WriteLine($"  {root.DisplayName}");
        Console.WriteLine($"    {root.Path}");
        Console.WriteLine($"    {(provider is null ? "provider unknown" : $"{provider.Name} {provider.Version}: {provider.StatusText}")}");
    }

    return ExitOk;
}

// ---------------------------------------------------------------- status

int Status(CommandLine cl)
{
    var list = cl.Flag("list") ? (cl.Value("list") ?? "all").ToLowerInvariant() : null;
    var csvPath = cl.Value("csv");
    var recursive = !cl.Flag("no-recursive");
    var root = RequireDirectory(cl, 0, "cloud folder");
    CheckUnknown(cl, expectedPositional: 1);

    if (list is not (null or "all" or "cloud" or "local"))
    {
        throw new UsageException("--list takes all, cloud or local.");
    }

    var status = FolderStatus.Compute(FileScanner.Scan(root, recursive));

    Console.WriteLine($"Folder: {root}");
    var provider = SyncRoots.GetProvider(root);
    if (provider is not null)
    {
        Console.WriteLine($"Cloud:  {SyncRoots.DisplayNameFor(root) ?? provider.Name}: {provider.StatusText}");
    }

    Console.WriteLine();
    Row("Files", status.All);
    Row("  Cloud only (not on this PC)", status.CloudOnly);
    Row("  On this PC", status.Local);
    Row("    always keep (pinned)", status.Pinned);
    Row("    being freed (unpinned)", status.Unpinned);
    Row("    not uploaded yet", status.NotUploaded);
    if (status.NotCloud.Count > 0)
    {
        Row("  Not cloud files", status.NotCloud);
    }

    if (status.LooksLikePlainFolder)
    {
        Console.WriteLine();
        Console.WriteLine("No file here is a cloud placeholder: this does not look like a cloud folder.");
    }

    if (list is not null)
    {
        Console.WriteLine();
        foreach (var file in status.Files.Where(f => Matches(f, list)))
        {
            Console.WriteLine($"{status.Describe(file),-12} {Bytes.Format(file.Length),9}  "
                              + $"{file.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {file.RelativePath}");
        }
    }

    if (csvPath is not null)
    {
        using var csv = new CsvWriter(csvPath, "Path", "State", "Bytes", "LastWritten", "Pinned", "Unpinned", "NotUploaded", "Attributes");
        foreach (var file in status.Files)
        {
            csv.Row(file.RelativePath, status.Describe(file), file.Length.ToString(CultureInfo.InvariantCulture),
                file.LastWriteTimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Bool(file.IsPinned), Bool(file.IsUnpinned), Bool(status.IsNotUploaded(file)), $"0x{(int)file.Attributes:X}");
        }

        Console.WriteLine();
        Console.WriteLine($"Wrote {status.All.Count:N0} rows to {Path.GetFullPath(csvPath)}");
    }

    return ExitOk;

    static bool Matches(FileEntry f, string list) => list switch
    {
        "cloud" => f.State == FileState.CloudOnly,
        "local" => f.State != FileState.CloudOnly,
        _ => true,
    };

    static void Row(string label, Tally tally) =>
        Console.WriteLine($"{label,-32}{tally.Count,8:N0}  {Bytes.Format(tally.Bytes),10}");
}

// ---------------------------------------------------------------- free

int FreeUp(CommandLine cl)
{
    var apply = cl.Flag("apply");
    var includePinned = cl.Flag("include-pinned");
    var recursive = !cl.Flag("no-recursive");
    var patterns = FileFilter.ParsePatterns(cl.Value("pattern"));
    var olderThan = ParseDays(cl.Value("older-than"), "--older-than");
    var minSize = ParseBytes(cl.Value("min-size"), "--min-size") ?? 0;
    var logPath = cl.Value("log");
    var root = RequireDirectory(cl, 0, "cloud folder");
    CheckUnknown(cl, expectedPositional: 1);

    var files = FileScanner.Scan(root, recursive);
    var (candidates, skippedPinned) = FileFilter.SelectToFree(files, patterns, olderThan, minSize, includePinned);

    Console.WriteLine($"Folder: {root}");
    Console.WriteLine($"{files.Count(f => f.State == FileState.Local):N0} files are on this PC; {candidates.Count:N0} match ({Bytes.Format(candidates.Sum(f => f.Length))}).");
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
        Console.WriteLine($"{queued:N0} files are marked \"free up space\"; the cloud app will remove their local copies shortly.");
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
    var listAll = cl.Flag("list");
    var maxDeleteText = cl.Value("max-delete") ?? "50";
    var maxDownloadText = cl.Value("max-download") ?? "5GB";
    var logPath = cl.Value("log");
    var settings = new SyncSettings
    {
        SourceRoot = RequireDirectory(cl, 0, "cloud folder"),
        MirrorRoot = cl.Positional.Count >= 2
            ? Path.GetFullPath(cl.Positional[1])
            : throw new UsageException("Name the mirror folder: CloudFileManage sync <cloud-folder> <mirror-folder>"),
        Delete = cl.Flag("delete"),
        SizeOnly = cl.Flag("size-only"),
        NewOnly = cl.Flag("new-only"),
        DownloadedOnly = cl.Flag("downloaded-only"),
        KeepLocal = cl.Flag("keep-local"),
        Recursive = !cl.Flag("no-recursive"),
        SkipProviderCheck = cl.Flag("skip-provider-check"),
        Patterns = FileFilter.ParsePatterns(cl.Value("pattern")),
        Limit = ParseInt(cl.Value("limit"), "--limit"),
        MinFreeBytes = ParseBytes(cl.Value("min-free"), "--min-free") ?? 1L << 30,
        MaxDelete = maxDeleteText.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? null
            : int.TryParse(maxDeleteText, out var m) && m >= 0 ? m : throw new UsageException("--max-delete takes a number or 'all'."),
        MaxDownload = maxDownloadText.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? null
            : Bytes.TryParse(maxDownloadText, out var md) ? md : throw new UsageException("--max-download takes a size such as 5GB, or 'all'."),
    };
    CheckUnknown(cl, expectedPositional: 2);

    Console.WriteLine($"Cloud folder:  {settings.SourceRoot}");
    Console.WriteLine($"Mirror folder: {settings.MirrorRoot}");

    var prepared = SyncPreparer.Prepare(settings);
    if (prepared.SafetyStop is not null)
    {
        Console.WriteLine();
        Console.WriteLine("SAFETY STOP: " + prepared.SafetyStop);
        return ExitSafetyStop;
    }

    var plan = prepared.Plan;
    Console.WriteLine();
    Console.WriteLine($"{prepared.SourceCount:N0} files in the cloud folder ({prepared.Placeholders:N0} cloud placeholders), {prepared.MirrorCount:N0} in the mirror.");
    Console.WriteLine($"  Unchanged:   {plan.Unchanged,8:N0}");
    Console.WriteLine($"  To add:      {plan.Copies.Count(c => c.Action == SyncAction.Add),8:N0}");
    Console.WriteLine($"  To update:   {plan.Copies.Count(c => c.Action == SyncAction.Update),8:N0}");
    Console.WriteLine($"  Not in the cloud any more: {plan.Deletes.Count,8:N0}{(settings.Delete ? "" : "  (kept; add --delete to remove them from the mirror)")}");
    Console.WriteLine($"  This run copies {prepared.Copies.Count:N0} files, {Bytes.Format(prepared.BytesToCopy)}, of which {Bytes.Format(prepared.BytesToDownload)} must be downloaded first.");
    if (prepared.LeftByLimit > 0)
    {
        Console.WriteLine($"  --limit={settings.Limit}: {prepared.LeftByLimit:N0} more copies are left for a later run.");
    }

    if (prepared.SkippedCloudOnly > 0)
    {
        Console.WriteLine($"  --downloaded-only: {prepared.SkippedCloudOnly:N0} cloud-only files are skipped.");
    }

    if (prepared.LeftByDownloadCap > 0)
    {
        Console.WriteLine($"  --max-download={maxDownloadText}: {prepared.LeftByDownloadCap:N0} cloud-only files are left for a later run "
                          + "(--max-download=all lifts the cap).");
    }

    if (prepared.DeleteBlocked)
    {
        Console.WriteLine();
        Console.WriteLine($"SAFETY STOP: {plan.Deletes.Count:N0} files would be removed from the mirror, more than --max-delete={settings.MaxDelete}.");
        Console.WriteLine("No files are removed in this run. Check that the cloud folder is complete, then raise --max-delete (or --max-delete=all).");
    }

    if (!apply)
    {
        Console.WriteLine();
        var shown = listAll ? int.MaxValue : 20;
        PrintItems(prepared.Copies, shown);
        if (prepared.WillDelete)
        {
            PrintItems(plan.Deletes, shown);
        }

        Console.WriteLine();
        Console.WriteLine("Dry run: nothing was changed. Add --apply to sync.");
        return prepared.DeleteBlocked ? ExitSafetyStop : ExitOk;
    }

    using var awake = new KeepAwake();
    using var cancel = HookCtrlC();
    using var log = logPath is null ? null : new CsvWriter(logPath, "Time", "Action", "Path", "Bytes", "Success", "Result", "Detail");
    var done = 0;
    var total = prepared.Copies.Count + (prepared.WillDelete ? plan.Deletes.Count : 0);

    var runner = new SyncRunner(settings.RunOptions, e =>
    {
        done++;
        var line = $"[{done}/{total}] {e.Action.ToString().ToLowerInvariant(),-6} {Bytes.Format(e.Length),9}  {e.RelativePath}: {e.Result}";
        Console.WriteLine(e.Detail is null ? line : $"{line} ({e.Detail})");
        log?.Row(Now(), e.Action.ToString(), e.RelativePath, e.Length.ToString(CultureInfo.InvariantCulture),
            Bool(e.Success), e.Result, e.Detail ?? "");
    });

    Console.WriteLine();
    var result = runner.Run(prepared.RunPlan, prepared.WillDelete, cancel.Token);

    Console.WriteLine();
    Console.WriteLine($"Added {result.Added:N0}, updated {result.Updated:N0}, removed {result.Deleted:N0} ({Bytes.Format(result.BytesCopied)} copied).");
    if (result.Freed + result.FreeQueued > 0)
    {
        Console.WriteLine($"Freed the cloud copy of {result.Freed:N0} files again{(result.FreeQueued > 0 ? $"; {result.FreeQueued:N0} more are queued for the cloud app to free" : "")}.");
    }

    if (result.Deleted > 0 || result.Updated > 0)
    {
        Console.WriteLine($"Removed and replaced mirror files are in {Path.Combine(settings.MirrorRoot, FileScanner.TrashFolderName)}.");
    }

    if (result.Failed > 0)
    {
        Console.WriteLine($"{result.Failed:N0} files failed.");
    }

    if (result.StopReason is not null)
    {
        Console.WriteLine($"Stopped early: {result.StopReason}.");
    }

    return prepared.DeleteBlocked || (result.StopReason is not null && !cancel.IsCancellationRequested)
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
        throw new UsageException($"Unknown option: --{unknown[0]}. Run CloudFileManage --help.");
    }

    var singleDash = cl.Positional.FirstOrDefault(p => p.Length > 1 && p[0] == '-' && p[1] != '-');
    if (singleDash is not null)
    {
        throw new UsageException($"Options start with two dashes: write -{singleDash}, not {singleDash}.");
    }

    if (cl.Positional.Count > expectedPositional)
    {
        throw new UsageException($"Unexpected argument '{cl.Positional[expectedPositional]}'. Put paths with spaces in quotes.");
    }
}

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

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return ExitUsage;
}

static void PrintHelp()
{
    Console.WriteLine("""
        CloudFileManage - see and manage which cloud files (OneDrive, Dropbox and other
        providers that use Windows' Cloud Files API) are on this PC, and mirror them to another folder.

        CloudFileManage folders
            List the cloud folders registered on this PC, with each provider's connection state.

        CloudFileManage status <cloud-folder> [--list[=all|cloud|local]] [--csv=<file>] [--no-recursive]
            Count which files are cloud-only and which are on this PC. Downloads nothing.

        CloudFileManage free <cloud-folder> [--apply] [--pattern=*.mov,*.mp4] [--older-than=<days>]
                             [--min-size=<size>] [--include-pinned] [--log=<file.csv>] [--no-recursive]
            Remove local copies and keep only the cloud link ("Free up space").

        CloudFileManage sync <cloud-folder> <mirror-folder> [--apply] [--delete] [--max-delete=<n>|all]
                             [--pattern=*.jpg,*.heic] [--size-only] [--new-only] [--downloaded-only]
                             [--limit=<n>] [--max-download=<size>|all] [--keep-local] [--min-free=<size>]
                             [--list] [--log=<file.csv>] [--no-recursive] [--skip-provider-check]
            Copy new and changed files to the mirror, downloading cloud-only files and freeing them again.
            --new-only copies only files the mirror doesn't have yet and never overwrites one.
            --downloaded-only skips cloud-only files, so nothing is downloaded.

        Nothing is changed without --apply. See README.md for details.
        Exit codes: 0 done, 1 some files failed, 2 usage error, 3 safety stop.
        """);
}

internal sealed class UsageException(string message) : Exception(message);
