# Threaded I/O

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`io-threads`](#io-threads) | ⚠️ Works, with caveats | `1` | restart |
| [`io-threads-client-types`](#io-threads-client-types) | ✅ Works | `all` | restart |

## io-threads

**Windows: ⚠️ Works, with caveats**

Works under load in CI ("io-threads 4 under load"), but whether more threads make this build faster on Windows is not benchmarked.

| | |
|---|---|
| Type | integer, 1 to 128 |
| Default | `1` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | debug |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `4` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis is mostly single threaded, however there are certain threaded operations such as UNLINK, slow I/O accesses and other things that are performed on side threads.

Now it is also possible to handle Redis clients socket reads and writes in different I/O threads. Since especially writing is so slow, normally Redis users use pipelining in order to speed up the Redis performances per core, and spawn multiple instances in order to scale more. Using I/O threads it is possible to easily speedup several times Redis without resorting to pipelining nor sharding of the instance.

By default threading is disabled, we suggest enabling it only in machines that have at least 4 or more cores, leaving at least one spare core. We also recommend using threaded I/O only if you actually have performance problems, with Redis instances being able to use a quite big percentage of CPU time, otherwise there is no point in using this feature.

So for instance if you have a four cores boxes, try to use 3 I/O threads, if you have a 8 cores, try to use 7 threads. In order to enable I/O threads use the following configuration directive:

```
io-threads 4
```

Setting io-threads to 1 will just use the main thread as usual. When I/O threads are enabled, we not only use threads for writes, that is to thread the write(2) syscall and transfer the client buffers to the socket, but also use threads for reads and protocol parsing.

NOTE: If you want to test the Redis speedup using redis-benchmark, make sure you also run the benchmark itself in threaded mode, using the --threads option to match the number of Redis threads, otherwise you'll not be able to notice the improvements.

</details>

## io-threads-client-types

**Windows: ✅ Works**

| | |
|---|---|
| Type | one or more of `all`, `replication-compressed`, `master-compressed`, `replica-compressed`, `replication`, `master`, `replica`, `normal` |
| Default | `all` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `normal` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Select the client types eligible for I/O threads. Multiple values can be combined. Other clients remain on the main thread. Replication connections must also satisfy the usual synchronization and safety requirements.

normal                  Ordinary client connections. replica                 Downstream replica connections, compressed or not. master                  Upstream master connections, compressed or not. replication             Both replica and master. replica-compressed      Compressed downstream replica connections. master-compressed       Compressed upstream master connections. replication-compressed  Both replica-compressed and master-compressed. all                     All of the above (the default).

Compression categories refer to the compression actually negotiated by the connection. Compression-only selections require compression support and repl-compression &gt; 0, unless the corresponding generic type is also selected. Conversely, repl-compression &gt; 0 requires a replication type in this setting. Compression can be negotiated only for directions eligible for I/O workers. This setting never creates threads; io-threads must be greater than 1 to enable I/O workers.

For example, to use I/O threads for ordinary clients and compressed replication connections:

```
io-threads-client-types "normal replication-compressed"

io-threads-client-types all
```

</details>
