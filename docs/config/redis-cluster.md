# Redis Cluster

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

In order to setup your cluster make sure to read the documentation available at https://redis.io web site.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`cluster-allow-pubsubshard-when-down`](#cluster-allow-pubsubshard-when-down) | ✅ Works | `yes` | yes |
| [`cluster-allow-reads-when-down`](#cluster-allow-reads-when-down) | ✅ Works | `no` | yes |
| [`cluster-allow-replica-migration`](#cluster-allow-replica-migration) | ✅ Works | `yes` | yes |
| [`cluster-announce-hostname`](#cluster-announce-hostname) | ✅ Works | `""` | yes |
| [`cluster-announce-human-nodename`](#cluster-announce-human-nodename) | ✅ Works | `""` | yes |
| [`cluster-bus-port-protected-mode`](#cluster-bus-port-protected-mode) | ✅ Works | `yes` | yes |
| [`cluster-compatibility-sample-ratio`](#cluster-compatibility-sample-ratio) | ✅ Works | `0` | yes |
| [`cluster-config-file`](#cluster-config-file) | ✅ Works | `nodes.conf` | restart |
| [`cluster-enabled`](#cluster-enabled) | ✅ Works | `no` | restart |
| [`cluster-link-sendbuf-limit`](#cluster-link-sendbuf-limit) | ✅ Works | `0` | yes |
| [`cluster-migration-barrier`](#cluster-migration-barrier) | ✅ Works | `1` | yes |
| [`cluster-node-timeout`](#cluster-node-timeout) | ✅ Works | `15000` | yes |
| [`cluster-port`](#cluster-port) | ✅ Works | `0` | restart |
| [`cluster-preferred-endpoint-type`](#cluster-preferred-endpoint-type) | ✅ Works | `ip` | yes |
| [`cluster-replica-no-failover`](#cluster-replica-no-failover) | ✅ Works | `no` | yes |
| [`cluster-replica-validity-factor`](#cluster-replica-validity-factor) | ✅ Works | `10` | yes |
| [`cluster-require-full-coverage`](#cluster-require-full-coverage) | ✅ Works | `yes` | yes |
| [`cluster-slot-migration-handoff-max-lag-bytes`](#cluster-slot-migration-handoff-max-lag-bytes) | ✅ Works | `1048576` | yes |
| [`cluster-slot-migration-write-pause-timeout`](#cluster-slot-migration-write-pause-timeout) | ✅ Works | `10000` | yes |
| [`cluster-slot-stats-enabled`](#cluster-slot-stats-enabled) | ✅ Works | `no` | yes |

## cluster-allow-pubsubshard-when-down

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

This option, when set to yes, allows nodes to serve pubsub shard traffic while the cluster is in a down state, as long as it believes it owns the slots.

This is useful if the application would like to use the pubsub feature even when the cluster global stable state is not OK. If the application wants to make sure only one shard is serving a given channel, this feature should be kept as yes.

```
cluster-allow-pubsubshard-when-down yes
```

</details>

## cluster-allow-reads-when-down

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

This option, when set to yes, allows nodes to serve read traffic while the cluster is in a down state, as long as it believes it owns the slots.

This is useful for two cases.  The first case is for when an application doesn't require consistency of data during node failures or network partitions. One example of this is a cache, where as long as the node has the data it should be able to serve it.

The second use case is for configurations that don't meet the recommended three shards but want to enable cluster mode and scale later. A master outage in a 1 or 2 shard configuration causes a read/write outage to the entire cluster without this option set, with it set there is only a write outage. Without a quorum of masters, slot ownership will not change automatically.

```
cluster-allow-reads-when-down no
```

</details>

## cluster-allow-replica-migration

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

Turning off this option allows to use less automatic cluster configuration. It both disables migration to orphaned masters and migration from masters that became empty.

Default is 'yes' (allow automatic migrations).

```
cluster-allow-replica-migration yes
```

</details>

## cluster-announce-hostname

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test-host` | ✅ | ✅ |
| CONFIG SET `guide-test-host` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Clusters can configure their announced hostname using this config. This is a common use case for applications that need to use TLS Server Name Indication (SNI) or dealing with DNS based routing. By default this value is only shown as additional metadata in the CLUSTER SLOTS command, but can be changed using 'cluster-preferred-endpoint-type' config. This value is communicated along the clusterbus to all nodes, setting it to an empty string will remove the hostname and also propagate the removal.

```
cluster-announce-hostname ""
```

</details>

## cluster-announce-human-nodename

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test-node` | ✅ | ✅ |
| CONFIG SET `guide-test-node` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Clusters can configure an optional nodename to be used in addition to the node ID for debugging and admin information. This name is broadcasted between nodes, so will be used in addition to the node ID when reporting cross node events such as node failures.

```
cluster-announce-human-nodename ""
```

</details>

## cluster-bus-port-protected-mode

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

The cluster bus port carries the internal cluster protocol and has no authentication of its own: any host that can reach the port can speak the cluster protocol and potentially threaten the whole cluster and its data - a MEET from an unknown host is enough to have it added as a node, with its gossip trusted.

What authenticates the bus is "tls-cluster yes" (see the TLS section): a peer then has to present, in either direction, a certificate that verifies against the CA that tls-cluster makes mandatory. Note that this does not depend on tls-auth-clients, which governs the client port only; the cluster bus always requires a peer certificate. With a CA dedicated to the cluster that is enough, since every certificate it signs belongs to a member; with a shared CA, pin the members with tls-expected-peer-name as well.

For that reason a cluster node refuses to start unless its cluster bus port is authenticated, or protection is explicitly waived with the directive below, much like protected-mode for unauthenticated client access. Waive it only if the cluster bus port cannot be reached by untrusted hosts, for instance because a firewall blocks it.

The directive has no effect outside cluster mode, as only a cluster node opens a cluster bus port. The default is "yes".

```
cluster-bus-port-protected-mode no
```

</details>

## cluster-compatibility-sample-ratio

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 100 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

This configuration defines the sampling ratio (0-100) for checking command compatibility in cluster mode. When a command is executed, it is sampled at the specified ratio to determine if it complies with Redis cluster constraints, such as cross-slot restrictions.

- A value of 0 means no commands are sampled for compatibility checks.  
- A value of 100 means all commands are checked.  
- Intermediate values (e.g., 10) mean that approximately 10% of the commands

```
  are randomly selected for compatibility verification.
```

Higher sampling ratios may introduce additional performance overhead, especially under high QPS. The default value is 0 (no sampling).

```
cluster-compatibility-sample-ratio 0
```

</details>

## cluster-config-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `nodes.conf` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-nodes.conf` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Every cluster node has a cluster configuration file. This file is not intended to be edited by hand. It is created and updated by Redis nodes. Every Redis Cluster node requires a different cluster configuration file. Make sure that instances running in the same system do not have overlapping cluster configuration file names.

```
cluster-config-file nodes-6379.conf
```

</details>

## cluster-enabled

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅<br>log: WARNING: Changing databases number from 16 to 1 since we are in cluster mode / WARNING: the cluster bus port is not authenticated: 'tls-cluster' is disabled and protected mode was waived with 'cluster-bus-port-protected-mode no'. Any host able to reach the cluster bus port can speak the cluster protocol, so make sure the port is reachable by trusted hosts only. | ✅<br>log: WARNING: Changing databases number from 16 to 1 since we are in cluster mode / WARNING: the cluster bus port is not authenticated: 'tls-cluster' is disabled and protected mode was waived with 'cluster-bus-port-protected-mode no'. Any host able to reach the cluster bus port can speak the cluster protocol, so make sure the port is reachable by trusted hosts only. |

<details><summary>Description from redis.conf</summary>

Normal Redis instances can't be part of a Redis Cluster; only nodes that are started as cluster nodes can. In order to start a Redis instance as a cluster node enable the cluster support uncommenting the following:

```
cluster-enabled yes
```

</details>

## cluster-link-sendbuf-limit

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^64-1, accepts units like 1gb |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Cluster link send buffer limit is the limit on the memory usage of an individual cluster bus link's send buffer in bytes. Cluster links would be freed if they exceed this limit. This is to primarily prevent send buffers from growing unbounded on links toward slow peers (E.g. PubSub messages being piled up). This limit is disabled by default. Enable this limit when 'mem\_cluster\_links' INFO field and/or 'send-buffer-allocated' entries in the 'CLUSTER LINKS\` command output continuously increase. Minimum limit of 1gb is recommended so that cluster link buffer can fit in at least a single PubSub message by default. (client-query-buffer-limit default value is 1gb)

```
cluster-link-sendbuf-limit 0
```

</details>

## cluster-migration-barrier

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

Cluster replicas are able to migrate to orphaned masters, that are masters that are left without working replicas. This improves the cluster ability to resist to failures as otherwise an orphaned master can't be failed over in case of failure if it has no working replicas.

Replicas migrate to orphaned masters only if there are still at least a given number of other working replicas for their old master. This number is the "migration barrier". A migration barrier of 1 means that a replica will migrate only if there is at least 1 other working replica for its master and so forth. It usually reflects the number of replicas you want for every master in your cluster.

Default is 1 (replicas migrate only if their masters remain with at least one replica). To disable migration just set it to a very large value or set cluster-allow-replica-migration to 'no'. A value of 0 can be set but is useful only for debugging and dangerous in production.

```
cluster-migration-barrier 1
```

</details>

## cluster-node-timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `15000` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `15001` | ✅ | ✅ |
| CONFIG SET `15001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Cluster node timeout is the amount of milliseconds a node must be unreachable for it to be considered in failure state. Most other internal time limits are a multiple of the node timeout.

```
cluster-node-timeout 15000
```

</details>

## cluster-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The cluster port is the port that the cluster bus will listen for inbound connections on. When set to the default value, 0, it will be bound to the command port + 10000. Setting this value requires you to specify the cluster bus port when executing cluster meet.

```
cluster-port 0
```

</details>

## cluster-preferred-endpoint-type

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `ip`, `hostname`, `unknown-endpoint` |
| Default | `ip` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `hostname` | ✅ | ✅ |
| CONFIG SET `hostname` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Clusters can advertise how clients should connect to them using either their IP address, a user defined hostname, or by declaring they have no endpoint. Which endpoint is shown as the preferred endpoint is set by using the cluster-preferred-endpoint-type config with values 'ip', 'hostname', or 'unknown-endpoint'. This value controls how the endpoint returned for MOVED/ASKING requests as well as the first field of CLUSTER SLOTS. If the preferred endpoint type is set to hostname, but no announced hostname is set, a '?' will be returned instead.

When a cluster advertises itself as having an unknown endpoint, it's indicating that the server doesn't know how clients can reach the cluster. This can happen in certain networking situations where there are multiple possible routes to the node, and the server doesn't know which one the client took. In this case, the server is expecting the client to reach out on the same endpoint it used for making the last request, but use the port provided in the response.

```
cluster-preferred-endpoint-type ip
```

</details>

## cluster-replica-no-failover

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Alias | `cluster-slave-no-failover` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

This option, when set to yes, prevents replicas from trying to failover its master during master failures. However the replica can still perform a manual failover, if forced to do so.

This is useful in different scenarios, especially in the case of multiple data center operations, where we want one side to never be promoted if not in the case of a total DC failure.

```
cluster-replica-no-failover no
```

</details>

## cluster-replica-validity-factor

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `10` |
| Alias | `cluster-slave-validity-factor` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `11` | ✅ | ✅ |
| CONFIG SET `11` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

A replica of a failing master will avoid to start a failover if its data looks too old.

There is no simple way for a replica to actually have an exact measure of its "data age", so the following two checks are performed:

1) If there are multiple replicas able to failover, they exchange messages

```
   in order to try to give an advantage to the replica with the best
   replication offset (more data from the master processed).
   Replicas will try to get their rank by offset, and apply to the start
   of the failover a delay proportional to their rank.

2) Every single replica computes the time of the last interaction with
   its master. This can be the last ping or command received (if the master
   is still in the "connected" state), or the time that elapsed since the
   disconnection with the master (if the replication link is currently down).
   If the last interaction is too old, the replica will not try to failover
   at all.
```

The point "2" can be tuned by user. Specifically a replica will not perform the failover if, since the last interaction with the master, the time elapsed is greater than:

```
  (node-timeout * cluster-replica-validity-factor) + repl-ping-replica-period
```

So for example if node-timeout is 30 seconds, and the cluster-replica-validity-factor is 10, and assuming a default repl-ping-replica-period of 10 seconds, the replica will not try to failover if it was not able to talk with the master for longer than 310 seconds.

A replica that has not completed its first synchronization with its current master is considered to have been disconnected since forever. This includes a replica that has moved to a different shard but has not yet synchronized with its new master. When cluster-replica-validity-factor is non-zero, such a replica can't start an automatic failover until its first synchronization succeeds.

A large cluster-replica-validity-factor may allow replicas with too old data to failover a master, while a too small value may prevent the cluster from being able to elect a replica at all.

For maximum availability, it is possible to set the cluster-replica-validity-factor to a value of 0, which means, that replicas will always try to failover the master regardless of the last time they interacted with the master. (However they'll always try to apply a delay proportional to their offset rank).

Zero is the only value able to guarantee that when all the partitions heal the cluster will always be able to continue.

```
cluster-replica-validity-factor 10
```

</details>

## cluster-require-full-coverage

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

By default Redis Cluster nodes stop accepting queries if they detect there is at least a hash slot uncovered (no available node is serving it). This way if the cluster is partially down (for example a range of hash slots are no longer covered) all the cluster becomes, eventually, unavailable. It automatically returns available as soon as all the slots are covered again.

However sometimes you want the subset of the cluster which is working, to continue to accept queries for the part of the key space that is still covered. In order to do so, just set the cluster-require-full-coverage option to no.

```
cluster-require-full-coverage yes
```

</details>

## cluster-slot-migration-handoff-max-lag-bytes

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1, accepts units like 1gb |
| Default | `1048576` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1048577` | ✅ | ✅ |
| CONFIG SET `1048577` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

This config controls the maximum acceptable lag in bytes between source and destination nodes during slot migration before triggering the slot handoff phase. If the remaining replication stream size falls below this threshold, the source node pauses writes and then signals destination that it can take over the slot ownership after draining the remaining replication stream.

A smaller value means potentially shorter write pause duration, but it may take longer for the destination to catch up. A larger value means handoff can be triggered earlier, but the write pause may potentially be longer.

```
cluster-slot-migration-handoff-max-lag-bytes 1mb
```

</details>

## cluster-slot-migration-write-pause-timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `10000` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `10001` | ✅ | ✅ |
| CONFIG SET `10001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Slot migration write pause timeout controls how long the source node will pause write operations during slot migration handoff phase. This usually finishes in a few milliseconds, depending on traffic and load. When the source node pauses writes to allow the destination to catch up and take the ownership of the slots, this timeout prevents writes from being blocked indefinitely.

If the destination node fails to complete the slot ownership takeover within this timeout, the source node will resume accepting writes and assume the migration task is failed. This prevents the source node from being permanently blocked if the destination node becomes unresponsive or fails during migration.

If this timeout is set too low, the source may resume writes and assume that the slot migration has failed while the destination is still in the process of draining the replication stream and publishing the configuration update. During this window, writes accepted by the source will not be replicated to the destination; if the destination later publishes the updated config and takes ownership, those writes could be lost. Therefore, avoid setting this timeout too low.

This timeout is specified in milliseconds.

```
cluster-slot-migration-write-pause-timeout 10000
```

</details>

## cluster-slot-stats-enabled

**Windows: ✅ Works**

| | |
|---|---|
| Type | one or more of `no`, `yes`, `cpu`, `net`, `mem` |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ❌ ERR CONFIG SET failed (possibly related to argument 'cluster-slot-stats-enabled') - memory tracking cannot be enabled at runtime | ❌ ERR CONFIG SET failed (possibly related to argument 'cluster-slot-stats-enabled') - memory tracking cannot be enabled at runtime |

<details><summary>Description from redis.conf</summary>

Clusters can be configured to track per-slot resource statistics, which are accessible by the CLUSTER SLOT-STATS command.

By default, the 'cluster-slot-stats-enabled' is disabled, and only 'key-count' is captured. By enabling the 'cluster-slot-stats-enabled' config, the cluster will begin to capture advanced statistics. These statistics can be leveraged to assess general slot usage trends, identify hot / cold slots, migrate slots for a balanced cluster workload, and / or re-write application logic to better utilize slots.

The config accepts multiple values as a space-separated list:

```
  - cpu: Track CPU usage per slot (cpu-usec metric)
  - net: Track network bytes per slot (network-bytes-in, network-bytes-out metrics)
  - mem: Track memory usage per slot (memory-bytes metric)
  - yes: Enable all tracking (equivalent to "cpu net mem")
  - no: Disable all tracking (default)
```

Example: cluster-slot-stats-enabled "cpu net"

Note: Memory tracking (mem) can ONLY be enabled at startup. If you try to enable memory tracking via CONFIG SET when it wasn't enabled at startup, the command will fail. However, you can disable memory tracking at runtime by removing the 'mem' flag. Once disabled, memory tracking cannot be re-enabled without restarting the server.

```
cluster-slot-stats-enabled no
```

</details>
