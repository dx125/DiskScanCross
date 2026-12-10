#!/usr/bin/env bash
# Builds the offline NuGet feed: restores the whole solution from the public NuGet source into an isolated package
# cache and copies every package that was used into offline/packages. Run it once on a machine with internet access;
# the feed (offline/packages) is committed, so a clone also builds on a machine that has none. Run it again and
# commit the result after any change of package references.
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

# A fallback folder (Visual Studio registers one) would supply packages that then never reach the feed,
# so restore with a config that has this one source and no fallback folders.
cat >"$cache/NuGet.config" <<CONFIG
<configuration>
  <packageSources>
    <clear />
    <add key="source" value="$source_url" />
  </packageSources>
  <fallbackPackageFolders>
    <clear />
  </fallbackPackageFolders>
</configuration>
CONFIG

dotnet restore DiskScanCross.sln --configfile "$cache/NuGet.config" --force --verbosity quiet

count=0
while IFS= read -r -d '' package; do
  cp "$package" offline/packages/
  count=$((count + 1))
done < <(find "$cache" -name '*.nupkg' -print0)

echo "offline/packages: $count packages"
