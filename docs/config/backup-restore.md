# Backup / restore

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`backup-sealed-ttl`](#backup-sealed-ttl) | ✅ Works | `0` | yes |
| [`backupdirname`](#backupdirname) | ✅ Works | `backupdir` | restart |
| [`preload-file`](#preload-file) | ⚠️ Works, with caveats | `""` | restart |

## backup-sealed-ttl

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

How long Redis keeps a sealed backup before automatically cleaning it up. The value is in seconds. A value of 0 disables automatic cleanup, so the backup files remain pinned until BACKUP CLEANUP is called explicitly.

The default is 0 because the external backup process may need time to upload or copy the sealed files.

```
backup-sealed-ttl 0    # active in redis.conf
```

</details>

## backupdirname

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `backupdir` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `"backupdir"` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-backupdir` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

BACKUP creates a restorable MP-AOF file set under the Redis working directory. The backup directory name is configured by backupdirname. It must be a directory name only, not an absolute path or a nested path. For example, with:

```
  dir /var/lib/redis
  backupdirname backupdir
```

BACKUP writes its files under /var/lib/redis/backupdir.

The directory must be empty when BACKUP START is called. After BACKUP SEAL, the directory contains the immutable BASE, INCR, and manifest files until BACKUP CLEANUP removes them. backupdirname is a startup-only setting and cannot be changed with CONFIG SET.

```
backupdirname "backupdir"    # active in redis.conf
```

</details>

## preload-file

**Windows: ⚠️ Works, with caveats**

The path must be absolute in POSIX form (it has to start with `/`), so on Windows use `/cygdrive/c/...`; `C:/...` is rejected.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | skipped: Unset by default; an empty value is rejected. | skipped: Unset by default; an empty value is rejected. |
| Startup with `<tmp>/preload-test.rdb` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

```
preload-file can load an RDB file, an AOF file, or an AOF manifest and its
referenced files during server startup. The value is specified as
<type>:<path>, where <type> is either rdb or aof.
```

To restore a sealed backup created by BACKUP, specify its manifest:

```
preload-file aof:/tmp/restore-backup/appendonly.aof.manifest
```

To load an RDB file:

```
preload-file rdb:/tmp/backup-to-recover.rdb
```

To load a single AOF file:

```
preload-file aof:/tmp/appendonly.aof
```

When preload-file is set, Redis loads only the specified file or manifest and its associated files. It skips normal appendonlydir and dump.rdb loading even if AOF or RDB persistence is enabled. If the preload target is missing or cannot be loaded, startup aborts.

</details>
