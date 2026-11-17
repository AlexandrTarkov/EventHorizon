#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Режет ЛИСТ частей персонажа от GPT (9 частей на зелёном фоне, 3 ряда по 3) на
отдельные файлы и сразу прогоняет каждый через prep_texture.

Порядок на листе (слева направо, сверху вниз):
    ряд 1: Head,  Torso, Waist
    ряд 2: Thigh, Leg,   Foot
    ряд 3: Arm,   Forearm, Hand

Использование:
    python slice_sheet.py <лист.png> Characters/<Роль> [--bg #00FF00] [--tol 70]
Пример:
    python slice_sheet.py engineer_sheet.png Characters/Инженер

Части на листе не должны касаться друг друга (между ними виден зелёный фон).
Требуется: pip install pillow
"""
import argparse
import os
import subprocess
import sys
import tempfile
from collections import deque

from PIL import Image

ORDER = [["Head", "Torso", "Waist"], ["Thigh", "Leg", "Foot"], ["Arm", "Forearm", "Hand"]]


def close(c1, c2, tol):
    return sum((a - b) ** 2 for a, b in zip(c1[:3], c2[:3])) <= tol * tol


def blobs(img, bg, tol, min_area):
    w, h = img.size
    px = img.load()
    mask = bytearray(w * h)
    for y in range(h):
        for x in range(w):
            if not close(px[x, y], bg, tol):
                mask[y * w + x] = 1
    seen = bytearray(w * h)
    out = []
    for y in range(h):
        for x in range(w):
            i = y * w + x
            if not mask[i] or seen[i]:
                continue
            dq = deque([(x, y)]); seen[i] = 1
            x0 = x1 = x; y0 = y1 = y; area = 0
            while dq:
                cx, cy = dq.popleft(); area += 1
                x0 = min(x0, cx); x1 = max(x1, cx); y0 = min(y0, cy); y1 = max(y1, cy)
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < w and 0 <= ny < h:
                        j = ny * w + nx
                        if mask[j] and not seen[j]:
                            seen[j] = 1; dq.append((nx, ny))
            if area >= min_area:
                out.append((x0, y0, x1 + 1, y1 + 1, area))
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("sheet")
    ap.add_argument("key", help="Characters/<Роль>")
    ap.add_argument("--bg", default=None)
    ap.add_argument("--tol", type=int, default=70)
    ap.add_argument("--torso-trim", type=float, default=0.0,
                    help="срезать низ торса (доля), если ремень нарисован и на торсе, и на тазе; обычно 0.17")
    a = ap.parse_args()

    img = Image.open(a.sheet).convert("RGB")
    bg = tuple(int(a.bg.lstrip("#")[i:i + 2], 16) for i in (0, 2, 4)) if a.bg else img.getpixel((0, 0))
    min_area = img.size[0] * img.size[1] // 2000
    found = blobs(img, bg, a.tol, min_area)
    if len(found) != 9:
        sys.exit(f"Нашёл {len(found)} частей вместо 9. Части должны стоять отдельно, не касаясь друг друга "
                 f"(попробуй --tol 40..110).")

    found.sort(key=lambda b: (b[1] + b[3]) / 2)
    rows = [sorted(found[i * 3:(i + 1) * 3], key=lambda b: b[0]) for i in range(3)]

    here = os.path.dirname(os.path.abspath(__file__))
    prep = os.path.join(here, "prep_texture.py")
    with tempfile.TemporaryDirectory() as tmp:
        for r, row in enumerate(rows):
            for c, (x0, y0, x1, y1, _) in enumerate(row):
                name = ORDER[r][c]
                p = os.path.join(tmp, name + ".png")
                img.crop((x0, y0, x1, y1)).save(p)
                cmd = [sys.executable, prep, p, a.key.rstrip("/") + "/" + name, "--tol", str(a.tol)]
                if a.bg:
                    cmd += ["--bg", a.bg]
                if name == "Torso" and a.torso_trim > 0:
                    cmd += ["--trim-bottom", str(a.torso_trim)]
                subprocess.check_call(cmd)


if __name__ == "__main__":
    main()
