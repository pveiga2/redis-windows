#!/bin/bash
# Prints an msys2-package line for every package installed in this MSYS2, with
# the file name and SHA-256 from MSYS2's signed repository database. Paste the
# output into toolchain.lock to move the build to newer packages.
#
# Run it in a fresh MSYS2 made from the installer named in toolchain.lock (or a
# newer one, then update the msys2-installer line too), after:
#   pacman -Syuu --noconfirm     (twice, until nothing is left to update)
#   pacman -S --needed --noconfirm gcc make pkg-config libopenssl openssl-devel zip
set -euo pipefail

db=/var/lib/pacman/sync/msys.db
[ -f "$db" ] || { echo "$db is missing: run pacman -Sy first" >&2; exit 1; }
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
bsdtar -xf "$db" -C "$tmp"

pacman -Q | while read -r name version; do
  desc="$tmp/$name-$version/desc"
  if [ ! -f "$desc" ]; then
    echo "$name $version is not in the repository database (outdated or not from msys)" >&2
    exit 1
  fi
  file=$(awk '$0 == "%FILENAME%" {getline; print; exit}' "$desc")
  sha=$(awk '$0 == "%SHA256SUM%" {getline; print; exit}' "$desc")
  echo "msys2-package $name $version $file $sha"
done
