# Clients

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`maxclients`](#maxclients) | ⚠️ Works, with caveats | `3168` | yes |

## maxclients

**Windows: ⚠️ Works, with caveats**

Keep it at 2000 or lower: this build serves about 2,040 clients at once, fewer than the 3168 Redis allows. This fork's `redis.conf` and `sentinel.conf` set `maxclients 2000`; without it Redis lowers `maxclients` from 10000 to 3168 at startup, with a warning in the log, because the MSYS2 runtime allows a process 3,200 open files (CONFIG SET above 3168 fails). But in CI the runtime's socket layer refuses the 2,047th connection ("accept: No buffer space available"); Redis drops that connection and keeps serving the others (CI checks "maxclients 10000" and "Many clients at once").

Latency also grows with the number of open connections, because this build's event loop is `select()`: see the PING round trips in the "Many clients at once" details. This fork builds Redis with `-DFD_SETSIZE=4096`. With the MSYS2 default of 1024, which upstream redis-windows builds use, the server crashed in CI at about 1,140 connections.

| | |
|---|---|
| Type | integer, 1 to 2^32-1 |
| Default | `3168` |
| Default on Linux | `10000` |
| Change at runtime | yes, with CONFIG SET |
| This fork's redis.conf sets | `2000` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ reads back `3168` | ✅ |
| Startup with `10001` | ✅ reads back `3168`<br>log: Server can't set maximum open files to 10033 because of OS error: Operation not permitted. | ✅ |
| CONFIG SET `10001` | ❌ ERR CONFIG SET failed (possibly related to argument 'maxclients') - The operating system is not able to handle the specified number of clients, try with 3168 | ✅ |

<details><summary>Description from redis.conf</summary>

Set the max number of connected clients at the same time. By default this limit is set to 10000 clients, however if the Redis server is not able to configure the process file limit to allow for the specified limit the max number of allowed clients is set to the current file limit minus 32 (as Redis reserves a few file descriptors for internal uses).

Once the limit is reached Redis will close all the new connections sending an error 'max number of clients reached'.

IMPORTANT: When Redis Cluster is used, the max number of connections is also shared with the cluster bus: every node in the cluster will use two connections, one incoming and another outgoing. It is important to size the limit accordingly in case of very large clusters.

```
maxclients 10000
```

</details>
