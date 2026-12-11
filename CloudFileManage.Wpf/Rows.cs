using System.ComponentModel;
using System.Windows.Media;

namespace CloudFileManage.Wpf;

/// <summary>The colour of the cloud icon in the lists, and what it means.</summary>
public static class StateLook
{
    /// <summary>Only in the cloud.</summary>
    public static readonly Brush Cloud = Frozen(0x1E, 0x88, 0xE5);

    /// <summary>Downloaded: on this PC.</summary>
    public static readonly Brush Local = Frozen(0xE5, 0x39, 0x35);

    /// <summary>Not a cloud file, or only in the mirror.</summary>
    public static readonly Brush Other = Frozen(0x9E, 0x9E, 0x9E);

    public static Brush For(FileEntry file) => file.State switch
    {
        FileState.CloudOnly => Cloud,
        FileState.Local => Local,
        _ => Other,
    };

    /// <summary>Tooltip text for a state word from <see cref="FolderStatus.Describe"/>.</summary>
    public static string Explain(string state) => state switch
    {
        "cloud" => "Only in the cloud (not on this PC)",
        "local" => "Downloaded: on this PC",
        "local-pinned" => "Downloaded and set to \"Always keep on this device\"",
        "freeing" => "Downloaded; the cloud app is freeing it",
        "uploading" => "On this PC, not uploaded to the cloud yet",
        _ => "Not a cloud file",
    };

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>One line of the Files list.</summary>
public sealed class FileRow(FileEntry entry, string state)
{
    public FileEntry Entry { get; } = entry;
    public string Path => Entry.RelativePath;

    /// <summary>One-word state, used for sorting.</summary>
    public string State { get; } = state;
    public Brush StateBrush { get; } = StateLook.For(entry);
    public string StateTip { get; } = StateLook.Explain(state);

    public long Length => Entry.Length;
    public string SizeText { get; } = Bytes.Format(entry.Length);
    public DateTime Changed { get; } = entry.LastWriteTimeUtc.ToLocalTime();
}

/// <summary>One line of the sync plan; its Result fills in as the sync runs.</summary>
public sealed class PlanRow : INotifyPropertyChanged
{
    private string result = "";

    public PlanRow(SyncItem item)
    {
        Item = item;
        var file = item.Source ?? item.Mirror!;
        Changed = file.LastWriteTimeUtc.ToLocalTime();
        if (item.Source is null)
        {
            State = "mirror";
            StateBrush = StateLook.Other;
            StateTip = "Only in the mirror: no longer in the cloud";
        }
        else
        {
            State = item.Source.IsCloudOnly ? "cloud" : "local";
            StateBrush = StateLook.For(item.Source);
            StateTip = item.Source.IsCloudOnly
                ? "Only in the cloud: downloaded, copied, then freed again"
                : StateLook.Explain(State) + ": copied from this PC";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SyncItem Item { get; }
    public string Path => Item.RelativePath;

    public string State { get; }
    public Brush StateBrush { get; }
    public string StateTip { get; }

    public long Length => Item.Length;
    public string SizeText => Bytes.Format(Item.Length);
    public DateTime Changed { get; }

    public string Action => Item.Action switch
    {
        SyncAction.Add => "add",
        SyncAction.Update => "update",
        _ => "remove",
    };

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
