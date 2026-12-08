# Thief Fan Mission Manager
### A Thief 1,2,3 & System Shock 2 Mission Loader
Fan Mission Selector for the NewDark versions of System Shock 2, Thief 1 &amp; Thief 2 and for the Sneaky Upgraded version of Thief 3. You need to have the .NET Framework 4.8 installed on your pc for this to work.

[Discussion thread on TTLG.com](http://www.ttlg.com/forums/showthread.php?t=135810) | [Demo video of latest build](https://www.youtube.com/watch?v=ZwENQX5gC8g)

![](http://i.imgur.com/lVJJLfy.jpg)

## Thief Fan Mission Manager (TFMM) vX.Y

A fan mission manager for **Thief 1/Gold**, **Thief 2** and **System Shock 2** (NewDark) and **Thief: Deadly Shadows** (Sneaky Upgrade). It replaces the games' built-in FMSel: pick a mission from your archive library and TFMM installs it and starts the game.

### Requirements
- Windows with .NET Framework 4.8
- Thief 1/Gold and Thief 2 with NewDark (included in TFix / T2Fix)
- System Shock 2 with NewDark 2.4 or later (SS2Tool)
- Thief: Deadly Shadows with the Sneaky Upgrade

### Install
1. Download `TFMM-vX.Y.zip` below and unzip it into its own folder (not a game folder, not Program Files).
2. Follow **TFMM Setup Guide.html** in that folder. It walks through connecting each game, step by step.
   In TFMM it's also under **Help → Setup Guide** (F1) and the **Setup Guide** button in Settings.

### Upgrading from an older TFMM
- Copy your old `TFMM.db` and `TFMM.cfg` into the new folder to keep your missions, ratings and notes. The database is upgraded automatically.
- Point your games' `fm_selector` / `ExternSelector` at the new `TFMM.dll`.
- In **Settings**, set an **Installed Mission Folder** for each game, then click **Use install folder** in each game.
- Run **File → Rescan Mission Details** and **File → Re-read Mission Text** once to fill in the new columns and fix accented names.

### What's new
- **Installed Mission Folders:** choose where each game's missions are unzipped, one folder per mission.
- **Use install folder:** one click sets the game's `fm_path` (or the Sneaky Upgrade's `InstallPath`) to match. This fixes Thief Gold and System Shock 2 starting the original missions instead of the fan mission.
- **NewDark and Scripts columns:** see which missions were built with NewDark and which custom scripts they use. The filter searches scripts too.
- **More reliable game detection:** Thief 1, Thief 2 and System Shock 2 are now detected from the mission files themselves, including NewDark-era missions and custom gamesys files.
- **Readmes:** accented and non-English text now displays correctly (including old DOS-era readmes); .txt readmes use a fixed-width font.
- **Automatic fixes before launch:** old Thief missions that started with the original training mission now start correctly, and mods that would override a mission's own files are skipped for that mission.
- **Smarter Sync:** moved or renamed archives keep their ratings and notes; deleted archives are removed; an offline drive or NAS never deletes anything.
- **Progress:** Sync, Rescan and Re-read show the elapsed time.
- **Ratings:** gold stars, saved as soon as you click.
- **Setup guide** built in (Help → Setup Guide).

### Fixes
- No crash when an archive is damaged or a mission folder is missing during Sync.
- **Uninstall** now respects "No", and backs up saves before deleting. Uninstalling a Thief: Deadly Shadows mission you never played no longer fails.
- Edits (ratings, status, names) are no longer lost when you close the window right after making them.
- Closing TFMM after **Return to TFMM** no longer relaunches the last mission.
- Filter box no longer crashes on `'`, `[`, `*` or `%`.
- Sound conversion can no longer hang TFMM.
- Fixed a hang on Dark Mod archives.

### Under the hood
- Targets .NET Framework 4.8.
- Archives are handled by the maintained Squid-Box.SevenZipSharp, which also refuses to unzip files outside the mission folder.

![Hit Counter](http://tolsen64.com:8080/hc/index.php?id=GitHub.TFMM-fmsel")
