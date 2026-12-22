# Redis for Windows

[![Release](https://img.shields.io/github/v/release/pveiga2/redis-windows)](https://github.com/pveiga2/redis-windows/releases)

Compiled from official Redis source for Windows.

> [!NOTE]
> **Built on the work of the [redis-windows](https://github.com/redis-windows/redis-windows) team.** This project started as a fork of theirs and would not have been possible without their inspiration and groundwork: the automated MSYS2 build of Redis, its packaging, and the original `RedisService`. Thank you! See [Credits](#credits).

> [!WARNING]
> **Unofficial build, no warranty, no production claim.** Everything here is provided "AS IS", without warranties or conditions of any kind. The maintainers make no claim that these builds are fit for production or for any other purpose, and accept no responsibility or liability for any loss or damage from using them. If you use them, in production or anywhere else, that is your own decision and your own risk. See the [Disclaimer](#disclaimer).

## Quick Start

```cmd
# After download and extract
redis-server.exe redis.conf

# Or use RedisService (recommended)
RedisService.exe run --foreground

# Manage the Redis services in a window (with-Service zip; asks for administrator rights)
RedisManager.exe
```

## Included Programs

Each release has two zips. `Redis-<release>-Windows-x64-msys2.zip` holds the Redis programs; `Redis-<release>-Windows-x64-msys2-with-Service.zip` holds the same plus `RedisService.exe` and `RedisManager.exe`.

**Versions.** The Redis programs have the official Redis version, for example 8.12.2. `RedisService.exe` and `RedisManager.exe` are this project's own programs and share a version of their own, starting at 1.0.0. A release is named `<Redis version>-r<number>`, for example `8.12.2-r2`: a higher number is a newer release of the same Redis version, for example with only the two programs updated. Up to release `8.12.2` (the first one, without a number) the two programs carried the Redis version, so 1.0.0 is newer than their "8.12.2".

| File | Purpose |
|------|---------|
| `redis-server.exe` | The Redis server |
| `redis-cli.exe` | Command-line client: run commands, open an interactive prompt, check latency, find big keys, take a backup |
| `redis-benchmark.exe` | Load generator that measures how many requests per second a server handles |
| `redis-sentinel.exe` | Redis Sentinel: watches a primary and its replicas and fails over automatically. A copy of `redis-server.exe`; Redis picks the mode from the file name |
| `redis-check-rdb.exe` | Checks an RDB snapshot (`dump.rdb`) for corruption. A copy of `redis-server.exe` |
| `redis-check-aof.exe` | Checks, and can repair, an append-only file. A copy of `redis-server.exe` |
| `RedisService.exe` | Only in the `with-Service` zip. Runs redis-server as a Windows service, or in the foreground, and accepts normal Windows paths |
| `RedisManager.exe` | Only in the `with-Service` zip. A window to list, start, stop, add and remove the Redis services on a PC and change their main settings (see [below](#redismanagerexe)) |
| `start.bat` | Double-click to run `redis-server.exe redis.conf` from the zip's folder |
| `redis.conf` | Default server configuration (loopback only, port 6379, at most 2000 clients). See the [configuration guide](docs/config) |
| `sentinel.conf` | Example Sentinel configuration |
| `LICENSE`, `NOTICE` | The Apache License 2.0 of this repository's own files, with its disclaimer of warranty and limitation of liability, and the credit to the redis-windows team |
| `THIRD-PARTY-NOTICES.md`, `licenses\` | The licenses of Redis, the DLLs and the other third-party parts, and where their source code is (see [License](#license)) |
| `msys-*.dll` | Runtime libraries the Redis programs need; keep them next to the exes (see [Requirements](#requirements)) |

The examples below are for Command Prompt, run from the folder the zip was extracted to. In PowerShell, put `.\` in front of the program name (`.\redis-cli.exe PING`). The Redis programs take absolute paths in the `/cygdrive/<drive>/...` form (see [Option 2](#option-2-redis-serverexe-direct)); relative paths work as they are.

### redis-server.exe

```cmd
rem Start with the bundled config; Ctrl+C stops it (and saves, if redis.conf has save points)
redis-server.exe redis.conf

rem Config file plus overrides on the command line
redis-server.exe /cygdrive/c/redis/redis.conf --port 6380 --dir /cygdrive/d/data/redis

rem Show the version and build details
redis-server.exe --version
```

To run Redis as a Windows service that restarts it after a crash, use `RedisService.exe` instead (below).

### redis-cli.exe

```cmd
rem Interactive prompt on the local server (type QUIT to leave)
redis-cli.exe

rem Run one command and exit
redis-cli.exe PING
redis-cli.exe SET mykey myvalue
redis-cli.exe GET mykey

rem Another host, port and database number
redis-cli.exe -h 10.0.0.5 -p 6380 -n 2 INFO server

rem With a password: ask for it, or set it in the environment, rather than
rem typing it on the command line (-a), where other users can see it
redis-cli.exe --askpass PING
set REDISCLI_AUTH=s3cret
redis-cli.exe PING

rem Over TLS
redis-cli.exe --tls --cacert ca.crt -h redis.example.local -p 6380 PING

rem Health and troubleshooting
redis-cli.exe INFO memory
redis-cli.exe --latency
redis-cli.exe --stat
redis-cli.exe --bigkeys
redis-cli.exe --scan --pattern "session:*"

rem Repeat a command: 5 times, 1 second apart
redis-cli.exe -r 5 -i 1 DBSIZE

rem Copy the server's current data to a local RDB file (a backup)
redis-cli.exe --rdb backup.rdb

rem Save and stop the server
redis-cli.exe SHUTDOWN
```

`--rdb` asks the server for a full copy, the way a replica does, so it needs the `SYNC` command; it works on a password-protected server only with a user that may run it.

### redis-benchmark.exe

The benchmark writes test keys (`key:*`, `counter:*`, `mylist`, `myset` and others) and loads the server, so run it against a test server, never production.

```cmd
rem Default run: every test, 100,000 requests, 50 parallel connections
redis-benchmark.exe

rem Only SET and GET, one result line per test
redis-benchmark.exe -t set,get -q

rem Another server, 200,000 requests, 100 connections, 1 KB values,
rem random keys from a set of 100,000
redis-benchmark.exe -h 10.0.0.5 -p 6380 -n 200000 -c 100 -d 1024 -r 100000 -t set,get -q

rem Pipeline 16 commands per round trip
redis-benchmark.exe -t set,get -P 16 -q

rem Use database 15, with a password, and write CSV
redis-benchmark.exe --dbnum 15 -a s3cret -t set,get --csv

rem Benchmark one specific command
redis-benchmark.exe -n 100000 -q LPUSH mylist element
```

If `CONFIG` is renamed or disabled on the server, the benchmark prints a warning that it couldn't read the server's settings and runs anyway.

### redis-sentinel.exe

Sentinel rewrites its config file as it runs, so give it its own writable copy. Before the first start, change `dir` (`/tmp` in the example file) and `pidfile` (`/var/run/...`) to folders that exist, and set `sentinel monitor` to your primary. The example file also has `protected-mode no`; add a `bind` line or a password before exposing it to a network.

```cmd
rem Start Sentinel (default port 26379)
redis-sentinel.exe sentinel.conf

rem Same thing, through redis-server
redis-server.exe sentinel.conf --sentinel

rem Ask Sentinel which server is the current primary
redis-cli.exe -p 26379 SENTINEL get-master-addr-by-name mymaster
```

### redis-check-rdb.exe

```cmd
rem Check a snapshot; stop Redis first, or check a copy
redis-check-rdb.exe dump.rdb
redis-check-rdb.exe /cygdrive/d/data/redis/dump.rdb
```

### redis-check-aof.exe

Only needed when `appendonly yes` is set. Since Redis 7 the AOF is a folder (`appendonlydir`) with a manifest file; pass the manifest.

```cmd
rem Check the AOF
redis-check-aof.exe /cygdrive/d/data/redis/appendonlydir/appendonly.aof.manifest

rem Repair it: cuts off a damaged tail (the writes in it are lost). Back up the folder first
redis-check-aof.exe --fix /cygdrive/d/data/redis/appendonlydir/appendonly.aof.manifest
```

### RedisService.exe

```cmd
rem Run Redis in this window, with Windows paths
RedisService.exe run --foreground -c C:\redis\redis.conf --dir D:\data\redis

rem Install and start as a Windows service (needs an administrator prompt)
RedisService.exe install -c C:\redis\redis.conf --dir D:\data\redis --start-mode delayed-auto

rem Stop, start and remove the service
net stop Redis
net start Redis
RedisService.exe uninstall

rem Version, the Redis version it shipped with, build commit and toolchain hash
RedisService.exe --version
```

Every option is in the [RedisService CLI Reference](#redisservice-cli-reference); service behaviour is under [Service Settings](#service-settings).

### RedisManager.exe

Only in the `with-Service` zip. A small window for the Redis services on a PC: double-click it, and Windows asks for administrator rights, which installing and controlling services need.

- **List:** every Redis service with its status, whether Redis answers (a `PING` on its port every 3 seconds), port, start type, account and wrapper. It recognises services run by `RedisService.exe`, by WinSW and by `redis-server.exe` directly; other services with "redis" in their name or command line are listed as "Other".
- **Start, Stop, Restart:** run in the background with time limits, so the window never freezes, and one at a time per service. Stop and Restart ask first, because clients lose their connection. Stop waits for Redis to save and exit (the service's shutdown timeout plus 30 seconds); nothing is ever killed.
- **Start type:** Automatic, Automatic (delayed), Manual or Disabled.
- **Add...:** service name, port, config file, data and log folders, start type and account, checked as you type: the port and data folder must be free, and the data and log folders must not be the program folder. By default everything of one service goes in `%ProgramData%\Redis\<name>\` (`redis.conf`, `data\`, `logs\`). A config file that doesn't exist yet is created as a copy of the `redis.conf` next to `RedisManager.exe`, so updating the program files never overwrites it. Add runs `RedisService.exe install` from its own folder, so services are installed exactly as from the command line (virtual account, folder rights, restart on failure, Event Log source), and shows that command before you click Install; Copy puts it on the clipboard for scripts. Automatic services are started and checked right away.
- **Settings...:** the most used `redis.conf` settings of the selected service on five tabs, each explained in plain words and checked as you change it: who can connect (`bind`: this PC only, or chosen network addresses, which then require a password), port, idle timeout, password (`requirepass`, with a generator), memory limit and what happens when it is reached (`maxmemory`, `maxmemory-policy`), saving data (none, snapshots, snapshots plus AOF), `databases` (it can't go below a database that holds data now, read with `INFO keyspace`, because Redis refuses to start when its saved data uses a higher number), `maxclients` (at most 2,000, the limit of this build) and log level. Only the lines of changed settings are rewritten; comments and every other line stay as they are, and an earlier duplicate of a changed directive is commented out. Save shows a review of the changes, keeps a dated backup (`redis.conf.yyyy-MM-dd_HHmmss.bak`, the newest 20, same permissions as the file) and offers to restart. A change of address, port or password always stops Redis *before* the file is written, because `RedisService.exe` reads them from `redis.conf` to send `SHUTDOWN`. If Redis doesn't answer after the restart, the previous file is put back and Redis is started again, and the last lines of its log are shown; if even that fails, the message says so and names the backup to copy back. Nothing is saved while the service is starting or stopping, while the port is taken by another program, or while `redis.conf` has a line Redis would refuse (unbalanced quotes). Turning on the change log (`appendonly yes`) needs care, because Redis started with it and no change log yet ignores `dump.rdb` and starts empty. So the editor asks Redis to `SAVE` (in its own process, no fork), stops it, puts any old `appendonlydir` aside, and starts a new change log from that `dump.rdb`: a copy of it as the base file `appendonly.aof.1.base.rdb` plus the manifest, which Redis loads like a change log it wrote itself. This needs neither `CONFIG` (renamed in some setups) nor a background rewrite. Where Redis has no snapshot schedule (`save ""`) and holds data, a failed `SAVE` stops the change with nothing changed. After every restart the editor counts the keys (`INFO keyspace`): if Redis held keys before and comes back with none, the change counts as failed and is undone, unless saving was turned off on purpose. Ports below 1024 (80 and 443 are websites) and from 49152 on (handed out by Windows at random) are allowed with a warning, in Settings and in Add. Turning saving off renames the last `dump.rdb` to `dump.rdb.<date>.old`, because Redis would otherwise load that old snapshot at every start. A port set with `--port` on the service's command line is changed there (`RedisService.exe` services only); `--dir` and `--loglevel` on the command line are shown but not changed. **Restore a backup...** puts an earlier file back the same way.
- **Access...:** whether the service's Windows account may use what it needs: read and run the program folder, read the config file, write to the data and log folders, including the files already in them (`dump.rdb`, `appendonlydir`, the service's logs). The check only reads permissions; it runs with the list (again after 30 seconds, on F5 and after every operation), and a service with a problem gets a warning that names the folder and what it breaks. A failed start names it too. **Fix access** first lists what it will grant, then adds only the missing rights for that account and checks again, without interrupting a running Redis. It removes nothing, leaves "Deny" entries in force, and refuses to make the program files writable for the service or to open up a whole drive or a Windows folder; it then says what to do instead. For ordinary user accounts, whose groups it doesn't look up, and for network paths it says that it can't tell.
- **Remove...:** asks first, then stops the service (Redis saves its data) and removes it with `RedisService.exe uninstall`; services of other wrappers are removed through Windows directly. Config, data and log files are never deleted.
- **Open:** the config file or the Redis log file in Notepad; the data, log and program folders in Explorer; `redis-cli` in a command prompt (a password from `redis.conf` goes in `REDISCLI_AUTH`, not on the command line); Event Viewer filtered to the "Redis" source; the Services console.
- **Details** and **Recent events** of the selected service: paths, command line, process ID, last exit code, and its latest Event Log entries (source "Redis", written by `RedisService.exe`, and the Service Control Manager's).

Keep `RedisManager.exe` in the folder with `RedisService.exe` and `redis-server.exe`: services it adds run from that folder. It uses the .NET Framework 4.6.2 or later that is part of Windows 10 and Windows Server 2016 and later, so it is about 190 KB and needs nothing installed (a .NET 10 Windows Forms program would carry over 100 MB of runtime, because Windows Forms can't be trimmed). About shows the same build details as `RedisService.exe --version`. Keyboard: F5 refreshes, Ctrl+N adds, Ctrl+E opens the settings, Del removes.

## Requirements

The zips are self-contained: nothing needs to be installed first. No Visual C++ Redistributable, no .NET runtime, no MSYS2 or Cygwin.

- **Windows:** 64-bit Windows 10 or Windows Server 2016 or later (the minimum of the MSYS2 runtime; .NET 10 needs the same or older).
- **Redis programs** (`redis-server.exe`, `redis-cli.exe`, `redis-benchmark.exe`, `redis-sentinel.exe`, `redis-check-*.exe`) load only DLLs shipped in the same folder plus Windows' own system DLLs. Keep the DLLs next to the exes:

  | Shipped DLL | What it is |
  |-------------|------------|
  | `msys-2.0.dll` | MSYS2 runtime (POSIX layer). Uses only Windows system DLLs (`kernel32`, `ntdll`, and at run time `ws2_32`, `advapi32`, `iphlpapi` and similar) |
  | `msys-crypto-4.dll`, `msys-ssl-4.dll` | OpenSSL, for TLS. Also uses Windows' `crypt32.dll` |
  | `msys-gcc_s-seh-1.dll` | GCC support library |
  | `msys-stdc++-6.dll` | C++ library. No shipped program loads it; kept as in upstream packages |

- **`RedisService.exe`** is a self-contained .NET 10 single-file app: the .NET runtime is inside the exe. It uses the Universal C Runtime (`api-ms-win-crt-*.dll`), which is part of Windows 10 and Windows Server 2016 and later, and other Windows system DLLs only.
- **`RedisManager.exe`** runs on the .NET Framework 4.6.2 or later, which is part of Windows 10 and Windows Server 2016 and later and is kept up to date by Windows Update.

Checked from the import tables of the 8.12.2 release files.

**Exploit protection.** The Redis programs are marked DEP-compatible (64-bit Windows enforces DEP for them in any case). They are not built for ASLR: MSYS2's `fork()` emulation, which Redis uses for background saves, needs the program at the same address in both processes, so don't force "Mandatory ASLR" on them in Windows Exploit Protection. GCC can't build Control Flow Guard. `RedisService.exe` has ASLR (high entropy), DEP and Control Flow Guard. `RedisManager.exe` has ASLR (high entropy) and DEP; it holds only .NET code, which Control Flow Guard doesn't apply to. Every exe has an application manifest: targets Windows 10 and later, accepts long paths, and runs with the rights of whoever starts it (never asks for elevation), except `RedisManager.exe`, which asks for administrator rights. The release build checks all of this (`scripts/check-exes.ps1`).

**Icon.** Every exe carries the project icon, `assets/redis-windows.ico` (drawn from `assets/redis-windows.svg`), a yellow R on a dark tile. It is this project's own mark, not the Redis logo.

**Build information.** `RedisService.exe --version` prints its own version, the Redis version it shipped with, what `redis-server.exe` next to it reports, the commit of this repository it was built from and the SHA-256 of `toolchain/toolchain.lock`. `RedisManager.exe` records the same and shows it under About.

**Version details.** Right-click an exe, Properties > Details shows its description, version, product name and copyright line. The Redis programs show the Redis version and the product name "Redis &lt;version&gt; for Windows (redis-windows fork build)"; `RedisService.exe` and `RedisManager.exe` show their own version and "Redis for Windows tools (shipped with Redis &lt;version&gt;)". The Redis programs are marked English (United States); `RedisService.exe` and `RedisManager.exe`, like every .NET app, show Language Neutral. `redis-sentinel.exe`, `redis-check-aof.exe` and `redis-check-rdb.exe` are copies of `redis-server.exe` (Redis picks the mode from the file name), so they show its details. The DLLs are MSYS2's and OpenSSL's own files and keep their own details. These builds are not official Redis Ltd releases.

## Usage

### Option 1: RedisService.exe (Recommended)

Automatically handles path conversion. Use native Windows paths.

```cmd
# Run in foreground
RedisService.exe run --foreground --port 6379 --dir C:\redis-data

# Install as Windows service
RedisService.exe install -c C:\config\redis.conf --dir D:\data\redis --port 6379
net start Redis

# Uninstall service
RedisService.exe uninstall
```

### Option 2: redis-server.exe (Direct)

**Important:** This build uses the MSYS2 runtime. Command-line paths must use the Cygwin-style `/cygdrive/<drive>/` format.

```cmd
# ✅ Correct - Cygwin path format
redis-server.exe /cygdrive/c/config/redis.conf --dir /cygdrive/d/data --port 6379

# ❌ Wrong - Windows paths not supported
redis-server.exe C:\config\redis.conf --dir D:\data
```

**Path Conversion:**

| Windows | Cygwin |
|---------|--------|
| `C:\path` | `/cygdrive/c/path` |
| `D:\path` | `/cygdrive/d/path` |
| `.\data` | `./data` (relative works as-is) |

**In config file:** Use forward slashes (Windows style with `/`).

```conf
# Recommended in redis.conf
dir C:/redis/data
logfile C:/redis/logs/redis.log
```

## RedisService CLI Reference

```cmd
RedisService.exe [command] [options]

Commands:
  install       Install as Windows service
  uninstall     Uninstall Windows service
  run           Run Redis (default)

Options:
  -c, --config <FILE>      Config file path
  --port <PORT>            Server port
  --dir <DIRECTORY>        Data directory
  --loglevel <LEVEL>       Log level (debug/verbose/notice/warning)
  --shutdown-timeout <SEC> Seconds to wait for Redis to save and exit on stop (default: 60)
  --log-dir <DIRECTORY>    Write log files there (see "Log files" below)
  --log-mode <MODE>        append, reset, roll, roll-by-size or none (default: roll-by-size)
  --log-size <KB>          Size at which roll-by-size starts a new file (default: 10240)
  --log-keep <N>           Rolled files to keep (default: 8)
  --log-name <NAME>        Log file name prefix (default: the service name)
  -f, --foreground         Run in foreground
  --service-name <NAME>    Service name (default: Redis)
  --display-name <NAME>    Service display name
  --description <TEXT>     Service description
  --start-mode <MODE>      Startup type: auto, delayed-auto, manual, disabled (default: auto)
  --restart-delays <S,..>  Seconds before each restart after a failure; the last one
                           repeats (default: 5,10,30; none to turn restarts off)
  --account <NAME>         Service account (default: NT SERVICE\<service name>;
                           LocalService or NetworkService for the built-in accounts;
                           LocalSystem for the old, fully privileged behaviour)
  --password <PASSWORD>    Password for --account, only for a regular user
  -h, --help               Show help
  -v, --version            Show the version, the Redis version and build details
```

## Service Settings

### Start type

`--start-mode delayed-auto` installs the service as "Automatic (Delayed Start)": Windows starts it shortly after the other automatic services. `auto`, `manual` and `disabled` are also accepted. `install` starts an `auto` or `delayed-auto` service right away.

### Restart after a failure

If redis-server exits while the service should be running, the service stops with an error and Windows restarts it. The default delays are 5 s, 10 s, then 30 s for every later failure; the failure count resets after a day. Change them with `--restart-delays`, e.g. `--restart-delays 120,300` restarts after 2 minutes, then every 5 minutes.

### Service account and folder access

By default the service runs as its own low-privilege virtual account, `NT SERVICE\<service name>`. `install` gives that account (or the one set with `--account`) read access to the config file and write access to:

- the data folder: `--dir`, or `dir` from redis.conf;
- the folder of redis.conf's `logfile`;
- `--log-dir`.

Relative paths in redis.conf are resolved the way Redis resolves them: `dir` against the program folder (the service's working directory) and `logfile` against `dir`. Write access to the program folder itself is never granted, so keep data and logs in other folders.

`install` then checks the result. If the account can't read and run the program folder (the usual folders allow this for every account, but one with restricted permissions doesn't, and the start fails with "access denied"), it grants the account that right, and only that. It does the same for data and log files another account left behind. It prints a warning for what it can't or shouldn't grant: a "Deny" entry, a whole drive, a Windows folder, a network path. If permissions are changed after the install, **Access...** in `RedisManager.exe` finds and fixes it, or in an administrator prompt:

```bat
icacls "C:\redis" /grant "NT SERVICE\Redis:(OI)(CI)RX"
```

### Log files

With `--log-dir`, the service writes three files there, named like WinSW's:

| File | Content |
|------|---------|
| `<name>.wrapper.log` | The service's own messages: starts, stops, crashes, restarts |
| `<name>.out.log` | Redis standard output |
| `<name>.err.log` | Redis standard error (also sent to the Windows event log) |

`<name>` is the service name unless `--log-name` is given. Redis writes its main log to the `logfile` set in redis.conf; the `.out.log` file only gets output when `logfile` is empty, or messages printed before Redis opens its logfile.

`--log-mode` decides what happens to `.out.log` and `.err.log`:

| Mode | Behaviour |
|------|-----------|
| `roll-by-size` (default) | Start a new file at `--log-size` KB, keeping `--log-keep` old ones (`<name>.0.out.log` is the newest) |
| `roll` | At each start, rename the previous files to `*.log.old` and start new ones |
| `append` | Always append (files grow without limit) |
| `reset` | Truncate the files at each start |
| `none` | Discard Redis output |

The wrapper log always appends and is rolled by size with the same `--log-size` and `--log-keep`, so it never grows without limit.

### Event Log

The service writes to the Windows Application event log, source `Redis`, so monitoring can alert on these event IDs:

| ID | Level | When |
|----|-------|------|
| 1000 | Information | Redis started (version, PID, config file) |
| 1001 | Information | Redis stopped cleanly after a stop request (it saved according to redis.conf) |
| 1002 | Error | Redis exited unexpectedly; Windows restarts the service |
| 1003 | Error | Redis failed to start |
| 1004 | Error | Redis did not exit in time after a stop request and was killed (unsaved writes lost) |

Other warnings and errors, including Redis's standard error, go there too. Registering the source needs an administrator, so `install` does it; `uninstall` leaves it, so earlier events stay readable. A service installed by an older version writes no events until it is installed again.

### Replacing WinSW

RedisService covers the WinSW settings a typical Redis service uses. To move a WinSW service over, stop and uninstall it with WinSW (`<wrapper>.exe stop` and `<wrapper>.exe uninstall`), then install RedisService from the folder that holds redis-server.exe:

| WinSW XML | RedisService install option |
|-----------|-----------------------------|
| `<id>`, `<name>`, `<description>` | `--service-name`, `--display-name`, `--description` |
| `<executable>redis-server.exe</executable>` | not needed: RedisService starts redis-server.exe from its own folder |
| `<startargument>redis.conf</startargument>` | `-c redis.conf` |
| `<workingdirectory>%BASE%</workingdirectory>` | always the program folder |
| `<serviceaccount>` `NT AUTHORITY\LocalService` | `--account LocalService` (or leave it out for the more isolated virtual account) |
| `<startmode>Automatic</startmode>` + `<delayedAutoStart>true</delayedAutoStart>` | `--start-mode delayed-auto` |
| `<onfailure action="restart" delay="2 min"/>` `<onfailure action="restart" delay="5 min"/>` | `--restart-delays 120,300` |
| `<resetfailure>` (default 1 day) | fixed at 1 day |
| `<stoptimeout>` (default 15 s, then kill) | `--shutdown-timeout` (default 60 s). RedisService sends `SHUTDOWN` with redis-cli so Redis saves before it exits; SHUTDOWN must not be renamed away in redis.conf |
| `<logpath>`, `<logmode>`, `<sizeThreshold>`, `<keepFiles>` | `--log-dir`, `--log-mode`, `--log-size`, `--log-keep` |
| `<priority>normal`, `<hidewindow>true`, `<interactive>false` | always so |

For example, for a WinSW service with id `redis`, LocalService, delayed start, restarts after 2 and 5 minutes and `roll` logs in `..\logs`:

```cmd
cd C:\redis\bin
RedisService.exe install --service-name redis --display-name redis -c redis.conf ^
  --account LocalService --start-mode delayed-auto --restart-delays 120,300 ^
  --log-dir ..\logs --log-mode roll
```

WinSW names its log files after the wrapper executable (`myservice.out.log` for `myservice.exe`), RedisService after the service name. Add `--log-name myservice` to keep the old file names for tools that watch them.

WinSW's `roll-by-time` and `roll-by-size-time` log modes, `<env>`, `<depend>`, `<download>` and extensions are not supported.

## Cross-Partition/Directories

Config, data, and program can be in any location:

```cmd
# Program: C:\redis\RedisService.exe
# Config:  D:\config\redis.conf
# Data:    E:\data\redis

RedisService.exe run -c D:\config\redis.conf --dir E:\data\redis --foreground
```

## Data Persistence

Data is saved automatically on shutdown. `RedisService.exe` correctly passes `--dir` to ensure data is saved to the specified directory.

```cmd
# Start
RedisService.exe run --foreground --dir C:\redis-data

# Write data
redis-cli SET mykey myvalue

# Graceful shutdown
redis-cli SHUTDOWN

# Restart - data persists
redis-cli GET mykey   # Returns "myvalue"
```

## FAQ

### redis-server.exe can't find config file?

Use Cygwin path format:
```cmd
redis-server.exe /cygdrive/c/config/redis.conf
```

Or use `RedisService.exe` which handles path conversion automatically.

### Log says "maxclients has been reduced to 3168"?

Redis's own default is `maxclients 10000`, but the MSYS2 runtime lets a process open only about 3,200 files, so Redis lowers the limit to 3168 at startup and logs:

```
You requested maxclients of 10000 requiring at least 10032 max file descriptors.
Server can't set maximum open files to 10032 because of OS error: Operation not permitted.
Current maximum open files is 3200. maxclients has been reduced to 3168 to compensate for low ulimit. If you need higher maxclients increase 'ulimit -n'.
```

It is harmless, but 3168 can't be reached either: Windows refuses new connections at about 2,047 (Redis keeps running and serving the clients already connected). The `redis.conf` and `sentinel.conf` in the zips set `maxclients 2000`, so the warning doesn't appear and a client past the limit gets Redis's "max number of clients reached" error. You see the warning when Redis starts without a config file, or with one that doesn't set `maxclients`; set `maxclients 2000` (or lower) there. See [`maxclients`](docs/config/clients.md#maxclients) in the configuration guide.

### Data lost after restart?

1. Always specify `--dir` option
2. Use graceful shutdown (`redis-cli SHUTDOWN` or `Ctrl+C`), don't kill the process
3. Use the same `--dir` when restarting

## Technical Details

- Source: [github.com/redis/redis](https://github.com/redis/redis), fetched with git at the commit of the version's tag, pinned in `toolchain/source.lock`
- Build toolchain: MSYS2, every package pinned in `toolchain/toolchain.lock`
- Service wrapper: .NET 10.0
- Path handling: RedisService auto-converts Windows ↔ Cygwin paths

## Building Locally

Local builds use exactly the toolchain of the release build: every MSYS2 package, Python and the Linux reference image are pinned with SHA-256 in [`toolchain/toolchain.lock`](toolchain/toolchain.lock), the .NET SDK in `global.json` and NuGet packages in `packages.lock.json` (and `RedisManager/packages.lock.json`). CI and local builds run the same scripts and refuse to build if the installed packages don't match the lock exactly. Both take the Redis source from [github.com/redis/redis](https://github.com/redis/redis) with git, at the commit pinned in [`toolchain/source.lock`](toolchain/source.lock) for that version, using the portable Git (MinGit) pinned there too; the build stops if the version's tag on GitHub no longer points to that commit.

```powershell
# From the checkout; everything goes under its parent folder (-Workspace to change it)
powershell -ExecutionPolicy Bypass -File .\scripts\build-local.ps1 -Version 8.12.2
# -CompareRelease  compare with the newest published release of this Redis version, section by section
# -Guide           also make the configuration guide
# -NoService       skip RedisService.exe and RedisManager.exe (when the .NET SDK from global.json isn't installed)
# -Test            RedisManager's unit tests, then the release build's tests that install nothing
#                  (SET/GET, 2,000 clients; 127.0.0.1 only)
# -ServiceTests    also the Windows service tests (elevated PowerShell; installs and removes temporary
#                  RedisCi* services, and registers the Event Log source "Redis", which stays)
# -FullTests       -Test, then Redis's own test suite (about 10 minutes; see below)
```

For a double-click instead: `scripts\rebuild.bat` builds (options are passed on, e.g. `rebuild.bat -Test`), and `scripts\run-full-tests.bat` builds and runs everything with `-FullTests` (`run-full-tests.bat -Unit unit/expire` runs single units on the last build). Both keep the window open at the end and show whether it worked. The checkout's path, and so the workspace's, must not contain spaces: Redis's makefiles can't handle them.

GitHub Actions only runs when started by hand: pull requests don't build there. Test changes locally with `-Test` (and `-ServiceTests` where installing a service is allowed). The release workflow builds and tests everything again on GitHub before it publishes.

GitHub has one workflow to start, **Manual Build Redis** (Actions > Manual Build Redis > Run workflow). It builds and tests the Redis version typed in and, with *Publish* ticked, releases it; [`build-redis.yml`](.github/workflows/build-redis.yml) is the build recipe it runs. Test builds leave the [configuration guide](docs/config) out, and a release makes it again only if something it depends on changed since the last one; tick *Regenerate the guide* to make it in any case ([details](tools/config-guide/README.md#when-it-runs)). To move to a new Redis version: add a line with its commit to [`toolchain/source.lock`](toolchain/source.lock) (the file says how to look it up), change [`.github/redis_latest_version.txt`](.github/redis_latest_version.txt) and the version box's default in `manual-redis.yml` together, build and test locally, merge, then run Manual Build Redis with *Publish* and *Mark as Latest Release* ticked.

The release build finds the release number itself: the first release of a Redis version is `-r1`, each further one gets the next number ([`scripts/release-tag.ps1`](scripts/release-tag.ps1)). To release only a new `RedisService.exe` and `RedisManager.exe`: raise their version in [`Directory.Build.props`](Directory.Build.props) (one number for both), merge, and run the same workflow with the Redis version unchanged. If their source changed since the last release and the version wasn't raised, the release build stops before building anything.

`RedisManager.Tests` holds the unit tests of `RedisManager.exe`: the `redis.conf` editor (every setting, comments and line endings kept, the quoting rules of Redis), that `RedisService.exe` reads the port and password the editor writes, the checks of Add and Settings, and saving with a fake service that fails at every step, to prove the previous file and the running service always come back. They run on .NET 10 against the Windows-independent source files, so `dotnet test RedisManager.Tests` works on any machine in seconds and touches no service; `-Test` runs them first, and the release build on GitHub stops if one fails.

`RedisManager.UiTests` tests the windows and buttons: it opens the real `RedisManager.exe` and uses mouse and keyboard like a person (add a service, change its port and password, save, undo, restore a backup, remove it, click too fast or at the wrong moment, small screens), then checks Windows' service list, `redis.conf` and Redis itself to see that what the window says is true. **Only for a test machine:** it installs, breaks and removes services named `UiTest-*`. `scripts\ui-tests.ps1 -TestMachine -Package <with-Service folder> -Out <folder>` runs it and writes a report with a screenshot of every failure; `scripts\ui-tests-machine.ps1` lets a test machine sign in by itself, so nobody has to be there.

`-FullTests` runs Redis's own test suite (`runtest`) on the exes just built. It installs nothing: Tcl and procps, pinned in [`toolchain/test-tools.lock`](toolchain/test-tools.lock), are unpacked into a folder of their own. Some upstream tests can't work on MSYS2; [`scripts/test-suite-known.txt`](scripts/test-suite-known.txt) lists them, and only other failures count. `scripts\test-suite.ps1 -Unit unit/expire,unit/type/list` runs single units on the last build without rebuilding.

Needs only Windows PowerShell and, for `RedisService.exe` and `RedisManager.exe`, the .NET SDK version in `global.json`. Where things end up (`<workspace>` is the checkout's parent folder):

| Path | What |
|------|------|
| `<workspace>\work\build-<version>\Redis-<version>-Windows-x64-msys2-with-Service\` | The executables, DLLs, `redis.conf`, `RedisService.exe` and `RedisManager.exe`, as in the release zip |
| `<workspace>\work\build-<version>\Redis-<version>-Windows-x64-msys2\` | The same without `RedisService.exe` and `RedisManager.exe` |
| `<workspace>\work\build-<version>\*.zip` | Both folders zipped, laid out like the release zips |
| `<workspace>\work\build-<version>\SHA256SUMS`, `sections.txt`, `toolchain-report.txt` | Hashes, per-section hashes, and every package version used |
| `<workspace>\work\build-<version>\guide\out\config\` | Configuration guide (with `-Guide`) |
| `<workspace>\work\build-<version>\test-results.txt`, `test-tmp\` | Test results and the tests' working files (with `-Test`) |
| `<workspace>\work\test-suite-<version>\results.txt`, `logs\` | Redis test suite results and one log per unit (with `-FullTests`) |
| `<workspace>\toolchain\` | The pinned MSYS2 (one folder per lock), Python and the test suite's tools |
| `<workspace>\_cache\`, `<workspace>\_downloads\` | Downloaded packages and release zips |

Builds of the same commit are meant to have identical code on any machine: the build ID comes from the source date instead of the host name and time, and the build folder is not recorded. `scripts/compare-builds.py` compares two builds section by section.

## Verifying a Release

Each release has three independent checks:

1. **Hashes.** `SHA256SUMS` lists the SHA-256 of both zips and of every exe and dll inside them. Put it next to the zips, extract the zips there, and run `sha256sum -c --ignore-missing SHA256SUMS`, or compare `Get-FileHash <file>` in PowerShell.
2. **Build provenance.** GitHub attests that each file was built by this repository's release workflow, from a given commit:
   ```bash
   gh attestation verify Redis-8.12.2-r2-Windows-x64-msys2-with-Service.zip --repo pveiga2/redis-windows
   ```
   This works for the zips and for every exe and dll extracted from them.
3. **Maintainer signature.** Once a release has been checked, the maintainer signs `SHA256SUMS` with an SSH key and attaches `SHA256SUMS.sig`. Verify it against the public keys on the maintainer's GitHub profile:
   ```bash
   curl -s https://github.com/pveiga2.keys | sed 's/^/pveiga2 /' > allowed_signers
   ssh-keygen -Y verify -f allowed_signers -I pveiga2 -n file -s SHA256SUMS.sig < SHA256SUMS
   ```

Maintainers sign with `scripts/sign-release.ps1 -Tag <release>`, for example `-Tag 8.12.2-r2`. It downloads the release, checks every hash and the build provenance, signs `SHA256SUMS` with the local SSH key (which never leaves the machine), verifies the signature against the GitHub profile keys, and with `-Upload` attaches `SHA256SUMS.sig` to the release.

The [wiki](https://github.com/pveiga2/redis-windows/wiki) has this documentation split into pages, with diagrams. It is edited on the wiki itself, not in this repository.

---

English | [简体中文](README.zh_CN.md)

## Credits

**The [redis-windows](https://github.com/redis-windows/redis-windows) team.** This project would not have been possible without them. They worked out how to build Redis for Windows with MSYS2 automatically, packaged it, wrote the original `RedisService`, and shared all of it under the Apache License 2.0. This project started as a fork of their repository and still builds on that groundwork. If it is useful to you, please give [their project](https://github.com/redis-windows/redis-windows) a star too. Thank you!

本项目最初 fork 自 [redis-windows](https://github.com/redis-windows/redis-windows)。没有 redis-windows 团队的启发和奠基工作，就不会有本项目。衷心感谢！

It also stands on the work of:

- [Redis](https://github.com/redis/redis), by Salvatore Sanfilippo, Redis Ltd. and its contributors: the software itself
- [MSYS2](https://www.msys2.org) and [Cygwin](https://cygwin.com), the compiler environment and the runtime that let Redis run on Windows
- [OpenSSL](https://openssl-library.org), [GCC](https://gcc.gnu.org) and [.NET](https://github.com/dotnet/dotnet)

## License

| What | License |
|------|---------|
| This repository's own files, `RedisService.exe`, `RedisManager.exe` | [Apache License 2.0](LICENSE), the license of redis-windows, which this project started from ([NOTICE](NOTICE)) |
| The Redis programs, `redis.conf`, `sentinel.conf` | Redis's own: RSALv2, SSPLv1 or AGPLv3, at your choice. This project redistributes them, slightly modified, under the AGPLv3 |
| The `msys-*.dll` files, the .NET runtime inside `RedisService.exe`, and the libraries inside the Redis programs | Their own licenses |
| The option descriptions in `docs/config` | Redis's, as they are quoted from its `redis.conf` |

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) has the details: each component, its license, what this project changes in Redis, and where the source code is. The zips carry the full license texts in their `licenses` folder.

## Disclaimer

This project is not affiliated with, endorsed by, or sponsored by Redis Ltd. These are not official Redis releases, and Redis Ltd does not support Redis on Windows. The Apache License 2.0 applies only to this repository's own files, not to Redis, which is under its own licenses (see [License](#license)). Redis is a registered trademark of Redis Ltd. Any rights therein are reserved to Redis Ltd.

**No warranty, no liability.** Everything in this repository and in its releases (source code, scripts, programs, configuration files, documentation and the configuration guide) is provided on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied, including, without limitation, any warranties or conditions of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A PARTICULAR PURPOSE. In no event shall the maintainers or contributors be liable for any damages arising from its use, as set out in sections 7 and 8 of the [LICENSE](LICENSE).

**No production claim.** The maintainers make no claim or recommendation that these builds are suitable for production use, and nothing in this repository, its wiki or its release notes is meant as one. The tests and checks described here show only that those checks passed when a release was built; they are not a promise about your workload, data or environment. Whether to use these builds, in production or anywhere else, is your own decision and your own responsibility: test them for your use and keep your own backups. For production, Redis's official guidance is to run Redis on Linux.
