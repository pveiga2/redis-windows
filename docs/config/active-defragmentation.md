# Active defragmentation

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

What is active defragmentation? -------------------------------

Active (online) defragmentation allows a Redis server to compact the spaces left between small allocations and deallocations of data in memory, thus allowing to reclaim back memory.

Fragmentation is a natural process that happens with every allocator (but less so with Jemalloc, fortunately) and certain workloads. Normally a server restart is needed in order to lower the fragmentation, or at least to flush away all the data and create it again. However thanks to this feature implemented by Oran Agra for Redis 4.0 this process can happen at runtime in a "hot" way, while the server is running.

Basically when the fragmentation is over a certain level (see the configuration options below) Redis will start to create new copies of the values in contiguous memory regions by exploiting certain specific Jemalloc features (in order to understand if an allocation is causing fragmentation and to allocate it in a better place), and at the same time, will release the old copies of the data. This process, repeated incrementally for all the keys will cause the fragmentation to drop back to normal values.

Important things to understand:

1. This feature is disabled by default, and only works if you compiled Redis

```
   to use the copy of Jemalloc we ship with the source code of Redis.
   This is the default with Linux builds.

2. You never need to enable this feature if you don't have fragmentation
   issues.

3. Once you experience fragmentation, you can enable this feature when
   needed with the command "CONFIG SET activedefrag yes".
```

The configuration parameters are able to fine tune the behavior of the defragmentation process. If you are not sure about what they mean it is a good idea to leave the defaults untouched.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`active-defrag-cycle-max`](#active-defrag-cycle-max) | ➖ No effect | `25` | yes |
| [`active-defrag-cycle-min`](#active-defrag-cycle-min) | ➖ No effect | `1` | yes |
| [`active-defrag-ignore-bytes`](#active-defrag-ignore-bytes) | ➖ No effect | `104857600` | yes |
| [`active-defrag-max-scan-fields`](#active-defrag-max-scan-fields) | ➖ No effect | `1000` | yes |
| [`active-defrag-threshold-lower`](#active-defrag-threshold-lower) | ➖ No effect | `10` | yes |
| [`active-defrag-threshold-upper`](#active-defrag-threshold-upper) | ➖ No effect | `100` | yes |
| [`activedefrag`](#activedefrag) | ❌ Does not work | `no` | yes |
| [`aof-rewrite-cpulist`](#aof-rewrite-cpulist) | ➖ No effect | `""` | restart |
| [`bgsave-cpulist`](#bgsave-cpulist) | ➖ No effect | `""` | restart |
| [`bio-cpulist`](#bio-cpulist) | ➖ No effect | `""` | restart |
| [`ignore-warnings`](#ignore-warnings) | ✅ Works | `""` | yes |
| [`jemalloc-bg-thread`](#jemalloc-bg-thread) | ➖ No effect | `yes` | yes |
| [`key-memory-histograms`](#key-memory-histograms) | ✅ Works | `no` | yes |
| [`server-cpulist`](#server-cpulist) | ➖ No effect | `""` | restart |

## active-defrag-cycle-max

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 1 to 99 |
| Default | `25` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `26` | ✅ | ✅ |
| CONFIG SET `26` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Maximal effort for defrag in CPU percentage, to be used when the upper threshold is reached

```
active-defrag-cycle-max 25
```

</details>

## active-defrag-cycle-min

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 1 to 99 |
| Default | `1` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `2` | ✅ | ✅ |
| CONFIG SET `2` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Minimal effort for defrag in CPU percentage, to be used when the lower threshold is reached

```
active-defrag-cycle-min 1
```

</details>

## active-defrag-ignore-bytes

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 1 to 2^63-1, accepts units like 1gb |
| Default | `104857600` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `104857601` | ✅ | ✅ |
| CONFIG SET `104857601` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Minimum amount of fragmentation waste to start active defrag

```
active-defrag-ignore-bytes 100mb
```

</details>

## active-defrag-max-scan-fields

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 1 to 2^63-1 |
| Default | `1000` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1001` | ✅ | ✅ |
| CONFIG SET `1001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Maximum number of set/hash/zset/list fields that will be processed from the main dictionary scan

```
active-defrag-max-scan-fields 1000
```

</details>

## active-defrag-threshold-lower

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 0 to 1000 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Minimum percentage of fragmentation to start active defrag. This value should be less than active-defrag-threshold-upper. Otherwise, active defrag will use the maximum CPU effort once this threshold is reached.

```
active-defrag-threshold-lower 10
```

</details>

## active-defrag-threshold-upper

**Windows: ➖ No effect**

Accepted, but active defragmentation can't be turned on in this build (see `activedefrag`).

| | |
|---|---|
| Type | integer, 0 to 1000 |
| Default | `100` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Maximum percentage of fragmentation at which we use maximum effort

```
active-defrag-threshold-upper 100
```

</details>

## activedefrag

**Windows: ❌ Does not work**

Active defragmentation needs Redis' bundled jemalloc, which this build doesn't use, so `activedefrag yes` is rejected.

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ❌ &gt;&gt;&gt; 'activedefrag yes' / Active defragmentation cannot be enabled: it requires a Redis server compiled with a modified Jemalloc like the one shipped by default with the Redis source distribution | ✅ |
| CONFIG SET `yes` | ❌ ERR CONFIG SET failed (possibly related to argument 'activedefrag') - Active defragmentation cannot be enabled: it requires a Redis server compiled with a modified Jemalloc like the one shipped by default with the Redis source distribution | ✅ |

<details><summary>Description from redis.conf</summary>

Active defragmentation is disabled by default

```
activedefrag no
```

</details>

## aof-rewrite-cpulist

**Windows: ➖ No effect**

CPU pinning is only compiled in on Linux and the BSDs (`USE_SETCPUAFFINITY` in `src/config.h`); elsewhere Redis ignores these values. Use Windows processor affinity tools instead.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Alias | `aof_rewrite_cpulist` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `0` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible to pin different threads and processes of Redis to specific CPUs in your system, in order to maximize the performances of the server. This is useful both in order to pin different Redis threads in different CPUs, but also in order to make sure that multiple Redis instances running in the same host will be pinned to different CPUs.

Normally you can do this using the "taskset" command, however it is also possible to this via Redis configuration directly, both in Linux and FreeBSD.

You can pin the server/IO threads, bio threads, aof rewrite child process, and the bgsave child process. The syntax to specify the cpu list is the same as the taskset command:

Set redis server/io threads to cpu affinity 0,2,4,6:

```
server-cpulist 0-7:2
```

Set bio threads to cpu affinity 1,3:

```
bio-cpulist 1,3
```

Set aof rewrite child process to cpu affinity 8,9,10,11:

```
aof-rewrite-cpulist 8-11
```

Set bgsave child process to cpu affinity 1,10,11

```
bgsave-cpulist 1,10-11
```

</details>

## bgsave-cpulist

**Windows: ➖ No effect**

CPU pinning is only compiled in on Linux and the BSDs (`USE_SETCPUAFFINITY` in `src/config.h`); elsewhere Redis ignores these values. Use Windows processor affinity tools instead.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Alias | `bgsave_cpulist` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `0` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible to pin different threads and processes of Redis to specific CPUs in your system, in order to maximize the performances of the server. This is useful both in order to pin different Redis threads in different CPUs, but also in order to make sure that multiple Redis instances running in the same host will be pinned to different CPUs.

Normally you can do this using the "taskset" command, however it is also possible to this via Redis configuration directly, both in Linux and FreeBSD.

You can pin the server/IO threads, bio threads, aof rewrite child process, and the bgsave child process. The syntax to specify the cpu list is the same as the taskset command:

Set redis server/io threads to cpu affinity 0,2,4,6:

```
server-cpulist 0-7:2
```

Set bio threads to cpu affinity 1,3:

```
bio-cpulist 1,3
```

Set aof rewrite child process to cpu affinity 8,9,10,11:

```
aof-rewrite-cpulist 8-11
```

Set bgsave child process to cpu affinity 1,10,11

```
bgsave-cpulist 1,10-11
```

</details>

## bio-cpulist

**Windows: ➖ No effect**

CPU pinning is only compiled in on Linux and the BSDs (`USE_SETCPUAFFINITY` in `src/config.h`); elsewhere Redis ignores these values. Use Windows processor affinity tools instead.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Alias | `bio_cpulist` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `0` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible to pin different threads and processes of Redis to specific CPUs in your system, in order to maximize the performances of the server. This is useful both in order to pin different Redis threads in different CPUs, but also in order to make sure that multiple Redis instances running in the same host will be pinned to different CPUs.

Normally you can do this using the "taskset" command, however it is also possible to this via Redis configuration directly, both in Linux and FreeBSD.

You can pin the server/IO threads, bio threads, aof rewrite child process, and the bgsave child process. The syntax to specify the cpu list is the same as the taskset command:

Set redis server/io threads to cpu affinity 0,2,4,6:

```
server-cpulist 0-7:2
```

Set bio threads to cpu affinity 1,3:

```
bio-cpulist 1,3
```

Set aof rewrite child process to cpu affinity 8,9,10,11:

```
aof-rewrite-cpulist 8-11
```

Set bgsave child process to cpu affinity 1,10,11

```
bgsave-cpulist 1,10-11
```

</details>

## ignore-warnings

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `ARM64-COW-BUG` | ✅ | ✅ |
| CONFIG SET `ARM64-COW-BUG` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In some cases redis will emit warnings and even refuse to start if it detects that the system is in bad state, it is possible to suppress these warnings by setting the following config which takes a space delimited list of warnings to suppress

```
ignore-warnings ARM64-COW-BUG
```

</details>

## jemalloc-bg-thread

**Windows: ➖ No effect**

This build uses the C library's allocator, not jemalloc (see "Memory allocator" in Behaviour checks), so there is no jemalloc background thread.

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

Jemalloc background thread for purging will be enabled by default

```
jemalloc-bg-thread yes    # active in redis.conf
```

</details>

## key-memory-histograms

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
| CONFIG SET `yes` | ❌ ERR CONFIG SET failed (possibly related to argument 'key-memory-histograms') - memory tracking cannot be enabled at runtime | ❌ ERR CONFIG SET failed (possibly related to argument 'key-memory-histograms') - memory tracking cannot be enabled at runtime |

<details><summary>Description from redis.conf</summary>

When enabled, 'key-memory-histograms' adds per-type memory allocation histograms (distrib\_\*\_sizes fields in bytes) to INFO keysizes output, complementing the existing size/item histograms with actual memory usage data.

This setting must be enabled at startup; later config changes have no effect. It is also implicitly enabled when 'cluster-slot-stats-enabled' is set.

```
key-memory-histograms no
```

</details>

## server-cpulist

**Windows: ➖ No effect**

CPU pinning is only compiled in on Linux and the BSDs (`USE_SETCPUAFFINITY` in `src/config.h`); elsewhere Redis ignores these values. Use Windows processor affinity tools instead.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Alias | `server_cpulist` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `0` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible to pin different threads and processes of Redis to specific CPUs in your system, in order to maximize the performances of the server. This is useful both in order to pin different Redis threads in different CPUs, but also in order to make sure that multiple Redis instances running in the same host will be pinned to different CPUs.

Normally you can do this using the "taskset" command, however it is also possible to this via Redis configuration directly, both in Linux and FreeBSD.

You can pin the server/IO threads, bio threads, aof rewrite child process, and the bgsave child process. The syntax to specify the cpu list is the same as the taskset command:

Set redis server/io threads to cpu affinity 0,2,4,6:

```
server-cpulist 0-7:2
```

Set bio threads to cpu affinity 1,3:

```
bio-cpulist 1,3
```

Set aof rewrite child process to cpu affinity 8,9,10,11:

```
aof-rewrite-cpulist 8-11
```

Set bgsave child process to cpu affinity 1,10,11

```
bgsave-cpulist 1,10-11
```

</details>
