# Security Policy

## Versions

Reports are looked at for the [latest release](https://github.com/pveiga2/redis-windows/releases/latest) only. Older releases get no fixes: update to the latest one. New releases, including after an upstream Redis security release, are made on a best-effort basis, with no promise of a fix, a release or a reply within any time.

This policy is not a warranty or a support commitment. The builds are provided "AS IS", without warranties or conditions of any kind and with no claim that they are fit for production, as set out in the [Disclaimer](README.md#disclaimer) and the [LICENSE](LICENSE).

## What to report where

| Problem in | Report to |
|---|---|
| Redis itself (the server, its commands, Lua, replication, persistence and so on) | Upstream Redis, following its [security policy](https://github.com/redis/redis/security/policy). This repository builds the official Redis source and does not change its logic. |
| The Windows packaging: `RedisService.exe`, `RedisManager.exe`, the shipped `redis.conf`, the build scripts, the release workflow or the published files | This repository, as described below. |

If you are not sure which one it is, report it here.

## Reporting a vulnerability

Report it privately with GitHub's [private vulnerability reporting](https://github.com/pveiga2/redis-windows/security/advisories/new) (Security tab > Report a vulnerability). This is the only reporting channel. Please do not open a public issue or pull request for a vulnerability.

Include the release version, Windows version, the steps to reproduce and what an attacker gains. Replies and fixes happen in the private advisory. Once a fixed release is out, the advisory is published.
