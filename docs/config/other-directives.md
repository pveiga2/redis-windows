# Other directives

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`sentinel`](#sentinel) | ✅ Works | – | – |

## sentinel

**Windows: ✅ Works**

| | |
|---|---|
| Kind | config file directive (not a CONFIG GET/SET option) |
| What it does | Sentinel settings; only valid when started in Sentinel mode. |
