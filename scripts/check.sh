#!/usr/bin/env bash
# Build, unit tests and an end-to-end smoke test of the web API. Prints one line per step and the failures in full.
#
# Usage: scripts/check.sh [--offline]
#   --offline  restore from offline/packages (see scripts/pack-offline.sh) instead of nuget.org
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

restore=(dotnet restore DiskScanCross.sln --verbosity quiet)
if [[ "${1:-}" == "--offline" ]]; then
  restore+=(--configfile NuGet.offline.config)
fi

step() { echo "== $1"; }

run_quiet() {
  local log
  log="$(mktemp)"
  if ! "$@" >"$log" 2>&1; then
    cat "$log"
    rm -f "$log"
    exit 1
  fi
  rm -f "$log"
}

step "restore";  run_quiet "${restore[@]}"
step "build";    run_quiet dotnet build DiskScanCross.sln -c Release --no-restore --nologo -v q
step "tests";    run_quiet dotnet test DiskScanCross.sln -c Release --no-build --nologo -v q
step "smoke";    python3 scripts/smoke.py
echo "OK"
