# Roadmap

## Where this goes

The base version scans a folder into an object tree and throws it away. That is fine for a few hundred thousand
files and useless for the real problem: a machine with millions of files where nobody wants to wait for a full
scan again, wants to know what grew since last week, and wants duplicates found without re-reading the disk.

The target is a **storage index engine**:

* a compact index of every file (path, size, times, flags) that costs tens of bytes per file, not hundreds;
* stored on disk, loaded in seconds, queryable without a scan;
* updated incrementally, from directory times or from file-system notifications, and always equal to what a
  fresh full scan would produce;
* comparable across time (snapshots and diffs);
* the basis for duplicate search that reads as few bytes as possible;
* the basis for a cleanup that can be previewed, undone and survives a crash.

## Status of the base version

Done: parallel scanner, entity tree, two-folder duplicate finder, platform rules (case, links, mounts), HTTP API,
folder drill-down page, largest files, duplicates page, synthetic tree generator, smoke test.
What has been run is in [VERIFY.md](VERIFY.md).

## How the stages are planned

Each stage is a milestone of its own: it ends in a working, tested state and has an acceptance bar that can be
measured with `tools/gen-tree` trees. The stages are sequential (each one builds on the previous), except where
noted. The estimates assume one developer; a stage is 3-6 hours.

Common rules for every stage:

* Behaviour first: a differential test compares the new component with the simple one it replaces
  (the object tree, a full scan, brute-force hashing) on generated trees.
* Numbers in a bar are measured on a tree from `gen-tree` with a fixed seed and written into the stage's
  notes in this file when it is done.
* No new package without need; whatever is added must be in `scripts/pack-offline.sh` output.

## Stage 1: compact index and snapshot file (4-6 h)

Replace the object tree with a columnar index: parallel arrays for parent, name offset, size, modification time
and flags; names stored once in a UTF-8 pool, sorted children per directory. Define a versioned binary snapshot
format with a checksum, with save and load. The web layer reads the index instead of the object tree.

Acceptance bar:

* `EntityTree` queries (`Find`, `Slice`, `LargestFiles`) give identical results on the index and on the object
  tree for random generated trees (differential test).
* 1,000,000 files: heap after scan at most 80 bytes per entry (measured with `GC.GetTotalMemory(true)`).
* Loading a 1,000,000-entry snapshot takes at most 1.5 s; a snapshot with a flipped byte is rejected.

## Stage 2: incremental rescan (4-6 h)

Rescan against a previous index: list only directories whose modification time changed, plus new ones; drop
removed subtrees; keep the rest untouched. Two modes: **fast** (directory times only; misses in-place edits of
a file inside an unchanged directory, which is documented) and **exact** (lists every directory but reuses the
index for names that did not change).

Acceptance bar:

* After a random mutation of 1% of the files (`gen-tree --mutate`, added to this stage), exact mode produces an
  index byte-identical to a fresh full scan; fast mode does so whenever the mutation changed directory times.
* Fast rescan after 1% of the directories changed takes at most 10% of the full scan time.
* Renamed, moved, deleted and replaced-by-directory entries are covered by tests.

## Stage 3: snapshot history and diff (3-5 h)

Keep several snapshots per root; compare two of them with a merge over the sorted path order: added, removed,
grown, shrunk, with sizes rolled up to folders. API and page: "what grew since <snapshot>".

Acceptance bar:

* Diff of two 1,000,000-entry snapshots takes at most 3 s and at most 200 MB.
* Rolled-up folder deltas equal the deltas computed by brute force on small trees (differential test).
* Diff of a snapshot with itself is empty; diff(a, b) is the mirror of diff(b, a).

## Stage 4: live updates from the file system (4-6 h)

Keep the index current with `FileSystemWatcher` (inotify on Linux, `ReadDirectoryChangesW` on Windows): batch
events, apply them, and on buffer overflow or a missed watch fall back to rescanning only the affected subtree.
Watch limits (`fs.inotify.max_user_watches`) are detected and reported, not crashed on.

Acceptance bar:

* 1,000 creates, deletes and renames in a watched tree are reflected within 2 s; afterwards the index equals a
  fresh full scan.
* A burst of 100,000 events (forced overflow) ends in the same equality, through the fallback.
* Watch limit exhaustion switches the affected part to polling and says so in the API status.

## Stage 5: duplicates at scale (4-6 h)

Duplicate search over one index instead of two folders: group by size, then by a hash of the first and last
4 KB, then full hashes only for what is still ambiguous. Hard links of the same file are recognised through
device and inode (a small platform call: `statx` on Linux, `GetFileInformationByHandle` on Windows) and are not
reported as duplicates of each other. A persistent hash cache keyed by (path, size, modification time) lets a
second search read almost nothing.

Acceptance bar:

* The result equals brute-force full hashing on a 20,000-file tree with 10% copies and with same-size,
  different-content decoys (differential test).
* On that tree the partial-hash step removes at least 90% of the same-size decoys, so the bytes read for full
  hashes are at most 15% of the size of all same-size candidates.
* A second search with a warm cache reads at most 1% of the bytes of the first.
* Hard links are reported as one file, not as duplicates.

## Stage 6: treemap and large lists in the page (3-5 h)

A squarified treemap as an engine-free layout model in Core (tested), drawn on a canvas by the page, with
drill-down by click. Long lists (100,000 rows) are virtualized in the page.

Acceptance bar:

* Layout tests: rectangle areas are proportional to sizes within rounding, rectangles do not overlap and stay
  inside the parent, the result is deterministic.
* Layout of 50,000 nodes takes at most 100 ms.
* The page stays responsive (a frame under 50 ms) while scrolling a 100,000-row list; checked by hand and
  written down in VERIFY.md.

## Stage 7: cleanup with preview, quarantine and undo (4-6 h)

Turn duplicate groups into a deletion plan with a keep-rule (oldest, shortest path, preferred folder), show it
as a dry run, and execute it by moving files into a quarantine folder with a write-ahead journal. Undo restores
from the journal. Safety rules: only inside scanned roots, never follow links, never touch the quarantine itself,
re-check size and modification time right before a move.

Acceptance bar:

* The same input always gives the same plan (determinism test).
* A crash injected between any two steps of an execution (tests kill the operation at every journal position)
  leaves a state that recovery repairs: every file is either at its place or in the quarantine, never lost.
* Undo restores every moved file byte-for-byte and the original modification time.
* A file changed after the plan was made is skipped and reported.

## Stage 8: platform accuracy (3-5 h)

Allocated size instead of logical length (sparse files, compression), hard links counted once, unreadable
folders reported with the amount of space that could not be accounted for, long paths on Windows, case
collisions when comparing across systems.

Acceptance bar:

* A sparse file of 1 GB with 1 MB written is reported as about 1 MB on disk and 1 GB logical.
* The total of a tree with hard links equals what `du` reports on Linux (checked by hand, recorded in VERIFY.md).
* A folder with no read permission appears in the scan summary with its name; the unaccounted size is shown.

## Order and total

Stages 1 to 8 in order. Together about 30-45 hours. Stages 3 and 6 can be swapped if the page is wanted earlier.
Stage 8 can move earlier if platform accuracy turns out to matter for the numbers of other stages.
