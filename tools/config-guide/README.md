# Configuration guide generator

Builds [`docs/config/`](../../docs/config/README.md): every Redis configuration
option for the release this fork builds, with what CI found when it tried
each one on Windows.

Nothing in the guide is typed in by hand except
[`windows-notes.md`](windows-notes.md). The option list comes from the
Redis source, so a new Redis version brings its new options with it.

## How it runs

The `config-guide-linux` and `config-guide` jobs in
[`build-redis.yml`](../../.github/workflows/build-redis.yml) run on every
GitHub build (Manual Build Redis); `scripts/build-local.ps1 -Guide` runs the
same steps on a PC:

1. **extract** (Linux job): reads `src/config.c` from the Redis source archive,
   with the `standardConfig` table (names, aliases, types, flags, defaults,
   ranges, enum values), the directives handled outside it (`include`,
   `rename-command`, `user`, `loadmodule`, `sentinel`) and the configs of
   modules compiled into the server, plus the sections and descriptions of
   `redis.conf`.
2. **verify on Linux**: builds the same source on Linux and runs every check
   there. That's the reference for what upstream Redis does.
3. **verify on Windows** (Windows job): the same checks against the MSYS2
   build from the release zip. For each option: startup with its default,
   startup with a test value, and `CONFIG SET` to that value and back. Then
   behaviour checks: BGSAVE, AOF rewrite, replication, unix sockets, TLS,
   `daemonize`, `maxclients`, path spellings, `include`, `io-threads`,
   `CONFIG REWRITE`. Verify fails if the running server reports an option
   the extract step didn't find.
4. **render**: writes the Markdown pages. An option whose checks fail on
   Windows but pass on Linux and that has no note in `windows-notes.md` is
   reported as a warning in the job log; add a note to explain it.

The rendered pages are uploaded as the `redis-config-guide` artifact. When a
release of the newest Redis version is published, the release job commits
them to `docs/config/` in `main` before it creates the tag, so each release
tag carries the guide for that version. Every release also gets the guide as
a zip file.

## Running it locally

Python 3.9 or later, standard library only.

```
python configguide.py extract --source redis-8.12.2 --out options.json
python configguide.py verify --options options.json --bin path\to\redis --platform windows --out results-windows.json
python configguide.py render --options options.json --windows results-windows.json --out out\config
```

`verify` starts many short-lived `redis-server` processes on ports 20000 and
up; on Windows, run it where the firewall won't prompt for each one (CI
runners are fine).
