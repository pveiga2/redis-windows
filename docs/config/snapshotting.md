# Snapshotting

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`dbfilename`](#dbfilename) | ✅ Works | `dump.rdb` | yes |
| [`dir`](#dir) | ⚠️ Works, with caveats | start folder | yes |
| [`rdb-del-sync-files`](#rdb-del-sync-files) | ✅ Works | `no` | yes |
| [`rdbchecksum`](#rdbchecksum) | ✅ Works | `yes` | restart |
| [`rdbcompression`](#rdbcompression) | ✅ Works | `yes` | yes |
| [`sanitize-dump-payload`](#sanitize-dump-payload) | ✅ Works | `no` | yes |
| [`save`](#save) | ⚠️ Works, with caveats | `3600 1 300 100 60 10000` | yes |
| [`stop-writes-on-bgsave-error`](#stop-writes-on-bgsave-error) | ✅ Works | `yes` | yes |

## dbfilename

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `dump.rdb` |
| Change at runtime | yes, with CONFIG SET |
| Notes | protected (needs enable-protected-configs to change at runtime) |
| Upstream redis.conf sets | `dump.rdb` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-dump.rdb` | ✅ | ✅ |
| CONFIG SET `test-dump.rdb` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

The filename where to dump the DB

```
dbfilename dump.rdb    # active in redis.conf
```

</details>

## dir

**Windows: ⚠️ Works, with caveats**

Write paths in a spelling the MSYS2 runtime understands: "Path spellings on Windows" in the guide's README lists which ones CI found to work. Relative paths are relative to the working folder (the program folder under RedisService).

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | the folder redis-server was started in |
| Change at runtime | yes, with CONFIG SET |
| Notes | protected (needs enable-protected-configs to change at runtime), can't be changed while loading data |
| Upstream redis.conf sets | `./` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ reads back `<tmp>/default-dir` | ✅ reads back `<tmp>/default-dir` |
| Startup with `test-dir` | ✅ reads back `<tmp>/test-dir/test-dir` | ✅ reads back `<tmp>/test-dir/test-dir` |
| CONFIG SET `test-dir` | ✅ reads back `<tmp>/runtime/test-dir` | ✅ reads back `<tmp>/runtime/test-dir` |

<details><summary>Description from redis.conf</summary>

The working directory.

The DB will be written inside this directory, with the filename specified above using the 'dbfilename' configuration directive.

The Append Only File will also be created inside this directory.

Note that you must specify a directory here, not a file name.

```
dir ./    # active in redis.conf
```

</details>

## rdb-del-sync-files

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

Remove RDB files used by replication in instances without persistence enabled. By default this option is disabled, however there are environments where for regulations or other security concerns, RDB files persisted on disk by masters in order to feed replicas, or stored on disk by replicas in order to load them for the initial synchronization, should be deleted ASAP. Note that this option ONLY WORKS in instances that have both AOF and RDB persistence disabled, otherwise is completely ignored.

An alternative (and sometimes better) way to obtain the same effect is to use diskless replication on both master and replicas instances. However in the case of replicas, diskless is not always an option.

```
rdb-del-sync-files no    # active in redis.conf
```

</details>

## rdbchecksum

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `yes` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `yes` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Since version 5 of RDB a CRC64 checksum is placed at the end of the file. This makes the format more resistant to corruption but there is a performance hit to pay (around 10%) when saving and loading RDB files, so you can disable it for maximum performances.

RDB files created with checksum disabled have a checksum of zero that will tell the loading code to skip the check.

```
rdbchecksum yes    # active in redis.conf
```

</details>

## rdbcompression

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

Compress string objects using LZF when dump .rdb databases? By default compression is enabled as it's almost always a win. If you want to save some CPU in the saving child set it to 'no' but the dataset will likely be bigger if you have compressible values or keys.

```
rdbcompression yes    # active in redis.conf
```

</details>

## sanitize-dump-payload

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `no`, `yes`, `clients` |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Notes | debug |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Enables or disables full sanitization checks for ziplist and listpack etc when loading an RDB or RESTORE payload. This reduces the chances of a assertion or crash later on while processing commands. Options:

```
  no         - Never perform full sanitization
  yes        - Always perform full sanitization
  clients    - Perform full sanitization only for user connections.
               Excludes: RDB files, RESTORE commands received from the master
               connection, and client connections which have the
               skip-sanitize-payload ACL flag.
```

The default should be 'clients' but since it currently affects cluster resharding via MIGRATE, it is temporarily set to 'no' by default.

```
sanitize-dump-payload no
```

</details>

## save

**Windows: ⚠️ Works, with caveats**

Background saves work: the MSYS2 runtime emulates `fork()` (CI check "BGSAVE, AOF rewrite, reload"). The emulation copies the parent process, so a save of a large data set takes longer and needs more memory than on Linux. Test with production-sized data.

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `3600 1 300 100 60 10000` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `900 1 300 10` | ✅ | ✅ |
| CONFIG SET `900 1 300 10` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Save the DB to disk.

```
save <seconds> <changes> [<seconds> <changes> ...]
```

Redis will save the DB if the given number of seconds elapsed and it surpassed the given number of write operations against the DB.

Snapshotting can be completely disabled with a single empty string argument as in following example:

```
save ""
```

Unless specified otherwise, by default Redis will save the DB:

```
  * After 3600 seconds (an hour) if at least 1 change was performed
  * After 300 seconds (5 minutes) if at least 100 changes were performed
  * After 60 seconds if at least 10000 changes were performed
```

You can set these explicitly by uncommenting the following line.

```
save 3600 1 300 100 60 10000
```

</details>

## stop-writes-on-bgsave-error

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

By default Redis will stop accepting writes if RDB snapshots are enabled (at least one save point) and the latest background save failed. This will make the user aware (in a hard way) that data is not persisting on disk properly, otherwise chances are that no one will notice and some disaster will happen.

If the background saving process will start working again Redis will automatically allow writes again.

However if you have setup your proper monitoring of the Redis server and persistence, you may want to disable this feature so that Redis will continue to work as usual even if there are problems with disk, permissions, and so forth.

```
stop-writes-on-bgsave-error yes    # active in redis.conf
```

</details>
