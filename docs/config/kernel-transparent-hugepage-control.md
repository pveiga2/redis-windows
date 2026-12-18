# Kernel transparent hugepage control

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

Usually the kernel Transparent Huge Pages control is set to "madvise" or "never" by default (/sys/kernel/mm/transparent\_hugepage/enabled), in which case this config has no effect. On systems in which it is set to "always", redis will attempt to disable it specifically for the redis process in order to avoid latency problems specifically with fork(2) and CoW. If for some reason you prefer to keep it enabled, you can set this config to "no" and the kernel global to "always".

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`disable-thp`](#disable-thp) | ➖ No effect | `yes` | restart |

## disable-thp

**Windows: ➖ No effect**

Transparent huge pages are a Linux kernel feature; the code that turns them off is Linux-only.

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

```
disable-thp yes    # active in redis.conf
```

</details>
