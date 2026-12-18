# Internal and testing options

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`aof-disable-auto-gc`](#aof-disable-auto-gc) | ✅ Works | `no` | yes |
| [`client-default-resp`](#client-default-resp) | 🚫 Not in this build | – | restart |
| [`cluster-ping-interval`](#cluster-ping-interval) | ✅ Works | `0` | yes |
| [`cluster-slot-migration-max-archived-tasks`](#cluster-slot-migration-max-archived-tasks) | ✅ Works | `32` | yes |
| [`cluster-slot-migration-sync-buffer-drain-timeout`](#cluster-slot-migration-sync-buffer-drain-timeout) | ✅ Works | `60000` | yes |
| [`config-rewrite-source-aware`](#config-rewrite-source-aware) | ✅ Works | `no` | restart |
| [`key-load-delay`](#key-load-delay) | ✅ Works | `0` | yes |
| [`lazyexpire-nested-arbitrary-keys`](#lazyexpire-nested-arbitrary-keys) | ✅ Works | `yes` | yes |
| [`loading-process-events-interval-bytes`](#loading-process-events-interval-bytes) | ✅ Works | `524288` | yes |
| [`lua-enable-deprecated-api`](#lua-enable-deprecated-api) | ✅ Works | `no` | restart |
| [`prefetch-batch-max-size`](#prefetch-batch-max-size) | ✅ Works | `16` | yes |
| [`rdb-key-save-delay`](#rdb-key-save-delay) | ✅ Works | `0` | yes |
| [`repl-rdb-channel`](#repl-rdb-channel) | ✅ Works | `yes` | yes |
| [`req-res-logfile`](#req-res-logfile) | 🚫 Not in this build | – | restart |
| [`use-exit-on-panic`](#use-exit-on-panic) | ✅ Works | `no` | yes |
| [`watchdog-period`](#watchdog-period) | ⚠️ Works, with caveats | `0` | yes |

## aof-disable-auto-gc

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

## client-default-resp

**Windows: 🚫 Not in this build**

| | |
|---|---|
| Type | integer, 2 to 3 |
| Default in the source | `2` |
| Compiled only with | `LOG_REQ_RES` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | hidden from CONFIG GET * |

## cluster-ping-interval

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

## cluster-slot-migration-max-archived-tasks

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^31-1 |
| Default | `32` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `33` | ✅ | ✅ |
| CONFIG SET `33` | ✅ | ✅ |

## cluster-slot-migration-sync-buffer-drain-timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `60000` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `60001` | ✅ | ✅ |
| CONFIG SET `60001` | ✅ | ✅ |

## config-rewrite-source-aware

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

## key-load-delay

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, -2^31 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

## lazyexpire-nested-arbitrary-keys

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

## loading-process-events-interval-bytes

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1024 to 2^31-1 |
| Default | `524288` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `524289` | ✅ | ✅ |
| CONFIG SET `524289` | ✅ | ✅ |

## lua-enable-deprecated-api

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

## prefetch-batch-max-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 128 |
| Default | `16` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `17` | ✅ | ✅ |
| CONFIG SET `17` | ✅ | ✅ |

## rdb-key-save-delay

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, -2^31 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

## repl-rdb-channel

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

## req-res-logfile

**Windows: 🚫 Not in this build**

| | |
|---|---|
| Type | string |
| Default in the source | `""` |
| Compiled only with | `LOG_REQ_RES` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | hidden from CONFIG GET * |

## use-exit-on-panic

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

## watchdog-period

**Windows: ⚠️ Works, with caveats**

Accepted, but it can't show where Redis is stuck: the watchdog's stack collector is Linux-only (`HAVE_CRASH_WATCHDOG` in `src/config.h`).

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Notes | hidden from CONFIG GET * |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1000` | ✅ | ✅ |
| CONFIG SET `1000` | ✅ | ✅ |
