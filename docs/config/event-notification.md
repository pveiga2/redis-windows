# Event notification

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`notify-keyspace-events`](#notify-keyspace-events) | ✅ Works | `""` | yes |

## notify-keyspace-events

**Windows: ✅ Works**

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `""` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `KEA` | ✅ reads back `AKE` | ✅ reads back `AKE` |
| CONFIG SET `KEA` | ✅ reads back `AKE` | ✅ reads back `AKE` |

<details><summary>Description from redis.conf</summary>

Redis can notify Pub/Sub clients about events happening in the key space. This feature is documented at https://redis.io/docs/latest/develop/use/keyspace-notifications/

For instance if keyspace events notification is enabled, and a client performs a DEL operation on key "foo" stored in the Database 0, two messages will be published via Pub/Sub:

PUBLISH \_\_keyspace@0\_\_:foo del PUBLISH \_\_keyevent@0\_\_:del foo

It is possible to select the events that Redis will notify among a set of classes. Every class is identified by a single character:

K     Keyspace events, published with \_\_keyspace@&lt;db&gt;\_\_ prefix. E     Keyevent events, published with \_\_keyevent@&lt;db&gt;\_\_ prefix. g     Generic commands (non-type specific) like DEL, EXPIRE, RENAME, ... $     String commands b     Bitmap commands on native bitmaps (string bitmaps use '$') l     List commands s     Set commands h     Hash commands z     Sorted set commands x     Expired events (events generated every time a key expires) e     Evicted events (events generated when a key is evicted for maxmemory) n     New key events (Note: not included in the 'A' class) t     Stream commands a     Array commands d     Module key type events m     Key-miss events (Note: It is not included in the 'A' class) o     Overwritten events generated every time a key is overwritten.

```
       (Note: not included in the 'A' class)
 c     Type-changed events generated every time a key's type changes
       (Note: not included in the 'A' class)
 S     Subkeyspace events, published with __subkeyspace@<db>__:<key> prefix.
 T     Subkeyevent events, published with __subkeyevent@<db>__:<event> prefix.
 I     Subkeyspaceitem events, published per subkey with
       __subkeyspaceitem@<db>__:<key>\n<subkey> prefix.
 V     Subkeyspaceevent events, published with
       __subkeyspaceevent@<db>__:<event>|<key> prefix.
 A     Alias for g$lshzxetdba, so that the "AKE" string means all the events
       except key-miss, new key, overwritten and type-changed.

 The "notify-keyspace-events" takes as argument a string that is composed
 of zero or multiple characters. The empty string means that notifications
 are disabled.

 Example: to enable list and generic events, from the point of view of the
          event name, use:

 notify-keyspace-events Elg

 Example 2: to get the stream of the expired keys subscribing to channel
            name __keyevent@0__:expired use:

 notify-keyspace-events Ex

 By default all notifications are disabled because most users don't need
 this feature and the feature has some overhead. Note that if you don't
 specify at least one of K or E, no events will be delivered.
notify-keyspace-events ""    # active in redis.conf
```

</details>
