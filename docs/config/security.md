# Security

Part of the [Redis 8.12.2 configuration guide for Windows](README.md). Descriptions are quoted from the redis.conf that ships with Redis 8.12.2.

Warning: since Redis is pretty fast, an outside user can try up to 1 million passwords per second against a modern box. This means that you should use very strong passwords, otherwise they will be very easy to break. Note that because the password is really a shared secret between the client and the server, and should not be memorized by any human, the password can be easily a long string from /dev/urandom or whatever, so by using a long and unguessable password no brute force attack will be possible.

| Option | Windows | Default | Runtime change |
|---|---|---|---|
| [`acl-pubsub-default`](#acl-pubsub-default) | ✅ Works | `resetchannels` | yes |
| [`aclfile`](#aclfile) | ✅ Works | `""` | restart |
| [`acllog-max-len`](#acllog-max-len) | ✅ Works | `128` | yes |
| [`requirepass`](#requirepass) | ✅ Works | `""` | yes |
| [`rename-command`](#rename-command) | ✅ Works | – | – |
| [`user`](#user) | ✅ Works | – | – |

## acl-pubsub-default

**Windows: ✅ Works**

| | |
|---|---|
| Type | one of `allchannels`, `resetchannels` |
| Default | `resetchannels` |
| Change at runtime | yes, with CONFIG SET |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `allchannels` | ✅ | ✅ |
| CONFIG SET `allchannels` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

New users are initialized with restrictive permissions by default, via the equivalent of this ACL rule 'off resetkeys -@all'. Starting with Redis 6.2, it is possible to manage access to Pub/Sub channels with ACL rules as well. The default Pub/Sub channels permission if new users is controlled by the

```
acl-pubsub-default configuration directive, which accepts one of these values:

allchannels: grants access to all Pub/Sub channels
resetchannels: revokes access to all Pub/Sub channels
```

From Redis 7.0, acl-pubsub-default defaults to 'resetchannels' permission.

```
acl-pubsub-default resetchannels
```

</details>

## aclfile

**Windows: ✅ Works**

| | |
|---|---|
| Type | string |
| Default | `""` |
| Change at runtime | no, set it in redis.conf and restart |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `users.acl` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

Using an external ACL file

Instead of configuring users here in this file, it is possible to use a stand-alone file just listing users. The two methods cannot be mixed: if you configure users here and at the same time you activate the external ACL file, the server will refuse to start.

The format of the external ACL user file is exactly the same as the format that is used inside redis.conf to describe users.

```
aclfile /etc/redis/users.acl
```

</details>

## acllog-max-len

**Windows: ✅ Works**

| | |
|---|---|
| Type | integer, 0 to 2^63-1 |
| Default | `128` |
| Change at runtime | yes, with CONFIG SET |
| Upstream redis.conf sets | `128` |

| Check | Windows | Linux |
|---|---|---|
| Startup with the default | ✅ | ✅ |
| Startup with `129` | ✅ | ✅ |
| CONFIG SET `129` | ✅ | ✅ |

<details><summary>Description from redis.conf</summary>

ACL LOG

The ACL Log tracks failed commands and authentication events associated with ACLs. The ACL Log is useful to troubleshoot failed commands blocked by ACLs. The ACL Log is stored in memory. You can reclaim memory with ACL LOG RESET. Define the maximum entry length of the ACL Log below.

```
acllog-max-len 128    # active in redis.conf
```

</details>

## requirepass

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

IMPORTANT NOTE: starting with Redis 6 "requirepass" is just a compatibility layer on top of the new ACL system. The option effect will be just setting the password for the default user. Clients will still authenticate using AUTH &lt;password&gt; as usually, or more explicitly with AUTH default &lt;password&gt; if they follow the new protocol: both will work.

The requirepass is not compatible with aclfile option and the ACL LOAD command, these will cause requirepass to be ignored.

```
requirepass foobared
```

</details>

## rename-command

**Windows: ✅ Works**

| | |
|---|---|
| Kind | config file directive (not a CONFIG GET/SET option) |
| What it does | Renames a command, or removes it when renamed to "". |

<details><summary>Description from redis.conf</summary>

Command renaming (DEPRECATED).

------------------------------------------------------------------------ WARNING: avoid using this option if possible. Instead use ACLs to remove commands from the default user, and put them only in some admin user you create for administrative purposes. ------------------------------------------------------------------------

It is possible to change the name of dangerous commands in a shared environment. For instance the CONFIG command may be renamed into something hard to guess so that it will still be available for internal-use tools but not available for general clients.

Example:

```
rename-command CONFIG b840fc02d524045429941cc15f59e41cb7be6c52
```

It is also possible to completely kill a command by renaming it into an empty string:

```
rename-command CONFIG ""
```

Please note that changing the name of commands that are logged into the AOF file or transmitted to replicas may cause problems.

</details>

## user

**Windows: ✅ Works**

| | |
|---|---|
| Kind | config file directive (not a CONFIG GET/SET option) |
| What it does | Defines an ACL user, using the same rules as ACL SETUSER. |
