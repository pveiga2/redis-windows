# Modules

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`loadmodule`](#loadmodule) | ⚠️ Works, with caveats | – | – |

## loadmodule

**Windows: ⚠️ Works, with caveats**

No modules ship with this build. Redis 8's bundled modules (JSON, Search, Time Series, probabilistic types) don't build on MSYS2, so this fork builds Redis core only. Vector sets are compiled into the server and work.

| | |
|---|---|
| Kind | config file directive (not a CONFIG GET/SET option) |
| What it does | Loads a module at startup (path plus optional arguments). |
| Upstream redis.conf sets | `./modules/redisbloom/redisbloom.so`, `./modules/redisearch/redisearch.so`, `./modules/redisjson/rejson.so`, `./modules/redistimeseries/redistimeseries.so` |

<details><summary>Description from redis.conf</summary>

Load modules at startup. If the server is not able to load modules it will abort. It is possible to use multiple loadmodule directives.

```
loadmodule /path/to/my_module.so
loadmodule /path/to/other_module.so
loadmodule /path/to/args_module.so [arg [arg ...]]
```

&gt;&gt;&gt; BEGIN: loadmodule paths (replaced by make deploy) &lt;&lt;&lt;

```
loadmodule ./modules/redisbloom/redisbloom.so    # active in redis.conf
loadmodule ./modules/redisearch/redisearch.so    # active in redis.conf
loadmodule ./modules/redisjson/rejson.so    # active in redis.conf
loadmodule ./modules/redistimeseries/redistimeseries.so    # active in redis.conf
<<< END: loadmodule paths <<<
```

</details>
