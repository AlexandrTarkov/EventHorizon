#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Закрашивает тканью тёмную пройму под рукав на торсе (GPT иногда рисует торс
«без рукавов» с дыркой). Пройма — эллипс у спины в верхней части торса.

    python fix_armhole.py Characters/Player            (по умолчанию эллипс под лист Стажёра)
    python fix_armhole.py Characters/Инженер --box 0,42,64,170

--box x0,y0,x1,y1 — эллипс проймы в пикселях Torso.png (0,0 — левый верхний угол).
"""
import argparse
import os

from PIL import Image, ImageChops, ImageDraw, ImageFilter

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def fix(path, box):
    im = Image.open(path).convert("RGBA")
    w, h = im.size
    px = im.load()
    # Цвет ткани по строкам — из полосы правее проймы.
    base = Image.new("RGBA", (w, h))
    bp = base.load()
    x_lo, x_hi = min(w - 1, box[2] - 2), min(w, box[2] + 32)
    for y in range(h):
        cols = [px[x, y] for x in range(x_lo, x_hi) if px[x, y][3] > 250]
        if not cols:
            cols = [(80, 92, 106, 255)]
        c = tuple(sum(v[i] for v in cols) // len(cols) for i in range(3))
        for x in range(w):
            bp[x, y] = c + (255,)
    base = base.filter(ImageFilter.GaussianBlur(3))
    # Фактура ткани — с куска ниже проймы.
    sy = min(h - 120, box[3] - 20)
    src = im.crop((box[2] - 4, sy, box[2] + 60, sy + 120)).convert("RGB")
    detail = ImageChops.subtract(src, src.filter(ImageFilter.GaussianBlur(4)), 1, 128)
    tex = Image.new("RGB", (w, h), (128, 128, 128))
    for yy in range(0, h, 120):
        for xx in range(0, w, 64):
            tex.paste(detail, (xx, yy))
    fill = ImageChops.add(base.convert("RGB"), tex, 1, -128).convert("RGBA")
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).ellipse(box, fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(5))
    out = Image.composite(fill, im, mask)
    a = im.getchannel("A")
    out.putalpha(a)
    # Тонкий тёмный контур по силуэту, как на остальном рисунке.
    op, ap = out.load(), a.load()
    for y in range(max(0, box[1] - 2), min(h, box[3] + 5)):
        for x in range(0, min(w, 30)):
            if ap[x, y] > 0 and (x == 0 or ap[x - 1, y] < 128):
                r, g, b, al = op[x, y]
                op[x, y] = (r // 3, g // 3, b // 3, al)
                if x + 1 < w:
                    r, g, b, al = op[x + 1, y]
                    op[x + 1, y] = (r * 2 // 3, g * 2 // 3, b * 2 // 3, al)
                break
    out.save(path)
    print("OK", path)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("key", help="Characters/<Роль>")
    ap.add_argument("--box", default="-8,42,64,170")
    a = ap.parse_args()
    box = tuple(int(v) for v in a.box.split(","))
    fix(os.path.join(PROJECT, "Assets", "Resources", *a.key.split("/"), "Torso.png"), box)


if __name__ == "__main__":
    main()
