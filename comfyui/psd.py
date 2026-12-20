"""Writes an 8-bit RGB PSD with named layers. Only numpy is needed."""
import struct

import numpy as np


def _packbits(row):
    """PackBits for one row: runs of three or more equal bytes, the rest as literals."""
    n = len(row)
    edges = np.flatnonzero(np.diff(row)) + 1
    starts = np.concatenate(([0], edges))
    ends = np.concatenate((edges, [n]))
    keep = ends - starts >= 3
    out, pos, raw = bytearray(), 0, row.tobytes()

    def literal(a, b):
        for i in range(a, b, 128):
            j = min(i + 128, b)
            out.append(j - i - 1)
            out.extend(raw[i:j])

    for a, b in zip(starts[keep].tolist(), ends[keep].tolist()):
        literal(pos, a)
        for i in range(a, b, 128):
            m = min(128, b - i)
            if m == 1:
                out.extend((0, raw[a]))
            else:
                out.extend((257 - m, raw[a]))
        pos = b
    literal(pos, n)
    return bytes(out)


def _rows(channel):
    rows = [_packbits(r) for r in channel]
    return struct.pack(f">{len(rows)}H", *map(len, rows)), b"".join(rows)


def _record(name, x, y, rgba):
    h, w = rgba.shape[:2]
    data, sizes = [], []
    for cid, c in ((-1, 3), (0, 0), (1, 1), (2, 2)):
        counts, rows = _rows(np.ascontiguousarray(rgba[..., c]))
        blob = struct.pack(">H", 1) + counts + rows
        blob += b"\0" * (len(blob) % 2)  # some readers take for granted that every channel starts at an even place
        data.append(blob)
        sizes.append((cid, len(blob)))
    short = name.encode("ascii", "replace")[:255]
    pascal = bytes([len(short)]) + short
    pascal += b"\0" * (-len(pascal) % 4)
    wide = name.encode("utf-16-be")
    luni = struct.pack(">I", len(wide) // 2) + wide
    luni += b"\0" * (-len(luni) % 4)
    extra = struct.pack(">II", 0, 0) + pascal + b"8BIMluni" + struct.pack(">I", len(luni)) + luni
    head = struct.pack(">iiiiH", y, x, y + h, x + w, 4)
    head += b"".join(struct.pack(">hI", cid, size) for cid, size in sizes)
    head += b"8BIMnorm" + bytes([255, 0, 0, 0]) + struct.pack(">I", len(extra)) + extra
    return head, b"".join(data)


def write(path, width, height, layers, composite):
    """layers: (name, x, y, HxWx4 uint8), back to front. composite: height x width x 3 uint8, the flat picture."""
    records = [_record(*layer) for layer in layers]
    info = struct.pack(">h", len(records)) + b"".join(r[0] for r in records) + b"".join(r[1] for r in records)
    info += b"\0" * (len(info) % 2)
    section = struct.pack(">I", len(info)) + info + struct.pack(">I", 0)
    flat = [_rows(np.ascontiguousarray(composite[..., c])) for c in range(3)]
    with open(path, "wb") as f:
        f.write(b"8BPS" + struct.pack(">H6xHIIHH", 1, 3, height, width, 8, 3))
        f.write(struct.pack(">II", 0, 0))
        f.write(struct.pack(">I", len(section)) + section)
        f.write(struct.pack(">H", 1) + b"".join(c for c, _ in flat) + b"".join(r for _, r in flat))
