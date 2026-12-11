# <img src="CloudFileManage.Wpf/Assets/CloudFileManage-256.png" width="40" align="top" alt=""> CloudFileManage

[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)

**See which of your cloud files are on this PC and which are only in the cloud, free up local space, and mirror a cloud folder to another disk without filling your own.**

Cloud apps such as OneDrive and Dropbox keep their files on Windows as *placeholders*, through the Windows Cloud Files API. A placeholder looks like a normal file, with its real name, size and date, but its contents may be only in the cloud until you open it. CloudFileManage works with any provider that uses this API. It reads those states without downloading anything.

It comes as a command-line tool (`CloudFileManage.exe`) and as a window (`CloudFileManage.Wpf.exe`, see [The window](#the-window)). Both share the same engine and safety rules. It can:

- **`folders`**: list the cloud folders registered on this PC, with each provider's connection state.
- **`status`**: count (and list) which files are cloud-only, which are on this PC, which are pinned ("Always keep on this device") and which haven't been uploaded yet.
- **`free`**: remove local copies and keep only the cloud link, like Explorer's *Free up space*, to save disk space.
- **`sync`**: keep a separate folder (an external drive, a NAS, a backup folder) a one-way copy of a cloud folder. It adds new files and updates changed ones, and can remove files you deleted in the cloud. Each cloud-only file is downloaded, copied, and then freed again, so the cloud folder doesn't fill up your disk.

Safety comes first:

- **Nothing changes without `--apply`.** A run without it shows what would happen. The window asks before every change.
- **CloudFileManage never deletes, renames or writes files in the cloud folder.** A delete there would delete the file from the cloud and from all your devices. The only change it makes there is freeing local copies.
- **Files removed or replaced in the mirror go to a trash folder** (`<mirror>\.cloudfilemanage-trash\<date-time>\`), so nothing in the mirror is ever deleted outright.
- **A sync stops before it starts** if the cloud folder looks empty, if the folder's cloud provider reports that it isn't connected, or if more files would be removed than `--max-delete` allows (default 50). A half-synced or signed-out cloud app can't wipe your mirror.
- **One sync run downloads at most 5 GB** (`--max-download`), so a typo can't pull your whole cloud down at once.
- **A sync stops cleanly** if the mirror's drive disappears (an unplugged USB disk), if a drive gets too full, or if 10 files in a row fail (no network, the cloud app stopped). Run it again later to carry on.
- **Windows doesn't go to sleep** while a sync runs, so an overnight transfer isn't cut short.

For copying a whole cloud library to a local disk step by step, see [TRANSFER-GUIDE.md](TRANSFER-GUIDE.md).

## Build

Requires the .NET 10 SDK (or newer) on Windows 10 1709 or later.

```powershell
dotnet build -c Release
```

The command-line program is `CloudFileManage.Cli\bin\Release\net10.0\CloudFileManage.exe`, and the window is `CloudFileManage.Wpf\bin\Release\net10.0-windows\CloudFileManage.Wpf.exe`. `run.bat` builds and starts the window in one step. For single self-contained exes that run without .NET installed:

```powershell
dotnet publish CloudFileManage.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

```powershell
dotnet publish CloudFileManage.Wpf -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## The window

`CloudFileManage.Wpf.exe` opens on a cloud folder and scans it at once; scanning downloads nothing. The **Cloud folder** box lists every cloud folder registered on this PC. You can also type or browse to any other folder. The first tile names the provider and says whether it is connected; it turns red when it isn't. The other tiles show how many files are cloud-only, on this PC, pinned and not uploaded yet.

- **Files** lists every file with its name, state, size and date. The state is a cloud: **blue** means only in the cloud, **red** means downloaded to this PC. Hover over it for details, such as pinned or not uploaded yet. Filter by state, or by name with wildcards such as `*.mov, *.mp4`. **Free selected** and **Free all shown** remove local copies, like `free --apply`. Pinned files are left alone, and both ask before doing anything.
- **Copy to another folder** is `sync`. Choose the mirror folder and options (they match the `sync` options below). Press **Preview** to see the plan, which changes nothing; it lists the same name, state, size and date columns, followed by the action, the reason and the result. **Start copying** shows what it will do and asks before it starts. While it runs, the *Result* column fills in, the progress bar shows how far it has got, and **Stop** stops after the current file. Each run writes a CSV log to `%LOCALAPPDATA%\CloudFileManage\logs`.

The window remembers its folders and options in `%LOCALAPPDATA%\CloudFileManage\settings.json`.

## Command line

`CloudFileManage folders` shows the cloud folders on this PC and their paths. The examples below use a OneDrive folder, `"$env:USERPROFILE\OneDrive"`; any cloud folder works the same way. Put paths with spaces in quotes.

### folders

```
CloudFileManage folders
```

```
Cloud folders registered on this PC:

  OneDrive - Personal
    C:\Users\you\OneDrive
    OneDrive - Personal 26.213.1101.0009: connected
```

The state is what the provider last reported: *connected*, *connected, syncing*, *not connected* (its app isn't running), *offline* (no connection to the cloud), *stopped* or *in error*.

### status

```
CloudFileManage status <cloud-folder> [--list[=all|cloud|local]] [--csv=<file>] [--no-recursive]
```

```
Folder: C:\Users\you\OneDrive
Cloud:  OneDrive - Personal: connected

Files                              5,928     53.7 GB
  Cloud only (not on this PC)      5,715     52.2 GB
  On this PC                         213      1.5 GB
    always keep (pinned)               0         0 B
    being freed (unpinned)             0         0 B
    not uploaded yet                   0         0 B
```

| Option | Meaning |
|---|---|
| `--list` | Also list every file with its state, size and date. `--list=cloud` or `--list=local` shows only those. |
| `--csv=<file>` | Write every file and its state to a CSV file (UTF-8 with BOM, so it opens in Excel). |
| `--no-recursive` | Only the folder itself, not its subfolders. |

### free

```
CloudFileManage free <cloud-folder> [--apply] [--pattern=*.mov,*.mp4] [--older-than=<days>]
                     [--min-size=<size>] [--include-pinned] [--log=<file.csv>] [--no-recursive]
```

Removes the local copy of files that are on this PC and keeps the cloud link. Opening a freed file later downloads it again.

| Option | Meaning |
|---|---|
| `--apply` | Free the files. Without it, only list what would be freed. |
| `--pattern=<list>` | Only files whose name matches one of these wildcards, separated by commas. |
| `--older-than=<days>` | Only files last changed more than this many days ago. |
| `--min-size=<size>` | Only files at least this large, such as `50MB`. |
| `--include-pinned` | Also free files set to *Always keep on this device*. Without it they are left alone. |
| `--log=<file.csv>` | Write the result for each file to a CSV file. |

A file that hasn't been uploaded to the cloud yet can't be freed; it is reported and skipped. Some cloud apps accept the request but free the file a little later; these are reported as *queued*.

Example: free all videos over 100 MB that haven't changed for a month:

```powershell
CloudFileManage free "$env:USERPROFILE\OneDrive" --pattern=*.mov,*.mp4 --min-size=100MB --older-than=30 --apply
```

### sync

```
CloudFileManage sync <cloud-folder> <mirror-folder> [--apply] [--delete] [--max-delete=<n>|all]
                     [--pattern=*.jpg,*.heic] [--size-only] [--limit=<n>] [--max-download=<size>|all]
                     [--keep-local] [--min-free=<size>] [--list] [--log=<file.csv>]
                     [--no-recursive] [--skip-provider-check]
```

Files are matched by their path relative to each folder (ignoring letter case). A file is copied if it isn't in the mirror yet, or if its size or its last-changed date differs (by more than 2 seconds). The copy gets the original's dates, so the next run sees it as unchanged.

For each file to copy:

1. If it is cloud-only, the cloud app downloads it when CloudFileManage reads it. This waits until the download is done.
2. It is copied to `<name>.cloudfilemanage-partial` in the mirror, its size is checked, and it is renamed to its real name. An interrupted copy never leaves a half file under the real name.
3. If the file was cloud-only before, its local copy is freed again. Files that were already on this PC stay there.

Before each file, CloudFileManage checks that the drives have room for it plus a reserve (`--min-free`, default 1 GB). If not, it stops.

| Option | Meaning |
|---|---|
| `--apply` | Do the sync. Without it, only show the plan (the first 20 items, or all with `--list`). |
| `--delete` | Also remove mirror files that are no longer in the cloud folder (moved to the trash folder, see above). Without it, they are kept and only counted. |
| `--max-delete=<n>` | If more than this many files would be removed, remove none and stop with exit code 3. Default 50. `all` turns the check off; use it only once you have checked the plan. |
| `--pattern=<list>` | Only sync files whose name matches one of these wildcards. Files outside the pattern are ignored on both sides, so `--delete` never touches them. |
| `--size-only` | Compare only sizes, not dates. Use this if your cloud app changes file dates when it downloads files again, which would otherwise make every file look changed. |
| `--limit=<n>` | Copy at most this many files in this run. Good for a first try. |
| `--max-download=<size>` | Download at most this much from the cloud in this run; the rest waits for a later run. Default `5GB`. `all` lifts the cap. Files already on this PC don't count. |
| `--keep-local` | Don't free downloaded files after copying them. |
| `--min-free=<size>` | Free space to keep on each drive. Default `1GB`. |
| `--log=<file.csv>` | Write every action and its result to a CSV file. |
| `--skip-provider-check` | Sync even if the folder's cloud provider reports that it isn't connected. |

A first sync of a large folder is best done in steps. Check the plan, try a few files, then let each run take up to the download cap until nothing is left:

```powershell
CloudFileManage sync "$env:USERPROFILE\OneDrive" "E:\OneDrive mirror"
```

```powershell
CloudFileManage sync "$env:USERPROFILE\OneDrive" "E:\OneDrive mirror" --apply --limit=10
```

```powershell
CloudFileManage sync "$env:USERPROFILE\OneDrive" "E:\OneDrive mirror" --apply --log=sync.csv
```

Once the mirror is complete, a regular run with `--delete` keeps it exact:

```powershell
CloudFileManage sync "$env:USERPROFILE\OneDrive" "E:\OneDrive mirror" --apply --delete
```

Ctrl+C stops after the current file, and so does a missing drive or 10 failures in a row. Running the same command again carries on where it stopped.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | Done, but some files failed (see the output or the log). |
| 2 | Wrong command line, or a folder doesn't exist. |
| 3 | Safety stop: too many removals, the cloud folder looked empty, its provider wasn't connected, a drive was too full or gone, or too many files failed in a row. |

## Things to know

- **Providers.** Any cloud app that keeps its files through the Windows Cloud Files API works, such as OneDrive and Dropbox. Apps that show their files on a virtual drive of their own instead (a separate drive letter) don't use placeholders, and their files appear as *not cloud files*.
- **Dates.** Some cloud apps, especially photo libraries, give a file the date it was downloaded rather than the date it was made. If repeated syncs keep finding "changed" files whose size is the same, use `--size-only`.
- **Settings that change files.** A cloud app setting that changes how files are delivered, such as a photo format setting, changes their names or sizes, and the next sync copies them all again. Decide on such settings before the first big sync.
- **Paired files.** Some photo libraries store a moving photo as an image plus a short video. CloudFileManage copies both as separate files.
- **Hidden and system files** (such as `desktop.ini`) are skipped. Directory links (junctions, symbolic links) in the mirror are not entered.

## How it works

- Each file's state is read from its attributes in the directory listing, which never downloads anything: *recall on data access* / *offline* means cloud-only; a reparse point without those means it is on this PC; *pinned* and *unpinned* are the *Always keep* and *Free up space* marks.
- By default, Windows hides placeholders from programs that haven't opted in, so a downloaded placeholder looks like an ordinary file. CloudFileManage opts in with `RtlSetProcessPlaceholderCompatibilityMode`.
- The pin and *in sync* (uploaded) state comes from `CfGetPlaceholderInfo`, with the file opened for attributes only and with `FILE_FLAG_OPEN_NO_RECALL`.
- The provider's name, version and connection state come from `CfGetSyncRootInfoByPath`. The list of cloud folders comes from the sync roots Windows keeps in the registry (`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager`).
- Freeing a file marks it unpinned (`CfSetPinState`) and then removes the local data at once (`CfDehydratePlaceholder`). If the cloud app refuses the immediate removal, the unpinned mark still makes it free the file shortly.

## Project layout

| Project | Contents |
|---|---|
| `CloudFileManage.Core` | Placeholder states and Cloud Files API calls (`CloudFiles`), cloud folders and providers (`SyncRoots`), scanning and status (`FileScanner`, `FolderStatus`), the sync plan and its safety rules (`SyncPlanner`, `SyncPreparer`) and its execution (`SyncRunner`). |
| `CloudFileManage.Cli` | The `CloudFileManage` command. |
| `CloudFileManage.Wpf` | The window (WPF). |
| `tools/make-icon.ps1` | Renders the app icon (`CloudFileManage.Wpf/Assets`) from the same cloud shape the lists use: `pwsh -STA tools/make-icon.ps1`. |
| `CloudFileManage.Tests` | xUnit tests: `dotnet test`. |

## License

MIT, see [LICENSE](LICENSE).
