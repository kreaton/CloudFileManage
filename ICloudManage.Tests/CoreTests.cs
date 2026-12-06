namespace ICloudManage.Tests;

public class SyncPlannerTests
{
    private static readonly DateTime T = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static FileEntry E(string path, long length, DateTime? time = null, FileAttributes attributes = FileAttributes.Archive) =>
        new(path, @"C:\x\" + path, length, time ?? T, attributes);

    [Fact]
    public void New_changed_unchanged_and_removed_files_are_sorted_out()
    {
        var source = new[] { E("a.jpg", 10), E("b.jpg", 20), E("c.jpg", 30) };
        var mirror = new[] { E("b.jpg", 21), E("c.jpg", 30), E("gone.jpg", 5) };

        var plan = SyncPlanner.Plan(source, mirror, new SyncCompareOptions());

        Assert.Equal(1, plan.Unchanged);
        Assert.Collection(plan.Copies,
            c => Assert.Equal((SyncAction.Add, "a.jpg"), (c.Action, c.RelativePath)),
            c => Assert.Equal((SyncAction.Update, "b.jpg"), (c.Action, c.RelativePath)));
        Assert.Equal("gone.jpg", Assert.Single(plan.Deletes).RelativePath);
    }

    [Fact]
    public void Names_match_without_regard_to_case()
    {
        var plan = SyncPlanner.Plan([E("IMG_1.JPG", 10)], [E("img_1.jpg", 10)], new SyncCompareOptions());

        Assert.Empty(plan.Copies);
        Assert.Empty(plan.Deletes);
    }

    [Fact]
    public void Date_difference_within_tolerance_is_ignored()
    {
        var plan = SyncPlanner.Plan([E("a", 1, T)], [E("a", 1, T.AddSeconds(2))], new SyncCompareOptions());

        Assert.Empty(plan.Copies);
    }

    [Fact]
    public void Date_difference_beyond_tolerance_updates_unless_size_only()
    {
        FileEntry[] source = [E("a", 1, T)];
        FileEntry[] mirror = [E("a", 1, T.AddHours(-1))];

        Assert.Equal(SyncAction.Update, Assert.Single(SyncPlanner.Plan(source, mirror, new SyncCompareOptions()).Copies).Action);
        Assert.Empty(SyncPlanner.Plan(source, mirror, new SyncCompareOptions(CompareDates: false)).Copies);
    }

    [Fact]
    public void Bytes_to_download_counts_only_cloud_only_files()
    {
        var cloud = (FileAttributes)(CloudAttributes.RecallOnDataAccess | CloudAttributes.Offline) | FileAttributes.ReparsePoint;
        var plan = SyncPlanner.Plan([E("cloud", 100, attributes: cloud), E("local", 7, attributes: FileAttributes.ReparsePoint)], [], new SyncCompareOptions());

        Assert.Equal(107, plan.BytesToCopy);
        Assert.Equal(100, plan.BytesToDownload);
    }
}

public class CloudAttributesTests
{
    [Theory]
    [InlineData(0x401620, FileState.CloudOnly)] // what iCloud Photos sets on a cloud-only file
    [InlineData(0x000420, FileState.Local)]     // a downloaded placeholder
    [InlineData(0x080420, FileState.Local)]     // pinned
    [InlineData(0x000020, FileState.NotCloudFile)]
    public void State_is_read_from_attributes(int attributes, FileState expected) =>
        Assert.Equal(expected, CloudAttributes.GetState((FileAttributes)attributes));

    [Fact]
    public void Pin_flags_are_read()
    {
        Assert.True(CloudAttributes.IsPinned((FileAttributes)0x080420));
        Assert.True(CloudAttributes.IsUnpinned((FileAttributes)0x100420));
        Assert.False(CloudAttributes.IsPinned((FileAttributes)0x420));
    }
}

public class BytesTests
{
    [Theory]
    [InlineData("500", 500)]
    [InlineData("500B", 500)]
    [InlineData("1KB", 1024)]
    [InlineData("1.5 GB", 1610612736)]
    [InlineData("2mb", 2097152)]
    public void Parses(string text, long expected)
    {
        Assert.True(Bytes.TryParse(text, out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1GB")]
    public void Rejects(string text) => Assert.False(Bytes.TryParse(text, out _));

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1073741824L * 150, "150 GB")]
    public void Formats(long value, string expected) => Assert.Equal(expected, Bytes.Format(value));
}

public class CommandLineTests
{
    [Fact]
    public void Splits_positional_arguments_flags_and_values()
    {
        var cl = new CommandLine(["src", "--apply", "--limit=5", "dst", "--bogus"]);

        Assert.Equal(["src", "dst"], cl.Positional);
        Assert.True(cl.Flag("apply"));
        Assert.Equal("5", cl.Value("limit"));
        Assert.Null(cl.Value("missing"));
        Assert.Equal(["bogus"], cl.Unknown);
    }
}

public class SyncRunnerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "icloudmanage-tests-" + Guid.NewGuid().ToString("N"));

    public SyncRunnerTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "src", "sub"));
        Directory.CreateDirectory(Path.Combine(root, "dst"));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Copies_new_and_changed_files_and_moves_removed_ones_to_trash()
    {
        var src = Path.Combine(root, "src");
        var dst = Path.Combine(root, "dst");
        File.WriteAllText(Path.Combine(src, "new.txt"), "new");
        File.WriteAllText(Path.Combine(src, "sub", "changed.txt"), "version 2");
        Directory.CreateDirectory(Path.Combine(dst, "sub"));
        File.WriteAllText(Path.Combine(dst, "sub", "changed.txt"), "v1");
        File.WriteAllText(Path.Combine(dst, "gone.txt"), "gone");

        var plan = SyncPlanner.Plan(FileScanner.Scan(src), FileScanner.Scan(dst), new SyncCompareOptions());
        var events = new List<SyncEvent>();
        var result = new SyncRunner(new SyncRunOptions(src, dst, MinFreeBytes: 0), events.Add)
            .Run(plan, applyDeletes: true, CancellationToken.None);

        Assert.Equal((1, 1, 1, 0), (result.Added, result.Updated, result.Deleted, result.Failed));
        Assert.Equal("new", File.ReadAllText(Path.Combine(dst, "new.txt")));
        Assert.Equal("version 2", File.ReadAllText(Path.Combine(dst, "sub", "changed.txt")));
        Assert.False(File.Exists(Path.Combine(dst, "gone.txt")));

        // The trash keeps the removed and the replaced file, and a second scan neither sees it nor plans anything.
        var trash = Directory.GetFiles(Path.Combine(dst, FileScanner.TrashFolderName), "*", SearchOption.AllDirectories);
        Assert.Equal(2, trash.Length);
        var again = SyncPlanner.Plan(FileScanner.Scan(src), FileScanner.Scan(dst), new SyncCompareOptions());
        Assert.Empty(again.Copies);
        Assert.Empty(again.Deletes);
    }
}
