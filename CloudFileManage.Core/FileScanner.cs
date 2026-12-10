namespace CloudFileManage;

/// <summary>Lists the files of a directory tree without opening, and so without downloading, any of them.</summary>
public static class FileScanner
{
    /// <summary>Folder in the mirror that receives deleted and replaced files instead of deleting them.</summary>
    public const string TrashFolderName = ".cloudfilemanage-trash";

    /// <summary>Suffix of a copy in progress in the mirror; renamed to the real name once complete.</summary>
    public const string PartialSuffix = ".cloudfilemanage-partial";

    /// <summary>
    /// Lists every file under <paramref name="root"/>, keyed by its path relative to the root.
    /// Hidden and system files (such as desktop.ini) are skipped, as are this tool's own trash folder
    /// and unfinished copies. Directory links (junctions and symbolic links) are not entered.
    /// </summary>
    public static List<FileEntry> Scan(string root, bool recursive = true)
    {
        if (OperatingSystem.IsWindows())
        {
            CloudFiles.ExposePlaceholders();
        }

        root = Path.GetFullPath(root);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };

        var result = new List<FileEntry>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var info in directory.EnumerateFileSystemInfos("*", options))
            {
                if (info is DirectoryInfo subdirectory)
                {
                    if (recursive && !IsTrash(root, subdirectory) && subdirectory.LinkTarget is null)
                    {
                        pending.Push(subdirectory);
                    }

                    continue;
                }

                var file = (FileInfo)info;
                if (file.Name.EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.Add(new FileEntry(
                    Path.GetRelativePath(root, file.FullName),
                    file.FullName,
                    file.Length,
                    file.LastWriteTimeUtc,
                    file.Attributes));
            }
        }

        result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath));
        return result;
    }

    private static bool IsTrash(string root, DirectoryInfo directory) =>
        string.Equals(directory.Name, TrashFolderName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(directory.Parent?.FullName.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}
