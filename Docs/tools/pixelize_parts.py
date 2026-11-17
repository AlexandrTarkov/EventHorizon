#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Пробник пиксельной куклы: берёт рисованные части героя из Resources/Characters/<Роль>/
и делает пиксельные в Resources/PixelCharacters/<Роль>/ (оригиналы не трогает).

  * размер — честный масштаб 32 px = 1 м (бедро 6×23, голень 5×22 …);
  * конечности — КАПСУЛЫ: концы скруглены радиусом в половину ширины, и капсула
    длиннее кости на этот радиус с каждой стороны — круглый конец лежит прямо
    на суставе, поэтому при сгибе части не расходятся;
  * общая палитра на всего героя (N цветов), тёмный контур по краю.

    python Docs/tools/pixelize_parts.py Player [--colors 20]
    python Docs/tools/pixelize_parts.py all
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(PROJECT, "Assets", "Resources", "Characters")
DST = os.path.join(PROJECT, "Assets", "Resources", "PixelCharacters")
PPU = 32

# Размер кости в метрах (как в HumanoidBuilder / Actor).
BONES = {
    "Head": (0.45, 0.45), "Torso": (0.50, 0.80), "Waist": (0.42, 0.30),
    "Thigh": (0.18, 0.55), "Leg": (0.15, 0.55), "Foot": (0.30, 0.12),
    "Arm": (0.15, 0.50), "Forearm": (0.13, 0.45), "Hand": (0.16, 0.16),
}
LIMBS = {"Thigh", "Leg", "Arm", "Forearm"}
EXTRA = {"Torso": 1.04, "Waist": 1.06}      # небольшое перекрытие корпуса (как в игре)
ROLES = ["Player", "Инженер", "Капитан", "Медик", "Учёный"]


# Ширина пиксельных конечностей — чуть толще кости: при 4–5 px контур съедал
# почти всё, и руки-ноги выглядели палочками. Физика (кости) не меняется.
LIMB_PX_W = {"Thigh": 7, "Leg": 6, "Arm": 6, "Forearm": 5}


def target_px(part):
    w, h = BONES[part]
    if part in LIMBS:
        wp = LIMB_PX_W[part]
        return wp, round(h * PPU) + wp     # капсула: + радиус (w/2) на каждом конце
    h = h * EXTRA.get(part, 1.0)
    return max(2, round(w * PPU)), max(2, round(h * PPU))


def downscale(img, size):
    """Уменьшение усреднением с премультипликацией (фон не просачивается в цвет)."""
    a = np.asarray(img.convert("RGBA")).astype(np.float32) / 255.0
    a[..., :3] *= a[..., 3:4]
    pre = Image.fromarray((a * 255).astype(np.uint8), "RGBA")
    pre = pre.filter(ImageFilter.UnsharpMask(radius=2, percent=80, threshold=2))
    s = np.asarray(pre.resize(size, Image.BOX)).astype(np.float32) / 255.0
    al = s[..., 3:4]
    rgb = np.where(al > 0.01, s[..., :3] / np.maximum(al, 1e-4), 0)
    return np.clip(rgb, 0, 1), al[..., 0]


def capsule_mask(w, h):
    r = w / 2.0
    m = np.zeros((h, w), dtype=bool)
    for y in range(h):
        for x in range(w):
            cx = x + 0.5
            cy = y + 0.5
            if r <= cy <= h - r:
                m[y, x] = True
            else:
                ey = r if cy < r else h - r
                m[y, x] = (cx - r) ** 2 + (cy - ey) ** 2 <= r * r + 0.35
    return m


def fill_holes(rgb, solid, mask):
    """Пиксели внутри маски, где исходник был прозрачным (концы «труб»), — цветом ближайшего непрозрачного."""
    out = rgb.copy()
    ys, xs = np.where(solid)
    if len(ys) == 0:
        return out
    for y, x in zip(*np.where(mask & ~solid)):
        d = (ys - y) ** 2 + (xs - x) ** 2
        k = d.argmin()
        out[y, x] = rgb[ys[k], xs[k]]
    return out


def outline(rgba):
    a = rgba[..., 3] > 0
    h, w = a.shape
    out = rgba.copy()
    for y in range(h):
        for x in range(w):
            if not a[y, x]:
                continue
            edge = x == 0 or y == 0 or x == w - 1 or y == h - 1 or not (a[y, x - 1] and a[y, x + 1] and a[y - 1, x] and a[y + 1, x])
            if edge:
                out[y, x, :3] = (out[y, x, :3].astype(np.float32) * 0.5).astype(np.uint8)
    return out


def palette_of(colors_list, n):
    pts = np.concatenate(colors_list, axis=0)
    strip = Image.fromarray((pts * 255).astype(np.uint8).reshape(1, -1, 3), "RGB")
    q = strip.quantize(colors=n, method=Image.MEDIANCUT)
    return np.array(q.getpalette()[:n * 3], dtype=np.float32).reshape(-1, 3) / 255.0


def snap(rgb, pal):
    flat = rgb.reshape(-1, 3)
    d = ((flat[:, None, :] - pal[None, :, :]) ** 2).sum(axis=2)
    return pal[d.argmin(axis=1)].reshape(rgb.shape)


def process_role(role, ncolors):
    src = os.path.join(SRC, role)
    if not os.path.isdir(src):
        print("нет папки", src)
        return
    parts = {}
    for part in BONES:
        p = os.path.join(src, part + ".png")
        if not os.path.exists(p):
            continue
        w, h = target_px(part)
        rgb, al = downscale(Image.open(p), (w, h))
        solid = al > 0.45
        if part in LIMBS:
            mask = capsule_mask(w, h)
            rgb = fill_holes(rgb, solid, mask)
        else:
            mask = solid
        parts[part] = (rgb, mask)
    pal = palette_of([rgb[m] for rgb, m in parts.values() if m.any()], ncolors)
    out_dir = os.path.join(DST, role)
    os.makedirs(out_dir, exist_ok=True)
    for part, (rgb, mask) in parts.items():
        q = snap(rgb, pal)
        rgba = np.zeros(q.shape[:2] + (4,), dtype=np.uint8)
        rgba[..., :3] = (q * 255).astype(np.uint8)
        rgba[..., 3] = mask.astype(np.uint8) * 255
        rgba = outline(rgba)
        Image.fromarray(rgba, "RGBA").save(os.path.join(out_dir, part + ".png"))
    print(f"OK  PixelCharacters/{role}: {len(parts)} частей, {ncolors} цветов")


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("role", help="Player, Инженер, … или all")
    ap.add_argument("--colors", type=int, default=20)
    a = ap.parse_args()
    for r in (ROLES if a.role == "all" else [a.role]):
        process_role(r, a.colors)


if __name__ == "__main__":
    main()
