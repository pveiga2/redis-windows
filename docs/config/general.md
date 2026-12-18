# General

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`always-show-logo`](#always-show-logo) | ✅ Works | `no` | restart |
| [`crash-log-enabled`](#crash-log-enabled) | ⚠️ Works, with caveats | `yes` | yes |
| [`crash-memcheck-enabled`](#crash-memcheck-enabled) | ✅ Works | `yes` | yes |
| [`daemonize`](#daemonize) | ⚠️ Works, with caveats | `no` | restart |
| [`databases`](#databases) | ✅ Works | `16` | restart |
| [`hide-user-data-from-log`](#hide-user-data-from-log) | ✅ Works | `no` | yes |
| [`locale-collate`](#locale-collate) | ✅ Works | `""` | yes |
| [`logfile`](#logfile) | ⚠️ Works, with caveats | `""` | restart |
| [`loglevel`](#loglevel) | ✅ Works | `notice` | yes |
| [`pidfile`](#pidfile) | ⚠️ Works, with caveats | `""` | restart |
| [`proc-title-template`](#proc-title-template) | ➖ No effect | `{title} {listen-addr} {server-mode}` | yes |
| [`set-proc-title`](#set-proc-title) | ➖ No effect | `yes` | restart |
| [`supervised`](#supervised) | ➖ No effect | `no` | restart |
| [`syslog-enabled`](#syslog-enabled) | ⚠️ Works, with caveats | `no` | restart |
| [`syslog-facility`](#syslog-facility) | ⚠️ Works, with caveats | `local0` | restart |
| [`syslog-ident`](#syslog-ident) | ⚠️ Works, with caveats | `redis` | restart |

## always-show-logo

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default Redis shows an ASCII art logo only when started to log to the standard output and if the standard output is a TTY and syslog logging is disabled. Basically this means that normally a logo is displayed only in interactive sessions.

However it is possible to force the pre-4.0 behavior and always show a ASCII art logo in startup logs by setting the following option to yes.

```
always-show-logo no    # active in redis.conf
```

</details>

## crash-log-enabled

**Windows: ⚠️ Works, with caveats**

Crash logs are written but without stack traces: those need `backtrace()`, which Redis only uses on Linux, macOS and the BSDs (`HAVE_BACKTRACE` in `src/config.h`).

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

To disable the built in crash log, which will possibly produce cleaner core dumps when they are needed, uncomment the following:

```
crash-log-enabled no
```

</details>

## crash-memcheck-enabled

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

To disable the fast memory check that's run as part of the crash log, which will possibly let redis terminate sooner, uncomment the following:

```
crash-memcheck-enabled no
```

</details>

## daemonize

**Windows: ⚠️ Works, with caveats**

Works for a server started by hand, but never set it for the Windows service: RedisService would see redis-server exit and treat it as a crash. CI check: with `daemonize yes` the launcher process exits and a detached server keeps answering.

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default Redis does not run as a daemon. Use 'yes' if you need it. Note that Redis will write a pid file in /var/run/redis.pid when daemonized. When Redis is supervised by upstart or systemd, this parameter has no impact.

```
daemonize no    # active in redis.conf
```

</details>

## databases

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^31-1 |
| Default | `16` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `16` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `17` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Set the number of databases. The default database is DB 0, you can select a different one on a per-connection basis using SELECT &lt;dbid&gt; where dbid is a number between 0 and 'databases'-1

```
databases 16    # active in redis.conf
```

</details>

## hide-user-data-from-log

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

To avoid logging personal identifiable information (PII) into server log file, uncomment the following:

```
hide-user-data-from-log yes
```

</details>

## locale-collate

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `""` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `C` | ✅ | ✅ |
| CONFIG SET `C` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Set the local environment which is used for string comparison operations, and also affect the performance of Lua scripts. Empty String indicates the locale is derived from the environment variables.

```
locale-collate ""    # active in redis.conf
```

</details>

## logfile

**Windows: ⚠️ Works, with caveats**

Write paths in a spelling the MSYS2 runtime understands: "Path spellings on Windows" in the guide's README lists which ones CI found to work. Relative paths are relative to the working folder (the program folder under RedisService).

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `""` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-redis.log` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Specify the log file name. Also the empty string can be used to force Redis to log on the standard output. Note that if you use standard output for logging but daemonize, logs will be sent to /dev/null

```
logfile ""    # active in redis.conf
```

</details>

## loglevel

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `debug`, `verbose`, `notice`, `warning`, `nothing` |
| Default | `notice` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `notice` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `debug` | ✅ | ✅ |
| CONFIG SET `debug` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Specify the server verbosity level. This can be one of: debug (a lot of information, useful for development/testing) verbose (many rarely useful info, but not a mess like the debug level) notice (moderately verbose, what you want in production probably) warning (only very important / critical messages are logged) nothing (nothing is logged)

```
loglevel notice    # active in redis.conf
```

</details>

## pidfile

**Windows: ⚠️ Works, with caveats**

Upstream redis.conf points this at `/var/run/redis_6379.pid`, which doesn't exist in this build, so this fork's redis.conf changes it to `./redis_6379.pid` (relative to the working folder).

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `/var/run/redis_6379.pid` |
| This fork's redis.conf sets | `./redis_6379.pid` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-redis.pid` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

If a pid file is specified, Redis writes it where specified at startup and removes it at exit.

When the server runs non daemonized, no pid file is created if none is specified in the configuration. When the server is daemonized, the pid file is used even if not specified, defaulting to "/var/run/redis.pid".

Creating a pid file is best effort: if Redis is not able to create it nothing bad happens, the server will start and run normally.

Note that on modern Linux systems "/run/redis.pid" is more conforming and should be used instead.

```
pidfile /var/run/redis_6379.pid    # active in redis.conf
```

</details>

## proc-title-template

**Windows: ➖ No effect**

Redis only rewrites its process title on Linux, macOS and the BSDs (`USE_SETPROCTITLE` in `src/config.h`). On Windows the process keeps its normal name in Task Manager.

| | |
|---|---|
| Type | string |
| Default | `{title} {listen-addr} {server-mode}` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `"{title} {listen-addr} {server-mode}"` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `{title} {listen-addr}` | ✅ | ✅ |
| CONFIG SET `{title} {listen-addr}` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When changing the process title, Redis uses the following template to construct the modified title.

Template variables are specified in curly brackets. The following variables are supported:

{title}           Name of process as executed if parent, or type of child process. {listen-addr}     Bind address or '\*' followed by TCP or TLS port listening on, or

```
                  Unix socket if only that's available.
{server-mode}     Special mode, i.e. "[sentinel]" or "[cluster]".
{port}            TCP port listening on, or 0.
{tls-port}        TLS port listening on, or 0.
{unixsocket}      Unix domain socket listening on, or "".
{config-file}     Name of configuration file used.

proc-title-template "{title} {listen-addr} {server-mode}"    # active in redis.conf
```

</details>

## set-proc-title

**Windows: ➖ No effect**

Redis only rewrites its process title on Linux, macOS and the BSDs (`USE_SETPROCTITLE` in `src/config.h`). On Windows the process keeps its normal name in Task Manager.

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, Redis modifies the process title (as seen in 'top' and 'ps') to provide some runtime information. It is possible to disable this and leave the process name as executed by setting the following to no.

```
set-proc-title yes    # active in redis.conf
```

</details>

## supervised

**Windows: ➖ No effect**

There is no upstart or systemd on Windows. `systemd` mode only talks to `$NOTIFY_SOCKET`, which nothing sets, so Redis logs a warning and runs normally. Use the Windows service wrapper instead.

| | |
|---|---|
| Type | one of `upstart`, `systemd`, `auto`, `no` |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `systemd` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

If you run Redis from upstart or systemd, Redis can interact with your supervision tree. Options:

```
  supervised no      - no supervision interaction
  supervised upstart - signal upstart by putting Redis into SIGSTOP mode
                       requires "expect stop" in your upstart job config
  supervised systemd - signal systemd by writing READY=1 to $NOTIFY_SOCKET
                       on startup, and updating Redis status on a regular
                       basis.
  supervised auto    - detect upstart or systemd method based on
                       UPSTART_JOB or NOTIFY_SOCKET environment variables
```

Note: these supervision methods only signal "process is ready."

```
      They do not enable continuous pings back to your supervisor.
```

The default is "no". To run under upstart/systemd, you can simply uncomment the line below:

```
supervised auto
```

</details>

## syslog-enabled

**Windows: ⚠️ Works, with caveats**

Accepted, but where the messages end up on Windows is not verified; use `logfile` instead. (Cygwin's documentation says its syslog writes to the Windows event log when no syslog daemon runs.)

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

To enable logging to the system logger, just set 'syslog-enabled' to yes, and optionally update the other syslog parameters to suit your needs.

```
syslog-enabled no
```

</details>

## syslog-facility

**Windows: ⚠️ Works, with caveats**

Accepted, but where the messages end up on Windows is not verified; use `logfile` instead. (Cygwin's documentation says its syslog writes to the Windows event log when no syslog daemon runs.)

| | |
|---|---|
| Type | one of `user`, `local0`, `local1`, `local2`, `local3`, `local4`, `local5`, `local6`, `local7` |
| Default | `local0` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `user` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Specify the syslog facility. Must be USER or between LOCAL0-LOCAL7.

```
syslog-facility local0
```

</details>

## syslog-ident

**Windows: ⚠️ Works, with caveats**

Accepted, but where the messages end up on Windows is not verified; use `logfile` instead. (Cygwin's documentation says its syslog writes to the Windows event log when no syslog daemon runs.)

| | |
|---|---|
| Type | string |
| Default | `redis` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Specify the syslog identity.

```
syslog-ident redis
```

</details>
