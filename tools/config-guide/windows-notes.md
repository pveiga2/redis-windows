# Windows notes for the configuration guide

Hand-written notes that `configguide.py render` merges into `docs/config/`.
CI decides most statuses by itself, by testing each option on Windows and
comparing with Linux. A note is needed where testing can't tell: an option
Redis accepts but that does nothing on Windows, or a caveat worth knowing.

Format: a `## option-name` heading (several names separated by commas), an
optional `status:` line (works, caveat, no-effect, fails, not-built), then
Markdown. The first sentence also appears in the index, so make it stand on
its own. Say what a claim is based on: a CI check (see the guide's
"Behaviour checks"), the Redis source, or "not verified".

## service

The `-with-Service` zip adds `RedisService.exe`, which runs `redis-server.exe redis.conf` as a Windows service. Settings that matter there:

- RedisService starts Redis from the program folder, so relative paths in redis.conf (`dir ./`, `pidfile ./redis.pid`, a relative `logfile`) are relative to that folder. `dir` is applied while the file is read, so a relative `logfile` after it lands in `dir`.
- It stops Redis with `redis-cli SHUTDOWN` so Redis saves before it exits. Keep the `SHUTDOWN` command (don't rename it away), and set `port`, `bind` and `requirepass` in redis.conf, since the wrapper reads them from there to connect.
- Keep `daemonize no`: the service expects Redis to stay in the foreground.
- `--dir` and `-c` take normal Windows paths; RedisService converts them for MSYS2.

See the README's [RedisService section](../../README.md#redisservice-cli-reference) for the install options.

## daemonize
status: caveat

Works for a server started by hand, but never set it for the Windows service: RedisService would see redis-server exit and treat it as a crash. CI check: with `daemonize yes` the launcher process exits and a detached server keeps answering.

## supervised
status: no-effect

There is no upstart or systemd on Windows. `systemd` mode only talks to `$NOTIFY_SOCKET`, which nothing sets, so Redis logs a warning and runs normally. Use the Windows service wrapper instead.

## pidfile
status: caveat

Upstream redis.conf points this at `/var/run/redis_6379.pid`, which doesn't exist in this build, so this fork's redis.conf changes it to `./redis_6379.pid` (relative to the working folder).

## oom-score-adj, oom-score-adj-values
status: no-effect

Linux only: the OOM killer setting in `/proc/self/oom_score_adj`, which Redis only implements on Linux (`HAVE_PROC_OOM_SCORE_ADJ` in `src/config.h`). On Windows it is accepted in redis.conf and ignored, while turning it on with CONFIG SET fails with "Failed to set current oom_score_adj" (CI). Windows has no equivalent.

## disable-thp
status: no-effect

Transparent huge pages are a Linux kernel feature; the code that turns them off is Linux-only.

## set-proc-title, proc-title-template
status: no-effect

Redis only rewrites its process title on Linux, macOS and the BSDs (`USE_SETPROCTITLE` in `src/config.h`). On Windows the process keeps its normal name in Task Manager.

## server-cpulist, bio-cpulist, aof-rewrite-cpulist, bgsave-cpulist
status: no-effect

CPU pinning is only compiled in on Linux and the BSDs (`USE_SETCPUAFFINITY` in `src/config.h`); elsewhere Redis ignores these values. Use Windows processor affinity tools instead.

## socket-mark-id
status: no-effect

`SO_MARK` is Linux-only; on other platforms Redis records the value and skips it (`anetSetSockMarkId` in `src/anet.c`).

## jemalloc-bg-thread
status: no-effect

This build uses the C library's allocator, not jemalloc (see "Memory allocator" in Behaviour checks), so there is no jemalloc background thread.

## activedefrag
status: fails

Active defragmentation needs Redis' bundled jemalloc, which this build doesn't use, so `activedefrag yes` is rejected.

## active-defrag-cycle-min, active-defrag-cycle-max, active-defrag-threshold-lower, active-defrag-threshold-upper, active-defrag-ignore-bytes, active-defrag-max-scan-fields
status: no-effect

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

## unixsocket, unixsocketperm
status: caveat

Works, but only for programs built on the same MSYS2/Cygwin runtime, such as the bundled `redis-cli -s`. The runtime emulates the socket with a special file, and a native Windows client (.NET's Unix domain socket support, in CI) gets "connection refused". Use TCP on `127.0.0.1` for applications.

## maxclients
status: caveat

Keep it at 2000 or lower: this build serves about 2,040 clients at once, fewer than the 3168 Redis allows. This fork's `redis.conf` and `sentinel.conf` set `maxclients 2000`; without it Redis lowers `maxclients` from 10000 to 3168 at startup, with a warning in the log, because the MSYS2 runtime allows a process 3,200 open files (CONFIG SET above 3168 fails). But in CI the runtime's socket layer refuses the 2,047th connection ("accept: No buffer space available"); Redis drops that connection and keeps serving the others (CI checks "maxclients 10000" and "Many clients at once").

Latency also grows with the number of open connections, because this build's event loop is `select()`: see the PING round trips in the "Many clients at once" details. This fork builds Redis with `-DFD_SETSIZE=4096`. With the MSYS2 default of 1024, which upstream redis-windows builds use, the server crashed in CI at about 1,140 connections.

## syslog-enabled, syslog-ident, syslog-facility
status: caveat

Accepted, but where the messages end up on Windows is not verified; use `logfile` instead. (Cygwin's documentation says its syslog writes to the Windows event log when no syslog daemon runs.)

## save
status: caveat

Background saves work: the MSYS2 runtime emulates `fork()` (CI check "BGSAVE, AOF rewrite, reload"). The emulation copies the parent process, so a save of a large data set takes longer and needs more memory than on Linux. Test with production-sized data.

## appendonly
status: caveat

AOF works, including background rewrites (CI check "BGSAVE, AOF rewrite, reload"). Rewrites use the same emulated `fork()` as `save`, with the same cost on large data sets.

## loadmodule, enable-module-command
status: caveat

No modules ship with this build. Redis 8's bundled modules (JSON, Search, Time Series, probabilistic types) don't build on MSYS2, so this fork builds Redis core only. Vector sets are compiled into the server and work.

## shutdown-on-sigint, shutdown-on-sigterm
status: caveat

Windows doesn't send SIGINT or SIGTERM to a service, so these rarely apply. RedisService stops Redis with `SHUTDOWN` instead. Stopping the process any other way (Task Manager's End task, `taskkill /F`, `Stop-Process`) ends it at once without saving, where SIGTERM on Linux saves first (CI check "Process stopped without SHUTDOWN").

## crash-log-enabled
status: caveat

Crash logs are written but without stack traces: those need `backtrace()`, which Redis only uses on Linux, macOS and the BSDs (`HAVE_BACKTRACE` in `src/config.h`).

## watchdog-period
status: caveat

Accepted, but it can't show where Redis is stuck: the watchdog's stack collector is Linux-only (`HAVE_CRASH_WATCHDOG` in `src/config.h`).

## tcp-backlog
status: caveat

Accepted, but Redis can't read the system's backlog limit on Windows, so it won't warn when Windows uses a smaller one (the `somaxconn` check in `src/config.h` is Linux/BSD-only).

## dir, logfile
status: caveat

Write paths in a spelling the MSYS2 runtime understands: "Path spellings on Windows" in the guide's README lists which ones CI found to work. Relative paths are relative to the working folder (the program folder under RedisService).

## preload-file
status: caveat

The path must be absolute in POSIX form (it has to start with `/`), so on Windows use `/cygdrive/c/...`; `C:/...` is rejected.

## io-threads
status: caveat

Works under load in CI ("io-threads 4 under load"), but whether more threads make this build faster on Windows is not benchmarked.
