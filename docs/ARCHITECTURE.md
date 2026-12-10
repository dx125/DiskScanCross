# Architecture

```
DiskScanCross.Web  (ASP.NET Core minimal API + embedded page)
   |  uses
DiskScanCross.Core (net8.0 class library, no UI)
   AnalyzeService/   AnalyzeDiskService -> DirectoryTreeScanner, ScanOptions, ScanProgress, CloudFiles
   DiskEntities/     BaseFileSystemEntity, DirectoryEntityInfo, FileEntityInfo, EntityTree
   Duplicates/       DuplicateFinderService, DuplicateFileGroup, DuplicateSearchProgress
   IO/               PathRules, MountTable
   Reporting/        RelayProgress<T>
```

`DiskScanCross.Core` depends on nothing but the .NET base libraries. `DiskScanCross.Web` is the only
project that knows about HTTP; everything the page shows is computed in Core (`EntityTree.Slice`,
`EntityTree.LargestFiles`, `EntityTree.FindChain`) so it is tested without a server.

## Scan

1. `AnalyzeDiskService.AnalyzePathsAsync` turns each existing path into a root entity (directory or file).
2. `ScanOptions.BuildSkippedDirectories` computes the set of directories that are never entered:
   excluded paths, other mount points (when `StayOnFileSystem` is on), and kernel interfaces such as `/proc`.
3. `DirectoryTreeScanner` runs `ProcessorCount` workers over a shared channel of directories. Each
   directory is owned by exactly one worker, lists its entries in one `FileSystemEnumerable` pass and
   enqueues its subdirectories. Counters are published once per directory.
4. `AnalyzeDiskService` reports progress every 200 ms, awaits the scan and calls `CalculateSize()` on every
   root (an iterative, post-order sum).

The result is an object tree held in memory. That is the base version's main limit: roughly 200-300 bytes per
entry, so a few million files already cost gigabytes. Stage 1 of the [roadmap](ROADMAP.md) replaces it.

## Platform rules

| Question | Windows | Linux / macOS |
|---|---|---|
| Default roots | ready fixed drives | `/` |
| Case of paths | insensitive | sensitive on Linux; insensitive on macOS (`PathRules.IsCaseInsensitive`) |
| Directory links | junctions and symlinks are not followed; other reparse points (cloud folders) are | symlinks are not followed |
| File links | a reparse point on a file is usually a cloud placeholder and is counted | a symlink is skipped; its target is counted where it lives |
| Cloud-only files | counted as 0 bytes, never hashed | not applicable |
| Other file systems | not distinguished | skipped by default; `/proc`, `/sys`, `/dev` and similar are always skipped |
| Hidden files | counted | dot files counted |

Known gaps (each has a stage in the roadmap):

* A file's size is its logical length. Sparse files and compressed file systems occupy less, and hard links
  are counted once per name (stage 8).
* Folders the process may not read are skipped silently; their space is not reported (stage 8).
* Changes made while a scan runs may or may not be seen; the tree is a best-effort snapshot.

## Duplicates

`DuplicateFinderService` scans two folders, keeps only files whose (size, lower-cased extension) occurs on both
sides, hashes those with SHA-256 in parallel and groups by (size, extension, hash). When one folder contains
the other, the comparison is "the rest of the outer folder" against "the inner folder", so a file is never its
own duplicate. Empty files and cloud-only placeholders are ignored.

## HTTP API

All bodies are JSON with camelCase names. Scans and duplicate searches are background jobs: start one, poll its
status, read its result. At most four jobs of each kind are kept; starting another drops the oldest finished one.

| Method and path | Purpose |
|---|---|
| `GET /` | the page |
| `GET /api/info` | default roots, home folder, path separator, case rule |
| `POST /api/scans` | body `{paths?, stayOnFileSystem?, exclude?}`; returns `{id}`; no paths means the default roots |
| `GET /api/scans/{id}` | `state` (`running`, `completed`, `failed`, `canceled`), counters, current path, `totalSize` once completed |
| `DELETE /api/scans/{id}` | cancels a running scan and forgets it |
| `GET /api/scans/{id}/node?path=&limit=` | one folder: breadcrumb, largest children (default 200), count and size of the rest |
| `GET /api/scans/{id}/largest-files?limit=` | the largest files of the whole scan (default 100) |
| `POST /api/duplicates` | body `{left, right}`; returns `{id}` |
| `GET /api/duplicates/{id}?limit=` | phase and progress; when completed the groups with the most reclaimable space first |
| `DELETE /api/duplicates/{id}` | cancels and forgets |

Errors are `{error: "..."}` with status 400 (bad input) or 404 (unknown job or a path outside the scan).

## Security

The API reveals file names of the machine, so:

* it listens on `127.0.0.1:5080` unless `--urls` says otherwise;
* a middleware answers 421 to requests whose `Host` is not `localhost` or a loopback address (this stops
  DNS-rebinding from a web page open in the same browser); `DiskScanCross:AllowAnyHost=true` turns it off;
* the page builds its DOM with `textContent` only, because file names are untrusted text;
* nothing in the API changes or deletes files.

## Tests

`tests/DiskScanCross.Core.Tests` creates real folders under the system temp directory (`TempDirectory`) and
removes them afterwards. Tests that depend on the platform return early where the behavior does not apply
(for example file symlinks on Windows) and say so in a comment. `scripts/smoke.py` checks the HTTP layer against
a tree written by `tools/gen-tree` and measured independently by Python.
