# Lazy freeing

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

Redis has two primitives to delete keys. One is called DEL and is a blocking deletion of the object. It means that the server stops processing new commands in order to reclaim all the memory associated with an object in a synchronous way. If the key deleted is associated with a small object, the time needed in order to execute the DEL command is very small and comparable to most other O(1) or O(log\_N) commands in Redis. However if the key is associated with an aggregated value containing millions of elements, the server can block for a long time (even seconds) in order to complete the operation.

For the above reasons Redis also offers non blocking deletion primitives such as UNLINK (non blocking DEL) and the ASYNC option of FLUSHALL and FLUSHDB commands, in order to reclaim memory in background. Those commands are executed in constant time. Another thread will incrementally free the object in the background as fast as possible.

DEL, UNLINK and ASYNC option of FLUSHALL and FLUSHDB are user-controlled. It's up to the design of the application to understand when it is a good idea to use one or the other. However the Redis server sometimes has to delete keys or flush the whole database as a side effect of other operations. Specifically Redis deletes objects independently of a user call in the following scenarios:

1) On eviction, because of the maxmemory and maxmemory policy configurations,

```
   in order to make room for new data, without going over the specified
   memory limit.
2) Because of expire: when a key with an associated time to live (see the
   EXPIRE command) must be deleted from memory.
3) Because of a side effect of a command that stores data on a key that may
   already exist. For example the RENAME command may delete the old key
   content when it is replaced with another one. Similarly SUNIONSTORE
   or SORT with STORE option may delete existing keys. The SET command
   itself removes any old content of the specified key in order to replace
   it with the specified string.
4) During replication, when a replica performs a full resynchronization with
   its master, the content of the whole database is removed in order to
   load the RDB file just transferred.
```

In all the above cases the default is to delete objects in a blocking way, like if DEL was called. However you can configure each case specifically in order to instead release memory in a non-blocking way like if UNLINK was called, using the following configuration directives.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`lazyfree-lazy-eviction`](#lazyfree-lazy-eviction) | ✅ Works | `no` | yes |
| [`lazyfree-lazy-expire`](#lazyfree-lazy-expire) | ✅ Works | `no` | yes |
| [`lazyfree-lazy-server-del`](#lazyfree-lazy-server-del) | ✅ Works | `no` | yes |
| [`lazyfree-lazy-user-del`](#lazyfree-lazy-user-del) | ✅ Works | `no` | yes |
| [`lazyfree-lazy-user-flush`](#lazyfree-lazy-user-flush) | ✅ Works | `no` | yes |
| [`replica-lazy-flush`](#replica-lazy-flush) | ✅ Works | `no` | yes |

## lazyfree-lazy-eviction

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-eviction no    # active in redis.conf
lazyfree-lazy-expire no    # active in redis.conf
lazyfree-lazy-server-del no    # active in redis.conf
replica-lazy-flush no    # active in redis.conf
```

</details>

## lazyfree-lazy-expire

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-eviction no    # active in redis.conf
lazyfree-lazy-expire no    # active in redis.conf
lazyfree-lazy-server-del no    # active in redis.conf
replica-lazy-flush no    # active in redis.conf
```

</details>

## lazyfree-lazy-server-del

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-eviction no    # active in redis.conf
lazyfree-lazy-expire no    # active in redis.conf
lazyfree-lazy-server-del no    # active in redis.conf
replica-lazy-flush no    # active in redis.conf
```

</details>

## lazyfree-lazy-user-del

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-user-del no    # active in redis.conf
```

</details>

## lazyfree-lazy-user-flush

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-user-flush no    # active in redis.conf
```

</details>

## replica-lazy-flush

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Alias | `slave-lazy-flush` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
lazyfree-lazy-eviction no    # active in redis.conf
lazyfree-lazy-expire no    # active in redis.conf
lazyfree-lazy-server-del no    # active in redis.conf
replica-lazy-flush no    # active in redis.conf
```

</details>
