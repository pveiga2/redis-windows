# Slow log

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

The Redis Slow Log is a system to log queries that exceeded a specified execution time. The execution time does not include the I/O operations like talking with the client, sending the reply and so forth, but just the time needed to actually execute the command (this is the only stage of command execution where the thread is blocked and can not serve other requests in the meantime).

You can configure the slow log with two parameters: one tells Redis what is the execution time, in microseconds, to exceed in order for the command to get logged, and the other parameter is the length of the slow log. When a new command is logged the oldest one is removed from the queue of logged commands.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`off-cpu-tracking`](#off-cpu-tracking) | ✅ Works | `yes` | yes |
| [`slowlog-entry-max-argc`](#slowlog-entry-max-argc) | ✅ Works | `32` | yes |
| [`slowlog-entry-max-string-len`](#slowlog-entry-max-string-len) | ✅ Works | `128` | yes |
| [`slowlog-log-slower-than`](#slowlog-log-slower-than) | ✅ Works | `10000` | yes |
| [`slowlog-max-len`](#slowlog-max-len) | ✅ Works | `128` | yes |

## off-cpu-tracking

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Off-CPU tracking samples the main thread's CPU time once per event-loop wakeup, to report commands (in the slowlog) and event-loop cycles that were off-CPU (starved or blocked) for at least 10 milliseconds: see the CPU time field of SLOWLOG GET, the "off-CPU" log lines and the INFO stats counters. The sample costs a few percent on workloads with a single request per wakeup (no pipelining); set to no to skip it.

```
off-cpu-tracking yes    # active in redis.conf
```

</details>

## slowlog-entry-max-argc

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 2 to 2^31-1 |
| Default | `32` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `33` | ✅ | ✅ |
| CONFIG SET `33` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When a command is written to the slowlog we check how many arguments it has and if it has more than slowlog-entry-max-argc we trim the excess ones. The last of the non-trimmed arguments is overwritten with an info string about how many args were trimmed. That's why slowlog-entry-max-argc has minimum value of 2, so we can always preserve the command name. Moreover, each individual argument string is also trimmed depending on slowlog-entry-max-string-len. Default values:

```
slowlog-entry-max-argc 32
slowlog-entry-max-string-len 128
```

</details>

## slowlog-entry-max-string-len

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^63-1 |
| Default | `128` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `129` | ✅ | ✅ |
| CONFIG SET `129` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When a command is written to the slowlog we check how many arguments it has and if it has more than slowlog-entry-max-argc we trim the excess ones. The last of the non-trimmed arguments is overwritten with an info string about how many args were trimmed. That's why slowlog-entry-max-argc has minimum value of 2, so we can always preserve the command name. Moreover, each individual argument string is also trimmed depending on slowlog-entry-max-string-len. Default values:

```
slowlog-entry-max-argc 32
slowlog-entry-max-string-len 128
```

</details>

## slowlog-log-slower-than

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, -1 to 2^63-1 |
| Default | `10000` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `10000` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `10001` | ✅ | ✅ |
| CONFIG SET `10001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The following time is expressed in microseconds, so 1000000 is equivalent to one second. Note that a negative number disables the slow log, while a value of zero forces the logging of every command.

```
slowlog-log-slower-than 10000    # active in redis.conf
```

</details>

## slowlog-max-len

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `128` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `128` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `129` | ✅ | ✅ |
| CONFIG SET `129` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

There is no limit to this length. Just be aware that it will consume memory. You can reclaim memory used by the slow log with SLOWLOG RESET.

```
slowlog-max-len 128    # active in redis.conf
```

</details>
