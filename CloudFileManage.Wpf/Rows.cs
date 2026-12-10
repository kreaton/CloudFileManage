using System.ComponentModel;

namespace CloudFileManage.Wpf;

/// <summary>One line of the Files list.</summary>
public sealed class FileRow(FileEntry entry, string state)
{
    public FileEntry Entry { get; } = entry;
    public string State { get; } = state;
    public long Length => Entry.Length;
    public string SizeText { get; } = Bytes.Format(entry.Length);
    public DateTime Changed { get; } = entry.LastWriteTimeUtc.ToLocalTime();
    public string Path => Entry.RelativePath;
}

/// <summary>One line of the sync plan; its Result fills in as the sync runs.</summary>
public sealed class PlanRow(SyncItem item) : INotifyPropertyChanged
{
    private string result = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public SyncItem Item { get; } = item;

    public string Action { get; } = item.Action switch
    {
        SyncAction.Add => "add",
        SyncAction.Update => "update",
        _ => "remove",
    };

    public long Length => Item.Length;
    public string SizeText { get; } = Bytes.Format(item.Length);

    public string From { get; } = item.Source is null ? "mirror" : item.Source.IsCloudOnly ? "iCloud" : "this PC";

    public string Path => Item.RelativePath;
    public string Reason => Item.Reason;

    public string Result
    {
        get => result;
        set
        {
            result = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Result)));
        }
    }
}
