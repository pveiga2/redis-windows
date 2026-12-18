# Append only mode

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

By default Redis asynchronously dumps the dataset on disk. This mode is good enough in many applications, but an issue with the Redis process or a power outage may result into a few minutes of writes lost (depending on the configured save points).

The Append Only File is an alternative persistence mode that provides much better durability. For instance using the default data fsync policy (see later in the config file) Redis can lose just one second of writes in a dramatic event like a server power outage, or a single write if something wrong with the Redis process itself happens, but the operating system is still running correctly.

AOF and RDB persistence can be enabled at the same time without problems. If the AOF is enabled on startup Redis will load the AOF, that is the file with the better durability guarantees.

Note that changing this value in a config file of an existing database and restarting the server can lead to data loss. A conversion needs to be done by setting it via CONFIG command on a live server first.

Please check https://redis.io/docs/latest/operate/oss\_and\_stack/management/persistence/ for more information.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`aof-load-corrupt-tail-max-size`](#aof-load-corrupt-tail-max-size) | ✅ Works | `0` | yes |
| [`aof-load-truncated`](#aof-load-truncated) | ✅ Works | `yes` | yes |
| [`aof-timestamp-enabled`](#aof-timestamp-enabled) | ✅ Works | `no` | yes |
| [`aof-use-rdb-preamble`](#aof-use-rdb-preamble) | ✅ Works | `yes` | yes |
| [`appenddirname`](#appenddirname) | ✅ Works | `appendonlydir` | restart |
| [`appendfilename`](#appendfilename) | ✅ Works | `appendonly.aof` | restart |
| [`appendfsync`](#appendfsync) | ✅ Works | `everysec` | yes |
| [`appendonly`](#appendonly) | ⚠️ Works, with caveats | `no` | yes |
| [`auto-aof-rewrite-min-size`](#auto-aof-rewrite-min-size) | ✅ Works | `67108864` | yes |
| [`auto-aof-rewrite-percentage`](#auto-aof-rewrite-percentage) | ✅ Works | `100` | yes |
| [`no-appendfsync-on-rewrite`](#no-appendfsync-on-rewrite) | ✅ Works | `no` | yes |

## aof-load-corrupt-tail-max-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

An AOF file may be found to be corrupted at the end during the Redis startup process, when the AOF data gets loaded back into memory. This may happen when the system where Redis is running crashes.

The aof-load-corrupt-tail-max-size option allows Redis to automatically recover from small amounts of corruption at the end of the AOF file by truncating the corrupted portion and continuing with startup.

Set this to the maximum number of bytes of corruption you're willing to lose from the end of the AOF file. If the corrupted portion is larger than this value, Redis will refuse to start and require manual intervention.

Setting this to 0 (default) disables automatic recovery from corruption. Redis will exit with an error and suggest using redis-check-aof --fix.

Note: This is different from aof-load-truncated, which handles missing data (unexpected EOF) rather than corrupted data (format errors).

```
aof-load-corrupt-tail-max-size 4096
```

</details>

## aof-load-truncated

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

An AOF file may be found to be truncated at the end during the Redis startup process, when the AOF data gets loaded back into memory. This may happen when the system where Redis is running crashes, especially when an ext4 filesystem is mounted without the data=ordered option (however this can't happen when Redis itself crashes or aborts but the operating system still works correctly).

Redis can either exit with an error when this happens, or load as much data as possible (the default now) and start if the AOF file is found to be truncated at the end. The following option controls this behavior.

If aof-load-truncated is set to yes, a truncated AOF file is loaded and the Redis server starts emitting a log to inform the user of the event. Otherwise if the option is set to no, the server aborts with an error and refuses to start. When the option is set to no, the user requires to fix the AOF file using the "redis-check-aof" utility before to restart the server.

Note that if the AOF file will be found to be corrupted in the middle the server will still exit with an error. This option only applies when Redis will try to read more data from the AOF file but not enough bytes will be found.

```
aof-load-truncated yes    # active in redis.conf
```

</details>

## aof-timestamp-enabled

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis supports recording timestamp annotations in the AOF to support restoring the data from a specific point-in-time. However, using this capability changes the AOF format in a way that may not be compatible with existing AOF parsers.

```
aof-timestamp-enabled no    # active in redis.conf
```

</details>

## aof-use-rdb-preamble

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

Redis can create append-only base files in either RDB or AOF formats. Using the RDB format is always faster and more efficient, and disabling it is only supported for backward compatibility purposes.

```
aof-use-rdb-preamble yes    # active in redis.conf
```

</details>

## appenddirname

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `appendonlydir` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `"appendonlydir"` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-aofdir` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
appenddirname "appendonlydir"    # active in redis.conf
```

</details>

## appendfilename

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `appendonly.aof` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `"appendonly.aof"` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test.aof` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
appendfilename "appendonly.aof"    # active in redis.conf
```

</details>

## appendfsync

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `everysec`, `always`, `no` |
| Default | `everysec` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `everysec` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `always` | ✅ | ✅ |
| CONFIG SET `always` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
appendfsync always
appendfsync everysec    # active in redis.conf
appendfsync no
```

</details>

## appendonly

**Windows: ⚠️ Works, with caveats**

AOF works, including background rewrites (CI check "BGSAVE, AOF rewrite, reload"). Rewrites use the same emulated `fork()` as `save`, with the same cost on large data sets.

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
appendonly no    # active in redis.conf
```

</details>

## auto-aof-rewrite-min-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `67108864` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `64mb` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `67108865` | ✅ | ✅ |
| CONFIG SET `67108865` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
auto-aof-rewrite-percentage 100    # active in redis.conf
auto-aof-rewrite-min-size 64mb    # active in redis.conf
```

</details>

## auto-aof-rewrite-percentage

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `100` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `100` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
auto-aof-rewrite-percentage 100    # active in redis.conf
auto-aof-rewrite-min-size 64mb    # active in redis.conf
```

</details>

## no-appendfsync-on-rewrite

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
no-appendfsync-on-rewrite no    # active in redis.conf
```

</details>
