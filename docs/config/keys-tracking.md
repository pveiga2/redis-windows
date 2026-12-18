# Keys tracking

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`tracking-table-max-keys`](#tracking-table-max-keys) | ✅ Works | `1000000` | yes |

## tracking-table-max-keys

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `1000000` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1000001` | ✅ | ✅ |
| CONFIG SET `1000001` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis implements server assisted support for client side caching of values. This is implemented using an invalidation table that remembers, using a radix key indexed by key name, what clients have which keys. In turn this is used in order to send invalidation messages to clients. Please check this page to understand more about the feature:

```
  https://redis.io/docs/latest/develop/use/client-side-caching/
```

When tracking is enabled for a client, all the read only queries are assumed to be cached: this will force Redis to store information in the invalidation table. When keys are modified, such information is flushed away, and invalidation messages are sent to the clients. However if the workload is heavily dominated by reads, Redis could use more and more memory in order to track the keys fetched by many clients.

For this reason it is possible to configure a maximum fill value for the invalidation table. By default it is set to 1M of keys, and once this limit is reached, Redis will start to evict keys in the invalidation table even if they were not modified, just to reclaim memory: this will in turn force the clients to invalidate the cached values. Basically the table maximum size is a trade off between the memory you want to spend server side to track information about who cached what, and the ability of clients to retain cached objects in memory.

If you set the value to 0, it means there are no limits, and Redis will retain as many keys as needed in the invalidation table. In the "stats" INFO section, you can find information about the number of keys in the invalidation table at every given moment.

Note: when key tracking is used in broadcasting mode, no memory is used in the server side so this setting is useless.

```
tracking-table-max-keys 1000000
```

</details>
