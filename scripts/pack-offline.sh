#!/usr/bin/env bash
# Builds the offline NuGet feed: restores the whole solution from the public NuGet source into an isolated package
# cache and copies every package that was used into offline/packages. Run it once on a machine with internet access;
# the feed (offline/, not in git) then travels with the sources to the machine that has none.
#
# Usage: scripts/pack-offline.sh [source-url]     (default: https://api.nuget.org/v3/index.json)
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
source_url="${1:-https://api.nuget.org/v3/index.json}"

cache="$(mktemp -d)"
trap 'rm -rf "$cache"' EXIT
export NUGET_PACKAGES="$cache"

rm -rf offline/packages
mkdir -p offline/packages

dotnet restore DiskScanCross.sln --source "$source_url" --verbosity quiet

count=0
while IFS= read -r -d '' package; do
  cp "$package" offline/packages/
  count=$((count + 1))
done < <(find "$cache" -name '*.nupkg' -print0)

echo "offline/packages: $count packages"
