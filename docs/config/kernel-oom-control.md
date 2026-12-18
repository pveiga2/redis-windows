# Kernel OOM control

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`oom-score-adj`](#oom-score-adj) | ➖ No effect | `no` | yes |
| [`oom-score-adj-values`](#oom-score-adj-values) | ➖ No effect | `0 200 800` | yes |

## oom-score-adj

**Windows: ➖ No effect**

Linux only: the OOM killer setting in `/proc/self/oom_score_adj`, which Redis only implements on Linux (`HAVE_PROC_OOM_SCORE_ADJ` in `src/config.h`). On Windows it is accepted in redis.conf and ignored, while turning it on with CONFIG SET fails with "Failed to set current oom_score_adj" (CI). Windows has no equivalent.

| | |
|---|---|
| Type | one of `no`, `yes`, `relative`, `absolute` |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `no` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ❌ ERR CONFIG SET failed (possibly related to argument 'oom-score-adj') - Failed to set current oom\_score\_adj. Check server logs. | ✅ |

<details><summary>Description from redis.conf</summary>

On Linux, it is possible to hint the kernel OOM killer on what processes should be killed first when out of memory.

Enabling this feature makes Redis actively control the oom\_score\_adj value for all its processes, depending on their role. The default scores will attempt to have background child processes killed before all others, and replicas killed before masters.

Redis supports these options:

no:       Don't make changes to oom-score-adj (default). yes:      Alias to "relative" see below. absolute: Values in oom-score-adj-values are written as is to the kernel. relative: Values are used relative to the initial value of oom\_score\_adj when

```
          the server starts and are then clamped to a range of -1000 to 1000.
          Because typically the initial value is 0, they will often match the
          absolute values.
oom-score-adj no    # active in redis.conf
```

</details>

## oom-score-adj-values

**Windows: ➖ No effect**

Linux only: the OOM killer setting in `/proc/self/oom_score_adj`, which Redis only implements on Linux (`HAVE_PROC_OOM_SCORE_ADJ` in `src/config.h`). On Windows it is accepted in redis.conf and ignored, while turning it on with CONFIG SET fails with "Failed to set current oom_score_adj" (CI). Windows has no equivalent.

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `0 200 800` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |
| Upstream redis.conf sets | `0 200 800` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `0 100 500` | ✅ | ✅ |
| CONFIG SET `0 100 500` | ❌ ERR CONFIG SET failed (possibly related to argument 'oom-score-adj-values') - Failed to set current oom\_score\_adj. Check server logs. | ✅ |

<details><summary>Description from redis.conf</summary>

When oom-score-adj is used, this directive controls the specific values used for master, replica and background child processes. Values range -2000 to 2000 (higher means more likely to be killed).

Unprivileged processes (not root, and without CAP\_SYS\_RESOURCE capabilities) can freely increase their value, but not decrease it below its initial settings. This means that setting oom-score-adj to "relative" and setting the oom-score-adj-values to positive values will always succeed.

```
oom-score-adj-values 0 200 800    # active in redis.conf
```

</details>
