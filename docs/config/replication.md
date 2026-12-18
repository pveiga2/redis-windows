# Replication

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`masterauth`](#masterauth) | ✅ Works | `""` | yes |
| [`masteruser`](#masteruser) | ✅ Works | `""` | yes |
| [`min-replicas-max-lag`](#min-replicas-max-lag) | ✅ Works | `10` | yes |
| [`min-replicas-to-write`](#min-replicas-to-write) | ✅ Works | `0` | yes |
| [`propagation-error-behavior`](#propagation-error-behavior) | ✅ Works | `ignore` | yes |
| [`repl-backlog-size`](#repl-backlog-size) | ✅ Works | `1048576` | yes |
| [`repl-backlog-ttl`](#repl-backlog-ttl) | ✅ Works | `3600` | yes |
| [`repl-compression`](#repl-compression) | 🚫 Not in this build | – | restart |
| [`repl-compression-max-latency`](#repl-compression-max-latency) | 🚫 Not in this build | – | yes |
| [`repl-disable-tcp-nodelay`](#repl-disable-tcp-nodelay) | ✅ Works | `no` | yes |
| [`repl-diskless-load`](#repl-diskless-load) | ✅ Works | `disabled` | yes |
| [`repl-diskless-sync`](#repl-diskless-sync) | ✅ Works | `yes` | yes |
| [`repl-diskless-sync-delay`](#repl-diskless-sync-delay) | ✅ Works | `5` | yes |
| [`repl-diskless-sync-max-replicas`](#repl-diskless-sync-max-replicas) | ✅ Works | `0` | yes |
| [`repl-ping-replica-period`](#repl-ping-replica-period) | ✅ Works | `10` | yes |
| [`repl-timeout`](#repl-timeout) | ✅ Works | `60` | yes |
| [`replica-announce-ip`](#replica-announce-ip) | ✅ Works | `""` | yes |
| [`replica-announce-port`](#replica-announce-port) | ✅ Works | `0` | yes |
| [`replica-announced`](#replica-announced) | ✅ Works | `yes` | yes |
| [`replica-full-sync-buffer-limit`](#replica-full-sync-buffer-limit) | ✅ Works | `0` | yes |
| [`replica-ignore-disk-write-errors`](#replica-ignore-disk-write-errors) | ✅ Works | `no` | yes |
| [`replica-priority`](#replica-priority) | ✅ Works | `100` | yes |
| [`replica-read-only`](#replica-read-only) | ✅ Works | `yes` | yes |
| [`replica-serve-stale-data`](#replica-serve-stale-data) | ✅ Works | `yes` | yes |
| [`replicaof`](#replicaof) | ✅ Works | `""` | restart |

## masterauth

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | sensitive (hidden from logs) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test-secret` | ✅ | ✅ |
| CONFIG SET `guide-test-secret` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

If the master is password protected (using the "requirepass" configuration directive below) it is possible to tell the replica to authenticate before starting the replication synchronization process, otherwise the master will refuse the replica request.

```
masterauth <master-password>
```

However this is not enough if you are using Redis ACLs (for Redis version 6 or greater), and the default user is not capable of running the PSYNC command and/or other commands needed for replication. In this case it's better to configure a special user to use with replication, and specify the

```
masteruser configuration as such:

masteruser <username>
```

When masteruser is specified, the replica will authenticate against its master using the new AUTH form: AUTH &lt;username&gt; &lt;password&gt;.

</details>

## masteruser

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | sensitive (hidden from logs) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-replication` | ✅ | ✅ |
| CONFIG SET `guide-replication` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

If the master is password protected (using the "requirepass" configuration directive below) it is possible to tell the replica to authenticate before starting the replication synchronization process, otherwise the master will refuse the replica request.

```
masterauth <master-password>
```

However this is not enough if you are using Redis ACLs (for Redis version 6 or greater), and the default user is not capable of running the PSYNC command and/or other commands needed for replication. In this case it's better to configure a special user to use with replication, and specify the

```
masteruser configuration as such:

masteruser <username>
```

When masteruser is specified, the replica will authenticate against its master using the new AUTH form: AUTH &lt;username&gt; &lt;password&gt;.

</details>

## min-replicas-max-lag

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `10` |
| Alias | `min-slaves-max-lag` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible for a master to stop accepting writes if there are less than N replicas connected, having a lag less or equal than M seconds.

The N replicas need to be in "online" state.

The lag in seconds, that must be &lt;= the specified value, is calculated from the last ping received from the replica, that is usually sent every second.

This option does not GUARANTEE that N replicas will accept the write, but will limit the window of exposure for lost writes in case not enough replicas are available, to the specified number of seconds.

For example to require at least 3 replicas with a lag &lt;= 10 seconds use:

```
min-replicas-to-write 3
min-replicas-max-lag 10
```

Setting one or the other to 0 disables the feature.

By default min-replicas-to-write is set to 0 (feature disabled) and min-replicas-max-lag is set to 10.

</details>

## min-replicas-to-write

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `0` |
| Alias | `min-slaves-to-write` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

It is possible for a master to stop accepting writes if there are less than N replicas connected, having a lag less or equal than M seconds.

The N replicas need to be in "online" state.

The lag in seconds, that must be &lt;= the specified value, is calculated from the last ping received from the replica, that is usually sent every second.

This option does not GUARANTEE that N replicas will accept the write, but will limit the window of exposure for lost writes in case not enough replicas are available, to the specified number of seconds.

For example to require at least 3 replicas with a lag &lt;= 10 seconds use:

```
min-replicas-to-write 3
min-replicas-max-lag 10
```

Setting one or the other to 0 disables the feature.

By default min-replicas-to-write is set to 0 (feature disabled) and min-replicas-max-lag is set to 10.

</details>

## propagation-error-behavior

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `ignore`, `panic`, `panic-on-replicas` |
| Default | `ignore` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `panic` | ✅ | ✅ |
| CONFIG SET `panic` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The propagation error behavior controls how Redis will behave when it is unable to handle a command being processed in the replication stream from a master or processed while reading from an AOF file. Errors that occur during propagation are unexpected, and can cause data inconsistency. However, there are edge cases in earlier versions of Redis where it was possible for the server to replicate or persist commands that would fail on future versions. For this reason the default behavior is to ignore such errors and continue processing commands.

If an application wants to ensure there is no data divergence, this configuration should be set to 'panic' instead. The value can also be set to 'panic-on-replicas' to only panic when a replica encounters an error on the replication stream. One of these two panic values will become the default value in the future once there are sufficient safety mechanisms in place to prevent false positive crashes.

```
propagation-error-behavior ignore
```

</details>

## repl-backlog-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^63-1, accepts units like 1gb |
| Default | `1048576` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1048577` | ✅ | ✅ |
| CONFIG SET `1048577` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Set the replication backlog size. The backlog is a buffer that accumulates replica data when replicas are disconnected for some time, so that when a replica wants to reconnect again, often a full resync is not needed, but a partial resync is enough, just passing the portion of data the replica missed while disconnected.

The bigger the replication backlog, the longer the replica can endure the disconnect and later be able to perform a partial resynchronization.

The backlog is only allocated if there is at least one replica connected.

```
repl-backlog-size 1mb
```

</details>

## repl-backlog-ttl

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `3600` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `3601` | ✅ | ✅ |
| CONFIG SET `3601` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

After a master has no connected replicas for some time, the backlog will be freed. The following option configures the amount of seconds that need to elapse, starting from the time the last replica disconnected, for the backlog buffer to be freed.

Note that replicas never free the backlog for timeout, since they may be promoted to masters later, and should be able to correctly "partially resynchronize" with other replicas: hence they should always accumulate backlog.

A value of 0 means to never release the backlog.

```
repl-backlog-ttl 3600
```

</details>

## repl-compression

**Windows: 🚫 Not in this build**

| | |
|---|---|
| Type | integer, 0 to 22 |
| Default in the source | `0` |
| Compiled only with | `USE_COMPRESSION` |
| Change at runtime | no, set it in redis.conf and restart |

<details><summary>Description from redis.conf</summary>

Compression related configs. Compression is disabled by default, unless redis is build with BUILD\_COMPRESSION=yes, hence why the configs are commented out.

Enable client compression for replication at specified level when connecting to master 0-22 (0 for disabled compression). Currently only zstd compression lib is supported hence the compression values 1-22 are related to it. Requires io-threads &gt; 1.

```
repl-compression 0
```

When compression is enabled specify maximum latency in ms before the compressed data is flushed and send to the socket.

```
repl-compression-max-latency 100
```

</details>

## repl-compression-max-latency

**Windows: 🚫 Not in this build**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default in the source | `100` |
| Compiled only with | `USE_COMPRESSION` |
| Change at runtime | yes, with CONFIG SET |

<details><summary>Description from redis.conf</summary>

Compression related configs. Compression is disabled by default, unless redis is build with BUILD\_COMPRESSION=yes, hence why the configs are commented out.

Enable client compression for replication at specified level when connecting to master 0-22 (0 for disabled compression). Currently only zstd compression lib is supported hence the compression values 1-22 are related to it. Requires io-threads &gt; 1.

```
repl-compression 0
```

When compression is enabled specify maximum latency in ms before the compressed data is flushed and send to the socket.

```
repl-compression-max-latency 100
```

</details>

## repl-disable-tcp-nodelay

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

Disable TCP\_NODELAY on the replica socket after SYNC?

If you select "yes" Redis will use a smaller number of TCP packets and less bandwidth to send data to replicas. But this can add a delay for the data to appear on the replica side, up to 40 milliseconds with Linux kernels using a default configuration.

If you select "no" the delay for data to appear on the replica side will be reduced but more bandwidth will be used for replication.

By default we optimize for low latency, but in very high traffic conditions or when the master and replicas are many hops away, turning this to "yes" may be a good idea.

```
repl-disable-tcp-nodelay no    # active in redis.conf
```

</details>

## repl-diskless-load

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `disabled`, `on-empty-db`, `swapdb`, `flushdb` |
| Default | `disabled` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug, can't be changed while loading data |
| Upstream redis.conf sets | `disabled` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `on-empty-db` | ✅ | ✅ |
| CONFIG SET `on-empty-db` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

----------------------------------------------------------------------------- WARNING: Since in this setup the replica does not immediately store an RDB on disk, it may cause data loss during failovers. RDB diskless load + Redis modules not handling I/O reads may cause Redis to abort in case of I/O errors during the initial synchronization stage with the master. -----------------------------------------------------------------------------

Replica can load the RDB it reads from the replication link directly from the socket, or store the RDB to a file and read that file after it was completely received from the master.

In many cases the disk is slower than the network, and storing and loading the RDB file may increase replication time (and even increase the master's Copy on Write memory and replica buffers). However, when parsing the RDB file directly from the socket, in order to avoid data loss it's only safe to flush the current dataset when the new dataset is fully loaded in memory, resulting in higher memory usage. For this reason we have the following options:

"disabled"    - Don't use diskless load (store the rdb file to the disk first) "swapdb"      - Keep current db contents in RAM while parsing the data directly

```
                from the socket. Replicas in this mode can keep serving current
                dataset while replication is in progress, except for cases where
                they can't recognize master as having a data set from same
                replication history.
                Note that this requires sufficient memory, if you don't have it,
                you risk an OOM kill.
"flushdb"     - Always flush the entire dataset before diskless load.
                Note that if the diskless load fails, the replica will lose all
                existing data.
"on-empty-db" - Use diskless load only when current dataset is empty. This is
                safer and avoid having old and new dataset loaded side by side
                during replication.
repl-diskless-load disabled    # active in redis.conf
```

</details>

## repl-diskless-sync

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Replication SYNC strategy: disk or socket.

New replicas and reconnecting replicas that are not able to continue the replication process just receiving differences, need to do what is called a "full synchronization". An RDB file is transmitted from the master to the replicas.

The transmission can happen in two different ways:

1) Disk-backed: The Redis master creates a new process that writes the RDB

```
                file on disk. Later the file is transferred by the parent
                process to the replicas incrementally.
2) Diskless: The Redis master creates a new process that directly writes the
             RDB file to replica sockets, without touching the disk at all.
```

With disk-backed replication, while the RDB file is generated, more replicas can be queued and served with the RDB file as soon as the current child producing the RDB file finishes its work. With diskless replication instead once the transfer starts, new replicas arriving will be queued and a new transfer will start when the current one terminates.

When diskless replication is used, the master waits a configurable amount of time (in seconds) before starting the transfer in the hope that multiple replicas will arrive and the transfer can be parallelized.

With slow disks and fast (large bandwidth) networks, diskless replication works better.

```
repl-diskless-sync yes    # active in redis.conf
```

</details>

## repl-diskless-sync-delay

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `5` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `5` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `6` | ✅ | ✅ |
| CONFIG SET `6` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When diskless replication is enabled, it is possible to configure the delay the server waits in order to spawn the child that transfers the RDB via socket to the replicas.

This is important since once the transfer starts, it is not possible to serve new replicas arriving, that will be queued for the next RDB transfer, so the server waits a delay in order to let more replicas arrive.

The delay is specified in seconds, and by default is 5 seconds. To disable it entirely just set it to 0 seconds and the transfer will start ASAP.

```
repl-diskless-sync-delay 5    # active in redis.conf
```

</details>

## repl-diskless-sync-max-replicas

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When diskless replication is enabled with a delay, it is possible to let the replication start before the maximum delay is reached if the maximum number of replicas expected have connected. Default of 0 means that the maximum is not defined and Redis will wait the full delay.

```
repl-diskless-sync-max-replicas 0    # active in redis.conf
```

</details>

## repl-ping-replica-period

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^31-1 |
| Default | `10` |
| Alias | `repl-ping-slave-period` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Master send PINGs to its replicas in a predefined interval. It's possible to change this interval with the repl-ping-replica-period option. The default value is 10 seconds.

```
repl-ping-replica-period 10
```

</details>

## repl-timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 1 to 2^31-1 |
| Default | `60` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `61` | ✅ | ✅ |
| CONFIG SET `61` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The following option sets the replication timeout for:

1) Bulk transfer I/O during SYNC, from the point of view of replica.  
2) Master timeout from the point of view of replicas (data, pings).  
3) Replica timeout from the point of view of masters (REPLCONF ACK pings).

It is important to make sure that this value is greater than the value specified for repl-ping-replica-period otherwise a timeout will be detected every time there is low traffic between the master and the replica. The default value is 60 seconds.

```
repl-timeout 60
```

</details>

## replica-announce-ip

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Alias | `slave-announce-ip` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `10.1.2.3` | ✅ | ✅ |
| CONFIG SET `10.1.2.3` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

A Redis master is able to list the address and port of the attached replicas in different ways. For example the "INFO replication" section offers this information, which is used, among other tools, by Redis Sentinel in order to discover replica instances. Another place where this info is available is in the output of the "ROLE" command of a master.

The listed IP address and port normally reported by a replica is obtained in the following way:

```
  IP: The address is auto detected by checking the peer address
  of the socket used by the replica to connect with the master.

  Port: The port is communicated by the replica during the replication
  handshake, and is normally the port that the replica is using to
  listen for connections.
```

However when port forwarding or Network Address Translation (NAT) is used, the replica may actually be reachable via different IP and port pairs. The following two options can be used by a replica in order to report to its master a specific set of IP and port, so that both INFO and ROLE will report those values.

There is no need to use both the options if you need to override just the port or the IP address.

```
replica-announce-ip 5.5.5.5
replica-announce-port 1234
```

</details>

## replica-announce-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Alias | `slave-announce-port` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

A Redis master is able to list the address and port of the attached replicas in different ways. For example the "INFO replication" section offers this information, which is used, among other tools, by Redis Sentinel in order to discover replica instances. Another place where this info is available is in the output of the "ROLE" command of a master.

The listed IP address and port normally reported by a replica is obtained in the following way:

```
  IP: The address is auto detected by checking the peer address
  of the socket used by the replica to connect with the master.

  Port: The port is communicated by the replica during the replication
  handshake, and is normally the port that the replica is using to
  listen for connections.
```

However when port forwarding or Network Address Translation (NAT) is used, the replica may actually be reachable via different IP and port pairs. The following two options can be used by a replica in order to report to its master a specific set of IP and port, so that both INFO and ROLE will report those values.

There is no need to use both the options if you need to override just the port or the IP address.

```
replica-announce-ip 5.5.5.5
replica-announce-port 1234
```

</details>

## replica-announced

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

----------------------------------------------------------------------------- By default, Redis Sentinel includes all replicas in its reports. A replica can be excluded from Redis Sentinel's announcements. An unannounced replica will be ignored by the 'sentinel replicas &lt;master&gt;' command and won't be exposed to Redis Sentinel's clients.

This option does not change the behavior of replica-priority. Even with replica-announced set to 'no', the replica can be promoted to master. To prevent this behavior, set replica-priority to 0.

```
replica-announced yes
```

</details>

## replica-full-sync-buffer-limit

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

During a fullsync, the master may decide to send both the RDB file and the replication stream to the replica in parallel. This approach shifts the responsibility of buffering the replication stream to the replica during the fullsync process. The replica accumulates the replication stream data until the RDB file is fully loaded. Once the RDB delivery is completed and successfully loaded, the replica begins processing and applying the accumulated replication data to the db. The configuration below controls how much replication data the replica can accumulate during a fullsync.

When the replica reaches this limit, it will stop accumulating further data. At this point, additional data accumulation may occur on the master side depending on the 'client-output-buffer-limit &lt;replica&gt;' config of master.

A value of 0 means replica inherits hard limit of 'client-output-buffer-limit &lt;replica&gt;' config to limit accumulation size.

```
replica-full-sync-buffer-limit 0
```

</details>

## replica-ignore-disk-write-errors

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

Replica ignore disk write errors controls the behavior of a replica when it is unable to persist a write command received from its master to disk. By default, this configuration is set to 'no' and will crash the replica in this condition. It is not recommended to change this default, however in order to be compatible with older versions of Redis this config can be toggled to 'yes' which will just log a warning and execute the write command it got from the master.

```
replica-ignore-disk-write-errors no
```

</details>

## replica-priority

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `100` |
| Alias | `slave-priority` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `100` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `101` | ✅ | ✅ |
| CONFIG SET `101` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The replica priority is an integer number published by Redis in the INFO output. It is used by Redis Sentinel in order to select a replica to promote into a master if the master is no longer working correctly.

A replica with a low priority number is considered better for promotion, so for instance if there are three replicas with priority 10, 100, 25 Sentinel will pick the one with priority 10, that is the lowest.

However a special priority of 0 marks the replica as not able to perform the role of master, so a replica with priority of 0 will never be selected by Redis Sentinel for promotion.

By default the priority is 100.

```
replica-priority 100    # active in redis.conf
```

</details>

## replica-read-only

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Alias | `slave-read-only` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

You can configure a replica instance to accept writes or not. Writing against a replica instance may be useful to store some ephemeral data (because data written on a replica will be easily deleted after resync with the master) but may also cause problems if clients are writing to it because of a misconfiguration.

Since Redis 2.6 by default replicas are read-only.

Note: read only replicas are not designed to be exposed to untrusted clients on the internet. It's just a protection layer against misuse of the instance. Still a read only replica exports by default all the administrative commands such as CONFIG, DEBUG, and so forth. To a limited extent you can improve security of read only replicas using 'rename-command' to shadow all the administrative / dangerous commands.

```
replica-read-only yes    # active in redis.conf
```

</details>

## replica-serve-stale-data

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Alias | `slave-serve-stale-data` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When a replica loses its connection with the master, or when the replication is still in progress, the replica can act in two different ways:

1) if replica-serve-stale-data is set to 'yes' (the default) the replica will

```
   still reply to client requests, possibly with out of date data, or the
   data set may just be empty if this is the first synchronization.

2) If replica-serve-stale-data is set to 'no' the replica will reply with error
   "MASTERDOWN Link with MASTER is down and replica-serve-stale-data is set to 'no'"
   to all data access commands, excluding commands such as:
   INFO, REPLICAOF, AUTH, SHUTDOWN, REPLCONF, ROLE, CONFIG, SUBSCRIBE,
   UNSUBSCRIBE, PSUBSCRIBE, PUNSUBSCRIBE, PUBLISH, PUBSUB, COMMAND, POST,
   HOST and LATENCY.

replica-serve-stale-data yes    # active in redis.conf
```

</details>

## replicaof

**Windows: ✅ Works**

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `""` |
| Alias | `slaveof` |
| Change at runtime | no, set it in redis.conf and restart |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | skipped: Unset by default (not a replica); an empty value is not valid syntax. | skipped: Unset by default (not a replica); an empty value is not valid syntax. |
| Startup with `127.0.0.1 1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Master-Replica replication. Use replicaof to make a Redis instance a copy of another Redis server. A few things to understand ASAP about Redis replication.

```
  +------------------+      +---------------+
  |      Master      | ---> |    Replica    |
  | (receive writes) |      |  (exact copy) |
  +------------------+      +---------------+

1) Redis replication is asynchronous, but you can configure a master to
   stop accepting writes if it appears to be not connected with at least
   a given number of replicas.
2) Redis replicas are able to perform a partial resynchronization with the
   master if the replication link is lost for a relatively small amount of
   time. You may want to configure the replication backlog size (see the next
   sections of this file) with a sensible value depending on your needs.
3) Replication is automatic and does not need user intervention. After a
   network partition replicas automatically try to reconnect to masters
   and resynchronize with them.

replicaof <masterip> <masterport>
```

</details>
