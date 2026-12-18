# Shutdown

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`shutdown-on-sigint`](#shutdown-on-sigint) | ⚠️ Works, with caveats | `default` | yes |
| [`shutdown-on-sigterm`](#shutdown-on-sigterm) | ⚠️ Works, with caveats | `default` | yes |
| [`shutdown-timeout`](#shutdown-timeout) | ✅ Works | `10` | yes |

## shutdown-on-sigint

**Windows: ⚠️ Works, with caveats**

Windows doesn't send SIGINT or SIGTERM to a service, so these rarely apply. RedisService stops Redis with `SHUTDOWN` instead. Stopping the process any other way (Task Manager's End task, `taskkill /F`, `Stop-Process`) ends it at once without saving, where SIGTERM on Linux saves first (CI check "Process stopped without SHUTDOWN").

| | |
|---|---|
| Type | one or more of `default`, `save`, `nosave`, `now`, `force` |
| Default | `default` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `save` | ✅ | ✅ |
| CONFIG SET `save` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When Redis receives a SIGINT or SIGTERM, shutdown is initiated and by default an RDB snapshot is written to disk in a blocking operation if save points are configured. The options used on signaled shutdown can include the following values: default:  Saves RDB snapshot only if save points are configured.

```
          Waits for lagging replicas to catch up.
save:     Forces a DB saving operation even if no save points are configured.
nosave:   Prevents DB saving operation even if one or more save points are configured.
now:      Skips waiting for lagging replicas.
force:    Ignores any errors that would normally prevent the server from exiting.
```

Any combination of values is allowed as long as "save" and "nosave" are not set simultaneously. Example: "nosave force now"

```
shutdown-on-sigint default
shutdown-on-sigterm default
```

</details>

## shutdown-on-sigterm

**Windows: ⚠️ Works, with caveats**

Windows doesn't send SIGINT or SIGTERM to a service, so these rarely apply. RedisService stops Redis with `SHUTDOWN` instead. Stopping the process any other way (Task Manager's End task, `taskkill /F`, `Stop-Process`) ends it at once without saving, where SIGTERM on Linux saves first (CI check "Process stopped without SHUTDOWN").

| | |
|---|---|
| Type | one or more of `default`, `save`, `nosave`, `now`, `force` |
| Default | `default` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `save` | ✅ | ✅ |
| CONFIG SET `save` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When Redis receives a SIGINT or SIGTERM, shutdown is initiated and by default an RDB snapshot is written to disk in a blocking operation if save points are configured. The options used on signaled shutdown can include the following values: default:  Saves RDB snapshot only if save points are configured.

```
          Waits for lagging replicas to catch up.
save:     Forces a DB saving operation even if no save points are configured.
nosave:   Prevents DB saving operation even if one or more save points are configured.
now:      Skips waiting for lagging replicas.
force:    Ignores any errors that would normally prevent the server from exiting.
```

Any combination of values is allowed as long as "save" and "nosave" are not set simultaneously. Example: "nosave force now"

```
shutdown-on-sigint default
shutdown-on-sigterm default
```

</details>

## shutdown-timeout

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

Maximum time to wait for replicas when shutting down, in seconds.

During shut down, a grace period allows any lagging replicas to catch up with the latest replication offset before the master exists. This period can prevent data loss, especially for deployments without configured disk backups.

The 'shutdown-timeout' value is the grace period's duration in seconds. It is only applicable when the instance has replicas. To disable the feature, set the value to 0.

```
shutdown-timeout 10
```

</details>
