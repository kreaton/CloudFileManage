namespace CloudFileManage;

public sealed record SyncRunOptions(
    string SourceRoot,
    string MirrorRoot,
    bool FreeAfterCopy = true,
    long MinFreeBytes = 1L << 30);

/// <summary>One thing done (or attempted) by <see cref="SyncRunner"/>.</summary>
public sealed record SyncEvent(SyncAction Action, string RelativePath, long Length, bool Success, string Result, string? Detail = null);

public sealed record SyncResult
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Deleted { get; set; }
    public int Freed { get; set; }
    public int FreeQueued { get; set; }
    public int Failed { get; set; }
    public long BytesCopied { get; set; }
    public string? StopReason { get; set; }
}

/// <summary>
/// Carries out a <see cref="SyncPlan"/>. Never writes to, renames or deletes anything in the cloud folder: the only
/// change made there is freeing the local copy of a file that was cloud-only before it was copied. Files deleted or
/// replaced in the mirror are moved to its <see cref="FileScanner.TrashFolderName"/> folder, not deleted.
/// </summary>
public sealed class SyncRunner(SyncRunOptions options, Action<SyncEvent> report)
{
    private readonly string trashRoot = Path.Combine(
        options.MirrorRoot, FileScanner.TrashFolderName, DateTime.Now.ToString("yyyyMMdd-HHmmss"));

    /// <summary>Called before each file is copied (a cloud-only file is downloaded first, which can take a while).</summary>
    public Action<SyncItem>? Starting { get; init; }

    public SyncResult Run(SyncPlan plan, bool applyDeletes, CancellationToken cancellation)
    {
        var result = new SyncResult();
        var failedInARow = 0;

        foreach (var item in plan.Copies)
        {
            if (cancellation.IsCancellationRequested)
            {
                result.StopReason = "stopped on request";
                return result;
            }

            var problem = CheckMirrorAvailable() ?? CheckSpace(item.Length);
            if (problem is not null)
            {
                result.StopReason = problem;
                return result;
            }

            var failedBefore = result.Failed;
            Copy(item, result);
            failedInARow = result.Failed > failedBefore ? failedInARow + 1 : 0;
            if (failedInARow >= MaxFailuresInARow)
            {
                // Something is wrong for every file (no network, cloud app stopped, drive gone): stop rather than
                // churn through the whole list.
                result.StopReason = $"{MaxFailuresInARow} files in a row failed; check the cloud app, the network and the mirror drive, then run again";
                return result;
            }
        }

        if (!applyDeletes)
        {
            return result;
        }

        foreach (var item in plan.Deletes)
        {
            if (cancellation.IsCancellationRequested)
            {
                result.StopReason = "stopped on request";
                return result;
            }

            try
            {
                MoveToTrash(item.Mirror!.FullPath, item.RelativePath);
                result.Deleted++;
                report(new SyncEvent(SyncAction.Delete, item.RelativePath, item.Length, true, "moved to trash"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Failed++;
                report(new SyncEvent(SyncAction.Delete, item.RelativePath, item.Length, false, "failed", ex.Message));
            }
        }

        return result;
    }

    private void Copy(SyncItem item, SyncResult result)
    {
        var source = new FileInfo(item.Source!.FullPath);
        var destination = Path.Combine(options.MirrorRoot, item.RelativePath);
        var partial = destination + FileScanner.PartialSuffix;

        try
        {
            Starting?.Invoke(item);
            source.Refresh();
            var attributes = source.Attributes;
            var wasCloudOnly = CloudAttributes.GetState(attributes) == FileState.CloudOnly;
            var pinned = CloudAttributes.IsPinned(attributes);

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

            // Reading a cloud-only file makes the cloud provider download it; this blocks until the download is done.
            File.Copy(source.FullName, partial, overwrite: true);
            File.SetLastWriteTimeUtc(partial, source.LastWriteTimeUtc);
            File.SetCreationTimeUtc(partial, source.CreationTimeUtc);

            var copiedLength = new FileInfo(partial).Length;
            if (copiedLength != source.Length)
            {
                File.Delete(partial);
                throw new IOException($"copy is {copiedLength:N0} bytes, expected {source.Length:N0}");
            }

            if (item.Action == SyncAction.Update && File.Exists(destination))
            {
                MoveToTrash(destination, item.RelativePath);
            }

            File.Move(partial, destination, overwrite: true);

            if (item.Action == SyncAction.Add)
            {
                result.Added++;
            }
            else
            {
                result.Updated++;
            }

            result.BytesCopied += copiedLength;

            var outcome = "copied";
            string? detail = null;
            if (wasCloudOnly && !pinned && options.FreeAfterCopy)
            {
                var free = CloudFiles.Free(source.FullName);
                switch (free.Outcome)
                {
                    case FreeOutcome.Freed or FreeOutcome.AlreadyCloudOnly:
                        result.Freed++;
                        outcome = "copied, local copy freed";
                        break;
                    case FreeOutcome.Queued:
                        result.FreeQueued++;
                        outcome = "copied, freeing queued";
                        detail = free.Detail;
                        break;
                    default:
                        outcome = "copied, could not free";
                        detail = free.Detail;
                        break;
                }
            }

            report(new SyncEvent(item.Action, item.RelativePath, copiedLength, true, outcome, detail));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.Failed++;
            TryDelete(partial);
            report(new SyncEvent(item.Action, item.RelativePath, item.Length, false, "failed", ex.Message));
        }
    }

    /// <summary>After this many failed copies in a row, the run stops.</summary>
    public const int MaxFailuresInARow = 10;

    private string? CheckMirrorAvailable()
    {
        var drive = Path.GetPathRoot(Path.GetFullPath(options.MirrorRoot));
        return drive is not null && Directory.Exists(drive) ? null : $"the mirror drive {drive} is no longer available";
    }

    private string? CheckSpace(long fileLength)
    {
        // The download lands on the cloud folder's drive and the copy on the mirror's drive: twice the file when
        // they are the same drive.
        var sourceDrive = Path.GetPathRoot(Path.GetFullPath(options.SourceRoot))!;
        var mirrorDrive = Path.GetPathRoot(Path.GetFullPath(options.MirrorRoot))!;
        var needs = string.Equals(sourceDrive, mirrorDrive, StringComparison.OrdinalIgnoreCase)
            ? new[] { (sourceDrive, 2 * fileLength) }
            : new[] { (sourceDrive, fileLength), (mirrorDrive, fileLength) };

        foreach (var (root, needed) in needs)
        {
            var drive = new DriveInfo(root);
            long available;
            try
            {
                available = drive.AvailableFreeSpace;
            }
            catch (IOException ex)
            {
                return $"drive {root} cannot be read: {ex.Message}";
            }

            if (available < needed + options.MinFreeBytes)
            {
                return $"drive {drive.Name} has only {Bytes.Format(available)} free; "
                       + $"need {Bytes.Format(fileLength)} plus the {Bytes.Format(options.MinFreeBytes)} reserve (--min-free)";
            }
        }

        return null;
    }

    private void MoveToTrash(string path, string relativePath)
    {
        var target = Path.Combine(trashRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(path, target, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
