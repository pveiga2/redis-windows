"""Open many client connections at once and check redis-server survives.

The MSYS2 build uses select(), and with the default FD_SETSIZE of 1024 a
client fd past that limit overwrote memory: the server crashed at about 1,140
connections. Built with -DFD_SETSIZE=4096 it serves 2,000.

Usage: python test-many-clients.py <folder with redis-server> [connections]
"""
import os
import socket
import subprocess
import sys
import tempfile
import time

dist = sys.argv[1]
want = int(sys.argv[2]) if len(sys.argv) > 2 else 2000
port = 26379
exe = os.path.join(dist, "redis-server.exe" if os.name == "nt" else "redis-server")
workdir = tempfile.mkdtemp(prefix="many-clients-")
log = open(os.path.join(workdir, "redis.log"), "wb")
proc = subprocess.Popen([os.path.abspath(exe), "--port", str(port), "--bind", "127.0.0.1", "--save", ""],
                        cwd=workdir, stdout=log, stderr=subprocess.STDOUT)


def ping(sock):
    sock.sendall(b"PING\r\n")
    return sock.recv(64).startswith(b"+PONG")


try:
    for _ in range(100):
        try:
            main = socket.create_connection(("127.0.0.1", port), timeout=10)
            break
        except OSError:
            time.sleep(0.1)
    else:
        sys.exit("redis-server did not start")
    socks, failure = [], None
    try:
        while len(socks) < want:
            s = socket.create_connection(("127.0.0.1", port), timeout=10)
            socks.append(s)
            if not ping(s):
                failure = "connection %d got no PONG" % len(socks)
                break
    except OSError as e:
        failure = "connection %d: %s" % (len(socks), e)
    try:
        alive = ping(main)
    except OSError:
        alive = False
    for s in socks:
        s.close()
    print("%d connections opened, server alive: %s, failure: %s" % (len(socks), alive, failure))
    if failure or not alive:
        log.flush()
        print("".join(open(os.path.join(workdir, "redis.log"), encoding="utf-8", errors="replace").readlines()[-30:]))
        sys.exit(1)
finally:
    proc.kill()
    proc.wait()
