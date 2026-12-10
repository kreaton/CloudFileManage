namespace CloudFileManage;

/// <summary>Where a file's data is.</summary>
public enum FileState
{
    /// <summary>A placeholder whose data is only in the cloud; opening it for reading downloads it.</summary>
    CloudOnly,

    /// <summary>A placeholder whose data is on this PC.</summary>
    Local,

    /// <summary>An ordinary file that no cloud provider manages.</summary>
    NotCloudFile,
}

/// <summary>
/// The Windows file attributes the Cloud Files API uses. <see cref="FileAttributes"/> names only some of them.
/// </summary>
public static class CloudAttributes
{
    public const int Offline = 0x0000_1000;
    public const int RecallOnOpen = 0x0004_0000;
    public const int Pinned = 0x0008_0000;
    public const int Unpinned = 0x0010_0000;
    public const int RecallOnDataAccess = 0x0040_0000;

    public static FileState GetState(FileAttributes attributes)
    {
        var bits = (int)attributes;
        if ((bits & (RecallOnDataAccess | RecallOnOpen | Offline)) != 0)
        {
            return FileState.CloudOnly;
        }

        return attributes.HasFlag(FileAttributes.ReparsePoint) ? FileState.Local : FileState.NotCloudFile;
    }

    public static bool IsPinned(FileAttributes attributes) => ((int)attributes & Pinned) != 0;

    public static bool IsUnpinned(FileAttributes attributes) => ((int)attributes & Unpinned) != 0;
}

/// <summary>
/// One file found by <see cref="FileScanner"/>. Name, size and date are read from the directory listing,
/// which never downloads a cloud-only file.
/// </summary>
public sealed record FileEntry(
    string RelativePath,
    string FullPath,
    long Length,
    DateTime LastWriteTimeUtc,
    FileAttributes Attributes)
{
    public FileState State => CloudAttributes.GetState(Attributes);

    public bool IsCloudOnly => State == FileState.CloudOnly;

    public bool IsPinned => CloudAttributes.IsPinned(Attributes);

    public bool IsUnpinned => CloudAttributes.IsUnpinned(Attributes);
}
