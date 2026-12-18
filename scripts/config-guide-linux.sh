#!/bin/bash
# Linux reference results for the configuration guide: builds the same Redis
# tarball on Linux and tests every option, inside the container image pinned in
# toolchain/toolchain.lock (linux-image), so the compiler, libraries and Python
# are the same wherever it runs. Needs Docker.
#
# Usage: scripts/config-guide-linux.sh <version> <tarball> <out-dir>
# Writes <out-dir>/options.json, results-linux.json and redis.conf.upstream.
set -euo pipefail

version=$1
tarball=$2
out=$3

if [ -z "${CONFIG_GUIDE_IN_CONTAINER:-}" ]; then
  repo=$(cd "$(dirname "$0")/.." && pwd)
  image=$(awk '$1 == "linux-image" {print $2; exit}' "$repo/toolchain/toolchain.lock")
  [ -n "$image" ] || { echo "toolchain.lock has no linux-image line" >&2; exit 1; }
  mkdir -p "$out"
  tarball_dir=$(cd "$(dirname "$tarball")" && pwd)
  out_dir=$(cd "$out" && pwd)
  # As the calling user, so the results belong to them (CI uploads them).
  exec docker run --rm --user "$(id -u):$(id -g)" \
    -e CONFIG_GUIDE_IN_CONTAINER=1 -e HOME=/tmp \
    -v "$repo:/repo:ro" -v "$tarball_dir:/src:ro" -v "$out_dir:/out" \
    "$image" bash /repo/scripts/config-guide-linux.sh "$version" "/src/$(basename "$tarball")" /out
fi

# Inside the container.
export LC_ALL=C.UTF-8 TZ=UTC
python3 --version
gcc --version | head -1
work=$(mktemp -d)
tar -xzf "$tarball" -C "$work"
src="$work/redis-$version"
make -C "$src/src" BUILD_TLS=yes OPTIMIZATION=-O2 -j"$(nproc)" > "$work/build.log" 2>&1 || { tail -50 "$work/build.log"; exit 1; }
cp "$src/redis.conf" "$out/redis.conf.upstream"
python3 -I /repo/tools/config-guide/configguide.py extract --source "$src" --out "$out/options.json"
python3 -I /repo/tools/config-guide/configguide.py verify --options "$out/options.json" --bin "$src/src" --platform linux --out "$out/results-linux.json"
