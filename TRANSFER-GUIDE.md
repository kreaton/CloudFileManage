# Copying a whole cloud library to a local disk

This guide copies everything in a cloud folder (say 50 GB and some thousand files) to a local or external disk with CloudFileManage, so that you end up with a complete, checked copy. It works through the cloud app that is already signed in on this PC, and doesn't fill your C: drive: each file is downloaded, copied and freed again.

The commands below use the command line. In the window (`CloudFileManage.Wpf.exe`), the same steps are **Copy to another folder → Preview / Start copying**, with the same options. `<cloud-folder>` is the folder `CloudFileManage folders` lists for your cloud, and the examples copy to `E:\Cloud backup`.

## 1. Prepare

- **The target disk.** It needs room for the whole library plus about 10% extra. Format it **NTFS** (or exFAT). FAT32 can't hold files over 4 GB, so a long video would fail. Connect it directly, not through a USB hub that sleeps.
- **Power.** Plug the laptop in. CloudFileManage keeps Windows awake while it copies, but not if the battery runs out or the lid closes with "sleep on lid close" set.
- **The cloud app.** Check that it is running and signed in: `CloudFileManage folders` must show your folder as *connected*. Decide on any setting that changes how files are delivered (such as a photo format setting) now. Changing it later changes the files, and the next sync would copy them all again.
- **Let the cloud app finish listing.** After a fresh sign-in, a cloud app adds placeholders gradually. Run `status` twice, a few minutes apart. The file count must not change.

```powershell
CloudFileManage status "<cloud-folder>"
```

- **Compare with the cloud.** Check the number of files (or photos and videos) your cloud's website or phone app shows. The folder may hold *more* files than a photo app counts, because some photo formats are stored as two files (an image and a short video). It should never hold clearly fewer. If it does, the cloud app hasn't finished, or the missing items (such as shared albums) are kept outside this folder.

## 2. Look at the plan (changes nothing)

```powershell
CloudFileManage sync "<cloud-folder>" "E:\Cloud backup" --max-download=all
```

It should show all files as "to add", the total size, and how much must be downloaded.

## 3. Try 20 files

```powershell
CloudFileManage sync "<cloud-folder>" "E:\Cloud backup" --apply --limit=20
```

Open a few of the copies on E: (a document, a photo, a video) to check that they are complete. In the cloud folder, the same files are cloud-only again.

## 4. Copy everything

Start the full copy, preferably in the evening. The log goes outside the mirror folder, so that a later `--delete` doesn't see it as a stray file:

```powershell
CloudFileManage sync "<cloud-folder>" "E:\Cloud backup" --apply --max-download=all --log="$env:USERPROFILE\Documents\cloud-sync.csv"
```

How long it takes depends on your internet download speed and on how fast the cloud serves the files. 50 GB is about 35 minutes at 200 Mbit/s, 2.3 hours at 50 Mbit/s and 6 hours at 20 Mbit/s. Clouds are often slower than the line.

If you'd rather do it in parts, leave out `--max-download=all`. Each run then takes 5 GB (about 10 runs for 50 GB).

**If it stops** (Ctrl+C or Stop, network trouble, 10 failures in a row, a disconnected disk), run the same command again. Files already copied count as unchanged, and only what's missing is copied. A file that was being copied when it stopped is never left half-written under its real name.

## 5. Check the copy

1. Run the dry run from step 2 again. It must say **"This run copies 0 files"**, with every file **unchanged**.
2. Search the log for `failed`. There should be none, or they must have been copied by a later run (step 2 then says 0).
3. In Explorer, *Properties* of `E:\Cloud backup` should show the same number of files and about the same size as `status`.
4. Open a handful of files from different folders and years.

## 6. Make it a real backup

One copy on one external disk is not yet a backup. Disks fail, and get lost or dropped. Make a second copy, either on another disk or in another place. Many cloud services also offer a full export of your data from their website, which makes a good independent second copy.

## 7. Afterwards

- **Keeping the copy up to date:** run step 4 again now and then. Add `--delete` only if you want files you deleted in the cloud to disappear from the copy as well. They go to `E:\Cloud backup\.cloudfilemanage-trash`, and never more than 50 at once without `--max-delete`.
- **If you mean to delete files from the cloud** to free cloud storage after copying them, never run a sync with `--delete` afterwards. It would move your only copies to the trash folder. Delete in the cloud only after step 5.

## Other ways

| Way | Good for | Watch out for |
|---|---|---|
| **CloudFileManage** (this guide) | Uses the cloud app already signed in; resumable; checks every copy; keeps C: from filling up; can keep the copy up to date. | Gets what the cloud app shows in its folder, in the format its settings give. Items the app keeps outside the folder are not included. |
| **The cloud's own data export** (on its website) | An independent, complete second copy straight from the provider. | It can take days to prepare, and often comes as a series of large zip files to download and unpack. |
| **Downloading from the website** | A few hundred files. | Usually limited to a number of files at a time, downloaded as zips; slow and easy to get wrong for thousands of files. |
| Third-party "cloud downloader" apps | – | They ask for your account password. Prefer the provider's own tools, or open source you can check. |
