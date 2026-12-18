"""Compare the exe and dll files of two Redis for Windows builds, section by section.

Usage: python compare-builds.py <build A> <build B>
       python compare-builds.py --list <build>   (SHA-256 of every section, to
                                                  compare builds on different machines)
Each build is a package folder (Redis-<v>-Windows-x64-msys2[-with-Service])
or its zip file.

For every exe and dll in both builds it prints one of:
  identical       same bytes
  same code       code (.text) and every other section the same; only header
                  fields such as the link timestamp and checksum differ
  differs         code differs: .text, or the data appended after the last
                  section (where a .NET single-file exe keeps its program).
                  Lists each section that differs, with how many bytes, and
                  for data sections the text strings found only in A or only in B.
                  A different build ID string moves data, which changes the
                  addresses in .text too; builds from this repository use a
                  fixed build ID, so two of them should have identical code
Exits 0 when no file has different code (.text), 1 otherwise.
Standard library only.
"""
import hashlib
import io
import os
import re
import struct
import sys
import zipfile


def load(path):
    """{file name: bytes} for the exe and dll files of a build folder or zip."""
    files = {}
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as z:
            for name in z.namelist():
                if name.lower().endswith((".exe", ".dll")):
                    files[os.path.basename(name)] = z.read(name)
    else:
        for name in os.listdir(path):
            if name.lower().endswith((".exe", ".dll")):
                with open(os.path.join(path, name), "rb") as f:
                    files[name] = f.read()
    return files


def pe(data):
    """Header fields and sections ({name: bytes}) of a PE file."""
    e_lfanew = struct.unpack_from("<I", data, 0x3C)[0]
    if data[e_lfanew:e_lfanew + 4] != b"PE\0\0":
        raise ValueError("not a PE file")
    coff = e_lfanew + 4
    nsections, timestamp = struct.unpack_from("<HI", data, coff + 2)
    opt_size = struct.unpack_from("<H", data, coff + 16)[0]
    opt = coff + 20
    checksum = struct.unpack_from("<I", data, opt + 64)[0]
    sections = {}
    end = 0
    table = opt + opt_size
    for i in range(nsections):
        raw = data[table + 40 * i:table + 40 * (i + 1)]
        name = raw[:8].rstrip(b"\0").decode("ascii", "replace")
        if name.startswith("/"):  # long name in the COFF string table
            name = "/" + name[1:]
        size, offset = struct.unpack_from("<II", raw, 16)
        sections[name] = data[offset:offset + size]
        end = max(end, offset + size)
    # Bytes after the last section: a .NET single-file app keeps its whole
    # program there (RedisService.exe), so it counts as code.
    sections["(appended data)"] = data[end:]
    # Headers with the timestamp and checksum blanked, to compare the rest.
    headers = bytearray(data[:table + 40 * nsections])
    headers[coff + 4:coff + 8] = b"\0" * 4
    headers[opt + 64:opt + 68] = b"\0" * 4
    return {"timestamp": timestamp, "checksum": checksum, "sections": sections,
            "headers": bytes(headers)}


def strings(blob, minimum=6):
    return set(m.group().decode("ascii") for m in re.finditer(rb"[\x20-\x7e]{%d,}" % minimum, blob))


def compare(name, a, b):
    if a == b:
        return "identical", []
    try:
        pa, pb = pe(a), pe(b)
    except (ValueError, struct.error) as e:
        return "differs", ["  not a PE file: %s" % e]
    lines = []
    if pa["timestamp"] != pb["timestamp"]:
        lines.append("  header: link timestamp %d vs %d" % (pa["timestamp"], pb["timestamp"]))
    if pa["checksum"] != pb["checksum"]:
        lines.append("  header: checksum %08x vs %08x" % (pa["checksum"], pb["checksum"]))
    code_differs = False
    other_differs = pa["headers"] != pb["headers"]
    if other_differs:
        lines.append("  header: %d other bytes differ" % sum(1 for x, y in zip(pa["headers"], pb["headers"]) if x != y))
    for sec in sorted(set(pa["sections"]) | set(pb["sections"])):
        sa, sb = pa["sections"].get(sec), pb["sections"].get(sec)
        if sa == sb:
            continue
        if sa is None or sb is None:
            lines.append("  %s: only in %s" % (sec, "B" if sa is None else "A"))
            other_differs = True
            continue
        if sec in (".text", "(appended data)"):
            code_differs = True
        else:
            other_differs = True
        diff = sum(1 for x, y in zip(sa, sb) if x != y) + abs(len(sa) - len(sb))
        lines.append("  %s: %d of %d bytes differ%s" % (sec, diff, max(len(sa), len(sb)),
                     "" if len(sa) == len(sb) else " (size %d vs %d)" % (len(sa), len(sb))))
        if sec in (".rdata", ".data") or sec.startswith("/"):
            only_a, only_b = strings(sa) - strings(sb), strings(sb) - strings(sa)
            for s in sorted(only_a)[:8]:
                lines.append("      only in A: %r" % s)
            for s in sorted(only_b)[:8]:
                lines.append("      only in B: %r" % s)
    if not code_differs and not other_differs:
        return "same code", lines
    return ("differs" if code_differs else "same code, other sections differ"), lines


def list_sections(path):
    for name, data in sorted(load(path).items()):
        print("%s  %s" % (hashlib.sha256(data).hexdigest(), name))
        try:
            info = pe(data)
        except (ValueError, struct.error):
            continue
        print("    header (no timestamp/checksum)  %s" % hashlib.sha256(info["headers"]).hexdigest())
        for sec, blob in info["sections"].items():
            print("    %-30s  %s  %d bytes" % (sec, hashlib.sha256(blob).hexdigest(), len(blob)))


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--list":
        list_sections(sys.argv[2])
        return
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    a, b = load(sys.argv[1]), load(sys.argv[2])
    if not a or not b:
        sys.exit("no exe or dll files found in %s" % (sys.argv[1] if not a else sys.argv[2]))
    print("A: %s\nB: %s\n" % (sys.argv[1], sys.argv[2]))
    bad = False
    for name in sorted(set(a) | set(b)):
        if name not in a or name not in b:
            print("%-24s only in %s" % (name, "A" if name in a else "B"))
            continue
        verdict, lines = compare(name, a[name], b[name])
        print("%-24s %-34s A %s  B %s" % (name, verdict, hashlib.sha256(a[name]).hexdigest()[:12],
                                          hashlib.sha256(b[name]).hexdigest()[:12]))
        for line in lines:
            print(line)
        bad = bad or verdict == "differs"
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
