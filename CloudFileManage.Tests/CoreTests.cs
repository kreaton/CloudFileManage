namespace CloudFileManage.Tests;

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
    public void NewOnly_CopiesOnlyFilesMissingFromTheMirror()
    {
        var plan = SyncPlanner.Plan([E("new", 1), E("changed", 2)], [E("changed", 1)], new SyncCompareOptions(NewOnly: true));
        var copy = Assert.Single(plan.Copies);
        Assert.Equal(SyncAction.Add, copy.Action);
        Assert.Equal("new", copy.RelativePath);
        Assert.Equal(1, plan.Unchanged);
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
    [InlineData(0x401620, FileState.CloudOnly)] // what a provider sets on a cloud-only file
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
    private readonly string root = Path.Combine(Path.GetTempPath(), "cloudfilemanage-tests-" + Guid.NewGuid().ToString("N"));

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

public class SyncRunnerStopTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "cloudfilemanage-stop-" + Guid.NewGuid().ToString("N"));

    public SyncRunnerStopTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_run_stops_after_too_many_failures_in_a_row()
    {
        // Source files that have vanished: every copy fails.
        var missing = Enumerable.Range(0, 15)
            .Select(i => new FileEntry($"f{i}.jpg", Path.Combine(root, "gone", $"f{i}.jpg"), 1, DateTime.UtcNow, FileAttributes.Archive))
            .ToList();
        var plan = SyncPlanner.Plan(missing, [], new SyncCompareOptions());

        var result = new SyncRunner(new SyncRunOptions(Path.Combine(root, "gone"), Path.Combine(root, "dst"), MinFreeBytes: 0), _ => { })
            .Run(plan, applyDeletes: false, CancellationToken.None);

        Assert.Equal(SyncRunner.MaxFailuresInARow, result.Failed);
        Assert.NotNull(result.StopReason);
    }
}

public class SyncPreparerTests
{
    private static readonly ProviderInfo Connected = new("Cloud", "1", ProviderStatus.Idle);
    private static readonly ProviderInfo Disconnected = new("Cloud", "1", ProviderStatus.Disconnected);

    private const FileAttributes CloudOnly =
        (FileAttributes)(CloudAttributes.RecallOnDataAccess | CloudAttributes.Offline) | FileAttributes.ReparsePoint;

    private static FileEntry E(string path, long length, FileAttributes attributes = FileAttributes.ReparsePoint) =>
        new(path, @"C:\x\" + path, length, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), attributes);

    private static SyncSettings S(Func<SyncSettings, SyncSettings>? change = null)
    {
        var settings = new SyncSettings { SourceRoot = @"C:\src", MirrorRoot = @"D:\dst" };
        return change is null ? settings : change(settings);
    }

    [Fact]
    public void Empty_cloud_folder_is_a_safety_stop_with_nothing_to_do()
    {
        var prepared = SyncPreparer.Prepare(S(s => s with { Delete = true }), [], [E("a", 1)], Connected);

        Assert.NotNull(prepared.SafetyStop);
        Assert.Empty(prepared.Copies);
        Assert.False(prepared.WillDelete);
    }

    [Fact]
    public void Placeholders_with_a_disconnected_provider_are_a_safety_stop()
    {
        var offline = new ProviderInfo("Cloud", "1", ProviderStatus.ConnectivityLost | ProviderStatus.Idle);

        Assert.NotNull(SyncPreparer.Prepare(S(), [E("a", 1)], [], Disconnected).SafetyStop);
        Assert.NotNull(SyncPreparer.Prepare(S(), [E("a", 1)], [], offline).SafetyStop);
        Assert.Null(SyncPreparer.Prepare(S(s => s with { SkipProviderCheck = true }), [E("a", 1)], [], Disconnected).SafetyStop);

        // A provider that can't be read doesn't block; nor do ordinary files without a provider.
        Assert.Null(SyncPreparer.Prepare(S(), [E("a", 1)], [], null).SafetyStop);
        Assert.Null(SyncPreparer.Prepare(S(), [E("a", 1, FileAttributes.Archive)], [], Disconnected).SafetyStop);
    }

    [Fact]
    public void Download_cap_leaves_cloud_only_files_for_later_but_not_local_ones()
    {
        FileEntry[] source = [E("a", 60, CloudOnly), E("b", 60, CloudOnly), E("c", 500), E("d", 30, CloudOnly)];

        var prepared = SyncPreparer.Prepare(S(s => s with { MaxDownload = 100 }), source, [], Connected);

        Assert.Equal(["a", "c", "d"], prepared.Copies.Select(c => c.RelativePath));
        Assert.Equal(1, prepared.LeftByDownloadCap);
        Assert.Equal(90, prepared.BytesToDownload);
    }

    [Fact]
    public void Downloaded_only_skips_cloud_only_files_without_deleting_their_mirror_copies()
    {
        FileEntry[] source = [E("cloud", 60, CloudOnly), E("local", 50), E("kept", 10, CloudOnly)];
        FileEntry[] mirror = [E("kept", 10)];

        var prepared = SyncPreparer.Prepare(S(s => s with { DownloadedOnly = true, Delete = true }), source, mirror, Connected);

        Assert.Equal(["local"], prepared.Copies.Select(c => c.RelativePath));
        Assert.Equal(1, prepared.SkippedCloudOnly);
        Assert.Empty(prepared.Plan.Deletes);
        Assert.Equal(0, prepared.BytesToDownload);
    }

    [Fact]
    public void Too_many_removals_block_all_removals()
    {
        FileEntry[] mirror = [E("x", 1), E("y", 1), E("z", 1)];

        var blocked = SyncPreparer.Prepare(S(s => s with { Delete = true, MaxDelete = 2 }), [E("a", 1)], mirror, Connected);
        var allowed = SyncPreparer.Prepare(S(s => s with { Delete = true, MaxDelete = 3 }), [E("a", 1)], mirror, Connected);

        Assert.True(blocked.DeleteBlocked);
        Assert.False(blocked.WillDelete);
        Assert.True(allowed.WillDelete);
    }

    [Fact]
    public void Pattern_limits_both_sides_so_other_mirror_files_are_never_removed()
    {
        var prepared = SyncPreparer.Prepare(
            S(s => s with { Delete = true, Patterns = ["*.jpg"] }), [E("a.jpg", 1), E("b.mov", 1)], [E("old.mov", 1)], Connected);

        Assert.Equal("a.jpg", Assert.Single(prepared.Copies).RelativePath);
        Assert.Empty(prepared.Plan.Deletes);
    }

    [Fact]
    public void Mirror_inside_cloud_folder_is_refused()
    {
        var root = Path.GetTempPath();
        Assert.Throws<ArgumentException>(() =>
            SyncPreparer.Validate(new SyncSettings { SourceRoot = root, MirrorRoot = Path.Combine(root, "mirror") }));
    }
}

public class FileFilterTests
{
    private static FileEntry E(string path, FileAttributes attributes = FileAttributes.ReparsePoint) =>
        new(path, @"C:\x\" + path, 10, DateTime.UtcNow.AddDays(-100), attributes);

    [Fact]
    public void Patterns_match_names_ignoring_case_and_accept_commas_or_semicolons()
    {
        var patterns = FileFilter.ParsePatterns("*.mov; *.MP4");

        Assert.True(FileFilter.MatchesAny(patterns, E(@"sub\clip.MOV")));
        Assert.True(FileFilter.MatchesAny(patterns, E("clip.mp4")));
        Assert.False(FileFilter.MatchesAny(patterns, E("photo.jpg")));
        Assert.True(FileFilter.MatchesAny([], E("anything")));
    }

    [Fact]
    public void Only_local_unpinned_files_are_selected_to_free()
    {
        var pinned = FileAttributes.ReparsePoint | (FileAttributes)CloudAttributes.Pinned;
        var cloud = FileAttributes.ReparsePoint | (FileAttributes)CloudAttributes.RecallOnDataAccess;
        FileEntry[] files = [E("local"), E("pinned", pinned), E("cloud", cloud), E("plain", FileAttributes.Archive)];

        var (candidates, skipped) = FileFilter.SelectToFree(files, []);

        Assert.Equal("local", Assert.Single(candidates).RelativePath);
        Assert.Equal(1, skipped);
        Assert.Equal(2, FileFilter.SelectToFree(files, [], includePinned: true).Candidates.Count);
    }
}

public class ProviderInfoTests
{
    [Theory]
    [InlineData(ProviderStatus.Idle, true)]
    [InlineData(ProviderStatus.SyncIncremental, true)]
    [InlineData(ProviderStatus.PopulateNamespace, true)]
    [InlineData(ProviderStatus.Disconnected, false)]
    [InlineData(ProviderStatus.Terminated, false)]
    [InlineData(ProviderStatus.Error, false)]
    [InlineData(ProviderStatus.Idle | ProviderStatus.ConnectivityLost, false)]
    public void Connected_only_when_the_provider_is_running_and_online(ProviderStatus status, bool connected) =>
        Assert.Equal(connected, new ProviderInfo("Cloud", "1", status).IsConnected);
}
