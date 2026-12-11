"""Generates the application icon (standard library only).

Run from the repository root:  python3 tools/make-icons.py
The .ico file is committed; a normal build never runs this script.
Motif: the violet hexagon with the product tree (one leaf green), the same drawing as
TrayIcon.CreateIcon and docs/design/Main.dc.html. 16 and 20 px use the simplified glyph (three dots).
"""
import math
import struct
import zlib
from pathlib import Path

VIOLET = (0x6B, 0x3F, 0xD4, 255)
WHITE = (255, 255, 255, 255)
LEAF = (0x7F, 0xE3, 0xB4, 255)
OUT = Path("src/DTrackMcp.Manager/Assets")


def hexagon(r):
    pts = [(12 + r * math.cos(math.radians(60 * i - 90)), 12 + r * math.sin(math.radians(60 * i - 90))) for i in range(6)]

    def inside(x, y):
        hit = False
        j = len(pts) - 1
        for i in range(len(pts)):
            xi, yi = pts[i]
            xj, yj = pts[j]
            if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
                hit = not hit
            j = i
        return hit
    return inside


def segment(ax, ay, bx, by, width):
    def inside(x, y):
        vx, vy = bx - ax, by - ay
        t = max(0.0, min(1.0, ((x - ax) * vx + (y - ay) * vy) / (vx * vx + vy * vy)))
        px, py = ax + t * vx - x, ay + t * vy - y
        return px * px + py * py <= (width / 2) ** 2
    return inside


def circle(cx, cy, r):
    return lambda x, y: (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def layers(small):
    if small:
        return [
            (hexagon(11.3), VIOLET),
            (circle(12, 6.9, 3.2), WHITE),
            (circle(7.4, 16.6, 3.2), WHITE),
            (circle(16.6, 16.6, 3.2), LEAF),
        ]
    return [
        (hexagon(10.8), VIOLET),
        (segment(12, 9.2, 12, 12, 1.4), WHITE),
        (segment(7.8, 12, 16.2, 12, 1.4), WHITE),
        (segment(7.8, 12, 7.8, 14.3, 1.4), WHITE),
        (segment(16.2, 12, 16.2, 14.3, 1.4), WHITE),
        (circle(12, 7.4, 2.3), WHITE),
        (circle(7.8, 16.2, 2.3), WHITE),
        (circle(16.2, 16.2, 2.3), LEAF),
    ]


def render(size, samples=4):
    pixels = []
    shapes = layers(size <= 20)
    for py in range(size):
        row = []
        for px in range(size):
            acc = [0.0, 0.0, 0.0, 0.0]
            for sy in range(samples):
                for sx in range(samples):
                    x = (px + (sx + 0.5) / samples) * 24 / size
                    y = (py + (sy + 0.5) / samples) * 24 / size
                    color = (0, 0, 0, 0)
                    for test, c in shapes:
                        if test(x, y):
                            color = c
                    a = color[3] / 255
                    acc[0] += color[0] * a
                    acc[1] += color[1] * a
                    acc[2] += color[2] * a
                    acc[3] += a
            n = samples * samples
            alpha = acc[3] / n
            if alpha == 0:
                row.append((0, 0, 0, 0))
            else:
                row.append(tuple(round(acc[i] / n / alpha) for i in range(3)) + (round(alpha * 255),))
        pixels.append(row)
    return pixels


def png(pixels):
    size = len(pixels)
    raw = b"".join(b"\x00" + bytes(v for p in row for v in p) for row in pixels)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def dib(pixels):
    size = len(pixels)
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    xor = b"".join(bytes((b, g, r, a)) for row in reversed(pixels) for (r, g, b, a) in row)
    mask_row = math.ceil(size / 32) * 4
    return header + xor + b"\x00" * (mask_row * size)


def ico(path, sizes):
    images = [(s, png(render(s)) if s >= 256 else dib(render(s))) for s in sizes]
    offset = 6 + 16 * len(images)
    directory, blobs = b"", b""
    for s, data in images:
        directory += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(data), offset + len(blobs))
        blobs += data
    path.write_bytes(struct.pack("<HHH", 0, 1, len(images)) + directory + blobs)


OUT.mkdir(parents=True, exist_ok=True)
ico(OUT / "app.ico", [16, 20, 24, 32, 40, 48, 64, 256])
print("written:", sorted(p.name for p in OUT.glob("*.ico")))
