# History

## Origin

DiskScanCross starts from **DiskAnalyze**, a personal Windows disk-usage tool written in C# with WPF
(`net10.0-windows`). Its eight commits are part of this repository's history (`git log` shows them
before the port).

## What was kept

* The parallel, channel-based directory scanner (`DirectoryTreeScanner`): one worker per core, one
  enumeration pass per directory, no `FileInfo` allocations.
* The entity tree (`BaseFileSystemEntity`, `DirectoryEntityInfo`, `FileEntityInfo`) with an iterative size
  calculation that survives 200,000 levels of nesting.
* The two-folder duplicate finder (size and extension prefilter, then SHA-256), including its handling of
  nested selections.
* The OneDrive placeholder detection, now used on Windows only.
* The unit tests, rewritten to use `/` in paths and, where needed, symbolic links instead of junctions.

## What changed in the port

| Area | DiskAnalyze | DiskScanCross |
|---|---|---|
| Target | `net10.0` and `net10.0-windows` | `net8.0` everywhere |
| UI | WPF, MVVM | ASP.NET Core minimal API and a web page |
| Roots | `DriveInfo.GetDrives()` | drives on Windows, `/` elsewhere |
| Path comparison | always case-insensitive | by platform (`PathRules`) |
| Links | junctions and directory symlinks skipped | also file symlinks skipped on Unix |
| Other mounts | not considered | skipped by default on Linux (`/proc/self/mountinfo`) |
| Settings, themes, photo-analysis switches | present | removed with the WPF front end |

## What was removed on purpose

The WPF project, the settings store and the unfinished photo-browser plans. They belong to the desktop
application, not to the scanning engine this repository is about.
