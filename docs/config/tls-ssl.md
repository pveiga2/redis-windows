# TLS/SSL

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`tls-auth-clients`](#tls-auth-clients) | ✅ Works | `yes` | yes |
| [`tls-auth-clients-user`](#tls-auth-clients-user) | ✅ Works | `off` | yes |
| [`tls-ca-cert-dir`](#tls-ca-cert-dir) | ✅ Works | `""` | yes |
| [`tls-ca-cert-file`](#tls-ca-cert-file) | ✅ Works | `""` | yes |
| [`tls-cert-file`](#tls-cert-file) | ✅ Works | `""` | yes |
| [`tls-ciphers`](#tls-ciphers) | ✅ Works | `""` | yes |
| [`tls-ciphersuites`](#tls-ciphersuites) | ✅ Works | `""` | yes |
| [`tls-client-cert-file`](#tls-client-cert-file) | ✅ Works | `""` | yes |
| [`tls-client-key-file`](#tls-client-key-file) | ✅ Works | `""` | yes |
| [`tls-client-key-file-pass`](#tls-client-key-file-pass) | ✅ Works | `""` | yes |
| [`tls-cluster`](#tls-cluster) | ✅ Works | `no` | yes |
| [`tls-dh-params-file`](#tls-dh-params-file) | ✅ Works | `""` | yes |
| [`tls-expected-peer-name`](#tls-expected-peer-name) | ✅ Works | `""` | yes |
| [`tls-groups`](#tls-groups) | ✅ Works | `""` | yes |
| [`tls-key-file`](#tls-key-file) | ✅ Works | `""` | yes |
| [`tls-key-file-pass`](#tls-key-file-pass) | ✅ Works | `""` | yes |
| [`tls-port`](#tls-port) | ✅ Works | `0` | yes |
| [`tls-prefer-server-ciphers`](#tls-prefer-server-ciphers) | ✅ Works | `no` | yes |
| [`tls-protocols`](#tls-protocols) | ✅ Works | `""` | yes |
| [`tls-replication`](#tls-replication) | ✅ Works | `no` | yes |
| [`tls-session-cache-size`](#tls-session-cache-size) | ✅ Works | `20480` | yes |
| [`tls-session-cache-timeout`](#tls-session-cache-timeout) | ✅ Works | `300` | yes |
| [`tls-session-caching`](#tls-session-caching) | ✅ Works | `yes` | yes |

## tls-auth-clients

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `no`, `yes`, `optional` |
| Default | `yes` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `no` | ✅ | ✅ |
| CONFIG SET `no` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, clients (including replica servers) on a TLS port are required to authenticate using valid client side certificates.

If "no" is specified, client certificates are not required and not accepted. If "optional" is specified, client certificates are accepted and must be valid if provided, but are not required.

This directive governs the client port only. The Redis Cluster bus always requires the peer to present a certificate that verifies against the configured CA, in both the accepting and the connecting direction, so relaxing this setting cannot weaken the cluster bus. See "tls-cluster" below, and "cluster-bus-port-protected-mode" in the REDIS CLUSTER section.

```
tls-auth-clients no
tls-auth-clients optional
```

</details>

## tls-auth-clients-user

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `CN`, `off` |
| Default | `off` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `CN` | ✅ | ✅ |
| CONFIG SET `CN` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Automatically authenticate TLS clients as Redis users based on their certificates.

If set to a field like "CN", the server will extract the corresponding field from the client's TLS certificate and attempt to find a Redis user with the same name. If a matching user is found, the client is automatically authenticated as that user during the TLS handshake. If no matching user is found, the client is connected as the unauthenticated default user. Set to "off" to disable automatic user authentication via certificate fields.

Supported values: CN, off. Default: off.

Matches certificate CN to Redis username (exact match only). Example: Cert CN=myapp -&gt; authenticates as user "myapp"

```
tls-auth-clients-user CN
```

</details>

## tls-ca-cert-dir

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a CA certificate(s) bundle or directory to authenticate TLS/SSL clients and peers.  Redis requires an explicit configuration of at least one of these, and will not implicitly use the system wide configuration.

```
tls-ca-cert-file ca.crt
tls-ca-cert-dir /etc/ssl/certs
```

</details>

## tls-ca-cert-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/ca.crt` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/ca.crt` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a CA certificate(s) bundle or directory to authenticate TLS/SSL clients and peers.  Redis requires an explicit configuration of at least one of these, and will not implicitly use the system wide configuration.

```
tls-ca-cert-file ca.crt
tls-ca-cert-dir /etc/ssl/certs
```

</details>

## tls-cert-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/redis.crt` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/redis.crt` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a X.509 certificate and private key to use for authenticating the server to connected clients, masters or cluster peers.  These files should be PEM formatted.

```
tls-cert-file redis.crt
tls-key-file redis.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-key-file-pass secret
```

</details>

## tls-ciphers

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `DEFAULT` | ✅ | ✅ |
| CONFIG SET `DEFAULT` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure allowed ciphers.  See the ciphers(1ssl) manpage for more information about the syntax of this string.

Note: this configuration applies only to &lt;= TLSv1.2.

```
tls-ciphers DEFAULT:!MEDIUM
```

</details>

## tls-ciphersuites

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `TLS_AES_256_GCM_SHA384` | ✅ | ✅ |
| CONFIG SET `TLS_AES_256_GCM_SHA384` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure allowed TLSv1.3 ciphersuites.  See the ciphers(1ssl) manpage for more information about the syntax of this string, and specifically for TLSv1.3 ciphersuites.

```
tls-ciphersuites TLS_CHACHA20_POLY1305_SHA256
```

</details>

## tls-client-cert-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/redis.crt` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/redis.crt` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Normally Redis uses the same certificate for both server functions (accepting connections) and client functions (replicating from a master, establishing cluster bus connections, etc.).

Sometimes certificates are issued with attributes that designate them as client-only or server-only certificates. In that case it may be desired to use different certificates for incoming (server) and outgoing (client) connections. To do that, use the following directives:

```
tls-client-cert-file client.crt
tls-client-key-file client.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-client-key-file-pass secret
```

</details>

## tls-client-key-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/redis.key` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/redis.key` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Normally Redis uses the same certificate for both server functions (accepting connections) and client functions (replicating from a master, establishing cluster bus connections, etc.).

Sometimes certificates are issued with attributes that designate them as client-only or server-only certificates. In that case it may be desired to use different certificates for incoming (server) and outgoing (client) connections. To do that, use the following directives:

```
tls-client-cert-file client.crt
tls-client-key-file client.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-client-key-file-pass secret
```

</details>

## tls-client-key-file-pass

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | sensitive (hidden from logs) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test-secret` | ✅ | ✅ |
| CONFIG SET `guide-test-secret` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Normally Redis uses the same certificate for both server functions (accepting connections) and client functions (replicating from a master, establishing cluster bus connections, etc.).

Sometimes certificates are issued with attributes that designate them as client-only or server-only certificates. In that case it may be desired to use different certificates for incoming (server) and outgoing (client) connections. To do that, use the following directives:

```
tls-client-cert-file client.crt
tls-client-key-file client.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-client-key-file-pass secret
```

</details>

## tls-cluster

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Enabling the following directive is what authenticates the Redis Cluster bus: every cluster bus peer then has to present a certificate that verifies against the configured CA. Note that, by default, a cluster node refuses to start with an unauthenticated bus: either enable it here or acknowledge the unauthenticated bus with "cluster-bus-port-protected-mode no". See the REDIS CLUSTER section.

```
tls-cluster yes
```

</details>

## tls-dh-params-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/redis.dh` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/redis.dh` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a DH parameters file to enable Diffie-Hellman (DH) key exchange, required by older versions of OpenSSL (&lt;3.0). Newer versions do not require this configuration and recommend against it.

```
tls-dh-params-file redis.dh
```

</details>

## tls-expected-peer-name

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test` | ✅ | ✅ |
| CONFIG SET `guide-test` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Verify the peer certificate's identity on server-to-server TLS connections.

By default, TLS validates only that a peer certificate chains to the trusted CA (tls-ca-cert-file / tls-ca-cert-dir); it does NOT check that the certificate belongs to the specific peer being contacted. This is safe when the CA is a dedicated, per-cluster CA, because every certificate it signs necessarily belongs to one of your own nodes. If instead you use a shared, organizational, or public CA, any holder of a certificate signed by that CA could impersonate a master/peer (for replication, cluster bus, or MIGRATE connections).

When set, tls-expected-peer-name additionally requires the peer certificate to carry one of the given names in its Subject Alternative Name (SAN) field (or CN as a fallback). Issue every node's certificate with a shared cluster-identity SAN and set this to that name; a certificate from the same CA that lacks the name is then rejected. The name is taken from this local configuration only — never from the address dialed or from data received over the wire.

The check applies to BOTH directions of server-to-server TLS: outbound connections (the peer's server certificate is verified) and inbound cluster-bus connections (the connecting peer's client certificate is verified). Because a node's outbound/client certificate is now verified by its peers, that identity SAN must be present on whatever certificate the node presents as a client, i.e. on tls-client-cert-file (or on tls-cert-file when no separate client cert is configured), in addition to its server certificate.

Multiple names may be given as a single space-separated value (quote it); a match against any one of them succeeds.

Only DNS names are accepted; an IP address is rejected when the configuration is loaded or set. This option names peers by stable DNS identities, and OpenSSL holds a single expected IP address that must match in addition to any host names, which does not fit a list where any entry may match. To verify an instance by its address, use Sentinel's tls-verify-hostnames or the identity check redis-cli and redis-benchmark perform by default.

Wildcards are matched from the certificate, not from this option: a certificate whose SAN is a full-label wildcard (e.g. "\*.example.com") matches a concrete name configured here (e.g. "node.example.com"), while a partial-label wildcard in the certificate (e.g. "f\*.example.com") never matches. Configuring a wildcard as the expected name does not perform wildcard matching.

A name beginning with a dot (e.g. ".example.com") is NOT a host name. OpenSSL treats it as a parent domain: it accepts any subdomain at ANY depth (node.example.com, a.b.example.com, ...) and does not accept example.com itself. A short suffix is correspondingly broad: ".com" accepts every name in that TLD, which under a shared or public CA is close to accepting any CA-signed certificate. This is a legitimate pattern, but much wider than pinning explicit hosts, so a warning is logged reporting how many such entries are configured, at startup and on CONFIG SET. Prefer explicit host names, a deeper parent (".dc1.example.com"), or several space-separated names.

This does not affect ordinary client connections to the data port, whose identity/authorization is handled by AUTH/ACL (and optionally tls-auth-clients-user). Default: unset (no peer-name check).

```
tls-expected-peer-name node.my-redis-cluster.example.com
```

</details>

## tls-groups

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `P-256:P-384` | ✅ | ✅ |
| CONFIG SET `P-256:P-384` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure TLS group preferences. See the SSL\_CTX\_set1\_groups\_list(3ssl) manpage for more information about the syntax of this string.

```
tls-groups prime256v1
```

</details>

## tls-key-file

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | re-read on change (file contents may change) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<tmp>/tls/redis.key` | ✅ | ✅ |
| CONFIG SET `<tmp>/tls/redis.key` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a X.509 certificate and private key to use for authenticating the server to connected clients, masters or cluster peers.  These files should be PEM formatted.

```
tls-cert-file redis.crt
tls-key-file redis.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-key-file-pass secret
```

</details>

## tls-key-file-pass

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |
| Notes | sensitive (hidden from logs) |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `guide-test-secret` | ✅ | ✅ |
| CONFIG SET `guide-test-secret` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Configure a X.509 certificate and private key to use for authenticating the server to connected clients, masters or cluster peers.  These files should be PEM formatted.

```
tls-cert-file redis.crt
tls-key-file redis.key
```

If the key file is encrypted using a passphrase, it can be included here as well.

```
tls-key-file-pass secret
```

</details>

## tls-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<port>` | ✅ | ✅ |
| CONFIG SET `<port>` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, TLS/SSL is disabled. To enable it, the "tls-port" configuration directive can be used to define TLS-listening ports. To enable TLS on the default port, use:

```
port 0
tls-port 6379
```

</details>

## tls-prefer-server-ciphers

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

When choosing a cipher, use the server's preference instead of the client preference. By default, the server follows the client's preference.

```
tls-prefer-server-ciphers yes
```

</details>

## tls-protocols

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `TLSv1.2 TLSv1.3` | ✅ | ✅ |
| CONFIG SET `TLSv1.2 TLSv1.3` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, only TLSv1.2 and TLSv1.3 are enabled and it is highly recommended that older formally deprecated versions are kept disabled to reduce the attack surface. You can explicitly specify TLS versions to support. Allowed values are case insensitive and include "TLSv1", "TLSv1.1", "TLSv1.2", "TLSv1.3" (OpenSSL &gt;= 1.1.1) or any combination. To enable only TLSv1.2 and TLSv1.3, use:

```
tls-protocols "TLSv1.2 TLSv1.3"
```

</details>

## tls-replication

**Windows: ✅ Works**

| | |
|---|---|
| Type | bool |
| Default | `no` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `yes` | ✅ | ✅ |
| CONFIG SET `yes` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

By default, a Redis replica does not attempt to establish a TLS connection with its master.

Use the following directive to enable TLS on replication links.

```
tls-replication yes
```

</details>

## tls-session-cache-size

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `20480` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `<port>` | ✅ | ✅ |
| CONFIG SET `<port>` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Change the default number of TLS sessions cached. A zero value sets the cache to unlimited size. The default size is 20480.

```
tls-session-cache-size 5000
```

</details>

## tls-session-cache-timeout

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^31-1 |
| Default | `300` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `301` | ✅ | ✅ |
| CONFIG SET `301` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Change the default timeout of cached TLS sessions. The default timeout is 300 seconds.

```
tls-session-cache-timeout 60
```

</details>

## tls-session-caching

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

By default, TLS session caching is enabled to allow faster and less expensive reconnections by clients that support it. Use the following directive to disable caching. This disables the server side session cache only: session tickets, which carry the session state to the client, are still issued and accepted, so clients that support them keep resuming sessions. A session is resumed only on a connection with the same client certificate requirements as the one it was established on. With caching enabled, cached sessions and tickets alike expire after tls-session-cache-timeout; with caching disabled, a ticket is valid for OpenSSL's default of two hours.

```
tls-session-caching no
```

</details>
