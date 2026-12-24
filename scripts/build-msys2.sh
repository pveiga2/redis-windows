#!/bin/bash
# Builds Redis from the official source and packages it, inside the pinned
# MSYS2 environment. The source is the redis/redis commit pinned in
# toolchain/source.lock, exported by scripts/redis-source.ps1. The release
# workflow and local builds both run this script through
# scripts/build-msys2.ps1, so the build steps are the same too.
#
# Usage: build-msys2.sh <version> <source .tar.gz> <work-dir> [<publish dir: RedisService.exe, RedisManager.exe>]
# REDIS_SOURCE_COMMIT: the redis/redis commit of the source (for the exes' details).
# REDIS_DIST: start of the package names, Redis-<version or release tag>-Windows-x64.
# Leaves in <work-dir>:
#   $REDIS_DIST-msys2/  and .zip
#   $REDIS_DIST-msys2-with-Service/ and .zip (if a publish dir is given)
set -euo pipefail

# Paths may be given in Windows form (D:\...); cygpath turns them into MSYS2 paths.
version=$1
tarball=$(cygpath -ua "$2")
work=$(cygpath -ua "$3")
publish=${4:+$(cygpath -ua "$4")}
repo=$(cd "$(dirname "$0")/.." && pwd)
source_commit=${REDIS_SOURCE_COMMIT:-}
if [[ ! $source_commit =~ ^[0-9a-f]{40}$ ]]; then
  echo "REDIS_SOURCE_COMMIT must be the full redis/redis commit of the source (got '$source_commit')" >&2
  exit 1
fi
dist=${REDIS_DIST:?}

# Same messages, sort order and dates whatever the PC's language and time zone.
export LC_ALL=C TZ=UTC

# Deletes files and folders, trying again for up to 30 seconds: on Windows this
# fails while another program has one of them open or is still deleting them
# (a delete in Explorer, the search index, a virus scanner).
remove() {
  local try
  for ((try = 0; try < 15; try++)); do
    rm -rf -- "$@" 2> /dev/null && return
    (( try == 0 )) && echo "Waiting for another program to let go of the old files in $PWD"
    sleep 2
  done
  rm -rf -- "$@" && return
  echo "Could not delete the old files in $PWD. Close Explorer windows, terminals and programs that use this folder, then try again." >&2
  return 1
}

mkdir -p "$work"
cd "$work"
remove "redis-$version" "$dist-msys2" "$dist-msys2-with-Service" "$dist-msys2.zip" "$dist-msys2-with-Service.zip"

# Compile fix for MSYS2's dlfcn.h (dladdr is hidden otherwise). Changing it a
# second time does nothing.
sed -i 's/__GNU_VISIBLE/1/' /usr/include/dlfcn.h

tar -xzf "$tarball"
# Fixed build ID: by default Redis builds it from the host name and the time of
# the build. Taking the time from the source instead (git archive gives every
# file the commit's date) makes every build of the same version get the same
# ID, wherever it is built.
SOURCE_DATE_EPOCH=$(stat -c %Y "redis-$version/src/version.h")
export SOURCE_DATE_EPOCH

cd "redis-$version/src" && ./mkreleasehdr.sh
sed -i 's/\"\;/\"/' asciilogo.h
# Startup banner: this fork's address (the build comes from here, not from
# the original redis-windows project).
echo '" Redis for Windows Project Home \n"' >> asciilogo.h
echo '" https://github.com/pveiga2/redis-windows  \n\n";' >> asciilogo.h
sed -i 's/all: \(.*\) module_tests$/all: \1/' Makefile

# preload-file (load a backup at startup) with "appendonly yes": Redis puts the
# backup into its append-only folder, and first deletes the file that has that
# name there unless both paths are the same text. On Windows one file has many
# paths: /cygdrive/c/Redis/x is also /Redis/x, which may be what Redis calls it
# itself, and /cygdrive/c/REDIS/X. So a preload-file naming the server's own
# files deleted the only copy. Compare the files, not the text; also in the
# clean-up afterwards, which deletes every file the manifest doesn't name.
if grep -q '^static int aofInstallPreloadFile(' aof.c; then
  cat > same-file.txt <<'C'

/* Windows build: true if both paths lead to the same file, however they are
 * written. MSYS2 takes these numbers from Windows' volume and file IDs. */
static int aofSameFile(char *a, char *b) {
    struct stat sa, sb;
    if (!strcmp(a, b)) return 1;
    return stat(a, &sa) == 0 && stat(b, &sb) == 0 &&
           sa.st_dev == sb.st_dev && sa.st_ino == sb.st_ino;
}

/* The same for two names in the append-only folder. */
static int aofSameName(char *a, char *b) {
    sds path_a = makePath(server.aof_dirname, a);
    sds path_b = makePath(server.aof_dirname, b);
    int same = aofSameFile(path_a, path_b);
    sdsfree(path_a);
    sdsfree(path_b);
    return same;
}
C
  sed -i -e '/^#include <sys\/param.h>$/r same-file.txt' \
    -e 's/^    if (!strcmp(source_path, target_path)) {$/    if (aofSameFile(source_path, target_path)) {/' \
    -e 's/ strcmp(preload_path, current_absolute_path) == 0;$/ aofSameFile(preload_path, current_absolute_path);/' \
    -e 's/ !strcmp(am->base_aof_info->file_name, name))$/ aofSameName(am->base_aof_info->file_name, name))/' \
    -e 's/^        if (!strcmp(ai->file_name, name))$/        if (aofSameName(ai->file_name, name))/' aof.c
  rm same-file.txt
  # Two functions and one call between them, four changed comparisons.
  if (( $(grep -c -E 'aofSame(File|Name)\(' aof.c) != 7 )); then
    echo "src/aof.c looks different in this Redis version: check that preload-file can't delete the server's own files" >&2
    exit 1
  fi
fi

# Windows version details (Properties > Details: description, file and
# product version, product name, copyright, language English (US)). windres
# from the pinned toolchain makes a version resource for each exe Redis links.
# Nothing in it depends on the time or the machine, so builds stay the same
# everywhere. redis-sentinel, redis-check-aof and redis-check-rdb are copies of
# redis-server (Redis picks the mode from the file name), so they show
# redis-server's details, original file name included.
redis_version=$(sed -n 's/^#define REDIS_VERSION "\(.*\)"$/\1/p' version.h)
if [[ ! $redis_version =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
  echo "Unexpected REDIS_VERSION '$redis_version' in version.h" >&2
  exit 1
fi
file_version="${BASH_REMATCH[1]},${BASH_REMATCH[2]},${BASH_REMATCH[3]},0"
# Application manifest (asInvoker, Windows 10+, long paths), shared with
# RedisService.exe. It takes the place of MSYS2's default manifest, which gcc
# links last: ld keeps ours and drops the default one.
cp "$repo/app.manifest" app.manifest
# Icon (assets/redis-windows.ico, made from assets/redis-windows.svg).
cp "$repo/assets/redis-windows.ico" redis-windows.ico
write_version_resource() {
  local name=$1 description=$2
  cat > "$name-version.rc" <<RC
1 VERSIONINFO
FILEVERSION $file_version
PRODUCTVERSION $file_version
FILEFLAGSMASK 0x3f
FILEFLAGS 0x0
FILEOS 0x40004
FILETYPE 0x1
FILESUBTYPE 0x0
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904b0"
    BEGIN
      VALUE "FileDescription", "$description"
      VALUE "FileVersion", "$redis_version"
      VALUE "InternalName", "$name"
      VALUE "OriginalFilename", "$name.exe"
      VALUE "ProductName", "Redis $redis_version for Windows (redis-windows fork build)"
      VALUE "ProductVersion", "$redis_version"
      VALUE "LegalCopyright", "Copyright (c) 2009-Present, Redis Ltd. Licensed under RSALv2, SSPLv1 or AGPLv3."
      VALUE "Comments", "Not an official Redis Ltd release. Built with MSYS2 from the official Redis $redis_version source, github.com/redis/redis commit $source_commit: https://github.com/pveiga2/redis-windows"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x409, 1200
  END
END
1 24 "app.manifest"
1 ICON "redis-windows.ico"
RC
  # .res, not .o: the Makefile's first run deletes *.o.
  windres -O coff -i "$name-version.rc" -o "$name-version.res"
}
write_version_resource redis-server "Redis server"
write_version_resource redis-cli "Redis command line client"
write_version_resource redis-benchmark "Redis benchmark tool"
# Link each into its exe: redis-server-version.res into redis-server, etc.
sed -i 's/ -o \$@ \$^ / -o $@ $^ $@-version.res /' Makefile
if (( $(grep -c -F ' -o $@ $^ $@-version.res ' Makefile) != 3 )); then
  echo "Expected to add the version resource to 3 link lines in src/Makefile" >&2
  exit 1
fi
cd ..

# OPTIMIZATION=-O2 (not CFLAGS) so Redis doesn't add -flto: with LTO on MSYS2,
# identical string literals aren't merged across LTO partitions, so
# `init == SDS_NOINIT` in sds.c fails and DUMP of a large bitmap memcpys from
# the SDS_NOINIT literal and crashes.
# Build Redis core only: "core" skips the Redis 8 modules (RedisJSON,
# RediSearch, ...), which don't build on MSYS2. The git source has only their
# build scripts, which would download them; the download.redis.io tarballs
# bundle their source.
# FD_SETSIZE=4096: Redis uses select() here, and MSYS2's default FD_SETSIZE of
# 1024 is below maxclients (3168); a client fd past it overwrote memory and
# crashed the server at ~1,140 connections.
# -ffile-prefix-map: the debug information records the build folder; writing
# it as "." makes the exes the same wherever they are built (CI: D:\a\...,
# a PC: E:\redis_build\work\...). It changes no code.
# --nxcompat marks the exes DEP-compatible (Windows enforces DEP for every
# 64-bit process anyway; the mark is for scanners and Exploit Protection).
# No ASLR (--dynamicbase): MSYS2's fork() emulation, which BGSAVE uses, needs
# the exe at the same address in parent and child. No Control Flow Guard: gcc
# can't build it.
make BUILD_TLS=yes OPTIMIZATION=-O2 CFLAGS="-Wno-char-subscripts -DFD_SETSIZE=4096 -ffile-prefix-map=$PWD=." LDFLAGS="-Wl,--nxcompat" -j"$(nproc)" build core
cd ..

# Basic package (without service)
mkdir -p "$dist-msys2"
find "redis-$version" -mindepth 1 -maxdepth 2 -type f -regex '.*\(\.exe\|\.conf\)' -exec cp -f "{}" "$dist-msys2" \;
cp "$repo/README.md" "$repo/README.zh_CN.md" "$repo/LICENSE" "$repo/NOTICE" "$repo/THIRD-PARTY-NOTICES.md" "$repo/start.bat" /usr/bin/msys-2.0.dll /usr/bin/msys-gcc_s-seh-1.dll /usr/bin/msys-stdc++-6.dll "$dist-msys2"
for library in crypto ssl; do
  mapfile -t dlls < <(pacman --config /dev/null -Ql libopenssl | awk -v prefix="/usr/bin/msys-$library-" 'index($2, prefix) == 1 && $2 ~ /[.]dll$/ {print $2}')
  if (( ${#dlls[@]} != 1 )); then
    echo "Expected one installed OpenSSL $library DLL, found ${#dlls[@]}" >&2
    exit 1
  fi
  cp "${dlls[0]}" "$dist-msys2"
done
sed -i 's/pidfile \/var\/run/pidfile ./' "$dist-msys2/redis.conf"
# The download.redis.io tarballs' redis.conf loads the bundled modules, which
# we don't build. The git source's doesn't; this stays as a guard so a
# loadmodule line can never stop Redis from starting.
sed -i 's/^loadmodule /# loadmodule /' "$dist-msys2/redis.conf"
if grep -q '^loadmodule ' "$dist-msys2/redis.conf"; then
  echo "redis.conf still loads modules" >&2
  exit 1
fi
# maxclients 2000 instead of Redis's 10000, in redis.conf and sentinel.conf.
# The MSYS2 runtime lets a process open about 3,200 files, so Redis lowers
# 10000 to 3168 at startup and logs a warning; and Windows refuses new
# connections at about 2,047 anyway (CI, "Many clients at once" in the config
# guide). The comment goes after the line given, then "maxclients 2000".
set_maxclients() {
  local file=$1 after=$2 comment=$3
  printf '%s\nmaxclients 2000\n' "$comment" > maxclients.txt
  sed -i "/$after/r maxclients.txt" "$file"
  rm -f maxclients.txt
  if (( $(grep -c '^maxclients ' "$file") != 1 )) || ! grep -q '^maxclients 2000$' "$file"; then
    echo "Could not set maxclients 2000 in $file" >&2
    exit 1
  fi
}
set_maxclients "$dist-msys2/redis.conf" '^# maxclients 10000$' "#
# This Windows build: maxclients is set to 2000. Redis's default of 10000
# needs more files than the MSYS2 runtime lets a process open (about 3,200),
# so Redis would lower it to 3168 at startup and log a warning. And Windows
# refuses new connections at about 2,047 (\"accept: No buffer space
# available\"; Redis keeps running and serving the clients already connected).
# With 2000, a client past the limit gets Redis's 'max number of clients
# reached' error instead. Raise it only after testing that many connections."
set_maxclients "$dist-msys2/sentinel.conf" '^port 26379$' "
# This Windows build: at most 2000 connections. Redis's default of 10000 needs
# more files than the MSYS2 runtime lets a process open, so Redis would lower
# it to 3168 at startup and log a warning, and Windows refuses new connections
# at about 2,047 anyway."
# License texts of Redis, its libraries and the DLLs, and where their source is.
mkdir -p "$dist-msys2/licenses"
bash "$repo/scripts/collect-licenses.sh" "redis-$version" "$source_commit" / "$dist-msys2/licenses"
zip -q -r "$dist-msys2.zip" "$dist-msys2"

# Service package (with RedisService.exe and RedisManager.exe)
if [ -n "$publish" ]; then
  cp -r "$dist-msys2" "$dist-msys2-with-Service"
  cp -r "$publish"/* "$dist-msys2-with-Service/"
  if [ ! -s "$dist-msys2-with-Service/licenses/dotnet/LICENSE.TXT" ] || [ ! -s "$dist-msys2-with-Service/licenses/dotnet/THIRD-PARTY-NOTICES.TXT" ]; then
    echo "The .NET license texts are missing from $publish (RedisService.csproj adds them)" >&2
    exit 1
  fi
  zip -q -r "$dist-msys2-with-Service.zip" "$dist-msys2-with-Service"
fi

# The packaged exe can't run in here: it would load the package's own copy of
# msys-2.0.dll next to this shell's. The workflow checks it from PowerShell.
"redis-$version/src/redis-server" --version
