# What to verify

The base version was written in an environment that has no .NET SDK: the C# files were only checked for syntax
with a parser, the page script with `node --check`, and the Python and shell scripts with their own syntax checks.
It has since been built and tested on Windows (see the results log); Linux has not been run. Everything that
the log does not cover is unverified.

Record results at the bottom of this file (date, machine, result).

## 1. Build and unit tests

On any machine with the .NET 8 SDK:

```
dotnet --version                       # 8.0.x or newer
dotnet sln DiskScanCross.sln list      # four projects
dotnet build DiskScanCross.sln
dotnet test DiskScanCross.sln
```

Expected: build with no errors; **49 tests**: 41 `[Fact]` and 8 theory cases, 0 failed. A few tests return
early on one platform (symlink tests on Windows, case-sensitivity tests on Windows and macOS); the test runner
reports them as passed.

If the build fails, the most likely places, in order:

1. `src/DiskScanCross.Core/AnalyzeService/DirectoryTreeScanner.cs`: `CreateEntity` became an instance method and
   is passed to `FileSystemEnumerable` as a delegate.
2. `src/DiskScanCross.Web/Program.cs`: minimal API lambdas that return different `Results.*` values, and the
   local functions at the end of the file.
3. `src/DiskScanCross.Web/Jobs.cs`: generic constraints (`where TProgress : struct`) and `Nullable<TProgress>`.
4. `tools/gen-tree/Program.cs`: top-level statements followed by a record declaration, the `TryParse` overloads
   taking an `IFormatProvider`.
5. `tests/.../EntityTreeTests.cs`: path helpers.

## 2. Behaviour that depends on the operating system

These are assumptions about how .NET reports the file system. Each has a test; if one fails, read this list first.

| Assumption | Test | If it fails |
|---|---|---|
| On Linux a symlink to a folder has `FileAttributes.ReparsePoint`, and `DirectoryInfo.LinkTarget` is not null | `AnalyzePaths_DoesNotFollowDirectoryLinks` | the scanner follows symlinks and double counts |
| On Linux a symlink to a file reports `ReparsePoint` | `AnalyzePaths_DoesNotCountSymbolicLinksToFiles` | links are counted with the target's size |
| `/proc/self/mountinfo` has the format the parser expects | `MountTableTests`, and the manual check in section 4 | other mounts are not skipped |
| Dot files are listed with `AttributesToSkip = 0` | `AnalyzePaths_CountsDotFiles` | hidden files are missed |
| `Path.GetFullPath` collapses `..` | `Find_ResolvesDotDotSegmentsBeforeLooking` | a path could escape the check in the node endpoint |

On Windows check by hand that a junction is still skipped and that a OneDrive folder, if one is available, is
scanned and its online-only files show "cloud only".

## 3. Web app and smoke test

```
dotnet build DiskScanCross.sln -c Release
python3 scripts/smoke.py
```

Expected: a line starting with `ok` for each check and `smoke OK` at the end. The script starts the server on
port 5088, scans a generated tree of 3,000 files, and compares the API's totals with Python's own measurement.

If the port is taken: `python3 scripts/smoke.py --port 5099`.

## 4. Manual checks of the page

Start `dotnet run --project src/DiskScanCross.Web` and open http://127.0.0.1:5080.

- [ ] The page opens and the header shows the path style (Unix or Windows) and the case rule.
- [ ] Scan a folder with a few thousand files: the status line shows counters while running and a summary after.
- [ ] Drill down by clicking folders; the breadcrumb returns to any level; sizes in a row add up to the folder size
      (including the "smaller items" row).
- [ ] The largest files tab lists files in descending size order with full paths.
- [ ] Duplicates: make two folders with a copy of one file under different names; the group appears, and the
      "frees" value equals one copy's size.
- [ ] Cancel during a scan of a large folder (for example `/usr`) stops the progress and re-enables Scan.
- [ ] A file named `<b>x</b>.txt` or `a&b.txt` is shown literally, not interpreted.
- [ ] (Linux) Scan `/` with "Stay on one file system" on: it finishes in reasonable time and no `/proc`, `/sys`
      or `/dev` content appears. Turn the option off: `/proc` and `/sys` are still absent, other mounts appear.
- [ ] Requests with a foreign Host header are refused: `curl -H "Host: example.org" http://127.0.0.1:5080/api/info`
      answers 421.
- [ ] An error path is shown, not swallowed: a path that does not exist gives "Path not found".

## 5. Synthetic tree tool

```
dotnet run --project tools/gen-tree -- --root .testdata/a --files 20000 --seed 1
dotnet run --project tools/gen-tree -- --root .testdata/b --files 20000 --seed 1
diff -r .testdata/a .testdata/b && echo identical
```

Expected: the trees are identical (same seed, same options). Running it again on a non-empty folder must
refuse; with `--force` it clears and refills only a folder that holds the `.gen-tree` marker.

## 6. Offline restore (the target machine has no internet)

The feed `offline/packages` is committed. After a change of package references rebuild it on a machine with
internet access with `scripts/pack-offline.sh` (expected: `offline/packages: N packages`, 15 today) and commit it.
`python3 scripts/check-offline-feed.py` checks that every package and every net8.0 dependency of the projects is in the feed.
To prove it is complete, restore a fresh clone with an empty package cache:

```
NUGET_PACKAGES="$(mktemp -d)" dotnet restore DiskScanCross.sln --configfile NuGet.offline.config
```

Then on the offline machine:

```
scripts/check.sh --offline
```

Expected: restore, build, tests and smoke pass with no network. If restore asks for a package that is not in
`offline/packages`, run the pack script again on the networked machine and commit the result.

## 7. Performance baseline (write the numbers down)

These numbers are the starting point for the roadmap; record them once on the target machine.

```
dotnet run --project tools/gen-tree -c Release -- --root .testdata/big --files 1000000 --dirs 40000 --max-size 4096
```

Then scan `.testdata/big` in the page and note: scan time, peak memory of the web process (`ps -o rss`), and
whether the page stays usable. The expected order of magnitude is tens of seconds and a few hundred MB.

## Results log

| Date | Machine / OS | Section | Result |
|---|---|---|---|
| 2026-12-10 | Windows 11 Home, SDK 8.0.408 and 11.0.100-rc.2 | 1 | Passed after fixing two compile errors (a wrong interface name in `DuplicateFinderService`, missing `InternalsVisibleTo`): 0 warnings, 49 of 49 tests. |
| 2026-12-10 | Windows 11 Home, SDK 11.0.100-rc.2, Python 3.11 | 3 | Release build and `smoke OK`, after fixing `smoke.py`, which parsed the HTML page as JSON. `scripts/check.sh` stops at the smoke step here because `python3` is the Microsoft Store stub; `python scripts/smoke.py` was run instead. |
| 2026-12-10 | Windows 11 Home, SDK 8.0.408 | 6 | Fresh clone, empty package and HTTP caches, proxy pointing nowhere: offline restore, build, 49 of 49 tests and `smoke OK`, run step by step. With one package removed from the feed the restore fails. Needed a fix first: `NuGet.offline.config` was not valid XML. Not run on Linux or with the network physically off. |
