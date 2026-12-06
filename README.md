# iCloudManage

[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)

**See which iCloud files are on your PC and which are only in the cloud, free up local space, and mirror iCloud to another folder without filling your disk.**

iCloud for Windows keeps your iCloud Drive and iCloud Photos files as *placeholders* (it uses the Windows Cloud Files API, as OneDrive does). A placeholder looks like a normal file, with its real name, size and date, but its contents may be only in the cloud. iCloudManage reads those states without downloading anything, and can:

- **`status`**: count (and list) which files are cloud-only, which are on this PC, which are pinned ("Always keep on this device") and which haven't been uploaded yet.
- **`free`**: remove local copies and keep only the cloud link, like Explorer's *Free up space*, to save disk space.
- **`sync`**: keep a separate folder (an external drive, a NAS, a backup folder) a one-way copy of iCloud. It adds new files and updates changed ones, and can remove files you deleted from iCloud. Each cloud-only file is downloaded, copied, and then freed again, so your iCloud folder doesn't fill up your disk.

Safety comes first:

- **Nothing changes without `--apply`.** A run without it shows what would happen.
- **iCloudManage never deletes, renames or writes files in the iCloud folder.** A delete there would delete the photo from iCloud on all your devices. The only change it makes there is freeing local copies.
- **Files removed or replaced in the mirror go to a trash folder** (`<mirror>\.icloudmanage-trash\<date-time>\`), so nothing in the mirror is ever deleted outright.
- **A sync stops** if the iCloud folder looks empty, if iCloud isn't running, or if more files would be removed than `--max-delete` allows (default 50). A half-synced or signed-out iCloud can't wipe your mirror.
- **One sync run downloads at most 5 GB** (`--max-download`), so a typo can't pull your whole library down at once.

## Build

Requires the .NET 10 SDK (or newer) on Windows 10 1709 or later.

```powershell
dotnet build -c Release
```

The program is `ICloudManage.Cli\bin\Release\net10.0\iCloudManage.exe`. For a single self-contained exe that runs without .NET installed:

```powershell
dotnet publish ICloudManage.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Usage

In the examples, the iCloud Photos folder is `"$env:USERPROFILE\Pictures\iCloud Photos\Photos"`. iCloud Drive is usually `"$env:USERPROFILE\iCloudDrive"`. Put paths with spaces in quotes.

### status

```
iCloudManage status <icloud-folder> [--list[=all|cloud|local]] [--csv=<file>] [--no-recursive]
```

```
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
iCloudManage free <icloud-folder> [--apply] [--pattern=*.mov,*.mp4] [--older-than=<days>]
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

A file that hasn't been uploaded to iCloud yet can't be freed; it is reported and skipped. Sometimes iCloud accepts the request but frees the file a little later; these are reported as *queued*.

Example: free all videos over 100 MB that haven't changed for a month:

```powershell
iCloudManage free "$env:USERPROFILE\Pictures\iCloud Photos\Photos" --pattern=*.mov,*.mp4 --min-size=100MB --older-than=30 --apply
```

### sync

```
iCloudManage sync <icloud-folder> <mirror-folder> [--apply] [--delete] [--max-delete=<n>|all]
                  [--pattern=*.jpg,*.heic] [--size-only] [--limit=<n>] [--max-download=<size>|all]
                  [--keep-local] [--min-free=<size>] [--list] [--log=<file.csv>]
                  [--no-recursive] [--skip-icloud-check]
```

Files are matched by their path relative to each folder (ignoring letter case). A file is copied if it isn't in the mirror yet, or if its size or its last-changed date differs (by more than 2 seconds). The copy gets the original's dates, so the next run sees it as unchanged.

For each file to copy:

1. If it is cloud-only, iCloud downloads it when iCloudManage reads it. This waits until the download is done.
2. It is copied to `<name>.icloudmanage-partial` in the mirror, its size is checked, and it is renamed to its real name. An interrupted copy never leaves a half file under the real name.
3. If the file was cloud-only before, its local copy is freed again. Files that were already on this PC stay there.

Before each file, iCloudManage checks that the drives have room for it plus a reserve (`--min-free`, default 1 GB). If not, it stops.

| Option | Meaning |
|---|---|
| `--apply` | Do the sync. Without it, only show the plan (the first 20 items, or all with `--list`). |
| `--delete` | Also remove mirror files that are no longer in iCloud (moved to the trash folder, see above). Without it, they are kept and only counted. |
| `--max-delete=<n>` | If more than this many files would be removed, remove none and stop with exit code 3. Default 50. `all` turns the check off; use it only once you have checked the plan. |
| `--pattern=<list>` | Only sync files whose name matches one of these wildcards. Files outside the pattern are ignored on both sides, so `--delete` never touches them. |
| `--size-only` | Compare only sizes, not dates. Use this if iCloud changes file dates when it downloads files again, which would otherwise make every file look changed. |
| `--limit=<n>` | Copy at most this many files in this run. Good for a first try. |
| `--max-download=<size>` | Download at most this much from iCloud in this run; the rest waits for a later run. Default `5GB`. `all` lifts the cap. Files already on this PC don't count. |
| `--keep-local` | Don't free downloaded files after copying them. |
| `--min-free=<size>` | Free space to keep on each drive. Default `1GB`. |
| `--log=<file.csv>` | Write every action and its result to a CSV file. |
| `--skip-icloud-check` | Sync even if no iCloud process is running. |

A first sync of a large library is best done in steps. Check the plan, try a few files, then let each run take up to the download cap until nothing is left:

```powershell
iCloudManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos mirror"
```

```powershell
iCloudManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos mirror" --apply --limit=10
```

```powershell
iCloudManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos mirror" --apply --log=sync.csv
```

Once the mirror is complete, a regular run with `--delete` keeps it exact:

```powershell
iCloudManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos mirror" --apply --delete
```

Ctrl+C stops after the current file. Running the same command again carries on where it stopped.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | Done, but some files failed (see the output or the log). |
| 2 | Wrong command line, or a folder doesn't exist. |
| 3 | Safety stop: too many removals, the iCloud folder looked empty, iCloud wasn't running, or the disk was too full. |

## Things to know about iCloud

- **Dates.** In iCloud Photos, a file's date may be when iCloud downloaded it, not when the photo was taken. If repeated syncs keep finding "changed" files whose size is the same, use `--size-only`.
- **Duplicate names.** iCloud Photos is one flat folder, so names don't collide there. In iCloud Drive, files in different folders can share a name; they are told apart by their folder path.
- **Formats.** iCloud's *Download originals* vs *most compatible* setting changes extensions and sizes (HEIC vs JPG). Changing it makes many files look new.
- **Live Photos** come as an image plus a `.MOV`. Both are separate files to iCloudManage.
- **Hidden and system files** (such as `desktop.ini`) are skipped. Directory links (junctions, symbolic links) in the mirror are not entered.

## How it works

- Each file's state is read from its attributes in the directory listing, which never downloads anything: *recall on data access* / *offline* means cloud-only; a reparse point without those means it is on this PC; *pinned* and *unpinned* are the *Always keep* and *Free up space* marks.
- By default, Windows hides placeholders from programs that haven't opted in, so a downloaded placeholder looks like an ordinary file. iCloudManage opts in with `RtlSetProcessPlaceholderCompatibilityMode`.
- The pin and *in sync* (uploaded) state comes from `CfGetPlaceholderInfo`, with the file opened for attributes only and with `FILE_FLAG_OPEN_NO_RECALL`.
- Freeing a file marks it unpinned (`CfSetPinState`) and then removes the local data at once (`CfDehydratePlaceholder`). If iCloud refuses the immediate removal, the unpinned mark still makes iCloud free the file shortly.

## Project layout

| Project | Contents |
|---|---|
| `ICloudManage.Core` | Placeholder states and Cloud Files API calls (`CloudFiles`), scanning (`FileScanner`), the sync plan (`SyncPlanner`) and its execution (`SyncRunner`). |
| `ICloudManage.Cli` | The `iCloudManage` command. |
| `ICloudManage.Tests` | xUnit tests: `dotnet test`. |

## License

MIT, see [LICENSE](LICENSE).
