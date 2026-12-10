# DiskScanCross

A disk-usage analyzer that runs the same way on Linux and Windows. It scans folders or whole drives,
shows where the space goes (drill-down by size), lists the largest files and finds duplicate files
between two folders. The UI is a web page served by a small local ASP.NET Core app, so it needs only
a .NET 8 SDK and a browser.

The project grew out of **DiskAnalyze**, a Windows-only WPF tool; its git history is kept in this
repository. The WPF front end is gone, the scanning core was ported to `net8.0` and made
cross-platform. See [docs/HISTORY.md](docs/HISTORY.md).

The long-term goal is a **storage index engine**: a compact on-disk index of millions of files that is
updated incrementally, compared across time and used for duplicate search without re-reading the disk.
The plan is in [docs/ROADMAP.md](docs/ROADMAP.md).

## Quick start

Requirements: .NET 8 SDK, a browser. Python 3 only for the smoke test.

```
dotnet build DiskScanCross.sln
dotnet test DiskScanCross.sln
dotnet run --project src/DiskScanCross.Web
```

Open <http://127.0.0.1:5080>, enter a folder, press **Scan**. The server listens on the loopback
interface only and refuses requests addressed to other host names (see
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#security)).

`scripts/check.sh` runs restore, build, tests and an end-to-end smoke test of the HTTP API
(`scripts/smoke.py`) and prints one line per step.

### Without internet access

NuGet needs a package source. On a machine with internet access run `scripts/pack-offline.sh` once; it
fills `offline/packages` (not in git). Copy the repository including `offline/` to the offline machine
and restore from it:

```
dotnet restore DiskScanCross.sln --configfile NuGet.offline.config
dotnet build DiskScanCross.sln --no-restore
dotnet test DiskScanCross.sln --no-build
```

or simply `scripts/check.sh --offline`. The default configuration is untouched, so a normal machine
keeps restoring from nuget.org.

## Layout

| Path | What it is |
|---|---|
| `src/DiskScanCross.Core` | Scanner, entity tree, duplicate finder, path and mount rules. No UI, no web types. |
| `src/DiskScanCross.Web` | ASP.NET Core minimal API and the single-page UI (embedded `Ui/index.html`). |
| `tests/DiskScanCross.Core.Tests` | xUnit tests; they use real temporary folders. |
| `tools/gen-tree` | Writes a reproducible synthetic file tree for tests and benchmarks. |
| `scripts/` | `check.sh`, `smoke.py`, `pack-offline.sh`. |
| `docs/` | Architecture, roadmap, history, and the list of what to verify by hand. |

## Documents

* [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): components, platform rules, HTTP API, limits.
* [docs/ROADMAP.md](docs/ROADMAP.md): the staged plan with a measurable acceptance bar per stage.
* [docs/VERIFY.md](docs/VERIFY.md): what has and has not been run, and the manual checks.
* [docs/HISTORY.md](docs/HISTORY.md): where the code comes from.

## License

MIT, see [LICENSE](LICENSE).
