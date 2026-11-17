#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Пиксель-арт от GPT -> чистые кадры для игры.

GPT рисует «пиксели» крупными размытыми блоками и не держит сетку. Скрипт:
  1. режет лист на клетки 4×3 (1536×1024 -> клетки 384×341);
  2. в каждой клетке находит пурпурную линию земли (#FF00FF) — по ней все кадры
     встают на одну высоту — и стирает её;
  3. по ПЕРВОЙ клетке (эталонная стойка) считает масштаб: рост героя -> рост в
     пикселях игры (HEIGHT);
  4. уменьшает каждую клетку тем же масштабом (усреднением), убирает
     полупрозрачность (пиксель либо есть, либо нет) и сводит цвета к палитре
     героя (PALETTES) — кадры не «плывут» по цвету;
  5. складывает кадры в полосу 80×80 на кадр + JSON (fps, loop, pivot).

Режимы:
  anim   — анимация героя:      python pixel_sheet.py anim  <лист.png> <Роль> <анимация> [--fps 12] [--once]
  parts  — части ближней руки:  python pixel_sheet.py parts <лист.png> <Роль>
  sprite — предмет/мебель/тайл: python pixel_sheet.py sprite <картинка.png> <ключ> [<ширина>x<высота>] [--colors 24] [--tile]
           (размер, «тайл» и число цветов для известных ключей — в PIXEL_SIZES)

Куда пишет: Assets/Resources/Pixel/<Роль>/<анимация>.png + .json,
            Assets/Resources/Pixel/<Роль>/arm_upper.png, arm_fist.png, arm_open.png,
            Assets/Resources/PixelSkins/<ключ>.png
Требуется: pip install pillow numpy
"""
import argparse
import json
import os
import sys

import numpy as np
from PIL import Image

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_ROOT = os.path.join(PROJECT, "Assets", "Resources")

PPU = 32                     # пикселей игры на метр
FRAME_W, FRAME_H = 80, 80    # кадр анимации; ноги — по центру, на 2 px выше низа
PIVOT = (40, 2)
GRID = (4, 3)                # колонки × ряды на листе

# Рост героя в пикселях игры (в эталонной стойке, от земли до макушки).
HEIGHT = {"Player": 58, "Инженер": 58, "Капитан": 60, "Медик": 55, "Учёный": 57}

# Длины частей ближней руки Стажёра (px игры): плечо и предплечье с кистью.
ARM = {"arm_upper": 16, "arm_fist": 18, "arm_open": 19}

# Пиксельные спрайты окружения и предметов: ключ -> (ширина, высота, тайл?, цветов).
# Размеры = размер объекта в игре × 32 (предметы — крупнее реальных, ради читаемости).
PIXEL_SIZES = {
    "item_wrench": (20, 7, False, 10), "item_flashlight": (20, 7, False, 12), "item_tablet": (12, 16, False, 12),
    "item_extinguisher": (9, 22, False, 10), "item_keycard": (11, 7, False, 8), "item_medkit": (16, 12, False, 10),
    "prop_terminal_body": (29, 35, False, 16), "prop_terminal_screen": (20, 13, False, 8),
    "prop_generator_body": (51, 51, False, 20), "prop_generator_grille": (26, 29, False, 8),
    "prop_repair_panel": (29, 38, False, 16), "prop_shuttle_fusebox": (29, 35, False, 16),
    "prop_seat": (43, 40, False, 14), "prop_door": (10, 134, False, 16),
    "decor_locker": (24, 63, False, 12), "decor_crate": (29, 22, False, 12), "decor_vent": (23, 17, False, 8),
    "decor_cables": (100, 20, False, 10), "decor_lamp": (36, 6, False, 8),
    "room_background": (128, 134, True, 16), "room_floor": (128, 11, True, 12), "room_ceiling": (128, 11, True, 12),
    "room_wall": (11, 134, True, 12), "room_grating": (64, 11, True, 8), "decor_pipe": (64, 6, True, 10),
    "window_blackhole": (166, 96, True, 32), "window_shuttle": (109, 61, True, 24),
}

OUTLINE = "#15171c"
PALETTES = {
    "Player": [OUTLINE, "#e2b48c", "#c08a66", "#8f5e48", "#3b2a24", "#26190f", "#b7c6d4", "#8fa3b8",
               "#6c8197", "#4e5f73", "#36424f", "#2c3440", "#2b2a2e", "#4a3d33", "#6b5a4a", "#d9dde2"],
    "Инженер": [OUTLINE, "#d8a37a", "#b07a58", "#7d5440", "#5e4636", "#2a211c", "#e89a52", "#d47a2e",
                "#ad5c22", "#7f411a", "#3a3330", "#6d6a66", "#9a9894", "#2b2a2e", "#c9c3b8"],
    "Капитан": [OUTLINE, "#d9a882", "#b07c5c", "#80573f", "#c4c6ca", "#8b8d92", "#5b5d63", "#57709a",
                "#3f5277", "#2e3c5a", "#1f2940", "#c9a24a", "#8f7130", "#2b2a2e", "#e6e2d8"],
    "Медик": [OUTLINE, "#e9bc98", "#c99273", "#95654f", "#8d6248", "#6b4632", "#4a2f21", "#f0f1f2",
              "#dcdfe2", "#b3b8bd", "#868c93", "#48b0aa", "#2f8c88", "#22625f", "#7c8c99", "#5b6974", "#2b2a2e"],
    "Учёный": [OUTLINE, "#d6a684", "#ad7b5e", "#7a5544", "#e0e0e4", "#b8b8bc", "#8a8a90", "#b9b3c6",
               "#9a93a8", "#766f86", "#575167", "#4b4b52", "#33333a", "#2a2c33", "#9fb7c4", "#2b2a2e"],
}


def hex_rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


# ---------- маски ----------

def green_mask(a):
    """True там, где фон (ярко-зелёный)."""
    r, g, b = a[..., 0].astype(int), a[..., 1].astype(int), a[..., 2].astype(int)
    return (g > 140) & (g > r * 1.5) & (g > b * 1.5)


def magenta_mask(a):
    r, g, b = a[..., 0].astype(int), a[..., 1].astype(int), a[..., 2].astype(int)
    return (r > 170) & (b > 170) & (g < 110)


def find_ground(cell):
    """Строка линии земли (верх пурпурной полосы) или None."""
    m = magenta_mask(cell)
    rows = np.where(m.sum(axis=1) > cell.shape[1] * 0.35)[0]
    return int(rows.min()) if len(rows) else None


def content_mask(cell):
    return ~green_mask(cell) & ~magenta_mask(cell)


# ---------- уменьшение и палитра ----------

def downscale(cell, mask, scale, cx, ground):
    """Вырезает из клетки область под кадр (пивот — точка (cx, ground)) и уменьшает
    усреднением. Возвращает RGBA-массив FRAME_H×FRAME_W."""
    src_w, src_h = FRAME_W / scale, FRAME_H / scale
    x0 = cx - PIVOT[0] / scale
    y1 = ground + PIVOT[1] / scale            # низ кадра в координатах клетки
    y0 = y1 - src_h
    rgba = np.zeros(cell.shape[:2] + (4,), dtype=np.float32)
    rgba[..., :3] = cell[..., :3] / 255.0
    rgba[..., 3] = mask.astype(np.float32)
    rgba[..., :3] *= rgba[..., 3:4]           # премультипликация, чтобы фон не просачивался в цвет
    img = Image.fromarray((rgba * 255).astype(np.uint8), "RGBA")
    # crop за пределами клетки дополняет прозрачным — герой у края клетки не обрежется сдвигом.
    xi, yi = int(round(x0)), int(round(y0))
    region = img.crop((xi, yi, xi + int(round(src_w)), yi + int(round(src_h))))
    small = region.resize((FRAME_W, FRAME_H), Image.BOX)
    out = np.asarray(small).astype(np.float32) / 255.0
    a = out[..., 3:4]
    rgb = np.where(a > 0.01, out[..., :3] / np.maximum(a, 1e-4), 0)
    alpha = (a[..., 0] > 0.45)
    return rgb, alpha


def to_palette(rgb, alpha, palette):
    pal = np.array([hex_rgb(c) for c in palette], dtype=np.float32) / 255.0
    flat = rgb.reshape(-1, 3)
    d = ((flat[:, None, :] - pal[None, :, :]) ** 2).sum(axis=2)
    idx = d.argmin(axis=1)
    q = pal[idx].reshape(rgb.shape)
    out = np.zeros(rgb.shape[:2] + (4,), dtype=np.uint8)
    out[..., :3] = (q * 255).astype(np.uint8)
    out[..., 3] = alpha.astype(np.uint8) * 255
    return out


def adaptive_palette(rgb, alpha, colors):
    """Для предметов: своя палитра из N цветов (median cut по непрозрачным пикселям)."""
    pts = (rgb[alpha] * 255).astype(np.uint8)
    if len(pts) == 0:
        return np.zeros(rgb.shape[:2] + (4,), dtype=np.uint8)
    strip = Image.fromarray(pts.reshape(1, -1, 3), "RGB").quantize(colors=min(colors, max(2, len(pts))), method=Image.MEDIANCUT)
    pal = np.array(strip.getpalette()[:colors * 3], dtype=np.float32).reshape(-1, 3) / 255.0
    flat = rgb.reshape(-1, 3)
    d = ((flat[:, None, :] - pal[None, :, :]) ** 2).sum(axis=2)
    q = pal[d.argmin(axis=1)].reshape(rgb.shape)
    out = np.zeros(rgb.shape[:2] + (4,), dtype=np.uint8)
    out[..., :3] = (q * 255).astype(np.uint8)
    out[..., 3] = alpha.astype(np.uint8) * 255
    return out


# ---------- лист ----------

def cells_of(sheet):
    a = np.asarray(sheet.convert("RGB"))
    H, W = a.shape[:2]
    cw, ch = W // GRID[0], H // GRID[1]
    res = []
    for r in range(GRID[1]):
        for c in range(GRID[0]):
            res.append(a[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw])
    return res


def reference_scale(cell, role):
    ground = find_ground(cell)
    m = content_mask(cell)
    rows = np.where(m.any(axis=1))[0]
    if ground is None or len(rows) == 0:
        sys.exit("В первой клетке нет эталонной стойки или пурпурной линии земли.")
    top = int(rows.min())
    h = ground - top
    if h < 20:
        sys.exit("Эталон слишком маленький — проверь первую клетку.")
    return HEIGHT[role] / h, ground


def anim(sheet_path, role, name, fps, loop):
    cells = cells_of(Image.open(sheet_path))
    scale, ref_ground = reference_scale(cells[0], role)
    frames = []
    for i, cell in enumerate(cells[1:], start=2):
        m = content_mask(cell)
        if m.sum() < cell.size * 0.002:          # пустая клетка — кадры кончились
            continue
        ground = find_ground(cell)
        if ground is None:
            print(f"   клетка {i}: нет линии земли — беру как у эталона")
            ground = ref_ground
        cx = cell.shape[1] / 2.0                  # герой стоит по центру клетки
        rgb, alpha = downscale(cell, m, scale, cx, ground)
        frames.append(to_palette(rgb, alpha, PALETTES[role]))
    if not frames:
        sys.exit("Не нашёл ни одного кадра (клетки 2..12 пустые?).")
    strip = np.concatenate(frames, axis=1)
    out_dir = os.path.join(OUT_ROOT, "Pixel", role)
    os.makedirs(out_dir, exist_ok=True)
    Image.fromarray(strip, "RGBA").save(os.path.join(out_dir, name + ".png"))
    meta = {"frames": len(frames), "fps": fps, "loop": loop, "frameW": FRAME_W, "frameH": FRAME_H,
            "pivotX": PIVOT[0], "pivotY": PIVOT[1], "ppu": PPU}
    with open(os.path.join(out_dir, name + ".json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=1)
    print(f"OK  Pixel/{role}/{name}: {len(frames)} кадров, масштаб 1/{1 / scale:.1f}")


def parts(sheet_path, role):
    cells = cells_of(Image.open(sheet_path))
    scale, _ = reference_scale(cells[0], role)
    out_dir = os.path.join(OUT_ROOT, "Pixel", role)
    os.makedirs(out_dir, exist_ok=True)
    for name, cell in zip(["arm_upper", "arm_fist", "arm_open"], cells[1:4]):
        m = content_mask(cell)
        ys, xs = np.where(m)
        if len(ys) == 0:
            print(f"   {name}: клетка пустая")
            continue
        x0, x1, y0, y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1
        h = max(1, round((y1 - y0) * scale))
        w = max(1, round((x1 - x0) * scale))
        crop = cell[y0:y1, x0:x1]
        cm = m[y0:y1, x0:x1]
        rgba = np.zeros(crop.shape[:2] + (4,), dtype=np.uint8)
        rgba[..., :3] = crop
        rgba[..., :3] = (rgba[..., :3] * cm[..., None]).astype(np.uint8)
        rgba[..., 3] = cm.astype(np.uint8) * 255
        small = np.asarray(Image.fromarray(rgba, "RGBA").resize((w, h), Image.BOX)).astype(np.float32) / 255.0
        a = small[..., 3:4]
        rgb = np.where(a > 0.01, small[..., :3] / np.maximum(a, 1e-4), 0)
        out = to_palette(rgb, a[..., 0] > 0.45, PALETTES[role])
        Image.fromarray(out, "RGBA").save(os.path.join(out_dir, name + ".png"))
        print(f"OK  Pixel/{role}/{name}: {w}×{h} (ожидалось по длине ~{ARM[name]} px)")


# Как вписывать полосы-тайлы, если GPT нарисовал их не в той пропорции:
#   crop_top / crop_center — вписать по ширине и взять верхние/средние ряды (пол: кромка сверху);
#   crop_vcenter           — вписать по высоте и взять средние столбцы (переборка);
#   fit_height             — высота = заданной, ширина — какая выйдет (сетка, труба).
TILE_MODE = {"room_floor": "crop_top", "room_ceiling": "crop_center", "room_wall": "crop_vcenter",
             "room_grating": "fit_height", "decor_pipe": "fit_height"}


def sprite(src, key, size, colors, tile):
    """Предмет/мебель/тайл: вырезать по содержимому (без зелёного), вписать в размер и
    каждый пиксель взять самым частым цветом своей ячейки (без смешивания)."""
    from pixel_parts import index_image, mode_pool, sheet_palette   # ленивый импорт (pixel_parts импортирует нас)
    a = np.asarray(Image.open(src).convert("RGB"))
    m = ~green_mask(a)
    ys, xs = np.where(m)
    a, m = a[ys.min():ys.max() + 1, xs.min():xs.max() + 1], m[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    H, W = m.shape
    w, h = size
    mode = TILE_MODE.get(key) if tile else None
    if mode in ("crop_top", "crop_center"):
        rows = max(1, int(round(h * W / w)))          # столько рядов источника уходит в h пикселей
        if rows < H:
            y0 = 0 if mode == "crop_top" else (H - rows) // 2
            a, m = a[y0:y0 + rows], m[y0:y0 + rows]
    elif mode == "crop_vcenter":
        cols = max(1, int(round(w * H / h)))
        if cols < W:
            x0 = (W - cols) // 2
            a, m = a[:, x0:x0 + cols], m[:, x0:x0 + cols]
    elif mode == "fit_height":
        w = max(4, int(round(W * h / H)))
    pal = sheet_palette(a, m, colors)
    idx = index_image(a, pal)
    ix = mode_pool(idx, m, w, h, len(pal))
    out = np.zeros((h, w, 4), dtype=np.uint8)
    solid = ix >= 0
    out[solid, :3] = pal[ix[solid]].astype(np.uint8)
    out[solid, 3] = 255
    out_dir = os.path.join(OUT_ROOT, "PixelSkins")
    os.makedirs(out_dir, exist_ok=True)
    Image.fromarray(out, "RGBA").save(os.path.join(out_dir, key + ".png"))
    print(f"OK  PixelSkins/{key}: {w}×{h}, {colors} цветов" + (f" ({mode})" if mode else ""))


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("mode", choices=["anim", "parts", "sprite"])
    ap.add_argument("src")
    ap.add_argument("who", help="Роль (Player, Инженер, …) или ключ спрайта")
    ap.add_argument("name", nargs="?", help="anim: имя анимации; sprite: размер ШxВ")
    ap.add_argument("--fps", type=float, default=12)
    ap.add_argument("--once", action="store_true", help="не зацикливать")
    ap.add_argument("--colors", type=int, default=24)
    ap.add_argument("--tile", action="store_true", help="sprite: тайл, фон не вырезать")
    a = ap.parse_args()
    if a.mode == "anim":
        if a.who not in PALETTES:
            sys.exit("Роль должна быть одной из: " + ", ".join(PALETTES))
        anim(a.src, a.who, a.name, a.fps, not a.once)
    elif a.mode == "parts":
        parts(a.src, a.who)
    else:
        if a.name:
            w, h = (int(v) for v in a.name.lower().split("x"))
            sprite(a.src, a.who, (w, h), a.colors, a.tile)
        elif a.who in PIXEL_SIZES:
            w, h, tile, colors = PIXEL_SIZES[a.who]
            sprite(a.src, a.who, (w, h), colors, tile)
        else:
            sys.exit(f"Размер для «{a.who}» не задан: укажи ШxВ или допиши ключ в PIXEL_SIZES")


if __name__ == "__main__":
    main()
