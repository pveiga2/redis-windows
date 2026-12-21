#!/usr/bin/env python3
"""Build the Redis configuration guide for this fork's Windows (MSYS2) build.

Three steps, run by the "config-guide" jobs in .github/workflows/build-redis.yml:

  extract  Read every option from the Redis source tree: the standardConfig
           table in src/config.c (names, aliases, types, flags, defaults,
           ranges, enum values), the directives handled outside that table,
           and the descriptions and sections of redis.conf.
  verify   Start the built redis-server with each option and record what
           happens: accepted at startup with its default and with a test
           value, changed at runtime with CONFIG SET, plus probes for
           behaviour that matters on Windows (BGSAVE, paths, unix sockets,
           maxclients, daemonize, TLS, ...). Runs on Windows and, as a
           reference, on Linux built from the same tarball.
  render   Combine the above with tools/config-guide/windows-notes.md into
           Markdown pages under docs/config/.

Only the Python standard library is used, so it runs as-is on GitHub's
Windows and Linux runners.
"""

import argparse
import ast
import glob
import json
import os
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
from concurrent.futures import ThreadPoolExecutor

# Windows socket errors in fixed English words: Windows' own messages follow the
# PC's display language, which would make the guide differ between machines.
WINSOCK_ERRORS = {
    10035: "WSAEWOULDBLOCK", 10038: "WSAENOTSOCK", 10047: "WSAEAFNOSUPPORT",
    10048: "WSAEADDRINUSE", 10049: "WSAEADDRNOTAVAIL", 10053: "WSAECONNABORTED",
    10054: "WSAECONNRESET (connection reset by peer)", 10055: "WSAENOBUFS (no buffer space available)",
    10057: "WSAENOTCONN", 10060: "WSAETIMEDOUT (timed out)",
    10061: "WSAECONNREFUSED (connection refused)",
}


def os_error_text(e):
    """Text for an OSError that is the same on every PC (see WINSOCK_ERRORS)."""
    code = getattr(e, "winerror", None)
    if os.name == "nt" and code:
        return WINSOCK_ERRORS.get(code, "Windows error %d" % code)
    return e.strerror or str(e)


def winsock_unix_ping(path):
    """PING over AF_UNIX with Winsock directly (CPython has no AF_UNIX on Windows)."""
    import ctypes
    ws2 = ctypes.WinDLL("ws2_32")
    sock_t = ctypes.c_size_t
    ws2.socket.restype = sock_t
    ws2.socket.argtypes = [ctypes.c_int, ctypes.c_int, ctypes.c_int]
    for name, args in (("connect", [sock_t, ctypes.c_void_p, ctypes.c_int]),
                       ("send", [sock_t, ctypes.c_char_p, ctypes.c_int, ctypes.c_int]),
                       ("recv", [sock_t, ctypes.c_void_p, ctypes.c_int, ctypes.c_int]),
                       ("setsockopt", [sock_t, ctypes.c_int, ctypes.c_int, ctypes.c_void_p, ctypes.c_int]),
                       ("closesocket", [sock_t])):
        getattr(ws2, name).argtypes = args

    def failed(call):
        code = ws2.WSAGetLastError()
        return "failed: %s: %s" % (call, WINSOCK_ERRORS.get(code, "Windows error %d" % code))

    class SockaddrUn(ctypes.Structure):
        _fields_ = [("sun_family", ctypes.c_ushort), ("sun_path", ctypes.c_char * 108)]

    socket.socket().close()  # makes sure Winsock is started
    s = ws2.socket(1, 1, 0)  # AF_UNIX, SOCK_STREAM
    if s == ctypes.c_size_t(-1).value:
        return failed("socket")
    try:
        timeout_ms = ctypes.c_uint32(5000)
        ws2.setsockopt(s, 0xFFFF, 0x1006, ctypes.byref(timeout_ms), 4)  # SOL_SOCKET, SO_RCVTIMEO
        addr = SockaddrUn(1, os.fsencode(path))
        if ws2.connect(s, ctypes.byref(addr), ctypes.sizeof(addr)) != 0:
            return failed("connect")
        if ws2.send(s, b"PING\r\n", 6, 0) != 6:
            return failed("send")
        buf = ctypes.create_string_buffer(100)
        n = ws2.recv(s, buf, 100, 0)
        if n <= 0:
            return failed("recv") if n < 0 else "no reply"
        return buf.raw[:n].decode("ascii", "replace").strip() or "no reply"
    finally:
        ws2.closesocket(s)

# ---------------------------------------------------------------------------
# extract
# ---------------------------------------------------------------------------

NUMERIC_KINDS = {
    "Int": "int", "UInt": "unsigned int", "Long": "long", "ULong": "unsigned long",
    "LongLong": "long long", "ULongLong": "unsigned long long", "SizeT": "size_t",
    "SSizeT": "ssize_t", "TimeT": "time_t", "OffT": "off_t",
}
LAYOUTS = {
    "Bool": ["name", "alias", "flags", "addr", "default", "is_valid", "apply"],
    "String": ["name", "alias", "flags", "empty", "addr", "default", "is_valid", "apply"],
    "SDS": ["name", "alias", "flags", "empty", "addr", "default", "is_valid", "apply"],
    "Enum": ["name", "alias", "flags", "enum", "addr", "default", "is_valid", "apply"],
    "Special": ["name", "alias", "flags", "set", "get", "rewrite", "apply"],
}
NUMERIC_LAYOUT = ["name", "alias", "flags", "lower", "upper", "addr", "default",
                  "numflags", "is_valid", "apply"]

# Limits as seen by both targets (Linux and Cygwin/MSYS2 are LP64).
C_LIMITS = {
    "INT_MAX": 2**31 - 1, "INT_MIN": -2**31, "UINT_MAX": 2**32 - 1,
    "LONG_MAX": 2**63 - 1, "LONG_MIN": -2**63, "LLONG_MAX": 2**63 - 1,
    "LLONG_MIN": -2**63, "ULLONG_MAX": 2**64 - 1, "SSIZE_MAX": 2**63 - 1,
    "SIZE_MAX": 2**64 - 1,
}

# Directives that loadServerConfigFromString() handles itself instead of
# through the standardConfig table. Each is checked against config.c so a
# rename upstream fails the extract step instead of going unnoticed.
OTHER_DIRECTIVES = {
    "include": "Reads another config file at this point. Wildcards are allowed.",
    "rename-command": "Renames a command, or removes it when renamed to \"\".",
    "user": "Defines an ACL user, using the same rules as ACL SETUSER.",
    "loadmodule": "Loads a module at startup (path plus optional arguments).",
    "sentinel": "Sentinel settings; only valid when started in Sentinel mode.",
}


def read_text(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        return f.read()


def strip_c_comments(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"(?<![:\"])//[^\n]*", " ", text)


def split_top_level(s):
    """Split a C argument list on commas that aren't nested or quoted."""
    args, cur, depth, in_str, esc = [], [], 0, False, False
    for ch in s:
        if in_str:
            cur.append(ch)
            if esc:
                esc = False
            elif ch == "\\":
                esc = True
            elif ch == '"':
                in_str = False
            continue
        if ch == '"':
            in_str = True
        elif ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        elif ch == "," and depth == 0:
            args.append("".join(cur).strip())
            cur = []
            continue
        cur.append(ch)
    if "".join(cur).strip():
        args.append("".join(cur).strip())
    return args


def collect_defines(src_dir):
    defines = {}
    for path in sorted(glob.glob(os.path.join(src_dir, "*.h")) + glob.glob(os.path.join(src_dir, "*.c"))):
        for m in re.finditer(r"^[ \t]*#define[ \t]+([A-Za-z_]\w*)[ \t]+([^\n]*)$",
                             strip_c_comments(read_text(path)), re.M):
            name, value = m.group(1), m.group(2).strip()
            if value and name not in defines:
                defines[name] = value
    return defines


def eval_c_expr(expr, defines, depth=0):
    """Evaluate a constant C integer expression, or return None."""
    if expr is None or depth > 10:
        return None
    e = expr.strip()
    for name in sorted(set(re.findall(r"[A-Za-z_]\w*", e)), key=len, reverse=True):
        if name in C_LIMITS:
            value = C_LIMITS[name]
        elif name in defines:
            value = eval_c_expr(defines[name], defines, depth + 1)
        else:
            value = None
        if value is not None:
            e = re.sub(r"\b%s\b" % name, "(%d)" % value, e)
    e = re.sub(r"\b(0x[0-9a-fA-F]+|\d+)(?:[uU]?[lL]{1,2}|[lL]{1,2}[uU]?|[uU])\b", r"\1", e)
    e = re.sub(r"\b0([0-7]+)\b", r"0o\1", e)
    try:
        tree = ast.parse(e, mode="eval")
    except SyntaxError:
        return None
    allowed = (ast.Expression, ast.BinOp, ast.UnaryOp, ast.Constant, ast.Add, ast.Sub,
               ast.Mult, ast.Div, ast.FloorDiv, ast.LShift, ast.RShift, ast.USub, ast.UAdd,
               ast.BitOr, ast.BitAnd)
    if not all(isinstance(n, allowed) for n in ast.walk(tree)):
        return None
    try:
        value = eval(compile(tree, "<c-expr>", "eval"), {"__builtins__": {}})
    except Exception:
        return None
    return int(value) if isinstance(value, (int, float)) else None


def c_string(expr, defines, depth=0):
    e = expr.strip()
    if e == "NULL":
        return ""
    m = re.fullmatch(r'"((?:[^"\\]|\\.)*)"', e)
    if m:
        return bytes(m.group(1), "utf-8").decode("unicode_escape")
    if e in defines and depth < 5:
        return c_string(defines[e], defines, depth + 1)
    return None


def parse_enums(config_c):
    enums = {}
    for m in re.finditer(r"configEnum\s+(\w+)\[\]\s*=\s*\{(.*?)\n\};", config_c, re.S):
        entries = re.findall(r'\{\s*"([^"]+)"\s*,\s*([^}]+?)\s*\}', m.group(2))
        enums[m.group(1)] = [{"name": n, "value": v.strip()} for n, v in entries]
    return enums


def parse_config_table(config_c):
    start = config_c.index("standardConfig static_configs[] = {")
    end = config_c.index("{NULL}", start)
    body = config_c[start:end].split("\n")[1:]
    entries, conds, buf, cond_for_buf = [], [], "", None
    for raw in body:
        line = raw.strip()
        if line.startswith("#"):
            directive = line[1:].strip()
            if directive.startswith("ifdef "):
                conds.append(directive[6:].strip())
            elif directive.startswith("ifndef "):
                conds.append("!" + directive[7:].strip())
            elif directive.startswith("if "):
                conds.append(directive[3:].strip())
            elif directive.startswith("else"):
                conds[-1] = "!(" + conds[-1] + ")"
            elif directive.startswith("endif"):
                conds.pop()
            continue
        if not buf and "create" not in line:
            continue
        if not buf:
            cond_for_buf = " && ".join(conds) or None
        buf += " " + line
        if buf.count("(") <= buf.count(")"):
            m = re.search(r"create(\w+)Config\((.*)\)\s*,?\s*$", buf.strip())
            if not m:
                raise SystemExit("Can't parse config entry: %s" % buf.strip())
            entries.append((m.group(1), split_top_level(m.group(2)), cond_for_buf))
            buf = ""
    return entries


def extract(source_dir):
    src = os.path.join(source_dir, "src")
    config_c = strip_c_comments(read_text(os.path.join(src, "config.c")))
    defines = collect_defines(src)
    enums = parse_enums(config_c)
    version = re.search(r'REDIS_VERSION\s+"([^"]+)"', read_text(os.path.join(src, "version.h"))).group(1)

    options = []
    for kind, args, cond in parse_config_table(config_c):
        layout = NUMERIC_LAYOUT if kind in NUMERIC_KINDS else LAYOUTS.get(kind)
        if layout is None or len(args) != len(layout):
            raise SystemExit("Unexpected create%sConfig layout: %r" % (kind, args))
        a = dict(zip(layout, args))
        flags = [f.strip() for f in a["flags"].split("|")]
        opt = {
            "name": c_string(a["name"], defines),
            "alias": c_string(a["alias"], defines) or None,
            "kind": kind,
            "flags": flags,
            "modifiable": "IMMUTABLE_CONFIG" not in flags,
            "condition": cond,
        }
        if kind == "Bool":
            opt["type"] = "bool"
            opt["values"] = ["yes", "no"]
            opt["default"] = {"1": "yes", "0": "no"}.get(a["default"], a["default"])
        elif kind in ("String", "SDS"):
            opt["type"] = "string"
            default = c_string(a["default"], defines)
            opt["default"] = default if default is not None else a["default"]
        elif kind == "Enum":
            table = enums.get(a["enum"])
            if table is None:
                raise SystemExit("Enum table %s not found" % a["enum"])
            opt["type"] = "enum"
            opt["multi"] = "MULTI_ARG_CONFIG" in flags
            opt["values"] = [e["name"] for e in table]
            match = [e["name"] for e in table if e["value"] == a["default"].strip()]
            opt["default"] = match[0] if match else a["default"]
        elif kind == "Special":
            opt["type"] = "special"
            opt["default"] = None  # filled in from the running server
        else:
            numflags = [f.strip() for f in a["numflags"].split("|")]
            opt["type"] = "integer"
            opt["ctype"] = NUMERIC_KINDS[kind]
            opt["memory"] = "MEMORY_CONFIG" in numflags
            opt["percent"] = "PERCENT_CONFIG" in numflags
            opt["octal"] = "OCTAL_CONFIG" in numflags
            for key in ("lower", "upper", "default"):
                value = eval_c_expr(a[key], defines)
                opt[key] = value if value is not None else a[key]
            if opt["octal"] and isinstance(opt["default"], int):
                opt["default"] = "%o" % opt["default"]
        options.append(opt)

    options += extract_builtin_module_configs(source_dir)

    names = [o["name"] for o in options]
    dupes = sorted({n for n in names if names.count(n) > 1})
    if dupes:
        raise SystemExit("Duplicate option names: %s" % dupes)

    for name in OTHER_DIRECTIVES:
        if not re.search(r'strcasecmp\(argv\[0\],\s*"%s"\)' % re.escape(name), config_c):
            raise SystemExit("Directive %s no longer handled in config.c" % name)
    m = re.search(r"deprecatedConfig deprecated_configs\[\]\s*=\s*\{(.*?)\};", config_c, re.S)
    deprecated = re.findall(r'\{\s*"([^"]+)"', m.group(1)) if m else []

    conf = parse_redis_conf(read_text(os.path.join(source_dir, "redis.conf")),
                            set(names) | {o["alias"] for o in options if o["alias"]}
                            | set(OTHER_DIRECTIVES) | set(deprecated))
    by_alias = {o["alias"]: o["name"] for o in options if o["alias"]}
    for item in conf["mentions"]:
        item["option"] = by_alias.get(item["option"], item["option"])

    return {
        "redis_version": version,
        "options": sorted(options, key=lambda o: o["name"]),
        "directives": [{"name": n, "summary": s} for n, s in OTHER_DIRECTIVES.items()],
        "deprecated": deprecated,
        "redis_conf": conf,
    }


def extract_builtin_module_configs(source_dir):
    """Configs registered by modules that src/Makefile compiles into redis-server
    (vector-sets in Redis 8), as opposed to the optional bundled modules."""
    makefile = read_text(os.path.join(source_dir, "src", "Makefile"))
    options = []
    for mod in sorted(set(re.findall(r"vpath\s+%\.c\s+\.\./modules/([\w-]+)", makefile))):
        for path in sorted(glob.glob(os.path.join(source_dir, "modules", mod, "*.c"))):
            text = strip_c_comments(read_text(path))
            for m in re.finditer(r"RedisModule_Register(Bool|Numeric|String|Enum)Config\s*\((.*?)\)\s*\)", text, re.S):
                args = split_top_level(m.group(2) + ")")
                kind, name, default, flags = m.group(1), c_string(args[1], {}), args[2].strip(), args[3]
                if "REDISMODULE_CONFIG_UNPREFIXED" not in flags:
                    raise SystemExit("Prefixed module config %s in %s: add prefix support" % (name, path))
                opt = {"name": name, "alias": None, "kind": "Module" + kind, "module": mod,
                       "flags": ["MODULE_CONFIG"] + [f.strip() for f in flags.split("|")],
                       "modifiable": "REDISMODULE_CONFIG_IMMUTABLE" not in flags, "condition": None}
                if kind == "Bool":
                    opt.update(type="bool", values=["yes", "no"], default={"1": "yes", "0": "no"}.get(default, default))
                elif kind == "Numeric":
                    opt.update(type="integer", default=eval_c_expr(default, {}), lower=eval_c_expr(args[4], {}),
                               upper=eval_c_expr(args[5], {}))
                else:
                    opt.update(type=kind.lower(), default=c_string(default, {}) if kind == "String" else default)
                options.append(opt)
    return options


SECTION_RE = re.compile(r"^#{3,}\s*(.*?)\s*#{3,}\s*$")
DIRECTIVE_RE = re.compile(r"^([a-z][a-z0-9-]*)(?:\s+(.*))?$")


def parse_redis_conf(text, known):
    """Split redis.conf into sections and blank-line separated blocks.

    Each block keeps its comment text; every directive line in it (commented
    out or active) links the block to that option."""
    sections, blocks, mentions, active = [], [], [], []
    section = "Introduction"
    sections.append(section)
    block = []

    def flush():
        if not block:
            return
        idx = len(blocks)
        lines, names = [], []
        parsed = []
        for raw in block:
            if raw.startswith("#"):
                content = raw[1:]
                content = content[1:] if content.startswith(" ") else content
                parsed.append((content, False))
            else:
                parsed.append((raw.strip(), True))
        prev_is_break = True
        for i, (content, is_active) in enumerate(parsed):
            m = DIRECTIVE_RE.match(content)
            is_directive = bool(m and m.group(1) in known)
            if is_directive and not is_active and not prev_is_break:
                # A commented line that starts with an option name in the
                # middle of a paragraph is prose ("timeout too low."), unless
                # it ends the paragraph and reads like a value.
                next_is_break = i + 1 == len(parsed) or not parsed[i + 1][0].strip()
                is_directive = next_is_break and not content.rstrip().endswith(".")
            prev_is_break = is_directive or not content.strip()
            if is_directive and m.group(1) not in names:
                names.append(m.group(1))
            if is_active and is_directive:
                active.append({"option": m.group(1), "value": (m.group(2) or "").strip(), "block": idx})
            lines.append({"text": content, "directive": is_directive, "active": is_active})
        blocks.append({"section": section, "lines": lines})
        for n in names:
            mentions.append({"option": n, "block": idx})
        block.clear()

    for raw in text.splitlines():
        m = SECTION_RE.match(raw)
        if m:
            flush()
            section = re.sub(r"\s+", " ", m.group(1)).strip()
            sections.append(section)
            continue
        if not raw.strip():
            flush()
            continue
        block.append(raw.rstrip())
    flush()
    return {"sections": sections, "blocks": blocks, "mentions": mentions, "active": active}


def cmd_extract(args):
    data = extract(args.source)
    write_json(args.out, data)
    print("Extracted %d options and %d other directives from Redis %s"
          % (len(data["options"]), len(data["directives"]), data["redis_version"]))


def write_json(path, data):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1, sort_keys=True)
        f.write("\n")


def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)



# ---------------------------------------------------------------------------
# verify
# ---------------------------------------------------------------------------

TEST_PASSWORD = "guide-test-secret"

# Test values where "flip the bool / next enum value / default + 1" doesn't
# give a meaningful or valid value. {root} is the server's view of the test
# root folder, {tls} the folder with test certificates, {alt_port} and
# {tls_port} free ports.
TEST_VALUES = {
    "aclfile": "users.acl",
    "appenddirname": "test-aofdir",
    "appendfilename": "test.aof",
    "array-slice-size": "8192",
    "backupdirname": "test-backupdir",
    "bind": "127.0.0.1 -::1",
    "bind-source-addr": "127.0.0.1",
    "client-output-buffer-limit": "pubsub 16mb 4mb 30",
    "cluster-announce-hostname": "guide-test-host",
    "cluster-announce-human-nodename": "guide-test-node",
    "cluster-announce-ip": "10.1.2.3",
    "cluster-config-file": "test-nodes.conf",
    "dbfilename": "test-dump.rdb",
    "dir": "test-dir",
    "ignore-warnings": "ARM64-COW-BUG",
    "io-threads": "4",
    "io-threads-client-types": "normal",
    "latency-tracking-info-percentiles": "50 99 99.9 99.99",
    "locale-collate": "C",
    "logfile": "test-redis.log",
    "masterauth": TEST_PASSWORD,
    "masteruser": "guide-replication",
    "maxmemory": "104857600",
    "notify-keyspace-events": "KEA",
    "oom-score-adj-values": "0 100 500",
    "pidfile": "test-redis.pid",
    "port": "{alt_port}",
    "preload-file": "rdb:{root}/preload-test.rdb",
    "proc-title-template": "{title} {listen-addr}",
    "replica-announce-ip": "10.1.2.3",
    "replicaof": "127.0.0.1 1",
    "requirepass": TEST_PASSWORD,
    "save": "900 1 300 10",
    "server-cpulist": "0", "bio-cpulist": "0", "aof-rewrite-cpulist": "0", "bgsave-cpulist": "0",
    "supervised": "systemd",
    "syslog-ident": "guide-test",
    "timeout": "300",
    "tls-ca-cert-dir": "{tls}",
    "tls-ca-cert-file": "{tls}/ca.crt",
    "tls-cert-file": "{tls}/redis.crt",
    "tls-ciphers": "DEFAULT",
    "tls-ciphersuites": "TLS_AES_256_GCM_SHA384",
    "tls-client-cert-file": "{tls}/redis.crt",
    "tls-client-key-file": "{tls}/redis.key",
    "tls-client-key-file-pass": TEST_PASSWORD,
    "tls-dh-params-file": "{tls}/redis.dh",
    "tls-expected-peer-name": "guide-test",
    "tls-groups": "P-256:P-384",
    "tls-key-file": "{tls}/redis.key",
    "tls-key-file-pass": TEST_PASSWORD,
    "tls-port": "{tls_port}",
    "tls-protocols": "TLSv1.2 TLSv1.3",
    "unixsocket": "test-redis.sock",
    "unixsocketperm": "700",
    "watchdog-period": "1000",
}

# Startup tests that would stop the test harness from reaching the server.
STARTUP_DEFAULT_SKIP = {
    "port": "The test harness always sets its own port.",
    "bind": "Not started with the default (every interface): test servers listen on 127.0.0.1 only.",
    "replicaof": "Unset by default (not a replica); an empty value is not valid syntax.",
    "preload-file": "Unset by default; an empty value is rejected.",
}

# Redis's default for bind (CONFIG_DEFAULT_BINDADDR in src/server.h).
BIND_DEFAULT = "* -::*"

# Lines a startup test needs next to the option under test.
STARTUP_EXTRA = {
    "cluster-enabled": ["cluster-bus-port-protected-mode no"],
}

WARNING_RE = re.compile(r"warning|not supported|unsupported|can't|cannot|failed|unable", re.I)
LOG_PREFIX_RE = re.compile(r"^\d+:[A-Z] \d{1,2} \w{3} \d{4} [\d:.]+ [*#.-] ")


class Err(str):
    """An error reply from Redis."""


class Client:
    def __init__(self, port, host="127.0.0.1", timeout=10):
        self.sock = socket.create_connection((host, port), timeout=timeout)
        self.buf = b""

    def close(self):
        try:
            self.sock.close()
        except OSError:
            pass

    def call(self, *args):
        parts = [a.encode("utf-8") if isinstance(a, str) else a for a in args]
        out = b"*%d\r\n" % len(parts) + b"".join(b"$%d\r\n%s\r\n" % (len(p), p) for p in parts)
        self.sock.sendall(out)
        return self._read()

    def _fill(self):
        chunk = self.sock.recv(65536)
        if not chunk:
            raise ConnectionError("connection closed by server")
        self.buf += chunk

    def _line(self):
        while b"\r\n" not in self.buf:
            self._fill()
        line, self.buf = self.buf.split(b"\r\n", 1)
        return line

    def _exact(self, n):
        while len(self.buf) < n:
            self._fill()
        data, self.buf = self.buf[:n], self.buf[n:]
        return data

    def _read(self):
        line = self._line()
        kind, rest = line[:1], line[1:].decode("utf-8", "replace")
        if kind == b"+":
            return rest
        if kind == b"-":
            return Err(rest)
        if kind == b":":
            return int(rest)
        if kind == b"$":
            n = int(rest)
            return None if n < 0 else self._exact(n + 2)[:-2].decode("utf-8", "replace")
        if kind == b"*":
            n = int(rest)
            return None if n < 0 else [self._read() for _ in range(n)]
        raise ConnectionError("unexpected reply %r" % line)


def conf_quote(value):
    if value == "":
        return '""'
    if re.search(r'[\s"\'\\#]', value):
        return '"' + value.replace("\\", "\\\\").replace('"', '\\"') + '"'
    return value


def clean_log(text, limit=4):
    lines = []
    for raw in text.splitlines():
        line = LOG_PREFIX_RE.sub("", raw.strip())
        if not line or set(line) <= set("-*#=. "):
            continue
        lines.append(line)
    return lines[-limit:]


_port_lock = threading.Lock()
_next_port = [20000]


def free_port_block():
    """Three consecutive free TCP ports (base, alt, tls), from 20000 up so they
    stay clear of the ephemeral ranges of Windows (49152+) and Linux (32768+);
    base + 10000 is the cluster bus port."""
    with _port_lock:
        while True:
            base = _next_port[0]
            _next_port[0] += 3
            if _next_port[0] > 29990:
                _next_port[0] = 20000
            ok = True
            for p in (base, base + 1, base + 2, base + 10000):
                t = socket.socket()
                try:
                    t.bind(("127.0.0.1", p))
                except OSError:
                    ok = False
                finally:
                    t.close()
            if ok:
                return base


class Server:
    """One redis-server process started from a config file in its own folder."""

    def __init__(self, ctx, workdir, lines, port, password=None):
        self.ctx, self.workdir, self.port, self.password = ctx, workdir, port, password
        os.makedirs(workdir, exist_ok=True)
        self.conf = os.path.join(workdir, "redis.conf")
        with open(self.conf, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines) + "\n")
        self.proc = self.client = None
        self.daemonized = False

    def start(self, timeout=20):
        self.stdout_path = os.path.join(self.workdir, "stdout.log")
        self.stdout = open(self.stdout_path, "wb")
        self.proc = subprocess.Popen([self.ctx.server, "redis.conf"], cwd=self.workdir,
                                     stdout=self.stdout, stderr=subprocess.STDOUT,
                                     stdin=subprocess.DEVNULL)
        deadline = time.time() + timeout
        while time.time() < deadline:
            try:
                self.client = self.connect()
                return True
            except (OSError, ConnectionError):
                self.client = None
            rc = self.proc.poll()
            if rc is not None:
                if rc != 0:
                    return False
                self.daemonized = True
            time.sleep(0.05)
        return False

    def connect(self):
        c = Client(self.port, timeout=10)
        reply = c.call("PING")
        if isinstance(reply, Err) and reply.startswith("NOAUTH") and self.password:
            c.call("AUTH", self.password)
            reply = c.call("PING")
        if reply != "PONG" and not (isinstance(reply, Err) and reply.startswith("LOADING")):
            c.close()
            raise ConnectionError("unexpected PING reply %r" % reply)
        return c

    def output(self):
        try:
            self.stdout.flush()
        except (OSError, ValueError):
            pass
        text = read_text(self.stdout_path) if os.path.exists(self.stdout_path) else ""
        logfile = os.path.join(self.workdir, TEST_VALUES["logfile"])
        if os.path.exists(logfile):
            text += read_text(logfile)
        return text

    def stop(self):
        if self.client is not None:
            try:
                self.client.call("SHUTDOWN", "NOSAVE")
            except (OSError, ConnectionError):
                pass
            self.client.close()
            self.client = None
        if self.proc is not None:
            try:
                self.proc.wait(timeout=15)
            except subprocess.TimeoutExpired:
                self.proc.kill()
                self.proc.wait()
        if self.daemonized:
            # The daemon child isn't ours to wait on; wait for the port to close.
            for _ in range(200):
                try:
                    Client(self.port, timeout=1).close()
                    time.sleep(0.05)
                except OSError:
                    break
        try:
            self.stdout.close()
        except (OSError, AttributeError):
            pass


class Context:
    def __init__(self, bin_dir, platform, tmp, tls_dir):
        exe = ".exe" if os.name == "nt" else ""
        self.server = os.path.abspath(os.path.join(bin_dir, "redis-server" + exe))
        self.cli = os.path.abspath(os.path.join(bin_dir, "redis-cli" + exe))
        for path in (self.server, self.cli):
            if not os.path.exists(path):
                raise SystemExit("Not found: %s" % path)
        self.platform, self.tmp, self.tls_dir = platform, tmp, tls_dir
        self.server_root = None  # the server's own spelling of self.tmp
        self.base_warnings = set()
        self.counter = 0
        self.lock = threading.Lock()

    def new_dir(self, label):
        with self.lock:
            self.counter += 1
            n = self.counter
        path = os.path.join(self.tmp, "%04d-%s" % (n, re.sub(r"[^a-z0-9-]", "_", label)))
        os.makedirs(path)
        return path

    def base_lines(self, port, extra=()):
        return ["port %d" % port, "bind 127.0.0.1", 'save ""'] + list(extra)

    def fill(self, value, port):
        return (value.replace("{root}", self.server_root or "")
                .replace("{tls}", (self.tls_dir or "").replace("\\", "/"))
                .replace("{alt_port}", str(port + 1)).replace("{tls_port}", str(port + 2)))

    def normalize(self, value):
        """Make values comparable between runs and platforms: the scratch folder
        becomes <tmp> however it is spelled (C:\\..., C:/..., /cygdrive/c/...,
        8.3 short names), test ports become <port>."""
        if not isinstance(value, str):
            return value
        out = re.sub(r"[^\s'\"<>]*?redis-guide-[A-Za-z0-9_]+", "<tmp>", value)
        out = out.replace("\\", "/") if "<tmp>" in out else out
        out = re.sub(r"<tmp>/\d{4}-", "<tmp>/", out)
        out = re.sub(r"\b\d{4,5}\b", lambda m: "<port>" if self.is_test_port(int(m.group(0))) else m.group(0), out)
        return out

    def is_test_port(self, n):
        return n in getattr(self, "ports_used", set())

    def remember_port(self, base):
        with self.lock:
            self.ports_used = getattr(self, "ports_used", set()) | {base, base + 1, base + 2, base + 10000}


def config_get(client, name):
    reply = client.call("CONFIG", "GET", name)
    if isinstance(reply, Err):
        return reply
    pairs = dict(zip(reply[0::2], reply[1::2])) if reply else {}
    return pairs.get(name)


def tls_lines(ctx):
    if not ctx.tls_dir:
        return []
    t = ctx.tls_dir.replace("\\", "/")
    return ["tls-cert-file %s/redis.crt" % conf_quote(t), "tls-key-file %s/redis.key" % conf_quote(t),
            "tls-ca-cert-file %s/ca.crt" % conf_quote(t)]


def source_default(opt, live_value):
    d = opt.get("default")
    if d is None or opt["type"] in ("special", "string"):
        return live_value
    if isinstance(d, int):
        return str(d)
    return d if isinstance(d, str) and re.fullmatch(r"[\w.-]+", d) else live_value


def pick_test_value(opt, default):
    name = opt["name"]
    if name in TEST_VALUES:
        return TEST_VALUES[name]
    if opt["type"] == "bool":
        return "no" if default == "yes" else "yes"
    if opt["type"] == "enum":
        for v in opt["values"]:
            if v != default:
                return v
    if opt["type"] == "integer":
        try:
            d = int(default, 8) if opt.get("octal") else int(default)
        except (TypeError, ValueError):
            d = opt["default"] if isinstance(opt["default"], int) else 0
        for cand in (d + 1, d - 1):
            lo = opt["lower"] if isinstance(opt["lower"], int) else -2**63
            hi = opt["upper"] if isinstance(opt["upper"], int) else 2**64
            if lo <= cand <= hi:
                return ("%o" % cand) if opt.get("octal") else str(cand)
    return "guide-test"


def startup_check(ctx, opt, value, label):
    """Start redis-server with `<option> <value>` in its config file."""
    port = free_port_block()
    ctx.remember_port(port)
    name = opt["name"]
    value = ctx.fill(value, port)
    workdir = ctx.new_dir("%s-%s" % (label, name))
    if name == "aclfile" and value:
        open(os.path.join(workdir, value), "w").close()
    if name == "dir" and value and not os.path.isabs(value):
        os.makedirs(os.path.join(workdir, value), exist_ok=True)
    extra = list(STARTUP_EXTRA.get(name, []))
    if name.startswith("tls-") and name not in ("tls-cert-file", "tls-key-file", "tls-ca-cert-file"):
        extra += tls_lines(ctx)
    multi = "MULTI_ARG_CONFIG" in opt["flags"] and value != ""
    line = "%s %s" % (name, value if multi else conf_quote(value))
    connect_port = port + 1 if name == "port" else port
    password = TEST_PASSWORD if name == "requirepass" else None
    srv = Server(ctx, workdir, ctx.base_lines(port, extra) + [line], connect_port, password)
    result = {"value_set": ctx.normalize(value)}
    try:
        if srv.start():
            got = config_get(srv.client, name)
            result.update(ok=True, value=ctx.normalize(got))
            if srv.daemonized:
                result["note"] = "launcher process exited; server kept running (daemonized)"
        else:
            result.update(ok=False, error=clean_log(srv.output()))
    finally:
        srv.stop()
    if result.get("ok"):
        warnings = [l for l in (ctx.normalize(x) for x in clean_log(srv.output(), limit=400))
                    if WARNING_RE.search(l) and l not in ctx.base_warnings]
        if warnings:
            result["warnings"] = sorted(set(warnings))[:3]
    return result


def runtime_checks(ctx, options, live):
    """CONFIG SET each modifiable option to a test value and back."""
    results = {}
    state = {}

    def boot():
        port = free_port_block()
        ctx.remember_port(port)
        lines = ctx.base_lines(port, ["enable-protected-configs yes", "enable-debug-command yes",
                                      "enable-module-command yes"] + tls_lines(ctx))
        srv = Server(ctx, ctx.new_dir("runtime"), lines, port)
        if not srv.start():
            raise SystemExit("Runtime test server didn't start: %s" % clean_log(srv.output()))
        state.update(srv=srv, port=port)

    boot()
    for opt in options:
        name = opt["name"]
        if not opt["modifiable"] or live.get(name) is None:
            continue
        srv = state["srv"]
        c = srv.client
        value = ctx.fill(pick_test_value(opt, source_default(opt, live[name])), state["port"])
        if name == "dir":
            os.makedirs(os.path.join(srv.workdir, value), exist_ok=True)
        try:
            original = config_get(c, name)
            reply = c.call("CONFIG", "SET", name, value)
            got = config_get(c, name)
            restore = c.call("CONFIG", "SET", name, original)
            results[name] = {
                "value_set": ctx.normalize(value),
                "set": ctx.normalize(reply if isinstance(reply, Err) else "OK"),
                "ok": not isinstance(reply, Err),
                "value": ctx.normalize(got),
                "restore": ctx.normalize(restore if isinstance(restore, Err) else "OK"),
            }
        except (OSError, ConnectionError) as e:
            results[name] = {"value_set": ctx.normalize(value), "ok": False,
                             "set": "server stopped responding (%s)" % type(e).__name__,
                             "log": clean_log(srv.output())}
            srv.stop()
            boot()
    state["srv"].stop()
    return results


def run_cli(ctx, args, timeout=20):
    try:
        p = subprocess.run([ctx.cli] + args, capture_output=True, timeout=timeout,
                           stdin=subprocess.DEVNULL)
        out = (p.stdout + p.stderr).decode("utf-8", "replace").strip()
        return p.returncode, out
    except subprocess.TimeoutExpired:
        return -1, "timed out"


def wait_info(client, section, key, done, timeout=120):
    deadline = time.time() + timeout
    while time.time() < deadline:
        info = client.call("INFO", section)
        if isinstance(info, Err):
            time.sleep(0.2)
            continue
        fields = dict(l.split(":", 1) for l in info.splitlines() if ":" in l)
        if done(fields.get(key)):
            return fields
        time.sleep(0.2)
    return None


def probe_server(ctx, label, extra, fn, password=None):
    port = free_port_block()
    ctx.remember_port(port)
    srv = Server(ctx, ctx.new_dir("probe-" + label), ctx.base_lines(port, extra), port, password)
    try:
        if not srv.start():
            return {"ok": False, "summary": "server did not start", "details": clean_log(srv.output())}
        return fn(srv, port)
    except (OSError, ConnectionError) as e:
        return {"ok": False, "summary": "connection lost: %s" % os_error_text(e), "details": clean_log(srv.output())}
    finally:
        srv.stop()


def probe_basics(ctx):
    def fn(srv, port):
        c = srv.client
        info = dict(l.split(":", 1) for l in c.call("INFO", "server").splitlines() + c.call("INFO", "memory").splitlines() if ":" in l)
        lua = c.call("EVAL", "return redis.call('PING')", "0")
        return {"ok": lua == "PONG", "summary": "allocator `%s`, event loop `%s`, Lua %s"
                % (info.get("mem_allocator"), info.get("multiplexing_api"), "works" if lua == "PONG" else "FAILED"),
                "facts": {"mem_allocator": info.get("mem_allocator"), "os": info.get("os"),
                          "multiplexing_api": info.get("multiplexing_api")}}
    return probe_server(ctx, "basics", [], fn)


def probe_bgsave(ctx):
    def fn(srv, port):
        c = srv.client
        details = []
        c.call("DEBUG", "POPULATE", "200000", "key", "100")
        reply = c.call("BGSAVE")
        f = wait_info(c, "persistence", "rdb_bgsave_in_progress", lambda v: v == "0")
        rdb_ok = bool(f) and f.get("rdb_last_bgsave_status") == "ok" and os.path.getsize(os.path.join(srv.workdir, "dump.rdb")) > 0
        details.append("BGSAVE with 200,000 keys: %s (%s)" % ("ok" if rdb_ok else "FAILED", reply))
        c.call("CONFIG", "SET", "appendonly", "yes")
        f = wait_info(c, "persistence", "aof_rewrite_in_progress", lambda v: v == "0")
        f = wait_info(c, "persistence", "aof_rewrite_scheduled", lambda v: v == "0") and \
            wait_info(c, "persistence", "aof_rewrite_in_progress", lambda v: v == "0")
        aof_ok = bool(f) and f.get("aof_last_bgrewrite_status") == "ok"
        details.append("AOF rewrite after CONFIG SET appendonly yes: %s" % ("ok" if aof_ok else "FAILED"))
        c.call("SET", "after-aof", "1")
        try:
            srv.client.call("SHUTDOWN", "SAVE")
        except (OSError, ConnectionError):
            pass
        srv.client.close()
        srv.client = None
        srv.proc.wait(timeout=60)
        srv2 = Server(ctx, srv.workdir, ctx.base_lines(port, ["appendonly yes", "enable-debug-command yes"]), port)
        try:
            reload_ok = (srv2.start(timeout=120)
                         and wait_info(srv2.client, "persistence", "loading", lambda v: v == "0") is not None
                         and srv2.client.call("DBSIZE") == 200001)
        finally:
            srv2.stop()
        details.append("Restart loads the data back (200,001 keys from AOF+RDB preamble): %s" % ("ok" if reload_ok else "FAILED"))
        ok = rdb_ok and aof_ok and reload_ok
        return {"ok": ok, "summary": "all work with 200,000 keys" if ok else "background persistence failed",
                "details": details}
    return probe_server(ctx, "bgsave", ["enable-debug-command yes"], fn)


def probe_maxclients(ctx):
    def fn(srv, port):
        effective = config_get(srv.client, "maxclients")
        lines = [l for l in clean_log(srv.output(), limit=400) if "maxclients" in l or "open files" in l]
        raised = srv.client.call("CONFIG", "SET", "maxclients", "10000")
        lowered = srv.client.call("CONFIG", "SET", "maxclients", "100")
        back = srv.client.call("CONFIG", "SET", "maxclients", effective)
        alive = srv.client.call("PING") == "PONG"
        return {"ok": effective == "10000" and alive,
                "summary": "%s clients allowed" % effective,
                "facts": {"effective": effective},
                "details": lines[:3] + [
                    "CONFIG SET maxclients 10000: %s" % ("OK" if not isinstance(raised, Err) else raised),
                    "CONFIG SET maxclients 100, then back to %s: %s / %s" % (
                        effective, "OK" if not isinstance(lowered, Err) else lowered, "OK" if not isinstance(back, Err) else back)]}
    return probe_server(ctx, "maxclients", ["maxclients 10000"], fn)


def probe_connections(ctx):
    """Open client connections one at a time, each answering PING, up to 3000,
    and time PING on another connection as the count grows."""
    port = free_port_block()
    ctx.remember_port(port)
    srv = Server(ctx, ctx.new_dir("probe-connections"), ctx.base_lines(port), port)
    socks, error, latency = [], None, []
    milestones = [1, 100, 500, 1000, 1500, 2000, 2500, 3000]
    started = time.time()
    try:
        if not srv.start():
            return {"ok": False, "summary": "server did not start", "details": clean_log(srv.output())}
        limit = int(config_get(srv.client, "maxclients"))
        target = min(3000, limit - 5)
        try:
            while len(socks) < target:
                sk = socket.create_connection(("127.0.0.1", port), timeout=10)
                socks.append(sk)
                sk.sendall(b"PING\r\n")
                reply = sk.recv(64)
                if not reply.startswith(b"+PONG"):
                    error = "connection %d got %r" % (len(socks), reply[:40])
                    break
                if len(socks) in milestones:
                    times = []
                    for _ in range(20):
                        t0 = time.perf_counter()
                        srv.client.call("PING")
                        times.append((time.perf_counter() - t0) * 1000)
                    latency.append((len(socks), sorted(times)[10]))
        except OSError as e:
            error = "connection %d: %s" % (len(socks), os_error_text(e))
        try:
            alive = srv.client.call("PING") == "PONG"
        except (OSError, ConnectionError):
            alive = False
        out = clean_log(srv.output(), 400)
        details = [l for l in out if re.search(r"crashed by signal|Accessing address|Accepting client connection|Error registering fd", l)][:4]
        details.append("PING round trip (median of 20) with N connections open: " +
                       ", ".join("%d: %.2f ms" % (n, ms) for n, ms in latency))
        details.append("Opening the connections took %.0f s" % (time.time() - started))
        served = len(socks) - (1 if error else 0)
        if not alive:
            summary = "server crashed at connection %d" % len(socks)
        elif error:
            summary = "%d clients served; connection %d dropped, server stays up" % (served, len(socks))
        else:
            summary = "%d connections at once, all answered" % len(socks)
        return {"ok": error is None and alive, "summary": summary,
                "facts": {"served": served, "target": target, "alive": alive,
                          "latency_ms": [[n, round(ms, 2)] for n, ms in latency]},
                "details": details}
    finally:
        for sk in socks:
            sk.close()
        srv.stop()


def probe_unixsocket(ctx):
    def fn(srv, port):
        sock = os.path.join(srv.workdir, "redis.sock")
        rc, out = run_cli(ctx, ["-s", "redis.sock", "PING"]) if False else run_cli_in(ctx, srv.workdir, ["-s", "redis.sock", "PING"])
        details = ["redis-cli -s redis.sock PING: %s" % (out or rc)]
        native = "not tried"
        if hasattr(socket, "AF_UNIX"):
            s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
            s.settimeout(5)
            try:
                s.connect(sock)
                s.sendall(b"PING\r\n")
                native = s.recv(100).decode().strip() or "no reply"
            except OSError as e:
                native = "failed: %s" % os_error_text(e)
            finally:
                s.close()
        elif os.name == "nt":
            native = winsock_unix_ping(sock)
        else:
            native = "not tried (no AF_UNIX client available)"
        details.append("Native (non-MSYS2) client on the socket file: %s" % native)
        ok = out == "PONG" and "PONG" in native
        return {"ok": ok, "summary": "redis-cli -s: %s; a non-MSYS2 client: %s"
                % ("works" if out == "PONG" else "FAILED", "works" if "PONG" in native else "can't connect"),
                "details": details, "facts": {"redis_cli": out, "native": native}}
    return probe_server(ctx, "unixsocket", ["unixsocket redis.sock", "unixsocketperm 700"], fn)


def run_cli_in(ctx, cwd, args, timeout=20):
    try:
        p = subprocess.run([ctx.cli] + args, capture_output=True, timeout=timeout, cwd=cwd,
                           stdin=subprocess.DEVNULL)
        return p.returncode, (p.stdout + p.stderr).decode("utf-8", "replace").strip()
    except subprocess.TimeoutExpired:
        return -1, "timed out"


def probe_daemonize(ctx):
    def fn(srv, port):
        try:
            srv.daemonized = srv.proc.wait(timeout=10) == 0
        except subprocess.TimeoutExpired:
            srv.daemonized = False
        pid = None
        pidfile = os.path.join(srv.workdir, "daemon.pid")
        for _ in range(100):
            if os.path.exists(pidfile):
                pid = read_text(pidfile).strip()
                break
            time.sleep(0.05)
        info = dict(l.split(":", 1) for l in srv.client.call("INFO", "server").splitlines() if ":" in l)
        ok = srv.daemonized and pid == info.get("process_id")
        return {"ok": ok, "summary": "detaches and keeps running" if ok else
                "launcher exited: %s, pidfile matches: %s" % (srv.daemonized, pid == info.get("process_id")),
                "facts": {"launcher_exited": srv.daemonized}}
    return probe_server(ctx, "daemonize", ["daemonize yes", "pidfile daemon.pid"], fn)


def probe_paths(ctx):
    """How Windows path spellings work for dir, logfile and include."""
    if ctx.platform != "windows":
        return {"ok": True, "summary": "only relevant on Windows", "skipped": True}
    native = ctx.new_dir("paths")
    drive, rest = os.path.splitdrive(native)
    letter = drive[0].lower()
    fwd = native.replace("\\", "/")
    posix_rest = rest.replace("\\", "/")
    forms = [
        ("C:\\path unquoted", native),
        ("\"C:\\\\path\" quoted, backslashes doubled", conf_quote(native)),
        ("\"C:\\path\" quoted, single backslashes", '"%s"' % native),
        ("C:/path", fwd),
        ("/cygdrive/c/path", "/cygdrive/%s%s" % (letter, posix_rest)),
        ("/c/path", "/%s%s" % (letter, posix_rest)),
    ]
    results = []
    for label, spelled in forms:
        sub = "f%d" % len(results)
        os.makedirs(os.path.join(native, sub), exist_ok=True)
        entry = {"form": label}
        port = free_port_block()
        ctx.remember_port(port)
        target = spelled.rstrip('"') + ("\\\\" if spelled.startswith('"') and "\\\\" in spelled else
                                        "\\" if "\\" in spelled else "/") + sub
        if spelled.startswith('"'):
            target += '"'
        logname = target[:-1] + ('\\\\' if "\\\\" in target else "\\" if "\\" in target else "/") + 'redis.log"' \
            if target.endswith('"') else target + ("\\" if "\\" in target else "/") + "redis.log"
        workdir = ctx.new_dir("path-" + sub)
        srv = Server(ctx, workdir, ctx.base_lines(port, ["dir " + target, "logfile " + logname]), port)
        try:
            started = srv.start()
            entry["dir"] = "accepted" if started else "rejected: %s" % clean_log(srv.output(), 1)[0]
            if started:
                entry["dir_value"] = ctx.normalize(config_get(srv.client, "dir"))
                srv.client.call("SET", "k", "v")
                srv.client.call("SAVE")
                entry["save_lands_in_folder"] = os.path.exists(os.path.join(native, sub, "dump.rdb"))
                entry["logfile_in_folder"] = os.path.exists(os.path.join(native, sub, "redis.log"))
        finally:
            srv.stop()
        results.append(entry)
    preload = []
    shutil.copy(os.path.join(ctx.tmp, "preload-test.rdb"), os.path.join(native, "x.rdb"))
    for label, path in (("C:/path", fwd + "/x.rdb"), ("/cygdrive/c/path", "/cygdrive/%s%s/x.rdb" % (letter, posix_rest))):
        port = free_port_block()
        ctx.remember_port(port)
        srv = Server(ctx, ctx.new_dir("preload"), ctx.base_lines(port, ["preload-file rdb:" + path]), port)
        try:
            ok = srv.start()
            preload.append({"form": label, "accepted": ok,
                            "error": None if ok else "; ".join(clean_log(srv.output(), 1))})
        finally:
            srv.stop()
    working = [r["form"] for r in results if r.get("save_lands_in_folder")]
    return {"ok": bool(working), "summary": "%d of %d spellings work (table below)" % (len(working), len(results)),
            "forms": results, "preload": preload}


def probe_include(ctx):
    inc_dir = ctx.new_dir("include-files")
    with open(os.path.join(inc_dir, "extra.conf"), "w", newline="\n") as f:
        f.write("maxmemory 12345678\n")
    forms = [("relative path", "extra.conf", True)]
    if ctx.platform == "windows":
        forms += [("C:/path", inc_dir.replace("\\", "/") + "/extra.conf", False),
                  ("C:\\path unquoted", inc_dir + "\\extra.conf", False),
                  ("/cygdrive/c/path", "/cygdrive/%s%s/extra.conf" % (os.path.splitdrive(inc_dir)[0][0].lower(),
                                                                       os.path.splitdrive(inc_dir)[1].replace("\\", "/")), False)]
    else:
        forms += [("absolute path", inc_dir + "/extra.conf", False)]
    results = []
    for label, path, relative in forms:
        port = free_port_block()
        ctx.remember_port(port)
        workdir = ctx.new_dir("include")
        if relative:
            shutil.copy(os.path.join(inc_dir, "extra.conf"), workdir)
        srv = Server(ctx, workdir, ctx.base_lines(port, ["include " + path]), port)
        try:
            ok = srv.start() and config_get(srv.client, "maxmemory") == "12345678"
            results.append({"form": label, "applied": ok})
        finally:
            srv.stop()
    return {"ok": all(r["applied"] for r in results),
            "summary": "works with: %s" % ", ".join(r["form"] for r in results if r["applied"]),
            "forms": results}


def probe_tls(ctx):
    if not ctx.tls_dir:
        return {"ok": False, "summary": "skipped: no test certificates (openssl not found)", "skipped": True}

    def fn(srv, port):
        t = ctx.tls_dir
        rc, out = run_cli(ctx, ["--tls", "--cacert", os.path.join(t, "ca.crt"), "--cert", os.path.join(t, "redis.crt"),
                                "--key", os.path.join(t, "redis.key"), "-p", str(port + 2), "PING"])
        return {"ok": out == "PONG", "summary": "redis-cli --tls connects" if out == "PONG" else "redis-cli --tls: %s" % out}
    return probe_server(ctx, "tls", ["tls-port PORT"] + tls_lines(ctx), fn) if False else \
        probe_server_tls(ctx, fn)


def probe_server_tls(ctx, fn):
    port = free_port_block()
    ctx.remember_port(port)
    srv = Server(ctx, ctx.new_dir("probe-tls"), ctx.base_lines(port, ["tls-port %d" % (port + 2)] + tls_lines(ctx)), port)
    try:
        if not srv.start():
            return {"ok": False, "summary": "server did not start", "details": clean_log(srv.output())}
        return fn(srv, port)
    finally:
        srv.stop()


def probe_io_threads(ctx):
    def fn(srv, port):
        errors = []

        def worker(n):
            c = Client(port)
            try:
                for i in range(300):
                    key = "t%d:%d" % (n, i)
                    c.call("SET", key, str(i))
                    if c.call("GET", key) != str(i):
                        errors.append(key)
            finally:
                c.close()
        threads = [threading.Thread(target=worker, args=(n,)) for n in range(16)]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        info = srv.client.call("INFO", "threads") or ""
        return {"ok": not errors, "summary": "16 clients x 300 SET/GET: %s"
                % ("all correct" if not errors else "%d wrong replies" % len(errors)),
                "facts": {"info_threads_lines": len([l for l in info.splitlines() if l.startswith("io_thread_")])}}
    return probe_server(ctx, "io-threads", ["io-threads 4"], fn)


def probe_config_rewrite(ctx):
    def fn(srv, port):
        srv.client.call("CONFIG", "SET", "maxmemory", "10mb")
        reply = srv.client.call("CONFIG", "REWRITE")
        text = read_text(srv.conf)
        ok = reply == "OK" and "maxmemory 10mb" in text
        return {"ok": ok, "summary": "rewrites redis.conf" if ok else "CONFIG REWRITE: %s" % reply}
    return probe_server(ctx, "rewrite", [], fn)


def probe_modules(ctx):
    def fn(srv, port):
        listed = srv.client.call("MODULE", "LIST")
        shipped = sorted(os.path.basename(p) for p in glob.glob(os.path.join(os.path.dirname(ctx.server), "*.so")))
        return {"ok": True, "summary": "%d loaded (vector sets is built in), module files shipped: %s"
                % (len(listed or []), ", ".join(shipped) or "none"),
                "facts": {"loaded": len(listed or []), "shipped": shipped}}
    return probe_server(ctx, "modules", ["enable-module-command yes"], fn)


def probe_service_stop(ctx):
    """What a plain process kill does, the way a Windows service stop without SHUTDOWN would."""
    port = free_port_block()
    ctx.remember_port(port)
    srv = Server(ctx, ctx.new_dir("probe-kill"), ctx.base_lines(port, ["save 3600 1"]), port)
    try:
        if not srv.start():
            return {"ok": False, "summary": "server did not start"}
        srv.client.call("SET", "k", "v")
        srv.client.close()
        srv.client = None
        srv.proc.terminate()
        srv.proc.wait(timeout=15)
        saved = os.path.exists(os.path.join(srv.workdir, "dump.rdb"))
        lines = [l for l in clean_log(srv.output(), 400) if "shutdown" in l.lower() or "signal" in l.lower()]
        return {"ok": saved, "summary": "saves and exits cleanly" if saved and lines else
                "exits at once, unsaved data is lost" if not saved else "exits; data saved",
                "facts": {"graceful": bool(lines), "saved": saved}}
    finally:
        srv.stop()


def probe_replication(ctx):
    """A replica on the same machine syncs from a master, disk-based and diskless."""
    details, all_ok = [], True
    for label, master_extra, replica_extra in (
            ("disk-based sync", ["repl-diskless-sync no"], []),
            ("diskless sync", ["repl-diskless-sync yes", "repl-diskless-sync-delay 0"], []),
            ("diskless load", ["repl-diskless-sync yes", "repl-diskless-sync-delay 0"], ["repl-diskless-load swapdb"])):
        mport, rport = free_port_block(), free_port_block()
        ctx.remember_port(mport)
        ctx.remember_port(rport)
        master = Server(ctx, ctx.new_dir("probe-repl-master"), ctx.base_lines(mport, ["enable-debug-command yes"] + master_extra), mport)
        replica = Server(ctx, ctx.new_dir("probe-repl-replica"),
                         ctx.base_lines(rport, ["replicaof 127.0.0.1 %d" % mport] + replica_extra), rport)
        ok = False
        try:
            if master.start():
                master.client.call("DEBUG", "POPULATE", "50000", "key", "100")
                if replica.start():
                    up = wait_info(replica.client, "replication", "master_link_status", lambda v: v == "up", timeout=60)
                    if up:
                        master.client.call("SET", "after-sync", "1")
                        for _ in range(100):
                            if replica.client.call("GET", "after-sync") == "1":
                                break
                            time.sleep(0.05)
                        ok = replica.client.call("DBSIZE") == 50001
        except (OSError, ConnectionError):
            ok = False
        finally:
            replica.stop()
            master.stop()
        all_ok &= ok
        details.append("%s, 50,000 keys then a live write: %s" % (label, "ok" if ok else "FAILED"))
    return {"ok": all_ok, "summary": "disk-based, diskless and diskless-load syncs work" if all_ok else "replication failed",
            "details": details}


PROBES = [
    ("basics", probe_basics), ("bgsave", probe_bgsave), ("maxclients", probe_maxclients),
    ("connections", probe_connections),
    ("unixsocket", probe_unixsocket), ("daemonize", probe_daemonize), ("paths", probe_paths),
    ("include", probe_include), ("tls", probe_tls), ("io-threads", probe_io_threads),
    ("config-rewrite", probe_config_rewrite), ("modules", probe_modules),
    ("process-terminate", probe_service_stop), ("replication", probe_replication),
]


def make_tls_files(tls_dir, openssl=None):
    openssl = openssl or shutil.which("openssl")
    if not openssl:
        return None
    os.makedirs(tls_dir, exist_ok=True)

    def run(*args):
        subprocess.run([openssl] + list(args), cwd=tls_dir, check=True, capture_output=True)
    run("genrsa", "-out", "ca.key", "2048")
    run("req", "-x509", "-new", "-nodes", "-sha256", "-key", "ca.key", "-days", "2", "-subj", "/O=Guide Test/CN=Guide Test CA", "-out", "ca.crt")
    run("genrsa", "-out", "redis.key", "2048")
    run("req", "-new", "-sha256", "-subj", "/O=Guide Test/CN=guide-test", "-key", "redis.key", "-out", "redis.csr")
    with open(os.path.join(tls_dir, "san.ext"), "w") as f:
        f.write("subjectAltName=IP:127.0.0.1,DNS:guide-test\n")
    run("x509", "-req", "-sha256", "-CA", "ca.crt", "-CAkey", "ca.key", "-CAcreateserial", "-days", "2",
        "-extfile", "san.ext", "-in", "redis.csr", "-out", "redis.crt")
    run("dhparam", "-dsaparam", "-out", "redis.dh", "2048")
    return tls_dir


def cmd_verify(args):
    data = load_json(args.options)
    if args.workdir:
        os.makedirs(args.workdir, exist_ok=True)
    # The "redis-guide-" prefix is how normalize() finds the folder in values.
    tmp = tempfile.mkdtemp(prefix="redis-guide-", dir=args.workdir and os.path.abspath(args.workdir))
    tls_dir = None if args.no_tls else make_tls_files(os.path.join(tmp, "tls"), args.openssl)
    ctx = Context(args.bin, args.platform, tmp, tls_dir)
    started = time.time()

    # Baseline: defaults as the built server reports them.
    port = free_port_block()
    ctx.remember_port(port)
    # Loopback only, like every test server; the bind default is filled in below.
    base = Server(ctx, ctx.new_dir("baseline"), ["port %d" % port, "bind 127.0.0.1"], port)
    if not base.start():
        raise SystemExit("Baseline server didn't start: %s" % clean_log(base.output()))
    c = base.client
    ctx.server_root = config_get(c, "dir").rsplit("/", 1)[0]
    listed = sorted(config_get_all(c))
    live = {}
    for opt in data["options"]:
        value = config_get(c, opt["name"])
        live[opt["name"]] = None if value is None else value
    c.call("SAVE")
    shutil.copy(os.path.join(base.workdir, "dump.rdb"), os.path.join(tmp, "preload-test.rdb"))
    info = c.call("INFO", "server")
    version_line = [l for l in info.splitlines() if l.startswith("redis_version:")][0].split(":", 1)[1]
    base.stop()
    live["port"] = "6379" if live.get("port") is not None else None
    # CONFIG_DEFAULT_BINDADDR in src/server.h; the baseline ran with 127.0.0.1.
    live["bind"] = BIND_DEFAULT if live.get("bind") is not None else None

    known = {o["name"] for o in data["options"]} | {o["alias"] for o in data["options"] if o["alias"]}
    unknown = [n for n in listed if n not in known]
    if unknown:
        raise SystemExit("Options reported by CONFIG GET * but missing from the extract: %s" % unknown)

    # Warnings every test server logs, so startup checks report only new ones.
    port = free_port_block()
    ctx.remember_port(port)
    plain = Server(ctx, ctx.new_dir("plain"), ctx.base_lines(port), port)
    plain.start()
    plain.stop()
    ctx.base_warnings = {l for l in (ctx.normalize(x) for x in clean_log(plain.output(), limit=400)) if WARNING_RE.search(l)}

    present = [o for o in data["options"] if live.get(o["name"]) is not None]
    jobs = []
    for opt in present:
        name = opt["name"]
        # The default from the source, so both platforms test the same values
        # (the running server may report another one, e.g. a lowered maxclients).
        default = source_default(opt, live[name])
        if name == "dir":
            default = "./"
        if name not in STARTUP_DEFAULT_SKIP:
            jobs.append((opt, "default", default))
        jobs.append((opt, "test", pick_test_value(opt, default)))
    results = {o["name"]: {"present": live.get(o["name"]) is not None,
                           "default_live": ctx.normalize(live.get(o["name"]))} for o in data["options"]}
    for name, why in STARTUP_DEFAULT_SKIP.items():
        if name in results:
            results[name]["startup_default"] = {"skipped": why}

    def run_job(job):
        opt, kind, value = job
        return opt["name"], kind, startup_check(ctx, opt, value, kind)
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for name, kind, res in pool.map(run_job, jobs):
            results[name]["startup_" + kind] = res

    for name, res in runtime_checks(ctx, present, live).items():
        results[name]["runtime"] = res

    probes = {}
    for name, fn in PROBES:
        try:
            probes[name] = fn(ctx)
        except Exception as e:  # a broken probe is a finding, not a crash
            probes[name] = {"ok": False, "summary": "probe error: %s: %s" % (type(e).__name__, os_error_text(e) if isinstance(e, OSError) else e)}
        print("probe %-18s %s" % (name, probes[name]["summary"]))

    out = {
        "platform": args.platform,
        "redis_version": version_line,
        "config_get_all": listed,
        "options": results,
        "probes": probes,
    }
    write_json(args.out, out)
    failed = sorted(n for n, r in results.items() if r["present"] and not (
        r.get("startup_test", {}).get("ok") and r.get("startup_default", {}).get("ok", True)
        and r.get("runtime", {}).get("ok", True)))
    print("Verified %d options on %s in %.0f s; %d with a failed check: %s"
          % (len(present), args.platform, time.time() - started, len(failed), ", ".join(failed)))
    if not args.keep:
        shutil.rmtree(tmp, ignore_errors=True)


def config_get_all(client):
    reply = client.call("CONFIG", "GET", "*")
    return reply[0::2]


# ---------------------------------------------------------------------------
# render
# ---------------------------------------------------------------------------

STATUS = {
    "works": ("✅", "Works", "Works on Windows as on Linux."),
    "caveat": ("⚠️", "Works, with caveats", "Works, but behaves differently or needs care on Windows."),
    "no-effect": ("➖", "No effect", "Accepted, but does nothing on Windows."),
    "fails": ("❌", "Does not work", "Rejected or broken on Windows."),
    "not-built": ("🚫", "Not in this build", "Compiled out of this build; Redis reports it as an unknown option."),
}
STATUS_ORDER = ["fails", "no-effect", "caveat", "not-built", "works"]
INTERNAL_SECTION = "Internal and testing options"
MODULE_SECTION = "Built-in modules"
OTHER_SECTION = "Other directives"
DIRECTIVE_SECTIONS = {"user": "SECURITY", "sentinel": OTHER_SECTION}
FLAG_NAMES = {
    "SENSITIVE_CONFIG": "sensitive (hidden from logs)", "DEBUG_CONFIG": "debug",
    "HIDDEN_CONFIG": "hidden from CONFIG GET *", "PROTECTED_CONFIG": "protected (needs enable-protected-configs to change at runtime)",
    "DENY_LOADING_CONFIG": "can't be changed while loading data", "MULTI_ARG_CONFIG": "takes several values",
    "VOLATILE_CONFIG": "re-read on change (file contents may change)", "MODULE_CONFIG": "registered by a built-in module",
}


def parse_notes(path):
    """windows-notes.md: '## name[, name...]', a 'status:' line, then Markdown."""
    notes, current = {}, None
    for line in read_text(path).splitlines():
        m = re.match(r"^## (.+)$", line)
        if m:
            current = {"status": None, "text": []}
            for name in m.group(1).split(","):
                notes[name.strip().strip("`")] = current
            continue
        if current is None:
            continue
        m = re.match(r"^status:\s*(\S+)\s*$", line)
        if m and current["status"] is None and not current["text"]:
            if m.group(1) not in STATUS:
                raise SystemExit("Unknown status %r in %s" % (m.group(1), path))
            current["status"] = m.group(1)
            continue
        current["text"].append(line)
    for note in notes.values():
        if isinstance(note["text"], list):
            note["text"] = "\n".join(note["text"]).strip()
    return notes


def section_title(raw):
    t = raw.strip()
    if t in (INTERNAL_SECTION, MODULE_SECTION, OTHER_SECTION):
        return t
    t = t[0] + t[1:].lower()
    for a, b in (("tls/ssl", "TLS/SSL"), ("i/o", "I/O"), ("oom", "OOM"), ("docker/nat", "Docker/NAT"),
                 ("redis cluster", "Redis Cluster"), ("Redis cluster", "Redis Cluster"), ("Tls/ssl", "TLS/SSL")):
        t = t.replace(a, b)
    return t


def slug(text):
    return re.sub(r"-+", "-", re.sub(r"[^a-z0-9]+", "-", text.lower())).strip("-")


def md_code(value):
    if value is None:
        return "–"
    v = str(value)
    if v == "":
        return '`""`'
    v = v.replace("|", "\\|")
    return "``%s``" % v if "`" in v else "`%s`" % v


def md_text(text):
    return (text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
            .replace("*", "\\*").replace("_", "\\_").replace("|", "\\|").replace("`", "\\`"))


def render_block(block):
    """redis.conf comment block to Markdown: prose paragraphs and code."""
    out, para, code = [], [], []

    def flush_para():
        if para:
            if any(re.match(r"^\s*([-*]|\d+[.)]|[a-z-]+\s+-)\s", l) for l in para[1:]):
                out.append("  \n".join(md_text(l.strip()) for l in para))
            else:
                out.append(md_text(" ".join(l.strip() for l in para)))
            para.clear()

    def flush_code():
        if code:
            while code and not code[-1].strip():
                code.pop()
            out.append("```\n" + "\n".join(code) + "\n```")
            code.clear()

    for line in block["lines"]:
        text = line["text"]
        is_code = line["directive"] or line["active"] or text.startswith(("  ", "\t")) or \
            (code and text.strip() and not re.match(r"^[A-Z]", text))
        if not text.strip():
            if code:
                code.append("")
            else:
                flush_para()
            continue
        if is_code:
            flush_para()
            code.append(text if not line["active"] else text + "    # active in redis.conf")
        else:
            flush_code()
            para.append(text)
    flush_para()
    flush_code()
    return "\n\n".join(out)


def check_cell(res):
    if res is None:
        return "–"
    if "skipped" in res:
        return "skipped: " + md_text(res["skipped"])
    if res.get("ok"):
        cell = "✅"
        if "value" in res and res.get("value") != res.get("value_set"):
            cell += " reads back " + md_code(res.get("value"))
        if res.get("warnings"):
            cell += "<br>log: " + md_text(" / ".join(res["warnings"]))
        if res.get("note"):
            cell += "<br>" + md_text(res["note"])
        return cell
    detail = res.get("set") if "set" in res else " / ".join((res.get("error") or [])[-2:])
    if res.get("log"):
        detail += " / " + " / ".join(res["log"][-2:])
    return "❌ " + md_text(detail or "failed")


def outcome(res):
    """What a check did, reduced to what should match across platforms."""
    if res is None or "skipped" in res:
        return None
    return (bool(res.get("ok")), res.get("value"))


def auto_status(name, win, lin):
    if not win.get("present"):
        return "not-built", []
    diffs = []
    for key, label in (("startup_default", "startup with the default"), ("startup_test", "startup with a test value"),
                       ("runtime", "CONFIG SET")):
        w, l = outcome(win.get(key)), outcome(lin.get(key) if lin else None)
        if w is None:
            continue
        if not w[0] and (l is None or l[0]):
            diffs.append("%s fails on Windows" % label)
        elif l is not None and w != l:
            diffs.append("%s reads back a different value than on Linux" % label)
    if lin and lin.get("present") and win.get("default_live") != lin.get("default_live"):
        diffs.append("default differs from Linux")
    return ("fails" if any("fails" in d for d in diffs) else "caveat" if diffs else "works"), diffs


def conf_diff(upstream, packaged):
    """Lines the fork's packaging changed in redis.conf."""
    import difflib
    a, b = upstream.splitlines(), packaged.splitlines()
    changes = []
    for tag, i1, i2, j1, j2 in difflib.SequenceMatcher(None, a, b, autojunk=False).get_opcodes():
        if tag != "equal":
            changes.append((a[i1:i2], b[j1:j2]))
    return changes


def cmd_render(args):
    data = load_json(args.options)
    win = load_json(args.windows)
    lin = load_json(args.linux) if args.linux else None
    notes = parse_notes(args.notes)
    conf = data["redis_conf"]
    version = data["redis_version"]
    out_dir = args.out
    names = [o["name"] for o in data["options"]] + [d["name"] for d in data["directives"]]
    unknown_notes = sorted(n for n in notes if n not in names and n not in ("service",))
    if unknown_notes:
        raise SystemExit("windows-notes.md names unknown options: %s" % unknown_notes)

    blocks_for = {}
    for m in conf["mentions"]:
        blocks_for.setdefault(m["option"], []).append(m["block"])
    active_for = {}
    for a in conf["active"]:
        active_for.setdefault(a["option"], []).append(a["value"])
    packaged_active = {}
    if args.packaged_conf:
        packaged = parse_redis_conf(read_text(args.packaged_conf), set(names) | {o["alias"] for o in data["options"] if o["alias"]})
        for a in packaged["active"]:
            packaged_active.setdefault(a["option"], []).append(a["value"])

    entries, problems = [], []
    for opt in data["options"] + [dict(d, type="directive", flags=[], modifiable=False) for d in data["directives"]]:
        name = opt["name"]
        is_directive = opt["type"] == "directive"
        w = win["options"].get(name, {"present": True}) if not is_directive else {"present": True}
        l = (lin["options"].get(name) if lin else None) if not is_directive else None
        if is_directive:
            status, diffs = "works", []
        else:
            status, diffs = auto_status(name, w, l)
        note = notes.get(name)
        if note and note["status"]:
            if status == "fails" and note["status"] == "works":
                problems.append("%s: notes say works, CI says: %s" % (name, "; ".join(diffs)))
            final = note["status"]
        else:
            final = status
        if final == "works" and status == "caveat" and not (note and note["status"]):
            final = "caveat"
        if status == "fails" and not note:
            problems.append("%s: fails on Windows but has no note in windows-notes.md (%s)" % (name, "; ".join(diffs)))
        if name in blocks_for:
            section = conf["blocks"][blocks_for[name][0]]["section"]
        elif "HIDDEN_CONFIG" in opt["flags"]:
            section = INTERNAL_SECTION
        elif "MODULE_CONFIG" in opt["flags"]:
            section = MODULE_SECTION
        else:
            section = DIRECTIVE_SECTIONS.get(name, OTHER_SECTION)
        entries.append({"opt": opt, "win": w, "lin": l, "status": final, "auto": status, "diffs": diffs,
                        "note": note, "section": section})

    section_order = [s for s in conf["sections"] if any(e["section"] == s for e in entries)]
    for extra in (MODULE_SECTION, OTHER_SECTION, INTERNAL_SECTION):
        if any(e["section"] == extra for e in entries) and extra not in section_order:
            section_order.append(extra)

    if os.path.isdir(out_dir):
        for old in glob.glob(os.path.join(out_dir, "*.md")):
            os.remove(old)
    os.makedirs(out_dir, exist_ok=True)

    def page_of(section):
        return "%s.md" % slug(section_title(section))

    def link(e):
        return "[`%s`](%s#%s)" % (e["opt"]["name"], page_of(e["section"]), slug(e["opt"]["name"]))

    # Section pages
    for section in section_order:
        rows = [e for e in entries if e["section"] == section]
        title = section_title(section)
        lines = ["# %s" % title, "",
                 "Part of the [Redis %s configuration guide for Windows](README.md). "
                 "Descriptions are quoted from the redis.conf that ships with Redis %s." % (version, version), ""]
        intro_blocks = [i for i, b in enumerate(conf["blocks"]) if b["section"] == section
                        and not any(l["directive"] for l in b["lines"])]
        if intro_blocks and section not in (INTERNAL_SECTION, MODULE_SECTION, OTHER_SECTION):
            lines += [render_block(conf["blocks"][intro_blocks[0]]), ""]
        lines += ["| Option | Windows | Default | Runtime change |", "|---|---|---|---|"]
        for e in rows:
            icon, label, _ = STATUS[e["status"]]
            default = e["win"].get("default_live") if e["opt"]["type"] != "directive" else None
            default = "start folder" if "<tmp>" in (default or "") else md_code(default)
            lines.append("| [`%s`](#%s) | %s %s | %s | %s |" % (
                e["opt"]["name"], slug(e["opt"]["name"]), icon, label, default,
                "–" if e["opt"]["type"] == "directive" else ("yes" if e["opt"]["modifiable"] else "restart")))
        lines.append("")
        for e in rows:
            lines += render_option(e, conf, blocks_for, active_for, packaged_active, lin is not None)
        write_text(os.path.join(out_dir, page_of(section)), "\n".join(lines))

    # Index page
    counts = {k: sum(1 for e in entries if e["status"] == k and e["opt"]["type"] != "directive") for k in STATUS}
    total = sum(1 for e in entries if e["opt"]["type"] != "directive")
    lines = [
        "# Redis %s configuration guide for Windows" % version,
        "",
        "Every configuration option of Redis %s, checked against this fork's Windows build "
        "(MSYS2, x64) by starting `redis-server.exe` with it. Generated by "
        "[`tools/config-guide`](../../tools/config-guide/README.md) from the Redis source and CI test "
        "results; don't edit these pages by hand." % version,
        "",
        "The option descriptions and configuration excerpts are quoted from Redis's `redis.conf`, "
        "Copyright (c) Redis Ltd. and contributors, and stay under Redis's licenses "
        "([REDIS-LICENSE.txt](REDIS-LICENSE.txt), [REDISCONTRIBUTIONS.txt](REDISCONTRIBUTIONS.txt)). The rest is "
        "under this project's [Apache License 2.0](../../LICENSE).",
        "",
        "- Windows build tested: `%s` on `%s`" % (win["redis_version"], win["probes"].get("basics", {}).get("facts", {}).get("os", "?")),
    ]
    if lin:
        lines.append("- Reference: the same source built on Linux (`%s`), so the guide can tell Windows quirks "
                     "from upstream behaviour." % lin["probes"].get("basics", {}).get("facts", {}).get("os", "?"))
    lines += [
        "- %d options from `src/config.c` plus %d directives handled separately, "
        "and the options built-in modules register." % (total - sum(1 for e in entries if "MODULE_CONFIG" in e["opt"]["flags"]),
                                                         len(data["directives"])),
        "",
        "## How each option was checked",
        "",
        "1. **Startup with the default**: a config file with the option at its default value.",
        "2. **Startup with a test value**: the same with a non-default value; the value Redis reports back "
        "with `CONFIG GET` is compared with Linux.",
        "3. **CONFIG SET**: for options that can change at runtime, set the test value, read it back, "
        "and set the original back.",
        "",
        "The status combines those results with hand-written notes in "
        "[`windows-notes.md`](../../tools/config-guide/windows-notes.md) for options that are accepted but "
        "do nothing on Windows (for example Linux kernel settings).",
        "",
        "| Status | Meaning | Options |",
        "|---|---|---|",
    ]
    for key in STATUS_ORDER:
        icon, label, meaning = STATUS[key]
        lines.append("| %s %s | %s | %d |" % (icon, label, meaning, counts[key]))
    lines += ["", "## Windows at a glance", ""]
    for key in ("fails", "no-effect", "caveat", "not-built"):
        rows = [e for e in entries if e["status"] == key]
        if not rows:
            continue
        icon, label, _ = STATUS[key]
        lines += ["### %s %s" % (icon, label), ""]
        for e in rows:
            summary = first_sentence(e["note"]["text"]) if e["note"] and e["note"]["text"] else "; ".join(e["diffs"])
            lines.append("- %s: %s" % (link(e), summary or STATUS[key][2]))
        lines.append("")

    lines += ["## Behaviour checks", "",
              "Beyond single options, CI checks behaviour that commonly differs on Windows. "
              "Linux runs the same checks on the same source as the reference.", "",
              "| Check | Windows | Linux |" if lin else "| Check | Windows |",
              "|---|---|---|" if lin else "|---|---|"]
    for name, _fn in PROBES:
        cells = [probe_cell(win["probes"].get(name, {}))]
        if lin:
            cells.append(probe_cell(lin["probes"].get(name, {})))
        lines.append("| %s | %s |" % (PROBE_TITLES.get(name, name), " | ".join(cells)))
    lines.append("")
    detailed = [(n, win["probes"][n]["details"]) for n, _ in PROBES if win["probes"].get(n, {}).get("details")]
    if detailed:
        lines += ["Details from the Windows run:", ""]
        for n, details in detailed:
            lines.append("- %s: %s" % (PROBE_TITLES.get(n, n), " / ".join(md_text(d) for d in details)))
        lines.append("")
    paths = win["probes"].get("paths", {})
    if paths.get("forms"):
        lines += ["### Path spellings on Windows", "",
                  "`dir` and `logfile` set in redis.conf to the same folder spelled in different ways "
                  "(then `SAVE`, and a check that the files landed in that folder):", "",
                  "| Spelling in redis.conf | Accepted | dump.rdb in the folder | log file in the folder |",
                  "|---|---|---|---|"]
        for f in paths["forms"]:
            lines.append("| %s | %s | %s | %s |" % (md_text(f["form"]), "✅" if f.get("dir") == "accepted" else "❌ " + md_text(f.get("dir", "")),
                                                     yes_no(f.get("save_lands_in_folder")), yes_no(f.get("logfile_in_folder"))))
        for p in paths.get("preload", []):
            lines.append("")
            lines.append("`preload-file rdb:%s`: %s" % (md_text(p["form"]), "accepted" if p["accepted"] else "rejected (" + md_text(p.get("error") or "") + ")"))
        lines.append("")
    inc = win["probes"].get("include", {})
    if inc.get("forms"):
        lines += ["`include` with: " + ", ".join("%s %s" % (md_text(f["form"]), "✅" if f["applied"] else "❌") for f in inc["forms"]), ""]

    if args.packaged_conf:
        changes = conf_diff(read_text(args.upstream_conf), read_text(args.packaged_conf)) if args.upstream_conf else []
        lines += ["## This fork's redis.conf", "",
                  "The release zips ship the upstream redis.conf with these changes:", ""]
        if changes:
            for old, new in changes:
                lines += ["```diff"] + ["- " + l for l in old] + ["+ " + l for l in new] + ["```", ""]
        else:
            lines += ["None.", ""]
    service = notes.get("service")
    lines += ["## Running as a Windows service", ""]
    if service:
        lines += [service["text"], ""]

    lines += ["## All options", ""]
    for section in section_order:
        rows = [e for e in entries if e["section"] == section]
        lines.append("**[%s](%s)**: %s" % (section_title(section), page_of(section),
                                           ", ".join("%s %s" % (STATUS[e["status"]][0], link(e).replace(page_of(section), page_of(section))) for e in rows)))
        lines.append("")
    if data["deprecated"]:
        lines += ["Deprecated names that Redis still accepts and ignores: %s." % ", ".join("`%s`" % d for d in data["deprecated"]), ""]
    write_text(os.path.join(out_dir, "README.md"), "\n".join(lines))

    for p in problems:
        print("::warning::%s" % p)
    print("Rendered %d options in %d sections to %s" % (len(entries), len(section_order), out_dir))
    if problems and args.strict:
        raise SystemExit("%d problems; see the warnings above" % len(problems))


PROBE_TITLES = {
    "basics": "Memory allocator, event loop, Lua", "bgsave": "BGSAVE, AOF rewrite, reload",
    "maxclients": "`maxclients 10000`", "connections": "Many clients at once (up to 3000)", "unixsocket": "Unix socket", "daemonize": "`daemonize yes`",
    "paths": "Windows path spellings", "include": "`include` paths", "tls": "TLS connection",
    "io-threads": "`io-threads 4` under load", "config-rewrite": "`CONFIG REWRITE`",
    "modules": "Modules", "process-terminate": "Process stopped without SHUTDOWN (Windows: TerminateProcess, as Task Manager's End task; Linux: SIGTERM)",
    "replication": "Replication (same host)",
}


def probe_cell(p):
    if not p:
        return "–"
    if p.get("skipped"):
        return "– " + md_text(p.get("summary", ""))
    text = re.sub(r"\\`([^`\\]*)\\`", r"`\1`", md_text(p.get("summary", "")))
    return ("✅ " if p.get("ok") else "⚠️ ") + text


def yes_no(v):
    return "–" if v is None else ("yes" if v else "no")


def first_sentence(text):
    para = text.strip().split("\n\n")[0].replace("\n", " ")
    m = re.match(r"(.+?[.!?])(\s|$)", para)
    return m.group(1) if m else para


def render_option(e, conf, blocks_for, active_for, packaged_active, have_linux):
    opt, w, l = e["opt"], e["win"], e["lin"]
    name = opt["name"]
    icon, label, _ = STATUS[e["status"]]
    out = ["## %s" % name, "", "**Windows: %s %s**" % (icon, label), ""]
    if e["note"] and e["note"]["text"]:
        out += [e["note"]["text"], ""]
    elif e["diffs"]:
        out += ["CI found: %s." % "; ".join(e["diffs"]), ""]
    rows = []
    if opt["type"] == "directive":
        rows.append(("Kind", "config file directive (not a CONFIG GET/SET option)"))
        rows.append(("What it does", md_text(opt["summary"])))
    else:
        t = opt["type"]
        if t == "integer":
            bounds = ""
            if isinstance(opt.get("lower"), int) and isinstance(opt.get("upper"), int):
                bounds = ", %s to %s" % (fmt_int(opt["lower"]), fmt_int(opt["upper"]))
            extra = ", accepts units like 1gb" if opt.get("memory") else ""
            extra += ", or a percentage of maxmemory" if opt.get("percent") else ""
            extra += ", octal" if opt.get("octal") else ""
            t = "integer%s%s" % (bounds, extra)
        elif t == "enum":
            t = ("one or more of" if opt.get("multi") else "one of") + " " + ", ".join("`%s`" % v for v in opt["values"])
        elif t == "special":
            t = "special (own syntax, see the description)"
        rows.append(("Type", t))
        if w.get("present"):
            default = w.get("default_live")
            rows.append(("Default", "the folder redis-server was started in" if "<tmp>" in (default or "")
                         else md_code(default)))
            if l and l.get("present") and l.get("default_live") != w.get("default_live"):
                rows.append(("Default on Linux", md_code(l.get("default_live"))))
        else:
            rows.append(("Default in the source", md_code(opt.get("default"))))
        if opt.get("condition"):
            rows.append(("Compiled only with", "`%s`" % opt["condition"]))
        if opt.get("alias"):
            rows.append(("Alias", "`%s`" % opt["alias"]))
        rows.append(("Change at runtime", "yes, with CONFIG SET" if opt["modifiable"] else "no, set it in redis.conf and restart"))
        flags = [FLAG_NAMES[f] for f in opt["flags"] if f in FLAG_NAMES]
        if flags:
            rows.append(("Notes", ", ".join(flags)))
    if active_for.get(name):
        rows.append(("Upstream redis.conf sets", ", ".join(md_code(v) for v in active_for[name])))
    if packaged_active.get(name) is not None and packaged_active.get(name) != active_for.get(name):
        rows.append(("This fork's redis.conf sets", ", ".join(md_code(v) for v in packaged_active[name])))
    out += ["| | |", "|---|---|"] + ["| %s | %s |" % r for r in rows] + [""]

    if opt["type"] != "directive" and w.get("present"):
        checks = [("startup_default", "Startup with the default"), ("startup_test", "Startup with %s" % md_code(test_value_shown(w, "startup_test"))),
                  ("runtime", "CONFIG SET %s" % md_code(test_value_shown(w, "runtime")))]
        out += ["| Check | Windows | Linux |" if have_linux else "| Check | Windows |",
                "|---|---|---|" if have_linux else "|---|---|"]
        for key, title in checks:
            if key == "runtime" and not opt["modifiable"]:
                continue
            cells = [check_cell(w.get(key))]
            if have_linux:
                cells.append(check_cell(l.get(key) if l else None))
            out.append("| %s | %s |" % (title, " | ".join(cells)))
        out.append("")
    blocks = blocks_for.get(name, [])
    if blocks:
        out += ["<details><summary>Description from redis.conf</summary>", ""]
        for b in blocks:
            out += [render_block(conf["blocks"][b]), ""]
        out += ["</details>", ""]
    return out


def test_value_shown(w, key):
    res = w.get(key) or {}
    return res.get("value_set")


def fmt_int(n):
    for value, text in ((2**63 - 1, "2^63-1"), (2**64 - 1, "2^64-1"), (2**31 - 1, "2^31-1"),
                        (-2**31, "-2^31"), (2**32 - 1, "2^32-1")):
        if n == value:
            return text
    return "{:,}".format(n).replace(",", " ") if abs(n) >= 10000 else str(n)


def write_text(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text.rstrip() + "\n")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    p = sub.add_parser("extract")
    p.add_argument("--source", required=True, help="Redis source tree (tarball extracted)")
    p.add_argument("--out", required=True)
    p.set_defaults(func=cmd_extract)
    p = sub.add_parser("verify")
    p.add_argument("--options", required=True, help="output of extract")
    p.add_argument("--bin", required=True, help="folder with redis-server and redis-cli")
    p.add_argument("--platform", required=True, choices=["windows", "linux"])
    p.add_argument("--out", required=True)
    p.add_argument("--workdir", help="scratch folder (default: a new temp folder)")
    p.add_argument("--jobs", type=int, default=4)
    p.add_argument("--no-tls", action="store_true")
    p.add_argument("--openssl", help="openssl program for the test certificates (default: the one on PATH)")
    p.add_argument("--keep", action="store_true", help="keep the scratch folder")
    p.set_defaults(func=cmd_verify)
    p = sub.add_parser("render")
    p.add_argument("--options", required=True)
    p.add_argument("--windows", required=True, help="verify output from Windows")
    p.add_argument("--linux", help="verify output from Linux (reference)")
    p.add_argument("--notes", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "windows-notes.md"))
    p.add_argument("--upstream-conf", help="redis.conf from the source tarball")
    p.add_argument("--packaged-conf", help="redis.conf from the release zip")
    p.add_argument("--out", required=True)
    p.add_argument("--strict", action="store_true", help="fail on unexplained Windows failures")
    p.set_defaults(func=cmd_render)
    args = parser.parse_args()
    args.func(args)
