# Redis for Windows

[![Release](https://img.shields.io/github/v/release/pveiga2/redis-windows)](https://github.com/pveiga2/redis-windows/releases)

基于官方 Redis 源码编译的 Windows 版本。

> [!WARNING]
> **非官方构建，不提供任何担保，不声明适用于生产环境。** 本项目的所有内容均按“原样”（AS IS）提供，依据 [Apache License 2.0](LICENSE)，不附带任何明示或暗示的担保或条件。维护者不声明这些构建适用于生产环境或任何其他用途，也不对使用它们造成的任何损失或损害承担责任或义务。无论是否用于生产环境，使用与否均由您自行决定并自担风险。详见[免责声明](#免责声明)。

## 快速开始

```cmd
# 下载解压后，直接运行
redis-server.exe redis.conf

# 或使用 RedisService（推荐）
RedisService.exe run --foreground
```

## 使用方式

### 方式一：RedisService.exe（推荐）

自动处理路径转换，支持 Windows 原生路径。

```cmd
# 前台运行
RedisService.exe run --foreground --port 6379 --dir C:\redis-data

# 安装为 Windows 服务
RedisService.exe install -c C:\config\redis.conf --dir D:\data\redis --port 6379
net start Redis

# 卸载服务
RedisService.exe uninstall
```

### 方式二：redis-server.exe（直接运行）

**重要：** 此版本使用 MSYS2 运行时，命令行路径必须使用 Cygwin 风格的 `/cygdrive/<盘符>/` 格式。

```cmd
# ✅ 正确 - Cygwin 路径格式
redis-server.exe /cygdrive/c/config/redis.conf --dir /cygdrive/d/data --port 6379

# ❌ 错误 - Windows 路径不支持
redis-server.exe C:\config\redis.conf --dir D:\data
```

**路径转换规则：**

| Windows | Cygwin |
|---------|--------|
| `C:\path` | `/cygdrive/c/path` |
| `D:\path` | `/cygdrive/d/path` |
| `.\data` | `./data`（相对路径直接使用） |

**配置文件中：** 可直接使用 Windows 风格的正斜杠路径。

```conf
# redis.conf 中推荐写法
dir C:/redis/data
logfile C:/redis/logs/redis.log
```

## RedisService 命令参考

```cmd
RedisService.exe [command] [options]

Commands:
  install       安装为 Windows 服务
  uninstall     卸载 Windows 服务
  run           运行 Redis（默认）

Options:
  -c, --config <FILE>      配置文件路径
  --port <PORT>            端口号
  --dir <DIRECTORY>        数据目录
  --loglevel <LEVEL>       日志级别 (debug/verbose/notice/warning)
  --shutdown-timeout <SEC> 停止时等待 Redis 保存并退出的秒数（默认: 60）
  -f, --foreground         前台运行
  --service-name <NAME>    服务名称（默认: Redis）
  --start-mode <MODE>      启动类型 (auto/manual)
  -h, --help               显示帮助
  -v, --version            显示版本
```

## 跨分区/跨目录配置

配置文件、数据目录、程序可位于任意位置：

```cmd
# 程序: C:\redis\RedisService.exe
# 配置: D:\config\redis.conf
# 数据: E:\data\redis

RedisService.exe run -c D:\config\redis.conf --dir E:\data\redis --foreground
```

## 数据持久化

关闭 Redis 时数据自动保存。`RedisService.exe` 会正确传递 `--dir` 参数确保数据保存到指定目录。

```cmd
# 启动
RedisService.exe run --foreground --dir C:\redis-data

# 写入数据
redis-cli SET mykey myvalue

# 优雅关闭
redis-cli SHUTDOWN

# 重启后数据仍存在
redis-cli GET mykey   # 返回 "myvalue"
```

## 常见问题

### redis-server.exe 找不到配置文件？

使用 Cygwin 路径格式：
```cmd
redis-server.exe /cygdrive/c/config/redis.conf
```

或使用 `RedisService.exe`，它自动处理路径转换。

### 数据丢失？

1. 确保指定了 `--dir` 参数
2. 使用 `redis-cli SHUTDOWN` 或 `Ctrl+C` 优雅关闭，不要强制杀进程
3. 重启时使用相同的 `--dir` 参数

## 技术细节

- 编译工具：MSYS2
- 服务包装：.NET 10.0
- 路径转换：RedisService 自动处理 Windows ↔ Cygwin

---

[English](README.md) | 简体中文

## 致谢

本仓库 fork 自 [redis-windows](https://github.com/redis-windows/redis-windows)，建立在原维护者的工作之上。代码注释和提示信息已翻译为英文。衷心感谢！

## 免责声明

本项目与 Redis Ltd. 无关，未获其认可或赞助。这些不是 Redis 官方发布版本，Redis Ltd. 不支持在 Windows 上运行 Redis。本仓库的许可证（Apache License 2.0）仅适用于本仓库内容，不适用于官方 Redis 项目；Redis 本身适用其自己的许可证。

**不提供担保，不承担责任。** 本仓库及其发布版本中的所有内容（源代码、脚本、程序、配置文件、文档和配置指南）均按“原样”提供，不附带任何明示或暗示的担保或条件，包括但不限于对所有权、不侵权、适销性或特定用途适用性的担保或条件。在任何情况下，维护者和贡献者均不对因使用本项目而产生的任何损害承担责任，详见 [LICENSE](LICENSE) 第 7 条和第 8 条。以英文版为准。

**不声明适用于生产环境。** 维护者不声明也不建议这些构建适用于生产环境，本仓库、其 Wiki 及发布说明中的任何内容均不应被理解为此类声明。文中描述的测试和检查仅表明这些检查在构建发布版本时通过，并不对您的负载、数据或环境作出任何承诺。无论是否用于生产环境，是否使用这些构建均由您自行决定并自行负责：请针对您的用途进行测试，并自行做好备份。对于生产环境，Redis 官方建议在 Linux 上运行 Redis。
