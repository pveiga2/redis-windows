# Advanced config

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`activerehashing`](#activerehashing) | ✅ Works | `yes` | yes |
| [`aof-rewrite-incremental-fsync`](#aof-rewrite-incremental-fsync) | ✅ Works | `yes` | yes |
| [`array-slice-size`](#array-slice-size) | ✅ Works | `4096` | yes |
| [`array-sparse-kmax`](#array-sparse-kmax) | ✅ Works | `10` | yes |
| [`array-sparse-kmin`](#array-sparse-kmin) | ✅ Works | `5` | yes |
| [`bitmap-default-roaring`](#bitmap-default-roaring) | ✅ Works | `no` | yes |
| [`client-output-buffer-limit`](#client-output-buffer-limit) | ✅ Works | `normal 0 0 0 slave 268435456 67108864 60 pubsub 33554432 8388608 60` | yes |
| [`client-query-buffer-limit`](#client-query-buffer-limit) | ✅ Works | `1073741824` | yes |
| [`dynamic-hz`](#dynamic-hz) | ✅ Works | `yes` | yes |
| [`hash-max-listpack-entries`](#hash-max-listpack-entries) | ✅ Works | `512` | yes |
| [`hash-max-listpack-value`](#hash-max-listpack-value) | ✅ Works | `64` | yes |
| [`hash-max-template-entries`](#hash-max-template-entries) | ✅ Works | `0` | yes |
| [`hash-min-template-entries`](#hash-min-template-entries) | ✅ Works | `0` | yes |
| [`hash-rdb-load-max-template-entries`](#hash-rdb-load-max-template-entries) | ✅ Works | `0` | yes |
| [`hash-rdb-load-min-template-entries`](#hash-rdb-load-min-template-entries) | ✅ Works | `0` | yes |
| [`hash-rdb-load-template-disassembly-threshold`](#hash-rdb-load-template-disassembly-threshold) | ✅ Works | `0` | yes |
| [`hll-sparse-max-bytes`](#hll-sparse-max-bytes) | ✅ Works | `3000` | yes |
| [`hz`](#hz) | ✅ Works | `10` | yes |
| [`lfu-decay-time`](#lfu-decay-time) | ✅ Works | `1` | yes |
| [`lfu-log-factor`](#lfu-log-factor) | ✅ Works | `10` | yes |
| [`list-compress-depth`](#list-compress-depth) | ✅ Works | `0` | yes |
| [`list-max-listpack-size`](#list-max-listpack-size) | ✅ Works | `-2` | yes |
| [`lookahead`](#lookahead) | ✅ Works | `16` | yes |
| [`max-new-connections-per-cycle`](#max-new-connections-per-cycle) | ✅ Works | `10` | yes |
| [`max-new-tls-connections-per-cycle`](#max-new-tls-connections-per-cycle) | ✅ Works | `1` | yes |
| [`maxmemory-clients`](#maxmemory-clients) | ✅ Works | `0` | yes |
| [`proto-max-bulk-len`](#proto-max-bulk-len) | ✅ Works | `536870912` | yes |
| [`rdb-save-incremental-fsync`](#rdb-save-incremental-fsync) | ✅ Works | `yes` | yes |
| [`set-max-intset-entries`](#set-max-intset-entries) | ✅ Works | `512` | yes |
| [`set-max-listpack-entries`](#set-max-listpack-entries) | ✅ Works | `128` | yes |
| [`set-max-listpack-value`](#set-max-listpack-value) | ✅ Works | `64` | yes |
| [`stream-idmp-duration`](#stream-idmp-duration) | ✅ Works | `100` | yes |
| [`stream-idmp-maxsize`](#stream-idmp-maxsize) | ✅ Works | `100` | yes |
| [`stream-node-max-bytes`](#stream-node-max-bytes) | ✅ Works | `4096` | yes |
| [`stream-node-max-entries`](#stream-node-max-entries) | ✅ Works | `100` | yes |
| [`stream-stats`](#stream-stats) | ✅ Works | `no` | yes |
| [`zset-max-listpack-entries`](#zset-max-listpack-entries) | ✅ Works | `128` | yes |
| [`zset-max-listpack-value`](#zset-max-listpack-value) | ✅ Works | `64` | yes |

## activerehashing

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

Active rehashing uses 1 millisecond every 100 milliseconds of CPU time in order to help rehashing the main Redis hash table (the one mapping top-level keys to values). The hash table implementation Redis uses (see dict.c) performs a lazy rehashing: the more operation you run into a hash table that is rehashing, the more rehashing "steps" are performed, so if the server is idle the rehashing is never complete and some more memory is used by the hash table.

The default is to use this millisecond 10 times every second in order to actively rehash the main dictionaries, freeing memory when possible.

If unsure: use "activerehashing no" if you have hard latency requirements and it is not a good thing in your environment that Redis can reply from time to time to queries with 2 milliseconds delay.

use "activerehashing yes" if you don't have such hard requirements but want to free memory asap when possible.

```
activerehashing yes    # active in redis.conf
```

</details>

## aof-rewrite-incremental-fsync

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

When a child rewrites the AOF file, if the following option is enabled the file will be fsync-ed every 4 MB of data generated. This is useful in order to commit the file to the disk more incrementally and avoid big latency spikes.

```
aof-rewrite-incremental-fsync yes    # active in redis.conf
```

</details>

## array-slice-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 256 to 65 536 |
| Default | `4096` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `4096` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `8192` | ✅ | ✅ |
| CONFIG SET `8192` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Arrays use a sliced directory structure for O(1) access. The slice size controls the granularity of memory allocation - each slice covers a range of indices. Must be a power of two between 256 and 65536.

Smaller slices (1024-2048): Better for sparse data with large gaps between indices, or many small arrays. Uses less memory per slice but more directory entries.

Larger slices (8192-16384): Better for dense/contiguous data. Fewer directory entries but may waste memory if data is sparse within slices.

Default 4096 works well for mixed workloads. If you change this setting via CONFIG SET, existing arrays retain their original slice size.

IMPORTANT CONSIDERATION: Redis arrays, for slices with very few elements, are able to use a sparse representation, where the slice is not really materialized into an actual contiguous allocation. See the next configuration parameters for more information.

```
array-slice-size 4096    # active in redis.conf
```

</details>

## array-sparse-kmax

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 256 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `10` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Arrays start with sparse slices (sorted key-value pairs) for memory efficiency when elements are scattered. When a sparse slice exceeds array-sparse-kmax entries, it promotes to a dense slice (direct array). When a dense slice's element count drops below array-sparse-kmin and demotion would save memory, it demotes back to sparse. Set kmax to 0 to disable sparse encoding entirely. Set kmin to 0 if you never want dense slices to be demoted to sparse (useful when in your work load arrays reach an almost empty state to be filled again and so forth).

```
array-sparse-kmax 10    # active in redis.conf
array-sparse-kmin 5    # active in redis.conf
```

</details>

## array-sparse-kmin

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 256 |
| Default | `5` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `5` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `6` | ✅ | ✅ |
| CONFIG SET `6` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Arrays start with sparse slices (sorted key-value pairs) for memory efficiency when elements are scattered. When a sparse slice exceeds array-sparse-kmax entries, it promotes to a dense slice (direct array). When a dense slice's element count drops below array-sparse-kmin and demotion would save memory, it demotes back to sparse. Set kmax to 0 to disable sparse encoding entirely. Set kmin to 0 if you never want dense slices to be demoted to sparse (useful when in your work load arrays reach an almost empty state to be filled again and so forth).

```
array-sparse-kmax 10    # active in redis.conf
array-sparse-kmin 5    # active in redis.conf
```

</details>

## bitmap-default-roaring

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

Roaring bitmaps are a distinct, compressed bitmap type backed by 64-bit-capable Roaring internals. Their client-visible logical length is controlled by proto-max-bulk-len. TYPE reports Roaring bitmaps as "bitmap" and generic string commands return WRONGTYPE for them; all bitmap commands (SETBIT, GETBIT, BITCOUNT, BITPOS, BITOP, BITFIELD, BITFIELD\_RO) work on both representations.

Offset semantics across the two representations:

\* Bit offsets follow the historical string bitmap rule for both

```
  representations: commands reject offsets at or beyond proto-max-bulk-len
  times eight (except when applying the replication stream or AOF), and
  bits within that limit but past the end of the value read as 0.
* BITOP NOT with a Roaring bitmap source may materialize at most 65,536
  missing 8 KiB chunks, or the number of chunks spanned by the longest value
  SETBIT or BITFIELD can create under proto-max-bulk-len when that is larger
  (except when applying the replication stream or AOF). This bounds
  sparse-value allocation amplification while allowing dense values above
  512 MiB. Plain string sources are exempt because their memory is already
  proportional to their logical length. Other BITOP operations retain sparse
  high-offset support.
```

This flag controls whether bitmap write commands default to Roaring bitmaps:

\* no (the default): bitmap writes keep creating plain strings. Roaring

```
  bitmaps enter the keyspace when BITOP runs with at least one Roaring bitmap
  source (the destination then stays Roaring), via RESTORE or replication,
  or by loading an RDB or AOF that already contains them.
* yes: bitmap write commands create new keys as Roaring bitmaps, and a write
  against an existing string value converts it to a Roaring bitmap first.
  Created BITOP destinations are Roaring as well, except for the writes
  described below that keep plain strings.
```

The flag has no effect while the server is a replica, including for local writes on a writable replica (replica-read-only no), so that only the master decides the representation of the keys it replicates.

A conversion is an observable in-place type change, not an overwrite. On the server executing the bitmap write, the Roaring bitmap is installed first, then the conversion emits "type\_changed" under the 'c' notification class followed, when the write changes the value, by the triggering command's normal event under the 'b' bitmap class. It does not emit "overwritten". The transition callback therefore observes the bitmap value; RedisModule\_KeyType() reports string before conversion and bitmap after it. Conversion does not fire module key-overwrite/key-unlink or key-metadata unlink callbacks, and preserves the key's expiration and module metadata.

Replicas and the AOF never re-derive the representation decision from their own configuration: the decision travels in the replication stream as one of two internal commands. SETBIT and BITFIELD convert before they write, so a write that creates a Roaring bitmap or converts an existing string to one replays as the internal BITCONVERT command followed by the original command, grouped in a MULTI/EXEC transaction. BITOP computes its result before storing it, so a BITOP whose destination is Roaring only because of this configuration replays as the internal BITROAROP command, which takes the same arguments and stores the result directly as a Roaring bitmap, with the same notifications and no transient string value. Commands operating on values that are already Roaring bitmaps propagate verbatim.

Automatic Roaring creation/conversion is disabled for writes whose propagation excludes either AOF or replicas.

During replay BITCONVERT performs the same in-place conversion described above -- same notifications and module callbacks, expiration and module metadata preserved -- and creates a missing key as an empty Roaring bitmap with the usual "new" event. Replicas and AOF replay targets must be new enough to execute the internal BITCONVERT and BITROAROP commands and to load Roaring bitmap RDB and DUMP/RESTORE payloads before Roaring bitmap creation or conversion is enabled on a master.

```
bitmap-default-roaring no
```

</details>

## client-output-buffer-limit

**Windows: ✅ Works**

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `normal 0 0 0 slave 268435456 67108864 60 pubsub 33554432 8388608 60` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |
| Upstream redis.conf sets | `normal 0 0 0`, `replica 256mb 64mb 60`, `pubsub 32mb 8mb 60` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `pubsub 16mb 4mb 30` | ✅ reads back `normal 0 0 0 slave 268435456 67108864 60 pubsub 16777216 4194304 30` | ✅ reads back `normal 0 0 0 slave 268435456 67108864 60 pubsub 16777216 4194304 30` |
| CONFIG SET `pubsub 16mb 4mb 30` | ✅ reads back `normal 0 0 0 slave 268435456 67108864 60 pubsub 16777216 4194304 30` | ✅ reads back `normal 0 0 0 slave 268435456 67108864 60 pubsub 16777216 4194304 30` |

<details><summary>Description from redis.conf</summary>

The client output buffer limits can be used to force disconnection of clients that are not reading data from the server fast enough for some reason (a common reason is that a Pub/Sub client can't consume messages as fast as the publisher can produce them).

The limit can be set differently for the three different classes of clients:

normal -&gt; normal clients including MONITOR clients replica -&gt; replica clients pubsub -&gt; clients subscribed to at least one pubsub channel or pattern

The syntax of every client-output-buffer-limit directive is the following:

```
client-output-buffer-limit <class> <hard limit> <soft limit> <soft seconds>
```

A client is immediately disconnected once the hard limit is reached, or if the soft limit is reached and remains reached for the specified number of seconds (continuously). So for instance if the hard limit is 32 megabytes and the soft limit is 16 megabytes / 10 seconds, the client will get disconnected immediately if the size of the output buffers reach 32 megabytes, but will also get disconnected if the client reaches 16 megabytes and continuously overcomes the limit for 10 seconds.

By default normal clients are not limited because they don't receive data without asking (in a push way), but just after a request, so only asynchronous clients may create a scenario where data is requested faster than it can read.

Instead there is a default limit for pubsub and replica clients, since subscribers and replicas receive data in a push fashion.

Note that neither the soft nor the hard output buffer limit for replica clients should be set below repl-backlog-size. Otherwise, the replica may be disconnected even after a successful partial sync. Any non-zero limit below repl-backlog-size is treated as repl-backlog-size. This has no additional memory cost, since replica clients share the backlog buffers.

Both the hard or the soft limit can be disabled by setting them to zero.

```
client-output-buffer-limit normal 0 0 0    # active in redis.conf
client-output-buffer-limit replica 256mb 64mb 60    # active in redis.conf
client-output-buffer-limit pubsub 32mb 8mb 60    # active in redis.conf
```

</details>

## client-query-buffer-limit

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 048 576 to 2^63-1, accepts units like 1gb |
| Default | `1073741824` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1073741825` | ✅ | ✅ |
| CONFIG SET `1073741825` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Client query buffers accumulate new commands. They are limited to a fixed amount by default in order to avoid that a protocol desynchronization (for instance due to a bug in the client) will lead to unbound memory usage in the query buffer. However you can configure it here if you have very special needs, such as a command with huge argument, or huge multi/exec requests or alike.

```
client-query-buffer-limit 1gb
```

</details>

## dynamic-hz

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

Normally it is useful to have an HZ value which is proportional to the number of clients connected. This is useful in order, for instance, to avoid too many clients are processed for each background task invocation in order to avoid latency spikes.

Since the default HZ value by default is conservatively set to 10, Redis offers, and enables by default, the ability to use an adaptive HZ value which will temporarily raise when there are many connected clients.

When dynamic HZ is enabled, the actual configured HZ will be used as a baseline, but multiples of the configured HZ value will be actually used as needed once more clients are connected. In this way an idle instance will use very little CPU time while a busy instance will be more responsive.

```
dynamic-hz yes    # active in redis.conf
```

</details>

## hash-max-listpack-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `512` |
| Alias | `hash-max-ziplist-entries` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `512` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `513` | ✅ | ✅ |
| CONFIG SET `513` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Hashes are encoded using a memory efficient data structure when they have a small number of entries, and the biggest entry does not exceed a given threshold. These thresholds can be configured using the following directives.

```
hash-max-listpack-entries 512    # active in redis.conf
hash-max-listpack-value 64    # active in redis.conf
```

</details>

## hash-max-listpack-value

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `64` |
| Alias | `hash-max-ziplist-value` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `64` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `65` | ✅ | ✅ |
| CONFIG SET `65` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Hashes are encoded using a memory efficient data structure when they have a small number of entries, and the biggest entry does not exceed a given threshold. These thresholds can be configured using the following directives.

```
hash-max-listpack-entries 512    # active in redis.conf
hash-max-listpack-value 64    # active in redis.conf
```

</details>

## hash-max-template-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Upper bound for automatic template conversion. A hash with more fields than this is not converted to the template encoding, even if it meets hash-min-template-entries. This is useful to keep very wide hashes out of the shared template registry. The default 0 disables the upper bound. Like the minimum, this is applied lazily on the next write and never converts existing templates back.

```
hash-max-template-entries 0    # active in redis.conf
```

</details>

## hash-min-template-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Hashes that share the same set of field names can store those names once in a shared template instead of repeating them in every key, saving memory when many hashes use the same field set. A hash with at least this many fields is automatically converted to the template encoding on write. Hashes that use field expiration (e.g. HEXPIRE) are never converted, since templates target stable field sets. The default 0 disables automatic conversion.

Conversion is one-way: once a hash uses the template encoding it keeps it for the life of the key, even if fields are later removed (e.g. via HDEL) and the count drops back below the threshold. Changing this directive at runtime is applied lazily: it only affects a key on its next write (e.g. HSET); existing templates are never converted back.

Template encoding pays off when many keys share a field set that stays mostly stable. Adding or removing a field name moves the key to a different template, so a workload that frequently changes field names pays a template lookup or creation on every such write instead of saving memory.

```
hash-min-template-entries 0    # active in redis.conf
```

</details>

## hash-rdb-load-max-template-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The two directives above convert hashes on the write path (HSET and friends). The two below convert hashes while an RDB is being loaded. They only do something when the RDB has no templates in it; if the RDB already contains templates, it is loaded as is and these are ignored. So this is a one-time conversion that lets an old RDB (saved before templates existed) gain the memory savings on load. This is mainly because of the hash-rdb-load-template-disassembly-threshold configuration described below, which allows Redis to disassemble inefficient templates. Limiting the conversion to the initial upgrade avoids repeatedly assembling and disassembling templates on every restart.

While such an RDB loads, a plain hash is converted to a template when its field count is at least the minimum (and at most the maximum, if the maximum is non-zero). Hashes that use field expiration (e.g. HEXPIRE) are never converted. The default 0 disables this (and the maximum bound); a hash that would have qualified is left plain and may instead be converted later, on its next write, per hash-min-template-entries above.

```
hash-rdb-load-min-template-entries 0    # active in redis.conf
hash-rdb-load-max-template-entries 0    # active in redis.conf
```

</details>

## hash-rdb-load-min-template-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The two directives above convert hashes on the write path (HSET and friends). The two below convert hashes while an RDB is being loaded. They only do something when the RDB has no templates in it; if the RDB already contains templates, it is loaded as is and these are ignored. So this is a one-time conversion that lets an old RDB (saved before templates existed) gain the memory savings on load. This is mainly because of the hash-rdb-load-template-disassembly-threshold configuration described below, which allows Redis to disassemble inefficient templates. Limiting the conversion to the initial upgrade avoids repeatedly assembling and disassembling templates on every restart.

While such an RDB loads, a plain hash is converted to a template when its field count is at least the minimum (and at most the maximum, if the maximum is non-zero). Hashes that use field expiration (e.g. HEXPIRE) are never converted. The default 0 disables this (and the maximum bound); a hash that would have qualified is left plain and may instead be converted later, on its next write, per hash-min-template-entries above.

```
hash-rdb-load-min-template-entries 0    # active in redis.conf
hash-rdb-load-max-template-entries 0    # active in redis.conf
```

</details>

## hash-rdb-load-template-disassembly-threshold

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

A template shared by only a few keys costs more memory than it saves. After the load-time conversion above, this is the minimum number of keys a template must have to be kept: at the end of the load, any template used by fewer keys than this is broken back into plain hashes.

Safety valve: while loading, Redis tracks how many templates have fewer keys than this threshold. Once at least 1000 templates have been created, if more than half of them are still below the threshold, Redis assumes that an RDB with many distinct field sets, each used by only a few keys, is a poor fit for templates and stops creating new templates partway through the load. From that point, only hashes whose field set matches a template already created during this load are template-encoded; the rest stay plain. If that happens, keys will be partially converted to templates.

Like the two above, this applies only when loading an RDB that has no templates. The default 0 disables it, keeping every template the load created.

```
hash-rdb-load-template-disassembly-threshold 0    # active in redis.conf
```

</details>

## hll-sparse-max-bytes

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `3000` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `3000` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `3001` | ✅ | ✅ |
| CONFIG SET `3001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

HyperLogLog sparse representation bytes limit. The limit includes the 16 bytes header. When a HyperLogLog using the sparse representation crosses this limit, it is converted into the dense representation.

A value greater than 16000 is totally useless, since at that point the dense representation is more memory efficient.

The suggested value is ~ 3000 in order to have the benefits of the space efficient encoding without slowing down too much PFADD, which is O(N) with the sparse encoding. The value can be raised to ~ 10000 when CPU is not a concern, but space is, and the data set is composed of many HyperLogLogs with cardinality in the 0 - 15000 range.

```
hll-sparse-max-bytes 3000    # active in redis.conf
```

</details>

## hz

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `10` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis calls an internal function to perform many background tasks, like closing connections of clients in timeout, purging expired keys that are never requested, and so forth.

Not all tasks are performed with the same frequency, but Redis checks for tasks to perform according to the specified "hz" value.

By default "hz" is set to 10. Raising the value will use more CPU when Redis is idle, but at the same time will make Redis more responsive when there are many keys expiring at the same time, and timeouts may be handled with more precision.

The range is between 1 and 500, however a value over 100 is usually not a good idea. Most users should use the default of 10 and raise this up to 100 only in environments where very low latency is required.

```
hz 10    # active in redis.conf
```

</details>

## lfu-decay-time

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `1` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `2` | ✅ | ✅ |
| CONFIG SET `2` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis LFU eviction (see maxmemory setting) can be tuned. However it is a good idea to start with the default settings and only change them after investigating how to improve the performances and how the keys LFU change over time, which is possible to inspect via the OBJECT FREQ command.

There are two tunable parameters in the Redis LFU implementation: the counter logarithm factor and the counter decay time. It is important to understand what the two parameters mean before changing them.

The LFU counter is just 8 bits per key, it's maximum value is 255, so Redis uses a probabilistic increment with logarithmic behavior. Given the value of the old counter, when a key is accessed, the counter is incremented in this way:

1. A random number R between 0 and 1 is extracted.  
2. A probability P is calculated as 1/(old\_value\*lfu\_log\_factor+1).  
3. The counter is incremented only if R &lt; P.

The default lfu-log-factor is 10. This is a table of how the frequency counter changes with a different number of accesses with different logarithmic factors:

+--------+------------+------------+------------+------------+------------+ \| factor \| 100 hits   \| 1000 hits  \| 100K hits  \| 1M hits    \| 10M hits   \| +--------+------------+------------+------------+------------+------------+ \| 0      \| 104        \| 255        \| 255        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 1      \| 18         \| 49         \| 255        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 10     \| 10         \| 18         \| 142        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 100    \| 8          \| 11         \| 49         \| 143        \| 255        \| +--------+------------+------------+------------+------------+------------+

NOTE: The above table was obtained by running the following commands:

```
  redis-benchmark -n 1000000 incr foo
  redis-cli object freq foo
```

NOTE 2: The counter initial value is 5 in order to give new objects a chance to accumulate hits.

The counter decay time is the time, in minutes, that must elapse in order for the key counter to be decremented.

The default value for the lfu-decay-time is 1. A special value of 0 means we will never decay the counter.

```
lfu-log-factor 10
lfu-decay-time 1
```

</details>

## lfu-log-factor

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis LFU eviction (see maxmemory setting) can be tuned. However it is a good idea to start with the default settings and only change them after investigating how to improve the performances and how the keys LFU change over time, which is possible to inspect via the OBJECT FREQ command.

There are two tunable parameters in the Redis LFU implementation: the counter logarithm factor and the counter decay time. It is important to understand what the two parameters mean before changing them.

The LFU counter is just 8 bits per key, it's maximum value is 255, so Redis uses a probabilistic increment with logarithmic behavior. Given the value of the old counter, when a key is accessed, the counter is incremented in this way:

1. A random number R between 0 and 1 is extracted.  
2. A probability P is calculated as 1/(old\_value\*lfu\_log\_factor+1).  
3. The counter is incremented only if R &lt; P.

The default lfu-log-factor is 10. This is a table of how the frequency counter changes with a different number of accesses with different logarithmic factors:

+--------+------------+------------+------------+------------+------------+ \| factor \| 100 hits   \| 1000 hits  \| 100K hits  \| 1M hits    \| 10M hits   \| +--------+------------+------------+------------+------------+------------+ \| 0      \| 104        \| 255        \| 255        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 1      \| 18         \| 49         \| 255        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 10     \| 10         \| 18         \| 142        \| 255        \| 255        \| +--------+------------+------------+------------+------------+------------+ \| 100    \| 8          \| 11         \| 49         \| 143        \| 255        \| +--------+------------+------------+------------+------------+------------+

NOTE: The above table was obtained by running the following commands:

```
  redis-benchmark -n 1000000 incr foo
  redis-cli object freq foo
```

NOTE 2: The counter initial value is 5 in order to give new objects a chance to accumulate hits.

The counter decay time is the time, in minutes, that must elapse in order for the key counter to be decremented.

The default value for the lfu-decay-time is 1. A special value of 0 means we will never decay the counter.

```
lfu-log-factor 10
lfu-decay-time 1
```

</details>

## list-compress-depth

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Lists may also be compressed. Compress depth is the number of quicklist ziplist nodes from \*each\* side of the list to \*exclude\* from compression.  The head and tail of the list are always uncompressed for fast push/pop operations.  Settings are: 0: disable all list compression 1: depth 1 means "don't start compressing until after 1 node into the list,

```
   going from either the head or tail"
   So: [head]->node->node->...->node->[tail]
   [head], [tail] will always be uncompressed; inner nodes will compress.
2: [head]->[next]->node->node->...->node->[prev]->[tail]
   2 here means: don't compress head or head->next or tail->prev or tail,
   but compress all nodes between them.
3: [head]->[next]->[next]->node->node->...->node->[prev]->[prev]->[tail]
etc.
list-compress-depth 0    # active in redis.conf
```

</details>

## list-max-listpack-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, -2^31 to 2^31-1 |
| Default | `-2` |
| Alias | `list-max-ziplist-size` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `-2` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `-1` | ✅ | ✅ |
| CONFIG SET `-1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Lists are also encoded in a special way to save a lot of space. The number of entries allowed per internal list node can be specified as a fixed maximum size or a maximum number of elements. For a fixed maximum size, use -5 through -1, meaning: -5: max size: 64 Kb  &lt;-- not recommended for normal workloads -4: max size: 32 Kb  &lt;-- not recommended -3: max size: 16 Kb  &lt;-- probably not recommended -2: max size: 8 Kb   &lt;-- good -1: max size: 4 Kb   &lt;-- good Positive numbers mean store up to \_exactly\_ that number of elements per list node. The highest performing option is usually -2 (8 Kb size) or -1 (4 Kb size), but if your use case is unique, adjust the settings as necessary.

```
list-max-listpack-size -2    # active in redis.conf
```

</details>

## lookahead

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^31-1 |
| Default | `16` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `17` | ✅ | ✅ |
| CONFIG SET `17` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Defines how many commands in each client pipeline to decode and prefetch

```
lookahead 16
```

</details>

## max-new-connections-per-cycle

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 1000 |
| Default | `10` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The maximum number of new client connections accepted per event-loop cycle. This configuration is set independently for TLS connections.

By default, up to 10 new connection will be accepted per event-loop cycle for normal connections and up to 1 new connection per event-loop cycle for TLS connections.

Adjusting this to a larger number can slightly improve efficiency for new connections at the risk of causing timeouts for regular commands on established connections.  It is not advised to change this without ensuring that all clients have limited connection pools and exponential backoff in the case of command/connection timeouts.

If your application is establishing a large number of new connections per second you should also consider tuning the value of tcp-backlog, which allows the kernel to buffer more pending connections before dropping or rejecting connections.

```
max-new-connections-per-cycle 10
max-new-tls-connections-per-cycle 1
```

</details>

## max-new-tls-connections-per-cycle

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 1000 |
| Default | `1` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `2` | ✅ | ✅ |
| CONFIG SET `2` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The maximum number of new client connections accepted per event-loop cycle. This configuration is set independently for TLS connections.

By default, up to 10 new connection will be accepted per event-loop cycle for normal connections and up to 1 new connection per event-loop cycle for TLS connections.

Adjusting this to a larger number can slightly improve efficiency for new connections at the risk of causing timeouts for regular commands on established connections.  It is not advised to change this without ensuring that all clients have limited connection pools and exponential backoff in the case of command/connection timeouts.

If your application is establishing a large number of new connections per second you should also consider tuning the value of tcp-backlog, which allows the kernel to buffer more pending connections before dropping or rejecting connections.

```
max-new-connections-per-cycle 10
max-new-tls-connections-per-cycle 1
```

</details>

## maxmemory-clients

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, -100 to 2^63-1, accepts units like 1gb, or a percentage of maxmemory |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In some scenarios client connections can hog up memory leading to OOM errors or data eviction. To avoid this we can cap the accumulated memory used by all client connections (all pubsub and normal clients). Once we reach that limit connections will be dropped by the server freeing up memory. The server will attempt to drop the connections using the most memory first. We call this mechanism "client eviction".

Client eviction is configured using the maxmemory-clients setting as follows: 0 - client eviction is disabled (default)

A memory value can be used for the client eviction threshold, for example:

```
maxmemory-clients 1g
```

A percentage value (between 1% and 100%) means the client eviction threshold is based on a percentage of the maxmemory setting. For example to set client eviction at 5% of maxmemory:

```
maxmemory-clients 5%
```

</details>

## proto-max-bulk-len

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 048 576 to 2^63-1, accepts units like 1gb |
| Default | `536870912` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `536870913` | ✅ | ✅ |
| CONFIG SET `536870913` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In the Redis protocol, bulk requests, that are, elements representing single strings, are normally limited to 512 mb. However you can change this limit here, but must be 1mb or greater

```
proto-max-bulk-len 512mb
```

</details>

## rdb-save-incremental-fsync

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

When redis saves RDB file, if the following option is enabled the file will be fsync-ed every 4 MB of data generated. This is useful in order to commit the file to the disk more incrementally and avoid big latency spikes.

```
rdb-save-incremental-fsync yes    # active in redis.conf
```

</details>

## set-max-intset-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `512` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `512` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `513` | ✅ | ✅ |
| CONFIG SET `513` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Sets have a special encoding when a set is composed of just strings that happen to be integers in radix 10 in the range of 64 bit signed integers. The following configuration setting sets the limit in the size of the set in order to use this special memory saving encoding.

```
set-max-intset-entries 512    # active in redis.conf
```

</details>

## set-max-listpack-entries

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

Sets containing non-integer values are also encoded using a memory efficient data structure when they have a small number of entries, and the biggest entry does not exceed a given threshold. These thresholds can be configured using the following directives.

```
set-max-listpack-entries 128    # active in redis.conf
set-max-listpack-value 64    # active in redis.conf
```

</details>

## set-max-listpack-value

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `64` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `64` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `65` | ✅ | ✅ |
| CONFIG SET `65` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Sets containing non-integer values are also encoded using a memory efficient data structure when they have a small number of entries, and the biggest entry does not exceed a given threshold. These thresholds can be configured using the following directives.

```
set-max-listpack-entries 128    # active in redis.conf
set-max-listpack-value 64    # active in redis.conf
```

</details>

## stream-idmp-duration

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 86 400 |
| Default | `100` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis Streams support Idempotent Message Producer (IDMP) tracking to prevent duplicate message delivery. When producers send messages with IDMP identifiers (using XADD with IDMP or IDMPAUTO parameters), Redis tracks these identifiers to detect and reject duplicates within a configurable time window.

stream-idmp-duration: Specifies how long (in seconds) Redis should remember IDMP identifiers for duplicate detection. After this duration expires, old identifiers are automatically removed. This prevents unbounded memory growth while allowing reasonable duplicate detection windows. Valid range: 1 to 86400 seconds (1 second to 24 hours) Default: 100 seconds

stream-idmp-maxsize: Maximum number of IDMP identifiers to track per producer per stream. Once this limit is reached, the oldest identifiers are evicted to make room for new ones. This caps memory usage for IDMP tracking. Valid range: 1 to 10000 entries Default: 100 entries

Note: These are default values for new streams. Individual streams can override these settings using the XCFGSET command.

```
stream-idmp-duration 100
stream-idmp-maxsize 100
```

</details>

## stream-idmp-maxsize

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 10 000 |
| Default | `100` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis Streams support Idempotent Message Producer (IDMP) tracking to prevent duplicate message delivery. When producers send messages with IDMP identifiers (using XADD with IDMP or IDMPAUTO parameters), Redis tracks these identifiers to detect and reject duplicates within a configurable time window.

stream-idmp-duration: Specifies how long (in seconds) Redis should remember IDMP identifiers for duplicate detection. After this duration expires, old identifiers are automatically removed. This prevents unbounded memory growth while allowing reasonable duplicate detection windows. Valid range: 1 to 86400 seconds (1 second to 24 hours) Default: 100 seconds

stream-idmp-maxsize: Maximum number of IDMP identifiers to track per producer per stream. Once this limit is reached, the oldest identifiers are evicted to make room for new ones. This caps memory usage for IDMP tracking. Valid range: 1 to 10000 entries Default: 100 entries

Note: These are default values for new streams. Individual streams can override these settings using the XCFGSET command.

```
stream-idmp-duration 100
stream-idmp-maxsize 100
```

</details>

## stream-node-max-bytes

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `4096` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `4096` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `4097` | ✅ | ✅ |
| CONFIG SET `4097` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Streams macro node max size / items. The stream data structure is a radix tree of big nodes that encode multiple items inside. Using this configuration it is possible to configure how big a single node can be in bytes, and the maximum number of items it may contain before switching to a new node when appending new stream entries. If any of the following settings are set to zero, the limit is ignored, so for instance it is possible to set just a max entries limit by setting max-bytes to 0 and max-entries to the desired value.

```
stream-node-max-bytes 4096    # active in redis.conf
stream-node-max-entries 100    # active in redis.conf
```

</details>

## stream-node-max-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `100` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `100` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Streams macro node max size / items. The stream data structure is a radix tree of big nodes that encode multiple items inside. Using this configuration it is possible to configure how big a single node can be in bytes, and the maximum number of items it may contain before switching to a new node when appending new stream entries. If any of the following settings are set to zero, the limit is ignored, so for instance it is possible to set just a max entries limit by setting max-bytes to 0 and max-entries to the desired value.

```
stream-node-max-bytes 4096    # active in redis.conf
stream-node-max-entries 100    # active in redis.conf
```

</details>

## stream-stats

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

When enabled, 'stream-stats' adds the INFO streams section: per-database base-2 histograms of consumer groups per stream, pending entries per group and consumers per group (stream\_distrib\_\* fields), maintained incrementally by the stream commands. The section is reported only while enabled and is not part of INFO default.

Enabling at runtime does not rescan the keyspace: a stream and its groups are counted again once a group write command (XREADGROUP, XACK, XACKDEL, XCLAIM, XAUTOCLAIM, XNACK, XGROUP) touches them, so the histograms under-count until then, and streams whose groups see no command stay out until the data is reloaded. Disabling stops the bookkeeping and hides the section; a later enable keeps the counts if no stream changed in between, otherwise it starts over.

```
stream-stats no
```

</details>

## zset-max-listpack-entries

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `128` |
| Alias | `zset-max-ziplist-entries` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `128` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `129` | ✅ | ✅ |
| CONFIG SET `129` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Similarly to hashes and lists, sorted sets are also specially encoded in order to save a lot of space. This encoding is only used when the length and elements of a sorted set are below the following limits:

```
zset-max-listpack-entries 128    # active in redis.conf
zset-max-listpack-value 64    # active in redis.conf
```

</details>

## zset-max-listpack-value

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `64` |
| Alias | `zset-max-ziplist-value` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `64` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `65` | ✅ | ✅ |
| CONFIG SET `65` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Similarly to hashes and lists, sorted sets are also specially encoded in order to save a lot of space. This encoding is only used when the length and elements of a sorted set are below the following limits:

```
zset-max-listpack-entries 128    # active in redis.conf
zset-max-listpack-value 64    # active in redis.conf
```

</details>
