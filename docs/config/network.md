# Network

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`bind`](#bind) | ✅ Works | `* -::*` | yes |
| [`bind-source-addr`](#bind-source-addr) | ✅ Works | `""` | yes |
| [`enable-debug-command`](#enable-debug-command) | ✅ Works | `no` | restart |
| [`enable-module-command`](#enable-module-command) | ⚠️ Works, with caveats | `no` | restart |
| [`enable-protected-configs`](#enable-protected-configs) | ✅ Works | `no` | restart |
| [`port`](#port) | ✅ Works | `6379` | yes |
| [`protected-mode`](#protected-mode) | ✅ Works | `yes` | yes |
| [`socket-mark-id`](#socket-mark-id) | ➖ No effect | `0` | restart |
| [`tcp-backlog`](#tcp-backlog) | ⚠️ Works, with caveats | `511` | restart |
| [`tcp-keepalive`](#tcp-keepalive) | ✅ Works | `300` | yes |
| [`timeout`](#timeout) | ✅ Works | `0` | yes |
| [`unixsocket`](#unixsocket) | ⚠️ Works, with caveats | `""` | restart |
| [`unixsocketperm`](#unixsocketperm) | ⚠️ Works, with caveats | `0` | restart |

## bind

**Windows: ✅ Works**

| | |
|---|---|
| Type | special (own syntax, see the description) |
| Default | `* -::*` |
| Change at runtime | yes, with CONFIG SET |
| Notes | takes several values |
| Upstream redis.conf sets | `127.0.0.1 -::1` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | skipped: Not started with the default (every interface): test servers listen on 127.0.0.1 only. | skipped: Not started with the default (every interface): test servers listen on 127.0.0.1 only. |
| Startup with `127.0.0.1 -::1` | ✅ | ✅ |
| CONFIG SET `127.0.0.1 -::1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, if no "bind" configuration directive is specified, Redis listens for connections from all available network interfaces on the host machine. It is possible to listen to just one or multiple selected interfaces using the "bind" configuration directive, followed by one or more IP addresses. Each address can be prefixed by "-", which means that redis will not fail to start if the address is not available. Being not available only refers to addresses that does not correspond to any network interface. Addresses that are already in use will always fail, and unsupported protocols will always BE silently skipped.

Examples:

```
bind 192.168.1.100 10.0.0.1     # listens on two specific IPv4 addresses
bind 127.0.0.1 ::1              # listens on loopback IPv4 and IPv6
bind * -::*                     # like the default, all available interfaces

~~~ WARNING ~~~ If the computer running Redis is directly exposed to the
internet, binding to all the interfaces is dangerous and will expose the
instance to everybody on the internet. So by default we uncomment the
following bind directive, that will force Redis to listen only on the
```

IPv4 and IPv6 (if available) loopback interface addresses (this means Redis will only be able to accept client connections from the same host that it is running on).

IF YOU ARE SURE YOU WANT YOUR INSTANCE TO LISTEN TO ALL THE INTERFACES COMMENT OUT THE FOLLOWING LINE.

You will also need to set a password unless you explicitly disable protected mode. ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~

```
bind 127.0.0.1 -::1    # active in redis.conf
```

</details>

## bind-source-addr

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `127.0.0.1` | ✅ | ✅ |
| CONFIG SET `127.0.0.1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, outgoing connections (from replica to master, from Sentinel to instances, cluster bus, etc.) are not bound to a specific local address. In most cases, this means the operating system will handle that based on routing and the interface through which the connection goes out.

Using bind-source-addr it is possible to configure a specific address to bind to, which may also affect how the connection gets routed.

Example:

```
bind-source-addr 10.0.0.1
```

</details>

## enable-debug-command

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `no`, `yes`, `local` |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis uses default hardened security configuration directives to reduce the attack surface on innocent users. Therefore, several sensitive configuration directives are immutable, and some potentially-dangerous commands are blocked.

Configuration directives that control files that Redis writes to (e.g., 'dir' and 'dbfilename') and that aren't usually modified during runtime are protected by making them immutable.

Commands that can increase the attack surface of Redis and that aren't usually called by users are blocked by default.

These can be exposed to either all connections or just local ones by setting each of the configs listed below to either of these values:

no    - Block for any connection (remain immutable)  
yes   - Allow for any connection (no protection)  
local - Allow only for local connections. Ones originating from the

```
        IPv4 address (127.0.0.1), IPv6 address (::1) or Unix domain sockets.

enable-protected-configs no
enable-debug-command no
enable-module-command no
```

</details>

## enable-module-command

**Windows: ⚠️ Works, with caveats**

No modules ship with this build. Redis 8's bundled modules (JSON, Search, Time Series, probabilistic types) don't build on MSYS2, so this fork builds Redis core only. Vector sets are compiled into the server and work.

| | |
|---|---|
| Type | one of `no`, `yes`, `local` |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis uses default hardened security configuration directives to reduce the attack surface on innocent users. Therefore, several sensitive configuration directives are immutable, and some potentially-dangerous commands are blocked.

Configuration directives that control files that Redis writes to (e.g., 'dir' and 'dbfilename') and that aren't usually modified during runtime are protected by making them immutable.

Commands that can increase the attack surface of Redis and that aren't usually called by users are blocked by default.

These can be exposed to either all connections or just local ones by setting each of the configs listed below to either of these values:

no    - Block for any connection (remain immutable)  
yes   - Allow for any connection (no protection)  
local - Allow only for local connections. Ones originating from the

```
        IPv4 address (127.0.0.1), IPv6 address (::1) or Unix domain sockets.

enable-protected-configs no
enable-debug-command no
enable-module-command no
```

</details>

## enable-protected-configs

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `no`, `yes`, `local` |
| Default | `no` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Redis uses default hardened security configuration directives to reduce the attack surface on innocent users. Therefore, several sensitive configuration directives are immutable, and some potentially-dangerous commands are blocked.

Configuration directives that control files that Redis writes to (e.g., 'dir' and 'dbfilename') and that aren't usually modified during runtime are protected by making them immutable.

Commands that can increase the attack surface of Redis and that aren't usually called by users are blocked by default.

These can be exposed to either all connections or just local ones by setting each of the configs listed below to either of these values:

no    - Block for any connection (remain immutable)  
yes   - Allow for any connection (no protection)  
local - Allow only for local connections. Ones originating from the

```
        IPv4 address (127.0.0.1), IPv6 address (::1) or Unix domain sockets.

enable-protected-configs no
enable-debug-command no
enable-module-command no
```

</details>

## port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `6379` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `6379` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | skipped: The test harness always sets its own port. | skipped: The test harness always sets its own port. |
| Startup with `<port>` | ✅ | ✅ |
| CONFIG SET `<port>` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Accept connections on the specified port, default is 6379 (IANA #815344). If port 0 is specified Redis will not listen on a TCP socket.

```
port 6379    # active in redis.conf
```

By default, TLS/SSL is disabled. To enable it, the "tls-port" configuration directive can be used to define TLS-listening ports. To enable TLS on the default port, use:

```
port 0
tls-port 6379
```

</details>

## protected-mode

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
| Startup with `no` | ✅<br>log: WARNING: Redis does not require authentication. Redis will accept connections from any IP address on the configured network interface. | ✅<br>log: WARNING: Redis does not require authentication. Redis will accept connections from any IP address on the configured network interface. |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Protected mode is a layer of security protection, in order to avoid that Redis instances left open on the internet are accessed and exploited.

When protected mode is on and the default user has no password, the server only accepts local connections from the IPv4 address (127.0.0.1), IPv6 address (::1) or Unix domain sockets.

By default protected mode is enabled. You should disable it only if you are sure you want clients from other hosts to connect to Redis even if no authentication is configured.

```
protected-mode yes    # active in redis.conf
```

</details>

## socket-mark-id

**Windows: ➖ No effect**

`SO_MARK` is Linux-only; on other platforms Redis records the value and skips it (`anetSetSockMarkId` in `src/anet.c`).

| | |
|---|---|
| Type | integer, 0 to 2^32-1 |
| Default | `0` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Apply OS-specific mechanism to mark the listening socket with the specified ID, to support advanced routing and filtering capabilities.

On Linux, the ID represents a connection mark. On FreeBSD, the ID represents a socket cookie ID. On OpenBSD, the ID represents a route table ID.

The default value is 0, which implies no marking is required.

```
socket-mark-id 0
```

</details>

## tcp-backlog

**Windows: ⚠️ Works, with caveats**

Accepted, but Redis can't read the system's backlog limit on Windows, so it won't warn when Windows uses a smaller one (the `somaxconn` check in `src/config.h` is Linux/BSD-only).

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `511` |
| Change at runtime | no, set it in redis.conf and restart |
| Upstream redis.conf sets | `511` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `512` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

TCP listen() backlog.

In high requests-per-second environments you need a high backlog in order to avoid slow clients connection issues. Note that the Linux kernel will silently truncate it to the value of /proc/sys/net/core/somaxconn so make sure to raise both the value of somaxconn and tcp\_max\_syn\_backlog in order to get the desired effect.

```
tcp-backlog 511    # active in redis.conf
```

</details>

## tcp-keepalive

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `300` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `300` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `301` | ✅ | ✅ |
| CONFIG SET `301` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

TCP keepalive.

If non-zero, use SO\_KEEPALIVE to send TCP ACKs to clients in absence of communication. This is useful for two reasons:

1) Detect dead peers.  
2) Force network equipment in the middle to consider the connection to be

```
   alive.
```

On Linux, the specified value (in seconds) is the period used to send ACKs. Note that to close the connection the double of the time is needed. On other kernels the period depends on the kernel configuration.

A reasonable value for this option is 300 seconds, which is the new Redis default starting with Redis 3.2.1.

```
tcp-keepalive 300    # active in redis.conf
```

</details>

## timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `0` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `300` | ✅ | ✅ |
| CONFIG SET `300` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Close the connection after a client is idle for N seconds (0 to disable)

```
timeout 0    # active in redis.conf
```

</details>

## unixsocket

**Windows: ⚠️ Works, with caveats**

Works, but only for programs built on the same MSYS2/Cygwin runtime, such as the bundled `redis-cli -s`. The runtime emulates the socket with a special file, and a native Windows client (.NET's Unix domain socket support, in CI) gets "connection refused". Use TCP on `127.0.0.1` for applications.

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `test-redis.sock` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Unix socket.

Specify the path for the Unix socket that will be used to listen for incoming connections. There is no default, so Redis will not listen on a unix socket when not specified.

```
unixsocket /run/redis.sock
unixsocketperm 700
```

</details>

## unixsocketperm

**Windows: ⚠️ Works, with caveats**

Works, but only for programs built on the same MSYS2/Cygwin runtime, such as the bundled `redis-cli -s`. The runtime emulates the socket with a special file, and a native Windows client (.NET's Unix domain socket support, in CI) gets "connection refused". Use TCP on `127.0.0.1` for applications.

| | |
|---|---|
| Type | integer, 0 to 511, octal |
| Default | `0` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `700` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Unix socket.

Specify the path for the Unix socket that will be used to listen for incoming connections. There is no default, so Redis will not listen on a unix socket when not specified.

```
unixsocket /run/redis.sock
unixsocketperm 700
```

</details>
