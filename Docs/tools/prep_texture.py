#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Подготовка картинки от GPT для Event Horizon: вырезает однотонный фон, обрезает
по контуру, подгоняет пропорции под заглушку и кладёт PNG в Assets/Resources/...
под правильным именем. Unity подхватит при следующем Play.

Использование:
    python prep_texture.py <картинка.png> <ключ> [--bg #00FF00] [--tol 70] [--max 1200]

Примеры:
    python prep_texture.py head.png  Characters/Инженер/Head
    python prep_texture.py wrench.png Skins/item_wrench
    python prep_texture.py floor.png  Skins/room_floor            (тайл: без вырезания фона)
    python prep_texture.py all_parts/ Characters/Капитан          (папка: Head.png, Torso.png... имена = части)

Ключи и пропорции — в словарях ниже; нового ключа нет — допиши строку.
Требуется: pip install pillow
"""
import argparse
import os
import sys
from collections import deque

from PIL import Image

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
RESOURCES = os.path.join(PROJECT, "Assets", "Resources")

# Части персонажа: (ширина, высота) в юнитах — те же, что в билдере
PARTS = {
    "Head": (0.45, 0.45), "Torso": (0.50, 0.80), "Waist": (0.42, 0.30),
    "Thigh": (0.18, 0.55), "Leg": (0.15, 0.55), "Foot": (0.30, 0.12),
    "Arm": (0.15, 0.50), "Forearm": (0.13, 0.45), "Hand": (0.16, 0.16),
}

# Скины: ключ -> (ширина, высота) в юнитах; tile — повторяющаяся текстура: точный размер в пикселях
SKINS = {
    "item_flashlight": (0.42, 0.14), "item_wrench": (0.36, 0.10), "item_tablet": (0.30, 0.40),
    "item_extinguisher": (0.22, 0.52), "item_keycard": (0.28, 0.18), "item_medkit": (0.42, 0.30),
    "prop_terminal_body": (0.9, 1.1), "prop_terminal_screen": (0.62, 0.40),
    "prop_generator_body": (1.6, 1.6), "prop_generator_grille": (0.8, 0.9),
    "prop_repair_panel": (0.9, 1.2), "prop_shuttle_fusebox": (0.9, 1.1),
    "prop_seat": (1.29, 1.2), "prop_door": (0.3, 4.2),
    "window_blackhole": (5.2, 3.0), "window_shuttle": (3.4, 1.9),
    # декор станции (процедурные заглушки — StationArt.cs)
    "decor_cables": (3.2, 0.62), "decor_vent": (0.72, 0.52), "decor_locker": (0.74, 1.96),
    "decor_crate": (0.9, 0.68), "decor_lamp": (1.12, 0.2),
}
FULL = {"window_blackhole", "window_shuttle"}   # картинка целиком (без вырезания фона): кадрируется под пропорцию
# Тайлы (повторяются по поверхности). Разрешение сохраняется высоким: какого
# размера одна плитка в мире, решает игра (SkinSprite.tileHeight/tileWidth), а не
# пиксели. Вид: "square" — квадрат N×N; "h" — горизонтальная полоса высотой N
# (бесшовна по X); "v" — вертикальная полоса шириной N (бесшовна по Y).
TILES = {
    "room_background": ("square", 1024), "room_floor": ("h", 160),
    "room_ceiling": ("h", 160), "room_wall": ("v", 160),
    "room_grating": ("h", 70), "decor_pipe": ("h", 44),
}
BRIGHTEN = {"room_background": 0.42}   # средняя яркость, к которой подтягивать слишком тёмные тайлы


def parse_color(s):
    s = s.lstrip("#")
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))


def close(c1, c2, tol):
    return sum((a - b) ** 2 for a, b in zip(c1[:3], c2[:3])) <= tol * tol


def remove_background(img, bg, tol):
    """Заливка от краёв: убирает только связный с границей фон, внутренние зелёные детали не трогает."""
    img = img.convert("RGBA")
    w, h = img.size
    px = img.load()
    if bg is None:
        bg = px[0, 0]
    seen = bytearray(w * h)
    dq = deque()
    for x in range(w):
        dq.append((x, 0)); dq.append((x, h - 1))
    for y in range(h):
        dq.append((0, y)); dq.append((w - 1, y))
    while dq:
        x, y = dq.popleft()
        if x < 0 or y < 0 or x >= w or y >= h:
            continue
        i = y * w + x
        if seen[i]:
            continue
        seen[i] = 1
        if not close(px[x, y], bg, tol):
            continue
        px[x, y] = (px[x, y][0], px[x, y][1], px[x, y][2], 0)
        dq.append((x + 1, y)); dq.append((x - 1, y)); dq.append((x, y + 1)); dq.append((x, y - 1))
    # Хромакей: ярко-зелёные пиксели убираем и внутри (дырка в кольце ключа),
    # а у оставшихся гасим зелёный отсвет кромки.
    if bg[1] > 200 and bg[0] < 80 and bg[2] < 80:
        for y in range(h):
            for x in range(w):
                r, g, b, a = px[x, y]
                if a == 0:
                    continue
                m = max(r, b)
                if g > 150 and g > m * 1.6:
                    px[x, y] = (r, g, b, 0)
                elif g > m:
                    px[x, y] = (r, m, b, a)
        # Кромка (2 px от прозрачного): там пиксели смешаны с зелёным фоном —
        # зелень гасим жёстче, до среднего (r+b)/2 (иначе тонкие пряди волос
        # остаются оливковыми), и делаем такие пиксели прозрачнее. Внутри
        # спрайта не трогаем: там бирюза и зелень — настоящие цвета.
        from PIL import ImageFilter
        edge = img.getchannel("A").filter(ImageFilter.MinFilter(5)).load()
        for y in range(h):
            for x in range(w):
                r, g, b, a = px[x, y]
                if a == 0 or edge[x, y] > 0:
                    continue
                avg = (r + b) // 2
                if g > avg:
                    spill = g - avg
                    px[x, y] = (r, avg, b, int(a * max(0.25, 1.0 - max(0, spill - 25) / 110.0)))
    # Лёгкое сглаживание кромки: пиксели рядом с прозрачными чуть прозрачнее
    out = img.copy()
    op = out.load()
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y][3] == 0:
                continue
            n = sum(1 for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if px[x + dx, y + dy][3] == 0)
            if n >= 2:
                r, g, b, a = px[x, y]
                op[x, y] = (r, g, b, int(a * 0.55))
    return out


def crop_alpha(img):
    bbox = img.getchannel("A").getbbox()
    return img.crop(bbox) if bbox else img


def fit_aspect(img, aspect):
    """Дополняет прозрачным полем до нужной пропорции (без растягивания)."""
    w, h = img.size
    cur = w / h
    if abs(cur - aspect) < 0.01:
        return img
    if cur < aspect:
        nw, nh = int(round(h * aspect)), h
    else:
        nw, nh = w, int(round(w / aspect))
    canvas = Image.new("RGBA", (nw, nh), (0, 0, 0, 0))
    canvas.paste(img, ((nw - w) // 2, (nh - h) // 2), img)
    return canvas


def crop_to_aspect(img, aspect):
    """Обрезает по центру до нужной пропорции (для окон: фон — часть картинки)."""
    w, h = img.size
    if w / h > aspect:
        nw = int(round(h * aspect)); x = (w - nw) // 2
        return img.crop((x, 0, x + nw, h))
    nh = int(round(w / aspect)); y = (h - nh) // 2
    return img.crop((0, y, w, y + nh))


def limit(img, max_side):
    w, h = img.size
    m = max(w, h)
    if m <= max_side:
        return img
    k = max_side / m
    return img.resize((max(1, int(w * k)), max(1, int(h * k))), Image.LANCZOS)


LONG_PARTS = {"Thigh", "Leg", "Arm", "Forearm"}


def trim_hollow_ends(img, max_frac=0.14):
    """GPT часто рисует рукава и штанины «трубами» — с тёмной дыркой на конце.
    В суставе она видна тёмной полосой. Срезаем тёмные строки с обоих концов
    (не больше max_frac высоты с каждой стороны)."""
    w, h = img.size
    px = img.load()
    lum = []
    for y in range(h):
        row = [px[x, y] for x in range(w) if px[x, y][3] > 200]
        lum.append(sum((p[0] + p[1] + p[2]) / 3 for p in row) / len(row) if len(row) > w * 0.25 else None)
    vals = sorted(v for v in lum if v is not None)
    if not vals:
        return img
    med = vals[len(vals) // 2]
    lim = int(h * max_frac)

    def cut(rows):
        last, clean = -1, 0
        for i, y in enumerate(rows):
            if i > lim:
                break
            v = lum[y]
            if v is None or v < med * 0.72:
                last, clean = i, 0
            else:
                clean += 1
                if clean >= 4:
                    break
        return last + 2 if last >= 0 else 0

    top = cut(range(h))
    bottom = cut(range(h - 1, -1, -1))
    if top or bottom:
        img = img.crop((0, top, w, h - bottom))
    return img


# ---------- тайлы ----------

def trim_margins(img, tol=10):
    """Срезает однотонные поля по краям (GPT любит рисовать полосу на сером фоне)."""
    # С каждого края срезаем ОДНОРОДНЫЕ строки/столбцы (разброс яркости < 3):
    # поле сверху и снизу бывает разного оттенка, поэтому сравнивать с углом нельзя.
    import numpy as np
    g = np.asarray(img.convert("L")).astype(float)
    h, w = g.shape
    flat_r = g.std(axis=1) < 3
    flat_c = g.std(axis=0) < 3
    top, bottom, left, right = 0, h, 0, w
    while top < bottom - 1 and flat_r[top]: top += 1
    while bottom - 1 > top and flat_r[bottom - 1]: bottom -= 1
    while left < right - 1 and flat_c[left]: left += 1
    while right - 1 > left and flat_c[right - 1]: right -= 1
    return img.crop((left, top, right, bottom))


def make_seamless(img, axis):
    """Если края не стыкуются, вырезает целый период узора (поиск по автокорреляции).
    axis=1 — по X (горизонтальная полоса), axis=0 — по Y."""
    import numpy as np
    g = np.asarray(img.convert("L")).astype(float)
    if axis == 0:
        g = g.T
    L = g.shape[1]
    edge = np.abs(g[:, 0] - g[:, -1]).mean()
    near = np.abs(g[:, 1:] - g[:, :-1]).mean()
    if edge < near * 2.2:
        return img                                   # уже бесшовный
    sub = g[::max(1, g.shape[0] // 64)]              # для скорости — каждая n-я строка
    best = (1e9, L, 0)
    for P in range(int(L * 0.4), L - 4):
        d = np.abs(sub[:, :L - P] - sub[:, P:]).mean(axis=0)   # по каждому x0
        x0 = int(d.argmin())
        if d[x0] < best[0]:
            best = (float(d[x0]), P, x0)
    _, P, x0 = best
    print(f"   бесшовность: период {P}px с {x0}px (стык был {edge:.1f}, стал {best[0]:.1f})")
    if axis == 1:
        return img.crop((x0, 0, x0 + P, img.size[1]))
    return img.crop((0, x0, img.size[0], x0 + P))


def brighten(img, target):
    """Гамма так, чтобы средняя яркость стала target (только осветляет)."""
    import numpy as np
    a = np.asarray(img.convert("RGB")).astype(float) / 255.0
    m = a.mean()
    if m >= target or m <= 0.01:
        return img
    lo, hi = 0.2, 1.0
    for _ in range(30):
        gm = (lo + hi) / 2
        if (a ** gm).mean() < target:
            hi = gm
        else:
            lo = gm
    out = (np.clip(a ** ((lo + hi) / 2), 0, 1) * 255).astype("uint8")
    print(f"   яркость: {m:.2f} -> {target:.2f}")
    return Image.fromarray(out).convert("RGBA")


def process_tile(img, key, bg, tol):
    kind, n = TILES[key]
    if key == "room_grating":
        img = crop_alpha(remove_background(img, bg or (0, 255, 0), tol))
    else:
        img = trim_margins(img).convert("RGB")
        if kind == "h":
            img = make_seamless(img, 1)
        elif kind == "v":
            img = make_seamless(img, 0)
        if key in BRIGHTEN:
            img = brighten(img, BRIGHTEN[key])
        img = img.convert("RGBA")
    w, h = img.size
    if kind == "square":
        size = (n, n)
    elif kind == "h":
        size = (max(1, round(w * n / h)), n)
    else:
        size = (n, max(1, round(h * n / w)))
    return img.resize(size, Image.LANCZOS)


def stretch_aspect(img, aspect):
    """Растягивает до нужной пропорции без полей: часть тела заполняет свой прямоугольник
    целиком, и в суставах не остаётся зазоров. При сильном расхождении — поля (не уродуем)."""
    w, h = img.size
    cur = w / h
    if abs(cur / aspect - 1) > 0.35:
        return fit_aspect(img, aspect)
    if cur < aspect:
        return img.resize((int(round(h * aspect)), h), Image.LANCZOS)
    return img.resize((w, int(round(w / aspect))), Image.LANCZOS)


def process(src, key, bg, tol, max_side, trim_bottom=0.0):
    parts = key.replace("\\", "/").split("/")
    if parts[0] == "Characters" and len(parts) == 3 and parts[2] in PARTS:
        spec = PARTS[parts[2]]; tile = None
    elif parts[0] == "Skins" and len(parts) == 2 and parts[1] in TILES:
        spec = None; tile = TILES[parts[1]]
    elif parts[0] == "Skins" and len(parts) == 2 and parts[1] in SKINS:
        spec = SKINS[parts[1]]; tile = None
    else:
        sys.exit(f"Неизвестный ключ «{key}». Допиши его в PARTS/SKINS/TILES в {__file__}")

    img = Image.open(src).convert("RGBA")
    if tile:
        img = process_tile(img, parts[1], bg, tol)
    elif parts[0] == "Skins" and parts[1] in FULL:
        img = crop_to_aspect(img.convert("RGB"), spec[0] / spec[1]).convert("RGBA")
        img = limit(img, max_side)
    else:
        img = crop_alpha(remove_background(img, bg, tol))
        if trim_bottom > 0:           # срезать низ (например, лишний ремень у торса)
            w, h = img.size
            img = crop_alpha(img.crop((0, 0, w, int(h * (1 - trim_bottom)))))
        if parts[0] == "Characters":
            if parts[2] in LONG_PARTS:
                img = crop_alpha(trim_hollow_ends(img))
            img = stretch_aspect(img, spec[0] / spec[1])
        else:
            img = fit_aspect(img, spec[0] / spec[1])
        img = limit(img, max_side)

    dst = os.path.join(RESOURCES, *parts) + ".png"
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    img.save(dst)
    print(f"OK  {key}  ->  {dst}  ({img.size[0]}x{img.size[1]})")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("source", help="файл PNG/JPG или папка с файлами, названными по частям (Head.png…)")
    ap.add_argument("key", help="ключ, например Characters/Инженер/Head или Skins/item_wrench; для папки — Characters/<Роль>")
    ap.add_argument("--bg", default=None, help="цвет фона #RRGGBB (по умолчанию — цвет левого верхнего угла)")
    ap.add_argument("--tol", type=int, default=70, help="допуск цвета фона (0–255), по умолчанию 70")
    ap.add_argument("--max", type=int, default=1200, help="максимальная сторона результата в пикселях")
    ap.add_argument("--trim-bottom", type=float, default=0.0, help="срезать долю картинки снизу (0.12 = 12%%), например ремень у торса")
    a = ap.parse_args()

    bg = parse_color(a.bg) if a.bg else None
    if os.path.isdir(a.source):
        for f in sorted(os.listdir(a.source)):
            name, ext = os.path.splitext(f)
            if ext.lower() in (".png", ".jpg", ".jpeg", ".webp") and name in PARTS:
                process(os.path.join(a.source, f), a.key.rstrip("/") + "/" + name, bg, a.tol, a.max)
    else:
        process(a.source, a.key, bg, a.tol, a.max, a.trim_bottom)


if __name__ == "__main__":
    main()
