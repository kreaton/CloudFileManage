# Copying a whole iCloud Photos library to a local disk

This guide copies an iCloud Photos library (here about 54 GB, 5,900 files) to a local or external disk with CloudFileManage, so that you end up with a complete, checked copy. It uses iCloud for Windows, which is already signed in on this PC, and doesn't fill your C: drive: each photo is downloaded, copied and freed again.

The commands below use the command line. In the window (`CloudFileManage.Wpf.exe`), the same steps are **Copy to another folder → Preview / Start copying**, with the same options.

## 1. Prepare

- **The target disk.** It needs about 60 GB free: the library plus some room. Format it **NTFS** (or exFAT). FAT32 can't hold files over 4 GB, so a long video would fail. Connect it directly, not through a USB hub that sleeps. The examples use `E:\iCloud Photos`.
- **Power.** Plug the laptop in. CloudFileManage keeps Windows awake while it copies, but not if the battery runs out or the lid closes with "sleep on lid close" set.
- **iCloud for Windows.** Open it and check that **Photos** is on. Decide on the photo format setting now (keep HEIC/HEVC originals or convert to the most compatible format). Changing it later changes the files, and the next sync would copy them all again.
- **Let iCloud finish listing.** After a fresh sign-in, iCloud adds placeholders gradually. Run `status` twice, a few minutes apart. The file count must not change.

```powershell
CloudFileManage status "$env:USERPROFILE\Pictures\iCloud Photos\Photos"
```

- **Compare with your iPhone.** In the Photos app, the bottom of **Library** shows "N Photos, M Videos". The folder usually holds **more** files than that, because a Live Photo is two files (image + `.MOV`). It should never hold clearly fewer. If it does, iCloud hasn't finished, or the photos you're missing are in Shared Albums, which are kept apart and are not in this folder.

## 2. Look at the plan (changes nothing)

```powershell
CloudFileManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos" --max-download=all
```

It should show all files as "to add", the total size, and how much must be downloaded.

## 3. Try 20 files

```powershell
CloudFileManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos" --apply --limit=20
```

Open a few of the copies on E: (a photo, a HEIC, a video) to check that they are complete. In the iCloud folder, the same files are cloud-only again.

## 4. Copy everything

Start the full copy, preferably in the evening. The log goes outside the mirror folder, so that a later `--delete` doesn't see it as a stray file:

```powershell
CloudFileManage sync "$env:USERPROFILE\Pictures\iCloud Photos\Photos" "E:\iCloud Photos" --apply --max-download=all --log="$env:USERPROFILE\Documents\icloud-photos-sync.csv"
```

How long it takes depends on your internet download speed and on how fast iCloud serves the files. 54 GB is about 40 minutes at 200 Mbit/s, 2.5 hours at 50 Mbit/s and 6 hours at 20 Mbit/s; iCloud is often slower than the line.

If you'd rather do it in parts, leave out `--max-download=all`. Each run then takes 5 GB (about 11 runs for 54 GB).

**If it stops** (Ctrl+C or Stop, network trouble, 10 failures in a row, a disconnected disk), run the same command again. Files already copied count as unchanged, and only what's missing is copied. A file that was being copied when it stopped is never left half-written under its real name.

## 5. Check the copy

1. Run the dry run from step 2 again. It must say **"This run copies 0 files"**, with every file **unchanged**.
2. Search the log for `failed`. There should be none, or they must have been copied by a later run (step 2 then says 0).
3. In Explorer, *Properties* of `E:\iCloud Photos` should show the same number of files and about the same size as `status` (53.6 GB).
4. Open a handful of photos and videos from different years.

## 6. Make it a real backup

One copy on one external disk is not yet a backup. Disks fail, and get lost or dropped. Make a second copy, either on another disk or in another place. The independent option below works well for that.

## 7. Afterwards

- **Keeping the copy up to date:** run step 4 again now and then. Add `--delete` only if you want photos you deleted in iCloud to disappear from the copy as well (they go to `E:\iCloud Photos\.cloudfilemanage-trash`, and never more than 50 at once without `--max-delete`).
- **If you mean to delete photos from iCloud** to free iCloud storage after copying them, never run a sync with `--delete` afterwards. It would move your only copies to the trash folder. Delete in iCloud only after step 5.

## Other ways, and when to use them

| Way | Good for | Watch out for |
|---|---|---|
| **CloudFileManage** (this guide) | Uses the iCloud for Windows already signed in; resumable; checks every copy; keeps C: from filling up; can keep the copy up to date. | Gets what iCloud for Windows shows in the Photos folder, in the format set in iCloud for Windows. Shared Albums are not included. |
| **Apple's data copy** ([privacy.apple.com](https://privacy.apple.com) → *Request a copy of your data* → iCloud Photos) | An independent, complete second copy straight from Apple, including originals and a CSV of the photo details. | Apple takes up to several days to prepare it; you then download it as a series of large zip files and unpack them. |
| **icloudpd** (open source, [github.com/icloud-photos-downloader](https://github.com/icloud-photos-downloader/icloud_photos_downloader)) | Downloads straight from iCloud to any folder, by date folders, and can be re-run to fetch new photos. | You give your Apple ID and two-factor codes to a third-party tool, and must sign in again every couple of months. It doesn't work with Advanced Data Protection unless web access to iCloud data is on. |
| **icloud.com** (Photos in a browser) | A few hundred photos. | At most 1,000 at a time, downloaded as zips; for 5,900 files that's slow and easy to get wrong. |
| Store and download-site "iCloud downloader" apps | – | They ask for your Apple ID. Prefer Apple's own tools, or open source you can check. |
