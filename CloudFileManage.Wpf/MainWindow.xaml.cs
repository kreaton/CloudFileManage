using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudFileManage.Wpf;

public partial class MainWindow : Window
{
    private AppSettings settings = new();
    private List<FileRow> fileRows = [];
    private ICollectionView? filesView;
    private List<string> namePatterns = [];
    private Dictionary<string, PlanRow> planByPath = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? cancel;
    private bool loaded;
    private bool busy;

    private HelpWindow? help;

    public MainWindow()
    {
        InitializeComponent();
    }

    // ------------------------------------------------------------ help and about

    private void OnHelp(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        if (help is null)
        {
            help = new HelpWindow { Owner = this };
            help.Closed += (_, _) => help = null;
            help.Show();
        }
        else
        {
            if (help.WindowState == WindowState.Minimized)
                help.WindowState = WindowState.Normal;
            help.Activate();
        }
    }

    private void OnAbout(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();

    // ------------------------------------------------------------ start and close

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        settings = AppSettings.Load();
        var roots = SyncRoots.List();
        CloudFolderBox.ItemsSource = roots;
        CloudFolderBox.Text = settings.CloudFolder is { Length: > 0 } saved ? saved : roots.FirstOrDefault()?.Path ?? "";
        MirrorFolderBox.Text = settings.MirrorFolder ?? "";
        FreeAfterCopyBox.IsChecked = settings.FreeAfterCopy;
        SizeOnlyBox.IsChecked = settings.SizeOnly;
        NewOnlyBox.IsChecked = settings.NewOnly;
        DownloadedOnlyBox.IsChecked = settings.DownloadedOnly;
        SizeOnlyBox.IsEnabled = !settings.NewOnly;
        DeleteBox.IsChecked = settings.Delete;
        MaxDeleteBox.Text = settings.MaxDelete.ToString(CultureInfo.InvariantCulture);
        PatternBox.Text = settings.Pattern;
        CapDownloadBox.IsChecked = settings.CapDownload;
        MaxDownloadBox.Text = settings.MaxDownloadGb.ToString(CultureInfo.InvariantCulture);
        LimitBox.Text = settings.Limit;
        MinFreeBox.Text = settings.MinFreeGb.ToString(CultureInfo.InvariantCulture);
        loaded = true;

        Log("Nothing is changed until you choose Free or Start copying, and both ask first.");
        if (Directory.Exists(CloudFolderBox.Text))
        {
            await ScanAsync();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (busy && cancel is not null)
        {
            MessageBox.Show(this, "A run is in progress. Press Stop, wait for the current file to finish, then close.",
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
            e.Cancel = true;
            return;
        }

        SaveSettings();
    }

    // ------------------------------------------------------------ scanning and the Files tab

    private void OnBrowseCloud(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the cloud folder", InitialDirectory = ExistingOrNull(CloudFolderBox.Text) };
        if (dialog.ShowDialog(this) == true)
        {
            CloudFolderBox.Text = dialog.FolderName;
            _ = ScanAsync();
        }
    }

    private async void OnScan(object sender, RoutedEventArgs e) => await ScanAsync();

    private void OnCloudFolderPicked(object sender, SelectionChangedEventArgs e)
    {
        if (loaded && !busy && CloudFolderBox.SelectedItem is SyncRoot)
        {
            // The box shows the picked folder's path only after this event, so scan once it has.
            Dispatcher.BeginInvoke(async () => await ScanAsync());
        }
    }

    private async Task ScanAsync()
    {
        var root = CloudFolderBox.Text.Trim();
        if (!Directory.Exists(root))
        {
            Warn($"The folder '{root}' does not exist.");
            return;
        }

        SetBusy(true, "Scanning…", cancellable: false);
        try
        {
            var (status, provider, name) = await Task.Run(() =>
                (FolderStatus.Compute(FileScanner.Scan(root)), SyncRoots.GetProvider(root), SyncRoots.DisplayNameFor(root)));
            ShowStatus(status);
            ShowProvider(provider, name);
            Log($"Scanned {root}: {status.All}; cloud only {status.CloudOnly}; on this PC {status.Local}.");
            if (status.LooksLikePlainFolder)
            {
                Log("No file here is a cloud placeholder: this does not look like a cloud folder.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn("Could not scan the folder: " + ex.Message);
        }
        finally
        {
            SetBusy(false, "");
        }
    }

    private void ShowProvider(ProviderInfo? provider, string? name)
    {
        ProviderTile.Text = name ?? provider?.Name ?? "not a cloud folder";
        ProviderStatusText.Text = provider is null ? "Cloud" : "Cloud · " + provider.StatusText;
        ProviderStatusText.Foreground = provider is null || provider.IsConnected
            ? (Brush)FindResource(SystemColors.GrayTextBrushKey)
            : StateLook.Local;
        if (provider is { IsConnected: false })
        {
            Log($"{ProviderTile.Text} is {provider.StatusText}: cloud-only files can't be downloaded until it connects.");
        }
    }

    private void ShowStatus(FolderStatus status)
    {
        AllTile.Text = TileText(status.All);
        CloudTile.Text = TileText(status.CloudOnly);
        LocalTile.Text = TileText(status.Local);
        PinnedTile.Text = TileText(status.Pinned);
        UploadingTile.Text = TileText(status.NotUploaded);

        fileRows = status.Files.Select(f => new FileRow(f, status.Describe(f))).ToList();
        filesView = CollectionViewSource.GetDefaultView(fileRows);
        filesView.Filter = o => ShowRow((FileRow)o);
        FilesGrid.ItemsSource = filesView;
        UpdateShownText();

        static string TileText(Tally t) => $"{t.Count:N0}  ·  {Bytes.Format(t.Bytes)}";
    }

    private bool ShowRow(FileRow row)
    {
        var stateOk = StateFilter.SelectedIndex switch
        {
            1 => row.Entry.State == FileState.CloudOnly,
            2 => row.Entry.State != FileState.CloudOnly,
            _ => true,
        };
        return stateOk && FileFilter.MatchesAny(namePatterns, row.Entry);
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!loaded)
        {
            return;
        }

        namePatterns = FileFilter.ParsePatterns(NameFilter.Text);
        filesView?.Refresh();
        UpdateShownText();
    }

    private void UpdateShownText()
    {
        var shown = ShownRows().ToList();
        ShownText.Text = $"{shown.Count:N0} shown, {Bytes.Format(shown.Sum(r => r.Length))}";
    }

    private IEnumerable<FileRow> ShownRows() => filesView?.Cast<FileRow>() ?? [];

    private async void OnFreeSelected(object sender, RoutedEventArgs e) =>
        await FreeAsync(FilesGrid.SelectedItems.Cast<FileRow>().Select(r => r.Entry).ToList(), "the selected files");

    private async void OnFreeShown(object sender, RoutedEventArgs e) =>
        await FreeAsync(ShownRows().Select(r => r.Entry).ToList(), "the files shown");

    private async Task FreeAsync(List<FileEntry> chosen, string what)
    {
        var (candidates, skippedPinned) = FileFilter.SelectToFree(chosen, []);
        if (candidates.Count == 0)
        {
            Info($"None of {what} is on this PC, so there is nothing to free."
                 + (skippedPinned > 0 ? $" ({skippedPinned:N0} are set to \"Always keep on this device\".)" : ""));
            return;
        }

        var bytes = candidates.Sum(f => f.Length);
        var question = $"Free up {Bytes.Format(bytes)} by removing the local copy of {candidates.Count:N0} files?\n\n"
                       + "They stay in the cloud and download again when you open them."
                       + (skippedPinned > 0 ? $"\n\n{skippedPinned:N0} files set to \"Always keep on this device\" are left alone." : "");
        if (MessageBox.Show(this, question, Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            return;
        }

        SetBusy(true, "Freeing…", cancellable: true);
        Progress.Maximum = candidates.Count;
        Progress.Value = 0;
        var token = cancel!.Token;
        int freed = 0, queued = 0, failed = 0;

        try
        {
            await Task.Run(() =>
            {
                foreach (var file in candidates)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    var result = CloudFiles.Free(file.FullPath);
                    switch (result.Outcome)
                    {
                        case FreeOutcome.Freed or FreeOutcome.AlreadyCloudOnly:
                            freed++;
                            break;
                        case FreeOutcome.Queued:
                            queued++;
                            break;
                        default:
                            failed++;
                            Dispatcher.BeginInvoke(() => Log($"Could not free {file.RelativePath}: {result.Detail}"));
                            break;
                    }

                    Dispatcher.BeginInvoke(() =>
                    {
                        Progress.Value++;
                        ProgressText.Text = $"Freeing {Progress.Value:N0} of {candidates.Count:N0}: {file.RelativePath}";
                    });
                }
            });

            Log($"Freed {freed:N0} files"
                + (queued > 0 ? $"; {queued:N0} are queued for the cloud app to free shortly" : "")
                + (failed > 0 ? $"; {failed:N0} could not be freed" : "")
                + (token.IsCancellationRequested ? " (stopped)." : "."));
        }
        finally
        {
            SetBusy(false, "");
        }

        await ScanAsync();
    }

    // ------------------------------------------------------------ the sync tab

    private void OnBrowseMirror(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the folder to copy to", InitialDirectory = ExistingOrNull(MirrorFolderBox.Text) };
        if (dialog.ShowDialog(this) == true)
        {
            MirrorFolderBox.Text = dialog.FolderName;
        }
    }

    private void OnNewOnlyChanged(object sender, RoutedEventArgs e)
    {
        // Comparing sizes or dates only matters for files already in the mirror, which "new only" skips.
        SizeOnlyBox.IsEnabled = NewOnlyBox.IsChecked != true;
        OnSyncOptionChanged(sender, e);
    }

    private void OnSyncOptionChanged(object sender, RoutedEventArgs e)
    {
        if (loaded && !busy && PlanGrid.ItemsSource is not null)
        {
            PlanGrid.ItemsSource = null;
            PlanText.Text = "Options changed: press Preview to see the new plan.";
        }
    }

    private async void OnPreview(object sender, RoutedEventArgs e)
    {
        var syncSettings = ReadSyncSettings();
        if (syncSettings is null)
        {
            return;
        }

        SetBusy(true, "Comparing the folders…", cancellable: false);
        try
        {
            var prepared = await Task.Run(() => SyncPreparer.Prepare(syncSettings));
            ShowPlan(prepared);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Warn(ex.Message);
        }
        finally
        {
            SetBusy(false, "");
        }
    }

    private async void OnSync(object sender, RoutedEventArgs e)
    {
        var syncSettings = ReadSyncSettings();
        if (syncSettings is null)
        {
            return;
        }

        SaveSettings();
        PreparedSync prepared;
        SetBusy(true, "Comparing the folders…", cancellable: false);
        try
        {
            prepared = await Task.Run(() => SyncPreparer.Prepare(syncSettings));
            ShowPlan(prepared);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Warn(ex.Message);
            return;
        }
        finally
        {
            SetBusy(false, "");
        }

        if (prepared.SafetyStop is not null)
        {
            Warn(prepared.SafetyStop);
            return;
        }

        var removals = prepared.WillDelete ? prepared.Plan.Deletes.Count : 0;
        if (prepared.Copies.Count == 0 && removals == 0)
        {
            Info("The mirror is up to date: there is nothing to copy" + (prepared.DeleteBlocked ? " (removals are blocked, see the plan)." : "."));
            return;
        }

        var question = $"Copy {prepared.Copies.Count:N0} files ({Bytes.Format(prepared.BytesToCopy)}) to\n{syncSettings.MirrorRoot}?\n\n"
                       + $"{Bytes.Format(prepared.BytesToDownload)} must be downloaded from the cloud first"
                       + (syncSettings.KeepLocal ? " and stays on this PC." : "; each file is freed again after it is copied.")
                       + (removals > 0 ? $"\n\n{removals:N0} mirror files no longer in the cloud are moved to the mirror's trash folder." : "")
                       + "\n\nYou can stop at any time; the next run carries on where this one stopped.";
        if (MessageBox.Show(this, question, Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            return;
        }

        await RunSyncAsync(prepared);
    }

    private async Task RunSyncAsync(PreparedSync prepared)
    {
        var logFolder = Path.Combine(AppSettings.Folder, "logs");
        Directory.CreateDirectory(logFolder);
        var logPath = Path.Combine(logFolder, $"sync-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        using var csv = new CsvWriter(logPath, "Time", "Action", "Path", "Bytes", "Success", "Result", "Detail");
        using var awake = new KeepAwake();

        var total = prepared.Copies.Count + (prepared.WillDelete ? prepared.Plan.Deletes.Count : 0);
        var totalBytes = prepared.BytesToCopy;
        var done = 0;
        var doneBytes = 0L;

        SetBusy(true, "Copying…", cancellable: true);
        Progress.Maximum = Math.Max(1, total);
        Progress.Value = 0;
        Log($"Copying to {prepared.Settings.MirrorRoot}. Log: {logPath}");

        var runner = new SyncRunner(prepared.Settings.RunOptions, ev => Dispatcher.BeginInvoke(() =>
        {
            done++;
            if (ev.Action != SyncAction.Delete)
            {
                doneBytes += ev.Length;
            }

            Progress.Value = done;
            if (planByPath.TryGetValue(ev.RelativePath, out var row))
            {
                row.Result = ev.Detail is null ? ev.Result : $"{ev.Result} ({ev.Detail})";
            }

            if (!ev.Success)
            {
                Log($"FAILED {ev.RelativePath}: {ev.Detail}");
            }

            csv.Row(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), ev.Action.ToString(),
                ev.RelativePath, ev.Length.ToString(CultureInfo.InvariantCulture), ev.Success ? "yes" : "", ev.Result, ev.Detail ?? "");
        }))
        {
            Starting = item => Dispatcher.BeginInvoke(() =>
            {
                var verb = item.Source!.IsCloudOnly ? "Downloading and copying" : "Copying";
                ProgressText.Text = $"[{done + 1:N0}/{total:N0}]  {verb} {item.RelativePath} ({Bytes.Format(item.Length)})  ·  "
                                    + $"{Bytes.Format(doneBytes)} of {Bytes.Format(totalBytes)} done";
                if (planByPath.TryGetValue(item.RelativePath, out var row))
                {
                    row.Result = "working…";
                    PlanGrid.ScrollIntoView(row);
                }
            }),
        };

        var token = cancel!.Token;
        try
        {
            var result = await Task.Run(() => runner.Run(prepared.RunPlan, prepared.WillDelete, token));
            await Dispatcher.InvokeAsync(() => { }); // let the last progress events land first

            var summary = $"Added {result.Added:N0}, updated {result.Updated:N0}, removed {result.Deleted:N0} "
                          + $"({Bytes.Format(result.BytesCopied)} copied). Freed {result.Freed:N0} downloaded files in the cloud folder again"
                          + (result.FreeQueued > 0 ? $"; {result.FreeQueued:N0} more are queued for the cloud app to free." : ".");
            if (result.Failed > 0)
            {
                summary += $" {result.Failed:N0} files failed: see the plan and the log.";
            }

            if (result.StopReason is not null)
            {
                summary += $" Stopped early: {result.StopReason}.";
            }

            var more = prepared.LeftByDownloadCap + prepared.LeftByLimit;
            if (more > 0 && result.StopReason is null)
            {
                summary += $" {more:N0} files are left for the next run: press Start copying again.";
            }

            Log(summary);
            PlanText.Text = summary;
        }
        finally
        {
            SetBusy(false, "");
        }

        await ScanAsync();
    }

    private void ShowPlan(PreparedSync prepared)
    {
        var rows = prepared.Copies.Select(c => new PlanRow(c)).ToList();
        if (prepared.WillDelete)
        {
            rows.AddRange(prepared.Plan.Deletes.Select(d => new PlanRow(d)));
        }

        planByPath = rows.ToDictionary(r => r.Path, StringComparer.OrdinalIgnoreCase);
        PlanGrid.ItemsSource = rows;

        if (prepared.SafetyStop is not null)
        {
            PlanText.Text = "Safety stop: " + prepared.SafetyStop;
            return;
        }

        var plan = prepared.Plan;
        var text = $"{prepared.SourceCount:N0} files in the cloud folder, {prepared.MirrorCount:N0} in the mirror, {plan.Unchanged:N0} unchanged. "
                   + $"This run copies {prepared.Copies.Count:N0} files ({Bytes.Format(prepared.BytesToCopy)}, "
                   + $"{Bytes.Format(prepared.BytesToDownload)} downloaded from the cloud).";
        if (prepared.LeftByDownloadCap + prepared.LeftByLimit > 0)
        {
            text += $" {prepared.LeftByDownloadCap + prepared.LeftByLimit:N0} more are left for later runs.";
        }

        if (prepared.SkippedCloudOnly > 0)
        {
            text += $" {prepared.SkippedCloudOnly:N0} cloud-only files are skipped (not on this PC).";
        }

        if (plan.Deletes.Count > 0)
        {
            text += prepared.WillDelete ? $" {plan.Deletes.Count:N0} mirror files go to the trash."
                : prepared.DeleteBlocked ? $" {plan.Deletes.Count:N0} mirror files are no longer in the cloud: more than the limit, so none are removed."
                : $" {plan.Deletes.Count:N0} mirror files are no longer in the cloud (kept).";
        }

        PlanText.Text = text;
    }

    private SyncSettings? ReadSyncSettings()
    {
        var source = CloudFolderBox.Text.Trim();
        var mirror = MirrorFolderBox.Text.Trim();
        if (!Directory.Exists(source))
        {
            Warn($"The cloud folder '{source}' does not exist.");
            return null;
        }

        if (mirror.Length == 0 || !Path.IsPathFullyQualified(mirror))
        {
            Warn("Choose the folder to copy to (a full path, such as E:\\Cloud backup).");
            return null;
        }

        if (!int.TryParse(MaxDeleteBox.Text, out var maxDelete) || maxDelete < 0)
        {
            Warn("The number of files that may be removed must be 0 or more.");
            return null;
        }

        if (!TryReadNumber(MaxDownloadBox.Text, out var maxDownloadGb) || maxDownloadGb <= 0)
        {
            Warn("The download cap must be a number of GB, such as 5.");
            return null;
        }

        int? limit = null;
        if (LimitBox.Text.Trim().Length > 0)
        {
            if (!int.TryParse(LimitBox.Text, out var l) || l <= 0)
            {
                Warn("The number of files per run must be a positive number, or empty for no limit.");
                return null;
            }

            limit = l;
        }

        if (!TryReadNumber(MinFreeBox.Text, out var minFreeGb) || minFreeGb < 0)
        {
            Warn("The free space to keep must be a number of GB, such as 1.");
            return null;
        }

        return new SyncSettings
        {
            SourceRoot = Path.GetFullPath(source),
            MirrorRoot = Path.GetFullPath(mirror),
            KeepLocal = FreeAfterCopyBox.IsChecked != true,
            SizeOnly = SizeOnlyBox.IsChecked == true,
            NewOnly = NewOnlyBox.IsChecked == true,
            DownloadedOnly = DownloadedOnlyBox.IsChecked == true,
            Delete = DeleteBox.IsChecked == true,
            MaxDelete = maxDelete,
            Patterns = FileFilter.ParsePatterns(PatternBox.Text),
            MaxDownload = CapDownloadBox.IsChecked == true ? (long)(maxDownloadGb * (1L << 30)) : null,
            Limit = limit,
            MinFreeBytes = (long)(minFreeGb * (1L << 30)),
        };

        static bool TryReadNumber(string text, out double value) =>
            double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    // ------------------------------------------------------------ shared

    private void OnStop(object sender, RoutedEventArgs e)
    {
        cancel?.Cancel();
        StopButton.IsEnabled = false;
        ProgressText.Text = "Stopping after the current file…";
    }

    private void SetBusy(bool isBusy, string text, bool cancellable = false)
    {
        busy = isBusy;
        foreach (var control in new Control[]
                 {
                     ScanButton, FreeSelectedButton, FreeShownButton, PreviewButton, SyncButton, CloudFolderBox, MirrorFolderBox,
                 })
        {
            control.IsEnabled = !isBusy;
        }

        cancel?.Dispose();
        cancel = isBusy && cancellable ? new CancellationTokenSource() : null;
        StopButton.IsEnabled = isBusy && cancellable;
        Progress.IsIndeterminate = isBusy && !cancellable;
        if (!isBusy)
        {
            Progress.Value = 0;
        }

        ProgressText.Text = text;
    }

    private void SaveSettings()
    {
        settings.CloudFolder = CloudFolderBox.Text.Trim();
        settings.MirrorFolder = MirrorFolderBox.Text.Trim();
        settings.FreeAfterCopy = FreeAfterCopyBox.IsChecked == true;
        settings.SizeOnly = SizeOnlyBox.IsChecked == true;
        settings.NewOnly = NewOnlyBox.IsChecked == true;
        settings.DownloadedOnly = DownloadedOnlyBox.IsChecked == true;
        settings.Delete = DeleteBox.IsChecked == true;
        settings.MaxDelete = int.TryParse(MaxDeleteBox.Text, out var maxDelete) ? maxDelete : 50;
        settings.Pattern = PatternBox.Text;
        settings.CapDownload = CapDownloadBox.IsChecked == true;
        settings.MaxDownloadGb = double.TryParse(MaxDownloadBox.Text, CultureInfo.InvariantCulture, out var gb) ? gb : 5;
        settings.Limit = LimitBox.Text.Trim();
        settings.MinFreeGb = double.TryParse(MinFreeBox.Text, CultureInfo.InvariantCulture, out var free) ? free : 1;
        settings.Save();
    }

    private void Log(string message)
    {
        LogBox.AppendText($"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}");
        LogBox.ScrollToEnd();
    }

    private void Warn(string message)
    {
        Log(message);
        MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Info(string message) =>
        MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Information);

    private static string? ExistingOrNull(string path) => Directory.Exists(path.Trim()) ? path.Trim() : null;
}
