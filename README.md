# CloudFileManage

[![Release](https://img.shields.io/github/v/release/kreaton/CloudFileManage)](https://github.com/kreaton/CloudFileManage/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/CloudFileManage?style=flat&logo=github&color=yellow)](https://github.com/kreaton/CloudFileManage/stargazers)

⭐ If CloudFileManage earns a place on your machine, [star it on GitHub](https://github.com/kreaton/CloudFileManage) — it's free, made by one developer, and stars are how other people find it. I'd also be grateful if you <a href="https://www.buymeacoffee.com/phejndorf"><img src="https://img.shields.io/badge/buy%20me%20a%20coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=black" alt="buy me a coffee ☕" align="top"></a> to show your appreciation.

⬇️ **[Download the installer](https://github.com/kreaton/CloudFileManage/releases/latest/download/CloudFileManage-win-Setup.exe)** · [How to install](#install)

![CloudFileManage: see which cloud files are on this PC, free up space, and mirror a cloud folder](images/banner.png)

Cloud apps such as OneDrive and Dropbox keep their files on Windows as *placeholders*, through the Windows Cloud Files API. A placeholder looks like a normal file, with its real name, size and date, but its contents may be only in the cloud until you open it. CloudFileManage works with any provider that uses this API. It reads those states without downloading anything.

It comes as a Windows app and as a [command-line tool](#command-line), which share the same engine and safety rules. With it you can:

- **See your cloud folders**: list the cloud folders registered on this PC, with each provider's connection state.
- **See where your files are**: count and list which files are cloud-only, which are on this PC, which are pinned ("Always keep on this device") and which haven't been uploaded yet.
- **Free up space**: remove local copies and keep only the cloud link, like Explorer's *Free up space*, to save disk space.
- **Mirror a cloud folder**: keep a separate folder (an external drive, a NAS, a backup folder) a one-way copy of a cloud folder. It adds new files and updates changed ones, and can remove files you deleted in the cloud. Each cloud-only file is downloaded, copied, and then freed again, so the cloud folder doesn't fill up your disk.

Safety comes first:

- **Nothing changes without asking.** The app asks before every change, and on the command line a run without `--apply` only shows what would happen.
- **CloudFileManage never deletes, renames or writes files in the cloud folder.** A delete there would delete the file from the cloud and from all your devices. The only change it makes there is freeing local copies.
- **Files removed or replaced in the mirror go to a trash folder** (`<mirror>\.cloudfilemanage-trash\<date-time>\`), so nothing in the mirror is ever deleted outright.
- **A sync stops before it starts** if the cloud folder looks empty, if the folder's cloud provider reports that it isn't connected, or if more files would be removed than `--max-delete` allows (default 50). A half-synced or signed-out cloud app can't wipe your mirror.
- **One sync run downloads at most 5 GB** (`--max-download`), so a typo can't pull your whole cloud down at once.
- **A sync stops cleanly** if the mirror's drive disappears (an unplugged USB disk), if a drive gets too full, or if 10 files in a row fail (no network, the cloud app stopped). Run it again later to carry on.
- **Windows doesn't go to sleep** while a sync runs, so an overnight transfer isn't cut short.

For copying a whole cloud library to a local disk step by step, see [TRANSFER-GUIDE.md](TRANSFER-GUIDE.md).

## Install

**[Download the installer](https://github.com/kreaton/CloudFileManage/releases/latest/download/CloudFileManage-win-Setup.exe)** and run it. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed and not many people have downloaded it yet, so expect warnings along the way.

The [illustrated install guide](https://kreaton.github.io/WindowsApps/#install) shows each step, and also covers [other blockers](https://kreaton.github.io/WindowsApps/#blocked) such as Smart App Control, antivirus and work PCs.

**You only need to install it once: the app updates itself.** It checks for a newer version each time it starts, downloads it in the background and installs it when you close the app.

Press **F1** in the app for help.

## How to use it

The app opens on a cloud folder and scans it at once; scanning downloads nothing. The **Cloud folder** box lists every cloud folder registered on this PC. You can also type or browse to any other folder. The first tile names the provider and says whether it is connected; it turns red when it isn't. The other tiles show how many files are cloud-only, on this PC, pinned and not uploaded yet.

- **Files** lists every file with its name, state, size and date. The state is a cloud: **blue** means only in the cloud, **red** means downloaded to this PC. Hover over it for details, such as pinned or not uploaded yet. Filter by state, or by name with wildcards such as `*.mov, *.mp4`. **Free selected** and **Free all shown** remove the local copies and keep the cloud link. Opening a freed file later downloads it again. Pinned files are left alone, and both ask before doing anything.
- **Copy to another folder** keeps a mirror folder a copy of the cloud folder. Choose the mirror folder and options; they are explained under [sync](#sync). Press **Preview** to see the plan, which changes nothing; it lists the same name, state, size and date columns, followed by the action, the reason and the result. **Start copying** shows what it will do and asks before it starts. While it runs, the *Result* column fills in, the progress bar shows how far it has got, and **Stop** stops after the current file. Each run writes a CSV log to `%LOCALAPPDATA%\CloudFileManage\logs`.

The window remembers its folders and options in `%LOCALAPPDATA%\CloudFileManage\settings.json`.

---

## For developers

| Project | What it is |
| --- | --- |
| `CloudFileManage.Core` | The DLL with all the logic: placeholder states and Cloud Files API calls (`CloudFiles`), cloud folders and providers (`SyncRoots`), scanning and status (`FileScanner`, `FolderStatus`), the sync plan and its safety rules (`SyncPlanner`, `SyncPreparer`) and its execution (`SyncRunner`) |
| `CloudFileManage.Cli` | Command line, `CloudFileManage.exe` |
| `CloudFileManage.Wpf` | Windows GUI, `CloudFileManage.Wpf.exe` |
| `CloudFileManage.Tests` | xUnit tests |
| `tools/` | `make-icon.ps1` renders the app icon and `make-banner.ps1` the README banner: `pwsh -STA tools/make-icon.ps1` |

Installs and updates use [Velopack](https://velopack.io). The app needs no other libraries.

### Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), on Windows 10 1709 or later.

```bash
dotnet build CloudFileManage.slnx
```

```bash
dotnet test CloudFileManage.Tests
```

`run.bat` builds and starts the window in one step.

### Command line

The installer only includes the Windows app. To use the command line, build `CloudFileManage.Cli`, or run it from source:

```bash
dotnet run --project CloudFileManage.Cli -- folders
```

`CloudFileManage folders` shows the cloud folders on this PC and their paths. The examples below use a OneDrive folder, `"$env:USERPROFILE\OneDrive"`; any cloud folder works the same way. Put paths with spaces in quotes.

#### folders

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

#### status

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

#### free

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

#### sync

```
CloudFileManage sync <cloud-folder> <mirror-folder> [--apply] [--delete] [--max-delete=<n>|all]
                     [--pattern=*.jpg,*.heic] [--size-only] [--new-only] [--downloaded-only]
                     [--limit=<n>] [--max-download=<size>|all] [--keep-local] [--min-free=<size>]
                     [--list] [--log=<file.csv>] [--no-recursive] [--skip-provider-check]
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
| `--new-only` | Copy only files the mirror doesn't have yet. A file already in the mirror is never overwritten, even if it changed in the cloud. |
| `--downloaded-only` | Copy only files already downloaded to this PC; cloud-only files are skipped, so nothing is downloaded. Skipped files are not treated as removed from the cloud, so `--delete` leaves their mirror copies alone. |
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

#### Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | Done, but some files failed (see the output or the log). |
| 2 | Wrong command line, or a folder doesn't exist. |
| 3 | Safety stop: too many removals, the cloud folder looked empty, its provider wasn't connected, a drive was too full or gone, or too many files failed in a row. |

### Things to know

- **Providers.** Any cloud app that keeps its files through the Windows Cloud Files API works, such as OneDrive and Dropbox. Apps that show their files on a virtual drive of their own instead (a separate drive letter) don't use placeholders, and their files appear as *not cloud files*.
- **Dates.** Some cloud apps, especially photo libraries, give a file the date it was downloaded rather than the date it was made. If repeated syncs keep finding "changed" files whose size is the same, use `--size-only`.
- **Settings that change files.** A cloud app setting that changes how files are delivered, such as a photo format setting, changes their names or sizes, and the next sync copies them all again. Decide on such settings before the first big sync.
- **Paired files.** Some photo libraries store a moving photo as an image plus a short video. CloudFileManage copies both as separate files.
- **Hidden and system files** (such as `desktop.ini`) are skipped. Directory links (junctions, symbolic links) in the mirror are not entered.

### How it works

- Each file's state is read from its attributes in the directory listing, which never downloads anything: *recall on data access* / *offline* means cloud-only; a reparse point without those means it is on this PC; *pinned* and *unpinned* are the *Always keep* and *Free up space* marks.
- By default, Windows hides placeholders from programs that haven't opted in, so a downloaded placeholder looks like an ordinary file. CloudFileManage opts in with `RtlSetProcessPlaceholderCompatibilityMode`.
- The pin and *in sync* (uploaded) state comes from `CfGetPlaceholderInfo`, with the file opened for attributes only and with `FILE_FLAG_OPEN_NO_RECALL`.
- The provider's name, version and connection state come from `CfGetSyncRootInfoByPath`. The list of cloud folders comes from the sync roots Windows keeps in the registry (`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager`).
- Freeing a file marks it unpinned (`CfSetPinState`) and then removes the local data at once (`CfDehydratePlaceholder`). If the cloud app refuses the immediate removal, the unpinned mark still makes it free the file shortly.

### Releases

Every push to `main` runs the tests, builds the app on GitHub Actions and publishes a new release, one patch version higher than the last (`.github/workflows/release.yml`). To push without releasing, add `[skip ci]` to the commit message. You can also start a release by hand from the repository's Actions tab, or run `CloudFileManage.Wpf\BuildRelease.ps1` locally. Add `-LocalOnly` to build without uploading.

The repository must stay public, because the update check reads its releases without logging in.

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/CloudFileManage/blob/changelog/CHANGELOG.md) for what changed in each release. It is rebuilt from the commit history after every release (`.github/workflows/changelog.yml`).

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

CloudFileManage is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Microsoft, Dropbox or any other cloud provider or rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library and service the project uses, with version, licence, source and whether it was modified. It also records where the icons and images came from and how they are licensed.
<!-- notices:end -->
