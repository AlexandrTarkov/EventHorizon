#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Лист пиксельной куклы от GPT -> части героя для игры.

Лист 1536×1024, зелёный фон #00FF00, сетка 4×3 (клетки 384×341), по порядку
(слева направо, сверху вниз):

    1 Head        2 Head_blink   3 Head_talk   4 Torso
    5 Waist       6 Thigh        7 Leg         8 Foot
    9 Arm        10 Forearm     11 Hand       12 Hand_open

Как это работает (GPT рисует «пиксели» неровными и в разном масштабе у разных частей):
  1. весь лист сводится к ЕГО ЖЕ палитре (~28 цветов, без зелёного) — цвета героя
     остаются те, что нарисовал GPT, но шум и полутона на стыках пропадают;
  2. каждая часть приводится к точному размеру в пикселях игры (32 px = 1 м), и
     каждый её пиксель — САМЫЙ ЧАСТЫЙ цвет в своей ячейке (а не среднее: среднее
     смешивает кожу с волосами в «оранжевую кашу»);
  3. конечности (Thigh, Leg, Arm, Forearm) — капсулы: концы скругляются, круглый
     конец ложится на сустав; контур по краю силуэта — тёмный;
  4. стопа и кисть сохраняют свои пропорции (ширина — как у кости, высота — по
     рисунку): игра ставит стопу низом на пол, кисть верхом на запястье.

    python Docs/tools/pixel_parts.py <лист.png> <Роль> [--colors 28]

Пишет Assets/Resources/PixelCharacters/<Роль>/<Часть>.png и превью частей в 8×.
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pixelize_parts as pz          # noqa: E402  (размеры костей, капсулы)
from pixel_sheet import PALETTES, green_mask   # noqa: E402

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
DST = os.path.join(PROJECT, "Assets", "Resources", "PixelCharacters")
ORDER = ["Head", "Head_blink", "Head_talk", "Torso",
         "Waist", "Thigh", "Leg", "Foot",
         "Arm", "Forearm", "Hand", "Hand_open"]
GRID = (4, 3)
NATIVE_ASPECT = {"Foot", "Hand"}      # ширина по кости, высота по рисунку


def base_part(name):
    return name.split("_")[0]


def largest_blobs(mask, min_frac=0.004):
    """Только заметные пятна (мусорные точки по углам клеток выкидываем)."""
    from collections import deque
    h, w = mask.shape
    seen = np.zeros_like(mask)
    keep = np.zeros_like(mask)
    min_area = max(20, int(h * w * min_frac))
    for y0 in range(h):
        for x0 in range(w):
            if not mask[y0, x0] or seen[y0, x0]:
                continue
            q = deque([(y0, x0)]); seen[y0, x0] = True; pts = []
            while q:
                y, x = q.popleft(); pts.append((y, x))
                for ny, nx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                    if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not seen[ny, nx]:
                        seen[ny, nx] = True; q.append((ny, nx))
            if len(pts) >= min_area:
                ys, xs = zip(*pts)
                keep[list(ys), list(xs)] = True
    return keep


def part_masks(fg, W, H):
    """Маска каждой из 12 частей. GPT не всегда держит границы клеток (низ торса залезает
    в соседнюю клетку), поэтому ищем связные куски по ВСЕМУ листу и относим каждый к
    клетке, где его центр. Мелкие отдельные пиксели (пряди, блики) — к ближайшему куску."""
    from scipy import ndimage
    lab, n = ndimage.label(fg)
    if n == 0:
        return [np.zeros_like(fg) for _ in ORDER]
    sizes = ndimage.sum(fg, lab, range(1, n + 1))
    cents = ndimage.center_of_mass(fg, lab, range(1, n + 1))
    cw, ch = W / GRID[0], H / GRID[1]
    big = sizes >= W * H * 0.0004
    masks = [np.zeros_like(fg) for _ in ORDER]
    for k in range(n):
        if not big[k]:
            continue
        cy, cx = cents[k]
        cell = min(GRID[1] - 1, int(cy // ch)) * GRID[0] + min(GRID[0] - 1, int(cx // cw))
        masks[cell] |= lab == k + 1
    # мелочь — к ближайшей части, если совсем рядом (до 12 px)
    owner = np.full(fg.shape, -1, dtype=np.int16)
    for i, m in enumerate(masks):
        owner[m] = i
    dist, (iy, ix) = ndimage.distance_transform_edt(owner < 0, return_indices=True)
    for k in range(n):
        if big[k]:
            continue
        comp = lab == k + 1
        ys, xs = np.where(comp)
        y, x = ys[0], xs[0]
        if dist[y, x] <= 12:
            masks[owner[iy[y, x], ix[y, x]]] |= comp
    return masks


def sheet_palette(rgb, fg, n):
    """Палитра листа: median cut по пикселям героя; пиксели с зелёным отсветом (кромка) не берём."""
    px = rgb[fg].astype(np.float32)
    r, g, b = px[:, 0], px[:, 1], px[:, 2]
    clean = px[~((g > r * 1.15) & (g > b * 1.15) & (g > 90))]
    if len(clean) > 200000:
        clean = clean[np.random.default_rng(1).choice(len(clean), 200000, replace=False)]
    strip = Image.fromarray(clean.astype(np.uint8).reshape(1, -1, 3), "RGB")
    q = strip.quantize(colors=n, method=Image.MEDIANCUT)
    return np.array(q.getpalette()[:n * 3], dtype=np.float32).reshape(-1, 3)


def index_image(rgb, pal):
    """Номер ближайшего цвета палитры для каждого пикселя (по кускам — экономим память)."""
    flat = rgb.reshape(-1, 3).astype(np.float32)
    out = np.empty(len(flat), dtype=np.int16)
    for i in range(0, len(flat), 262144):
        d = ((flat[i:i + 262144, None, :] - pal[None, :, :]) ** 2).sum(axis=2)
        out[i:i + 262144] = d.argmin(axis=1)
    return out.reshape(rgb.shape[:2])


def mode_pool(idx, mask, w, h, ncol):
    """Уменьшает/увеличивает до w×h: в каждой ячейке — самый частый цвет; прозрачно, если ячейка в основном пустая."""
    H, W = idx.shape
    out = np.full((h, w), -1, dtype=np.int16)
    xs = np.linspace(0, W, w + 1)
    ys = np.linspace(0, H, h + 1)
    for j in range(h):
        y0, y1 = int(ys[j]), max(int(ys[j]) + 1, int(round(ys[j + 1])))
        for i in range(w):
            x0, x1 = int(xs[i]), max(int(xs[i]) + 1, int(round(xs[i + 1])))
            m = mask[y0:y1, x0:x1]
            if m.mean() < 0.5:
                continue
            vals = idx[y0:y1, x0:x1][m]
            out[j, i] = np.bincount(vals, minlength=ncol).argmax()
    return out


def capsule_fill(ix, cap):
    """Ячейки внутри капсулы, оставшиеся пустыми (концы «труб»), — цветом ближайшей заполненной."""
    ys, xs = np.where(ix >= 0)
    out = ix.copy()
    for y, x in zip(*np.where(cap & (ix < 0))):
        k = ((ys - y) ** 2 + (xs - x) ** 2).argmin()
        out[y, x] = ix[ys[k], xs[k]]
    out[~cap] = -1
    return out


def ensure_outline(ix, pal, sides_only=False):
    """Край силуэта — самым тёмным цветом палитры, если там не тёмный пиксель.
    sides_only — только по бокам (для конечностей: концы-суставы без обводки)."""
    lum = pal.mean(axis=1)
    darkest = int(lum.argmin())
    h, w = ix.shape
    out = ix.copy()
    solid = ix >= 0
    for y in range(h):
        for x in range(w):
            if not solid[y, x]:
                continue
            side = x == 0 or x == w - 1 or not solid[y, x - 1] or not solid[y, x + 1]
            if sides_only:
                r = w / 2.0
                if y < r or y >= h - r:          # скруглённые концы — без контура
                    continue
                edge = side
            else:
                edge = side or y == 0 or y == h - 1 or not solid[y - 1, x] or not solid[y + 1, x]
            if edge and lum[ix[y, x]] > 70:
                out[y, x] = darkest
    return out


def clear_cap_outline(ix, pal):
    """Снимает тёмную обводку с концов конечности (её рисует GPT вокруг всей капсулы).
    В суставе концы перекрываются, и обводка конца видна тёмной дугой поперёк руки —
    концы заливаем цветом ткани соседнего ряда."""
    lum = pal.mean(axis=1)
    h, w = ix.shape
    r = int(np.ceil(w / 2.0)) + 1
    out = ix.copy()
    solid = ix[ix >= 0]
    # «Обводка» — заметно темнее самой ткани (у чёрных брюк порог ниже).
    thr = min(60.0, float(np.median(lum[solid])) * 0.65) if len(solid) else 60.0
    for rows, step in ((range(0, r), 1), (range(h - 1, h - 1 - r, -1), -1)):
        for _ in range(2):                         # обводка бывает в 2 px
            for y in rows:
                for x in range(w):
                    v = out[y, x]
                    if v < 0 or lum[v] > thr:
                        continue
                    # ближайший светлый пиксель внутрь (к середине конечности)
                    yy = y + step
                    while 0 <= yy < h and (out[yy, x] < 0 or lum[out[yy, x]] <= thr):
                        yy += step
                    if 0 <= yy < h and abs(yy - y) <= r + 2:
                        out[y, x] = out[yy, x]
    return out


def part_size(name, bw, bh):
    part = base_part(name)
    w, h = pz.target_px(part)
    if part in NATIVE_ASPECT:
        h = max(3, int(round(w * bh / bw)))
    return w, h


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("sheet")
    ap.add_argument("role", choices=list(PALETTES))
    ap.add_argument("--colors", type=int, default=28)
    ap.add_argument("--preview", default=None, help="куда сохранить превью (по умолчанию рядом с листом)")
    a = ap.parse_args()

    rgb = np.asarray(Image.open(a.sheet).convert("RGB"))
    fg = ~green_mask(rgb)
    pal = sheet_palette(rgb, fg, a.colors)
    idx = index_image(rgb, pal)

    H, W = rgb.shape[:2]
    out_dir = os.path.join(DST, a.role)
    os.makedirs(out_dir, exist_ok=True)
    masks = part_masks(fg, W, H)

    done = []
    for i, name in enumerate(ORDER):
        m = masks[i]
        ys, xs = np.where(m)
        if len(ys) == 0:
            print(f"   {name}: клетка {i + 1} пустая — пропускаю")
            continue
        y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
        cell_idx = idx[y0:y1, x0:x1]
        cell_m = m[y0:y1, x0:x1]
        w, h = part_size(name, x1 - x0, y1 - y0)
        ix = mode_pool(cell_idx, cell_m, w, h, len(pal))
        if base_part(name) in pz.LIMBS:
            ix = capsule_fill(ix, pz.capsule_mask(w, h))
            ix = clear_cap_outline(ix, pal)
            ix = ensure_outline(ix, pal, sides_only=True)
        else:
            ix = ensure_outline(ix, pal)
        img = np.zeros((h, w, 4), dtype=np.uint8)
        solid = ix >= 0
        img[solid, :3] = pal[ix[solid]].astype(np.uint8)
        img[solid, 3] = 255
        Image.fromarray(img, "RGBA").save(os.path.join(out_dir, name + ".png"))
        done.append((name, img))
        print(f"OK  PixelCharacters/{a.role}/{name}  {w}×{h}  (на листе {x1 - x0}×{y1 - y0})")

    if done:
        k = 8
        Wp = sum(p.shape[1] * k + 16 for _, p in done) + 16
        Hp = max(p.shape[0] for _, p in done) * k + 32
        prev = Image.new("RGBA", (Wp, Hp), (40, 44, 52, 255))
        x = 16
        for _, p in done:
            im = Image.fromarray(p, "RGBA").resize((p.shape[1] * k, p.shape[0] * k), Image.NEAREST)
            prev.alpha_composite(im, (x, Hp - 16 - im.height))
            x += im.width + 16
        pp = a.preview or os.path.splitext(a.sheet)[0] + "_preview.png"
        prev.save(pp)
        print("превью:", pp)


if __name__ == "__main__":
    main()
