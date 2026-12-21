# License texts the MSYS2 runtime package lacks

`msys-2.0.dll` contains Cygwin and newlib code under several BSD-style licenses that ask for their notices in binary releases. MSYS2's `msys2-runtime` package doesn't ship them, so they are kept here and `scripts/collect-licenses.sh` puts them in the release zips.

Both files come from the source of msys2-runtime 3.6.12-1 (<https://repo.msys2.org/msys/sources/msys2-runtime-3.6.12-1.src.tar.zst>), git tag `cygwin-3.6.12`:

- `COPYING.NEWLIB`: the file of that name, unchanged.
- `cygwin-source-notices.txt`: every different comment in the `.c`, `.cc`, `.h` and `.S` files of `winsup/cygwin` with a copyright notice and license terms.

When `toolchain.lock` moves to another runtime version, take both from the new source and change the version in the first line of `cygwin-source-notices.txt`. The build stops until that is done.
