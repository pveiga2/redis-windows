# Cluster Docker/NAT support

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`cluster-announce-bus-port`](#cluster-announce-bus-port) | ✅ Works | `0` | yes |
| [`cluster-announce-ip`](#cluster-announce-ip) | ✅ Works | `""` | yes |
| [`cluster-announce-port`](#cluster-announce-port) | ✅ Works | `0` | yes |
| [`cluster-announce-tls-port`](#cluster-announce-tls-port) | ✅ Works | `0` | yes |

## cluster-announce-bus-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In certain deployments, Redis Cluster nodes address discovery fails, because addresses are NAT-ted or because ports are forwarded (the typical case is Docker and other containers).

In order to make Redis Cluster working in such environments, a static configuration where each node knows its public address is needed. The following four options are used for this scope, and are:

\* cluster-announce-ip  
\* cluster-announce-port  
\* cluster-announce-tls-port  
\* cluster-announce-bus-port

Each instructs the node about its address, client ports (for connections without and with TLS) and cluster message bus port. The information is then published in the header of the bus packets so that other nodes will be able to correctly map the address of the node publishing the information.

If tls-cluster is set to yes and cluster-announce-tls-port is omitted or set to zero, then cluster-announce-port refers to the TLS port. Note also that cluster-announce-tls-port has no effect if tls-cluster is set to no.

If the above options are not used, the normal Redis Cluster auto-detection will be used instead.

Note that when remapped, the bus port may not be at the fixed offset of clients port + 10000, so you can specify any port and bus-port depending on how they get remapped. If the bus-port is not set, a fixed offset of 10000 will be used as usual.

Example:

```
cluster-announce-ip 10.1.1.5
cluster-announce-tls-port 6379
cluster-announce-port 0
cluster-announce-bus-port 6380
```

</details>

## cluster-announce-ip

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `10.1.2.3` | ✅ | ✅ |
| CONFIG SET `10.1.2.3` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In certain deployments, Redis Cluster nodes address discovery fails, because addresses are NAT-ted or because ports are forwarded (the typical case is Docker and other containers).

In order to make Redis Cluster working in such environments, a static configuration where each node knows its public address is needed. The following four options are used for this scope, and are:

\* cluster-announce-ip  
\* cluster-announce-port  
\* cluster-announce-tls-port  
\* cluster-announce-bus-port

Each instructs the node about its address, client ports (for connections without and with TLS) and cluster message bus port. The information is then published in the header of the bus packets so that other nodes will be able to correctly map the address of the node publishing the information.

If tls-cluster is set to yes and cluster-announce-tls-port is omitted or set to zero, then cluster-announce-port refers to the TLS port. Note also that cluster-announce-tls-port has no effect if tls-cluster is set to no.

If the above options are not used, the normal Redis Cluster auto-detection will be used instead.

Note that when remapped, the bus port may not be at the fixed offset of clients port + 10000, so you can specify any port and bus-port depending on how they get remapped. If the bus-port is not set, a fixed offset of 10000 will be used as usual.

Example:

```
cluster-announce-ip 10.1.1.5
cluster-announce-tls-port 6379
cluster-announce-port 0
cluster-announce-bus-port 6380
```

</details>

## cluster-announce-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In certain deployments, Redis Cluster nodes address discovery fails, because addresses are NAT-ted or because ports are forwarded (the typical case is Docker and other containers).

In order to make Redis Cluster working in such environments, a static configuration where each node knows its public address is needed. The following four options are used for this scope, and are:

\* cluster-announce-ip  
\* cluster-announce-port  
\* cluster-announce-tls-port  
\* cluster-announce-bus-port

Each instructs the node about its address, client ports (for connections without and with TLS) and cluster message bus port. The information is then published in the header of the bus packets so that other nodes will be able to correctly map the address of the node publishing the information.

If tls-cluster is set to yes and cluster-announce-tls-port is omitted or set to zero, then cluster-announce-port refers to the TLS port. Note also that cluster-announce-tls-port has no effect if tls-cluster is set to no.

If the above options are not used, the normal Redis Cluster auto-detection will be used instead.

Note that when remapped, the bus port may not be at the fixed offset of clients port + 10000, so you can specify any port and bus-port depending on how they get remapped. If the bus-port is not set, a fixed offset of 10000 will be used as usual.

Example:

```
cluster-announce-ip 10.1.1.5
cluster-announce-tls-port 6379
cluster-announce-port 0
cluster-announce-bus-port 6380
```

</details>

## cluster-announce-tls-port

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 65 535 |
| Default | `0` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `1` | ✅ | ✅ |
| CONFIG SET `1` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

In certain deployments, Redis Cluster nodes address discovery fails, because addresses are NAT-ted or because ports are forwarded (the typical case is Docker and other containers).

In order to make Redis Cluster working in such environments, a static configuration where each node knows its public address is needed. The following four options are used for this scope, and are:

\* cluster-announce-ip  
\* cluster-announce-port  
\* cluster-announce-tls-port  
\* cluster-announce-bus-port

Each instructs the node about its address, client ports (for connections without and with TLS) and cluster message bus port. The information is then published in the header of the bus packets so that other nodes will be able to correctly map the address of the node publishing the information.

If tls-cluster is set to yes and cluster-announce-tls-port is omitted or set to zero, then cluster-announce-port refers to the TLS port. Note also that cluster-announce-tls-port has no effect if tls-cluster is set to no.

If the above options are not used, the normal Redis Cluster auto-detection will be used instead.

Note that when remapped, the bus port may not be at the fixed offset of clients port + 10000, so you can specify any port and bus-port depending on how they get remapped. If the bus-port is not set, a fixed offset of 10000 will be used as usual.

Example:

```
cluster-announce-ip 10.1.1.5
cluster-announce-tls-port 6379
cluster-announce-port 0
cluster-announce-bus-port 6380
```

</details>
