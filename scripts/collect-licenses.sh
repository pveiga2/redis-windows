#!/bin/bash
# Collects the license texts of everything third-party that goes into the
# release zips, from the exact source and packages the build used. Run by
# scripts/build-msys2.sh; THIRD-PARTY-NOTICES.md explains the result.
# (RedisService.csproj adds the .NET runtime's texts, licenses/dotnet.)
#
# Stops if a text is missing, so a new Redis or MSYS2 version can't silently
# ship without one.
#
# Usage: collect-licenses.sh <redis source dir> <redis commit> <MSYS2 root> <out dir>
set -euo pipefail

redis=$1
redis_commit=$2
msys=${3%/}
out=$4
repo=$(cd "$(dirname "$0")/.." && pwd)
export LC_ALL=C

copy() {
  if [ ! -s "$1" ]; then
    echo "License text missing: $1 (see scripts/collect-licenses.sh)" >&2
    exit 1
  fi
  mkdir -p "$(dirname "$out/$2")"
  cp "$1" "$out/$2"
}

# Redis, and the libraries in its deps folder that come with a license file.
# jemalloc is not in the list: this build uses the C library's malloc.
copy "$redis/LICENSE.txt" redis/LICENSE.txt
copy "$redis/REDISCONTRIBUTIONS.txt" redis/REDISCONTRIBUTIONS.txt
copy "$redis/deps/hiredis/COPYING" redis/deps/hiredis-COPYING.txt
copy "$redis/deps/lua/COPYRIGHT" redis/deps/lua-COPYRIGHT.txt
copy "$redis/deps/hdr_histogram/LICENSE.txt" redis/deps/hdr_histogram-LICENSE.txt
copy "$redis/deps/hdr_histogram/COPYING.txt" redis/deps/hdr_histogram-COPYING.txt
copy "$redis/deps/fpconv/LICENSE.txt" redis/deps/fpconv-LICENSE.txt
copy "$redis/deps/xxhash/LICENSE" redis/deps/xxhash-LICENSE.txt
copy "$redis/deps/tre/LICENSE" redis/deps/tre-LICENSE.txt
copy "$redis/deps/croaring/LICENSE" redis/deps/croaring-LICENSE.txt
# A library added by a later Redis version needs a line above (or here, if it
# isn't built or its license is only in its source files, like linenoise).
for dir in "$redis"/deps/*/; do
  case $(basename "$dir") in
    hiredis | lua | hdr_histogram | fpconv | xxhash | tre | croaring | linenoise | jemalloc) ;;
    *) echo "No license rule for $dir: add it to scripts/collect-licenses.sh and THIRD-PARTY-NOTICES.md" >&2; exit 1 ;;
  esac
done

# Other code (linenoise, LZF, Lua's extensions, SipHash, ...) has its license
# only in comments in the source files: every different comment that has a
# copyright or public domain notice, with the first file it is in.
{
  echo "Copyright and license notices in the source files of the Redis programs,"
  echo "copied from the comments in redis/redis commit $redis_commit."
  echo "A notice that several files share is listed once."
  (cd "$redis" && find src deps modules/vector-sets -type f \( -name '*.c' -o -name '*.h' \) \
      ! -path 'deps/jemalloc/*' ! -path '*/tests/*' ! -path '*/test/*' ! -path '*/examples/*' ! -path '*/fuzzing/*' ! -path 'src/modules/*' -print0 |
    sort -z | xargs -0 awk '
      FNR == 1 { inside = 0 }
      !inside && /\/\*/ { inside = 1; block = "" }
      inside {
        sub(/\r$/, "")
        block = block $0 "\n"
        if ($0 ~ /\*\//) {
          inside = 0
          if (tolower(block) ~ /copyright|public domain/ && !(block in seen)) {
            seen[block] = 1
            printf "\n---- %s\n\n%s", FILENAME, block
          }
        }
      }')
} > "$out/redis/source-notices.txt"
if ! grep -q 'Salvatore Sanfilippo' "$out/redis/source-notices.txt" || ! grep -q 'Marc Alexander Lehmann' "$out/redis/source-notices.txt"; then
  echo "source-notices.txt lacks notices that should be there" >&2
  exit 1
fi

# The DLLs from MSYS2. The runtime's package has Cygwin's license statement and
# the GPL, but not the LGPL 3.0 text (taken from libargp's package) or the
# notices of its BSD-licensed parts (kept in toolchain/licenses, for one version).
runtime=$(ls -d "$msys"/var/lib/pacman/local/msys2-runtime-[0-9]*)
runtime=$(basename "$runtime")
runtime=${runtime#msys2-runtime-}
if ! head -1 "$repo/toolchain/licenses/cygwin-source-notices.txt" | grep -qF "Cygwin ${runtime%-*} "; then
  echo "toolchain/licenses is not for msys2-runtime $runtime: update it (see its README.md)" >&2
  exit 1
fi
copy "$msys/usr/share/doc/Cygwin/CYGWIN_LICENSE" msys2-runtime/CYGWIN_LICENSE.txt
copy "$msys/usr/share/doc/Cygwin/COPYING" msys2-runtime/COPYING.txt
copy "$msys/usr/share/licenses/libargp/COPYING.LESSERv3" msys2-runtime/COPYING.LIB.txt
copy "$repo/toolchain/licenses/COPYING.NEWLIB" msys2-runtime/COPYING.NEWLIB.txt
copy "$repo/toolchain/licenses/cygwin-source-notices.txt" msys2-runtime/cygwin-source-notices.txt
copy "$msys/usr/share/licenses/libopenssl/LICENSE.txt" openssl/LICENSE.txt
copy "$msys/usr/share/licenses/gcc-libs/COPYING3" gcc/COPYING3.txt
copy "$msys/usr/share/licenses/gcc-libs/COPYING.LIB" gcc/COPYING.LIB.txt
copy "$msys/usr/share/licenses/gcc-libs/RUNTIME.LIBRARY.EXCEPTION" gcc/RUNTIME.LIBRARY.EXCEPTION.txt

# Which versions these are, and where their source code is.
source_line() {
  local files=$1 name=$2 desc base version
  desc=$(grep -lxF "$name" "$msys"/var/lib/pacman/local/"$name"-*/desc | head -1)
  base=$(awk '/^%BASE%$/ {getline; print; exit}' "$desc")
  version=$(awk '/^%VERSION%$/ {getline; print; exit}' "$desc")
  if [ -z "$base" ] || [ -z "$version" ]; then
    echo "No version of $name in $msys" >&2
    exit 1
  fi
  printf '%s\n  MSYS2 package %s %s, unmodified\n  Source: https://repo.msys2.org/msys/sources/%s-%s.src.tar.zst\n\n' \
    "$files" "$name" "$version" "$base" "$version"
}
{
  printf 'Source code of the third-party files in this folder (see THIRD-PARTY-NOTICES.md)\n\n'
  printf 'redis-*.exe, redis.conf, sentinel.conf\n  Redis, modified: THIRD-PARTY-NOTICES.md lists the changes\n'
  printf '  Source: https://github.com/redis/redis/tree/%s\n' "$redis_commit"
  printf '  Build scripts and changes: https://github.com/pveiga2/redis-windows\n\n'
  source_line 'msys-2.0.dll' msys2-runtime
  source_line 'msys-crypto-*.dll, msys-ssl-*.dll' libopenssl
  source_line 'msys-gcc_s-seh-1.dll, msys-stdc++-6.dll' gcc-libs
  printf 'If a link no longer works, ask for the source in an issue:\n  https://github.com/pveiga2/redis-windows/issues\n'
} > "$out/SOURCES.txt"
