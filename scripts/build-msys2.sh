#!/bin/bash
# Builds Redis from the official release tarball and packages it, inside the
# pinned MSYS2 environment. The release workflow and local builds both run this
# script through scripts/build-msys2.ps1, so the build steps are the same too.
#
# Usage: build-msys2.sh <version> <tarball> <work-dir> [<RedisService publish dir>]
# Leaves in <work-dir>:
#   Redis-<version>-Windows-x64-msys2/  and .zip
#   Redis-<version>-Windows-x64-msys2-with-Service/ and .zip (if a publish dir is given)
set -euo pipefail

# Paths may be given in Windows form (D:\...); cygpath turns them into MSYS2 paths.
version=$1
tarball=$(cygpath -ua "$2")
work=$(cygpath -ua "$3")
publish=${4:+$(cygpath -ua "$4")}
repo=$(cd "$(dirname "$0")/.." && pwd)
dist=Redis-$version-Windows-x64

# Same messages, sort order and dates whatever the PC's language and time zone.
export LC_ALL=C TZ=UTC

mkdir -p "$work"
cd "$work"
rm -rf "redis-$version" "$dist-msys2" "$dist-msys2-with-Service" "$dist-msys2.zip" "$dist-msys2-with-Service.zip"

# Compile fix for MSYS2's dlfcn.h (dladdr is hidden otherwise). Changing it a
# second time does nothing.
sed -i 's/__GNU_VISIBLE/1/' /usr/include/dlfcn.h

tar -xzf "$tarball"
# Fixed build ID: by default Redis builds it from the host name and the time of
# the build. Taking the time from the source instead makes every build of the
# same version get the same ID, wherever it is built.
SOURCE_DATE_EPOCH=$(stat -c %Y "redis-$version/src/version.h")
export SOURCE_DATE_EPOCH

cd "redis-$version/src" && ./mkreleasehdr.sh
sed -i 's/\"\;/\"/' asciilogo.h
echo '" Redis for Windows Project Home \n"' >> asciilogo.h
echo '" https://github.com/redis-windows/redis-windows  \n\n";' >> asciilogo.h
sed -i 's/all: \(.*\) module_tests$/all: \1/' Makefile
cd ..

# OPTIMIZATION=-O2 (not CFLAGS) so Redis doesn't add -flto: with LTO on MSYS2,
# identical string literals aren't merged across LTO partitions, so
# `init == SDS_NOINIT` in sds.c fails and DUMP of a large bitmap memcpys from
# the SDS_NOINIT literal and crashes.
# Build Redis core only. The official release tarball bundles the Redis 8
# modules (RedisJSON, RediSearch, ...), which don't build on MSYS2; "core"
# skips them (GitHub's source archive never had them).
# FD_SETSIZE=4096: Redis uses select() here, and MSYS2's default FD_SETSIZE of
# 1024 is below maxclients (3168); a client fd past it overwrote memory and
# crashed the server at ~1,140 connections.
# -ffile-prefix-map: the debug information records the build folder; writing
# it as "." makes the exes the same wherever they are built (CI: D:\a\...,
# a PC: E:\redis_build\work\...). It changes no code.
make BUILD_TLS=yes OPTIMIZATION=-O2 CFLAGS="-Wno-char-subscripts -DFD_SETSIZE=4096 -ffile-prefix-map=$PWD=." -j"$(nproc)" build core
cd ..

# Basic package (without service)
mkdir -p "$dist-msys2"
find "redis-$version" -mindepth 1 -maxdepth 2 -type f -regex '.*\(\.exe\|\.conf\)' -exec cp -f "{}" "$dist-msys2" \;
cp "$repo/README.md" "$repo/README.zh_CN.md" "$repo/start.bat" /usr/bin/msys-2.0.dll /usr/bin/msys-gcc_s-seh-1.dll /usr/bin/msys-stdc++-6.dll "$dist-msys2"
for library in crypto ssl; do
  mapfile -t dlls < <(pacman -Ql libopenssl | awk -v prefix="/usr/bin/msys-$library-" 'index($2, prefix) == 1 && $2 ~ /[.]dll$/ {print $2}')
  if (( ${#dlls[@]} != 1 )); then
    echo "Expected one installed OpenSSL $library DLL, found ${#dlls[@]}" >&2
    exit 1
  fi
  cp "${dlls[0]}" "$dist-msys2"
done
sed -i 's/pidfile \/var\/run/pidfile ./' "$dist-msys2/redis.conf"
# The release tarball's redis.conf loads the bundled modules, which we don't
# build; comment those lines out so Redis can start.
sed -i 's/^loadmodule /# loadmodule /' "$dist-msys2/redis.conf"
if grep -q '^loadmodule ' "$dist-msys2/redis.conf"; then
  echo "redis.conf still loads modules" >&2
  exit 1
fi
zip -q -r "$dist-msys2.zip" "$dist-msys2"

# Service package (with RedisService.exe)
if [ -n "$publish" ]; then
  cp -r "$dist-msys2" "$dist-msys2-with-Service"
  cp "$publish"/* "$dist-msys2-with-Service/"
  zip -q -r "$dist-msys2-with-Service.zip" "$dist-msys2-with-Service"
fi

# The packaged exe can't run in here: it would load the package's own copy of
# msys-2.0.dll next to this shell's. The workflow checks it from PowerShell.
"redis-$version/src/redis-server" --version
