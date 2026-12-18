# Latency tracking

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`latency-tracking`](#latency-tracking) | ✅ Works | `yes` | yes |
| [`latency-tracking-info-percentiles`](#latency-tracking-info-percentiles) | ✅ Works | `50 99 99.9` | yes |

## latency-tracking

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

The Redis extended latency monitoring tracks the per command latencies and enables exporting the percentile distribution via the INFO latencystats command, and cumulative latency distributions (histograms) via the LATENCY command.

By default, the extended latency monitoring is enabled since the overhead of keeping track of the command latency is very small.

```
latency-tracking yes
```

</details>

## latency-tracking-info-percentiles

**Windows: ✅ Works**

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `50 99 99.9` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `50 99 99.9 99.99` | ✅ | ✅ |
| CONFIG SET `50 99 99.9 99.99` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default the exported latency percentiles via the INFO latencystats command are the p50, p99, and p999.

```
latency-tracking-info-percentiles 50 99 99.9
```

</details>
