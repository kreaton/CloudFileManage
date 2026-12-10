using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CloudFileManage;

/// <summary>CF_PIN_STATE: whether the user asked to keep a file on this PC.</summary>
public enum PinState
{
    Unspecified = 0,
    Pinned = 1,
    Unpinned = 2,
    Excluded = 3,
    Inherit = 4,
}

/// <summary>CF_IN_SYNC_STATE: whether the local file matches the cloud, that is whether it has been uploaded.</summary>
public enum InSyncState
{
    NotInSync = 0,
    InSync = 1,
}

public readonly record struct PlaceholderInfo(PinState PinState, InSyncState InSyncState);

public enum FreeOutcome
{
    /// <summary>The local copy was removed; only the cloud link is left.</summary>
    Freed,

    /// <summary>The file is marked "free up space", but the provider has not removed the local copy yet.</summary>
    Queued,

    /// <summary>The file was already cloud-only.</summary>
    AlreadyCloudOnly,

    /// <summary>Not a cloud file, not uploaded yet, or an error.</summary>
    Failed,
}

public readonly record struct FreeResult(FreeOutcome Outcome, string? Detail = null);

/// <summary>
/// Calls into the Windows Cloud Files API (cldapi.dll), which iCloud for Windows uses for its
/// placeholders, the same way OneDrive does. None of these calls download a file.
/// </summary>
public static partial class CloudFiles
{
    private const uint FileReadAttributes = 0x0080;
    private const uint FileWriteAttributes = 0x0100;
    private const uint FileWriteData = 0x0002;
    private const uint ShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;
    private const uint FileFlagOpenNoRecall = 0x0010_0000;
    private const int ErrorMoreData = unchecked((int)0x8007_00EA);

    private const sbyte ExposePlaceholdersMode = 2; // PHCM_EXPOSE_PLACEHOLDERS
    private static int exposed;

    /// <summary>
    /// Makes this process see placeholders as they are. By default Windows disguises them to programs that have
    /// not opted in: a downloaded placeholder then looks like an ordinary file (no reparse-point attribute), and
    /// the pin attributes are hidden. Called by <see cref="FileScanner"/> before it lists anything.
    /// </summary>
    public static void ExposePlaceholders()
    {
        if (Interlocked.Exchange(ref exposed, 1) == 0)
        {
            RtlSetProcessPlaceholderCompatibilityMode(ExposePlaceholdersMode);
        }
    }

    /// <summary>
    /// Reads the pin and in-sync state of a placeholder, or returns null when the file is not a placeholder
    /// or cannot be opened.
    /// </summary>
    public static unsafe PlaceholderInfo? TryGetPlaceholderInfo(string path)
    {
        using var handle = Open(path, FileReadAttributes, FileFlagOpenNoRecall);
        if (handle.IsInvalid)
        {
            return null;
        }

        // CF_PLACEHOLDER_BASIC_INFO: PinState, InSyncState, FileId, SyncRootFileId, FileIdentityLength,
        // then the provider's file identity. Only the first two fields are wanted, so a buffer too small for
        // a long identity (ERROR_MORE_DATA) is fine.
        var buffer = stackalloc byte[1024];
        var hr = CfGetPlaceholderInfo(handle, 0, buffer, 1024, out _);
        if (hr < 0 && hr != ErrorMoreData)
        {
            return null;
        }

        return new PlaceholderInfo((PinState)((int*)buffer)[0], (InSyncState)((int*)buffer)[1]);
    }

    /// <summary>
    /// Removes the local copy of a file and keeps only the cloud link: marks it "free up space" (unpinned),
    /// as Explorer does, then asks the provider to drop the data at once. A file that is not uploaded yet
    /// cannot be freed.
    /// </summary>
    public static FreeResult Free(string path)
    {
        ExposePlaceholders();
        if (CloudAttributes.GetState(File.GetAttributes(path)) == FileState.CloudOnly)
        {
            return new FreeResult(FreeOutcome.AlreadyCloudOnly);
        }

        var info = TryGetPlaceholderInfo(path);
        if (info is null)
        {
            return new FreeResult(FreeOutcome.Failed, "not a cloud file");
        }

        if (info.Value.InSyncState != InSyncState.InSync)
        {
            return new FreeResult(FreeOutcome.Failed, "not uploaded yet");
        }

        using var handle = Open(path, FileReadAttributes | FileWriteAttributes | FileWriteData, 0);
        if (handle.IsInvalid)
        {
            return new FreeResult(FreeOutcome.Failed, new Win32Exception(Marshal.GetLastPInvokeError()).Message);
        }

        var hr = CfSetPinState(handle, (int)PinState.Unpinned, 0, IntPtr.Zero);
        if (hr < 0)
        {
            return new FreeResult(FreeOutcome.Failed, "could not mark as unpinned: " + Describe(hr));
        }

        // Offset 0, length -1: the whole file.
        hr = CfDehydratePlaceholder(handle, 0, -1, 0, IntPtr.Zero);
        handle.Dispose();

        if (CloudAttributes.GetState(File.GetAttributes(path)) == FileState.CloudOnly)
        {
            return new FreeResult(FreeOutcome.Freed);
        }

        return new FreeResult(FreeOutcome.Queued, hr < 0 ? Describe(hr) : null);
    }

    /// <summary>True when an iCloud for Windows process is running, so cloud-only files can be downloaded.</summary>
    public static bool IsICloudRunning()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.ProcessName.StartsWith("iCloud", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Describe(int hr) =>
        $"{Marshal.GetExceptionForHR(hr)?.Message ?? "error"} (0x{hr:X8})";

    private static SafeFileHandle Open(string path, uint access, uint flags) =>
        CreateFileW(@"\\?\" + Path.GetFullPath(path), access, ShareAll, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [LibraryImport("ntdll.dll")]
    private static partial sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);

    [LibraryImport("cldapi.dll")]
    private static unsafe partial int CfGetPlaceholderInfo(
        SafeFileHandle fileHandle, int infoClass, void* infoBuffer, uint infoBufferLength, out uint returnedLength);

    [LibraryImport("cldapi.dll")]
    private static partial int CfSetPinState(SafeFileHandle fileHandle, int pinState, int pinFlags, IntPtr overlapped);

    [LibraryImport("cldapi.dll")]
    private static partial int CfDehydratePlaceholder(
        SafeFileHandle fileHandle, long startingOffset, long length, int dehydrateFlags, IntPtr overlapped);
}
