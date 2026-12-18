# Memory management

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`active-expire-effort`](#active-expire-effort) | ✅ Works | `1` | yes |
| [`maxmemory`](#maxmemory) | ✅ Works | `0` | yes |
| [`maxmemory-eviction-tenacity`](#maxmemory-eviction-tenacity) | ✅ Works | `10` | yes |
| [`maxmemory-policy`](#maxmemory-policy) | ✅ Works | `noeviction` | yes |
| [`maxmemory-samples`](#maxmemory-samples) | ✅ Works | `5` | yes |
| [`replica-ignore-maxmemory`](#replica-ignore-maxmemory) | ✅ Works | `yes` | yes |

## active-expire-effort

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 10 |
| Default | `1` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `2` | ✅ | ✅ |
| CONFIG SET `2` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis reclaims expired keys in two ways: upon access when those keys are found to be expired, and also in background, in what is called the "active expire key". The key space is slowly and interactively scanned looking for expired keys to reclaim, so that it is possible to free memory of keys that are expired and will never be accessed again in a short time.

The default effort of the expire cycle will try to avoid having more than ten percent of expired keys still in memory, and will try to avoid consuming more than 25% of total memory and to add latency to the system. However it is possible to increase the expire "effort" that is normally set to "1", to a greater value, up to the value "10". At its maximum value the system will use more CPU, longer cycles (and technically may introduce more latency), and will tolerate less already expired keys still present in the system. It's a tradeoff between memory, CPU and latency.

```
active-expire-effort 1
```

</details>

## maxmemory

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^64-1, accepts units like 1gb |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `104857600` | ✅ | ✅ |
| CONFIG SET `104857600` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Set a memory usage limit to the specified amount of bytes. When the memory limit is reached Redis will try to remove keys according to the eviction policy selected (see maxmemory-policy).

If Redis can't remove keys according to the policy, or if the policy is set to 'noeviction', Redis will start to reply with errors to commands that would use more memory, like SET, LPUSH, and so on, and will continue to reply to read-only commands like GET.

This option is usually useful when using Redis as an LRU or LFU cache, or to set a hard memory limit for an instance (using the 'noeviction' policy).

WARNING: If you have replicas attached to an instance with maxmemory on, the size of the output buffers needed to feed the replicas are subtracted from the used memory count, so that network problems / resyncs will not trigger a loop where keys are evicted, and in turn the output buffer of replicas is full with DELs of keys evicted triggering the deletion of more keys, and so forth until the database is completely emptied.

In short... if you have replicas attached it is suggested that you set a lower limit for maxmemory so that there is some free RAM on the system for replica output buffers (but this is not needed if the policy is 'noeviction').

```
maxmemory <bytes>
```

</details>

## maxmemory-eviction-tenacity

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 100 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Eviction processing is designed to function well with the default setting. If there is an unusually large amount of write traffic, this value may need to be increased.  Decreasing this value may reduce latency at the risk of eviction processing effectiveness

```
  0 = minimum latency, 10 = default, 100 = process without regard to latency

maxmemory-eviction-tenacity 10
```

</details>

## maxmemory-policy

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `volatile-lru`, `volatile-lfu`, `volatile-random`, `volatile-ttl`, `volatile-lrm`, `allkeys-lru`, `allkeys-lfu`, `allkeys-random`, `allkeys-lrm`, `noeviction` |
| Default | `noeviction` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `volatile-lru` | ✅ | ✅ |
| CONFIG SET `volatile-lru` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

MAXMEMORY POLICY: how Redis will select what to remove when maxmemory is reached. You can select one from the following behaviors:

volatile-lru -&gt; Evict using approximated LRU, only keys with an expire set. allkeys-lru -&gt; Evict any key using approximated LRU. volatile-lfu -&gt; Evict using approximated LFU, only keys with an expire set. allkeys-lfu -&gt; Evict any key using approximated LFU. volatile-lrm -&gt; Evict using approximated LRM, only keys with an expire set. allkeys-lrm -&gt; Evict any key using approximated LRM. volatile-random -&gt; Remove a random key having an expire set. allkeys-random -&gt; Remove a random key, any key. volatile-ttl -&gt; Remove the key with the nearest expire time (minor TTL) noeviction -&gt; Don't evict anything, just return an error on write operations.

LRU means Least Recently Used LFU means Least Frequently Used LRM means Least Recently Modified (only write operations update the timestamp)

LRU, LFU, LRM and volatile-ttl are implemented using approximated randomized algorithms.

LRU vs LRM: Both use similar eviction logic based on access time, but:  
- LRU updates the timestamp on both read (GET) and write (SET) operations  
- LRM only updates the timestamp on write (SET, INCR, etc.) operations  
This makes LRM useful when you want to evict keys that haven't been updated  
recently, regardless of how often they are read.

Note: with any of the above policies, when there are no suitable keys for eviction, Redis will return an error on write operations that require more memory. These are usually commands that create new keys, add data or modify existing keys. A few examples are: SET, INCR, HSET, LPUSH, SUNIONSTORE, SORT (due to the STORE argument), and EXEC (if the transaction includes any command that requires memory).

The default is:

```
maxmemory-policy noeviction
```

</details>

## maxmemory-samples

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 64 |
| Default | `5` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `6` | ✅ | ✅ |
| CONFIG SET `6` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

LRU, LFU and minimal TTL algorithms are not precise algorithms but approximated algorithms (in order to save memory), so you can tune it for speed or accuracy. By default Redis will check five keys and pick the one that was used least recently, you can change the sample size using the following configuration directive.

The default of 5 produces good enough results. 10 Approximates very closely true LRU but costs more CPU. 3 is faster but not very accurate. The maximum value that can be set is 64.

```
maxmemory-samples 5
```

</details>

## replica-ignore-maxmemory

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Alias | `slave-ignore-maxmemory` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Starting from Redis 5, by default a replica will ignore its maxmemory setting (unless it is promoted to master after a failover or manually). It means that the eviction of keys will be just handled by the master, sending the DEL commands to the replica as keys evict in the master side.

This behavior ensures that masters and replicas stay consistent, and is usually what you want, however if your replica is writable, or you want the replica to have a different memory setting, and you are sure all the writes performed to the replica are idempotent, then you may change this default (but be sure to understand what you are doing).

Note that since the replica by default does not evict, it may end using more memory than the one set via maxmemory (there are certain buffers that may be larger on the replica, or data structures may sometimes take more memory and so forth). So make sure you monitor your replicas and make sure they have enough memory to never hit a real out-of-memory condition before the master hits the configured maxmemory setting.

```
replica-ignore-maxmemory yes
```

</details>
