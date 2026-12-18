# Includes

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`include`](#include) | ✅ Works | – | – |

## include

**Windows: ✅ Works**

| | |
|---|---|
| Kind | config file directive (not a CONFIG GET/SET option) |
| What it does | Reads another config file at this point. Wildcards are allowed. |

<details><summary>Description from redis.conf</summary>

Include one or more other config files here.  This is useful if you have a standard template that goes to all Redis servers but also need to customize a few per-server settings.  Include files can include other files, so use this wisely.

Note that option "include" won't be rewritten by command "CONFIG REWRITE" from admin or Redis Sentinel. Since Redis always uses the last processed line as value of a configuration directive, you'd better put includes at the beginning of this file to avoid overwriting config change at runtime.

If instead you are interested in using includes to override configuration options, it is better to use include as the last line.

Included paths may contain wildcards. All files matching the wildcards will be included in alphabetical order. Note that if an include path contains a wildcards but no files match it when the server is started, the include statement will be ignored and no error will be emitted.  It is safe, therefore, to include wildcard files from empty directories.

```
include /path/to/local.conf
include /path/to/other.conf
include /path/to/fragments/*.conf
```

</details>
