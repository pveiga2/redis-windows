"""Start redis-server with a preload-file that names its own files, and check nothing is lost.

On Windows one file has many paths: /cygdrive/c/x, /cygdrive/c/X, and the MSYS2
form Redis may use itself. Redis compared them as text, took its own file for
another one, and deleted the only copy to make room for it.
scripts/build-msys2.sh makes it compare the files.

Each case starts from the same data, loads it with preload-file, then starts
again without it: both starts must find all keys.

Usage: python test-preload-file.py <folder with redis-server>
"""
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time

exe = os.path.abspath(os.path.join(sys.argv[1], "redis-server.exe" if os.name == "nt" else "redis-server"))
port = 26380
KEYS = 1000
top = os.path.realpath(tempfile.mkdtemp(prefix="preload-file-"))
data = os.path.join(top, "data")
log_path = os.path.join(top, "redis.log")


def posix(path):
    """A Windows path as preload-file takes it: /cygdrive/c/..."""
    drive, rest = os.path.splitdrive(path)
    return ("/cygdrive/" + drive[0].lower() if drive else "") + rest.replace("\\", "/")


def command(*args):
    with socket.create_connection(("127.0.0.1", port), timeout=10) as s:
        s.sendall(b"".join([b"*%d\r\n" % len(args)] + [b"$%d\r\n%s\r\n" % (len(a.encode()), a.encode()) for a in args]))
        return s.recv(65536).decode()


def run(options, *commands):
    """Start Redis in the data folder, send the commands, shut it down. Returns the replies, or None if it didn't start."""
    with open(log_path, "wb") as log:
        proc = subprocess.Popen([exe, "--port", str(port), "--bind", "127.0.0.1", "--save", ""] + options,
                                cwd=data, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT)
    try:
        for _ in range(300):
            if proc.poll() is not None:
                return None
            try:
                if command("PING").startswith("+PONG"):
                    break
            except OSError:
                pass
            time.sleep(0.1)
        else:
            return None
        replies = [command(*c) for c in commands]
        try:
            command("SHUTDOWN")
        except OSError:
            pass
        proc.wait(30)
        return replies
    finally:
        if proc.poll() is None:
            proc.kill()
            proc.wait()


def main():
    # A backup from elsewhere: preload-file installs it as the server's own data.
    backup = os.path.join(top, "backup")
    os.mkdir(backup)
    os.mkdir(data)
    fill = "for i=1,%d do redis.call('SET','k:'..i,'v') end" % KEYS
    if run(["--appendonly", "no"], ("EVAL", fill, "0"), ("SAVE",)) is None:
        sys.exit("redis-server did not start")
    shutil.move(os.path.join(data, "dump.rdb"), os.path.join(backup, "dump.rdb"))
    aof = ["--appendonly", "yes"]
    replies = run(aof + ["--preload-file", "rdb:" + posix(backup) + "/dump.rdb"], ("DBSIZE",), ("SET", "late", "v"), ("CONFIG", "GET", "dir"))
    if replies is None or replies[0] != ":%d\r\n" % KEYS:
        sys.exit("a backup from another folder was not loaded: %r" % (replies,))
    if not os.path.exists(os.path.join(backup, "dump.rdb")):
        sys.exit("the backup itself is gone")
    own = replies[2].split("\r\n")[-2] + "/appendonlydir/"
    print("Redis calls its folder %s" % own)

    everything, base_only = KEYS + 1, KEYS
    manifest, base = "appendonly.aof.manifest", "dump.rdb"
    ours = posix(data) + "/appendonlydir/"
    cases = [("aof:" + own + manifest, everything), ("aof:" + ours + manifest, everything),
             ("rdb:" + own + base, base_only), ("rdb:" + ours + base, base_only)]
    if os.name == "nt":  # upper and lower case are the same file
        shouted = ours.replace("/data/", "/DATA/")
        cases += [("aof:" + shouted + manifest, everything), ("aof:" + ours + "APPENDONLY.AOF.manifest", everything),
                  ("rdb:" + shouted + base, base_only), ("rdb:" + ours + "DUMP.rdb", base_only)]

    start = os.path.join(top, "start")
    shutil.copytree(data, start)
    failed = 0
    for preload, keys in cases:
        shutil.rmtree(data)
        shutil.copytree(start, data)
        found = []
        for options in (aof + ["--preload-file", preload], aof):
            replies = run(options, ("DBSIZE",))
            found.append("no start" if replies is None else replies[0].strip(":\r\n"))
        good = found == [str(keys)] * 2
        print("%s  %s: %s keys, then %s without preload-file (expected %d)" % ("ok  " if good else "FAIL", preload, found[0], found[1], keys))
        if not good:
            failed += 1
            print("".join(open(log_path, encoding="utf-8", errors="replace").readlines()[-5:]))
    return failed


try:
    sys.exit(1 if main() else 0)
finally:
    shutil.rmtree(top, ignore_errors=True)
