#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Пакетная подстановка текстур от GPT: кладёшь картинки в Docs/textures_in/ и
запускаешь этот скрипт. Имя файла = ключ (без расширения):

    item_tablet.png            -> Skins/item_tablet       (предметы, мебель, окна, тайлы — см. prep_texture.py)
    prop_terminal_body.webp    -> Skins/prop_terminal_body
    Инженер.png                -> лист из 9 частей героя  -> Characters/Инженер
    Player.png  (или Стажёр)   -> Characters/Player

Обработанные файлы переезжают в Docs/textures_in/done/. Если Unity открыт и
мост EHBridge работает — после импорта сам делает refresh.

    python Docs/tools/import_textures.py
"""
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
INBOX = os.path.join(PROJECT, "Docs", "textures_in")
DONE = os.path.join(INBOX, "done")
sys.path.insert(0, HERE)
import prep_texture  # noqa: E402

ROLES = {"Player": "Player", "Стажёр": "Player", "Стажер": "Player",
         "Инженер": "Инженер", "Капитан": "Капитан", "Медик": "Медик", "Учёный": "Учёный", "Ученый": "Учёный"}
EXTS = (".png", ".jpg", ".jpeg", ".webp")


PIXEL_INBOX = os.path.join(INBOX, "pixel")


def import_pixel():
    """Docs/textures_in/pixel/: лист куклы героя (Player.png, Инженер.png …) или спрайт по ключу (item_wrench.png …)."""
    if not os.path.isdir(PIXEL_INBOX):
        return 0
    import pixel_sheet
    done_dir = os.path.join(PIXEL_INBOX, "done")
    os.makedirs(done_dir, exist_ok=True)
    n = 0
    for f in sorted(os.listdir(PIXEL_INBOX)):
        if not f.lower().endswith(EXTS):
            continue
        stem = os.path.splitext(f)[0]
        src = os.path.join(PIXEL_INBOX, f)
        role = ROLES.get(stem)
        try:
            if role:
                subprocess.check_call([sys.executable, "-X", "utf8", os.path.join(HERE, "pixel_parts.py"), src, role,
                                       "--preview", os.path.join(done_dir, stem + "_preview.png")])
            elif stem in pixel_sheet.PIXEL_SIZES:
                w, h, tile, colors = pixel_sheet.PIXEL_SIZES[stem]
                pixel_sheet.sprite(src, stem, (w, h), colors, tile)
            else:
                print(f"?? pixel/{f}: неизвестный ключ (см. PIXEL_SIZES в pixel_sheet.py или имя героя)")
                continue
            shutil.move(src, os.path.join(done_dir, f))
            n += 1
        except (Exception, SystemExit) as e:
            print(f"!! pixel/{f}: {e}")
    return n


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    os.makedirs(DONE, exist_ok=True)
    px = import_pixel()
    if px:
        print(f"Пиксельных: {px}")
    files = [f for f in sorted(os.listdir(INBOX)) if f.lower().endswith(EXTS)]
    if not files and not px:
        print("Папка пуста:", INBOX)
        return
    known = set(prep_texture.SKINS) | set(prep_texture.TILES)
    ok = 0
    for f in files:
        stem = os.path.splitext(f)[0]
        src = os.path.join(INBOX, f)
        try:
            if stem in ROLES:
                subprocess.check_call([sys.executable, "-X", "utf8", os.path.join(HERE, "slice_sheet.py"), src,
                                       "Characters/" + ROLES[stem], "--bg", "#00FF00"])
            elif stem in known:
                prep_texture.process(src, "Skins/" + stem, prep_texture.parse_color("#00FF00"), 70, 1200)
            else:
                print(f"?? {f}: неизвестный ключ. Назови файл как ключ (item_tablet, prop_door, room_floor…) или именем героя.")
                continue
            shutil.move(src, os.path.join(DONE, f))
            ok += 1
        except (Exception, SystemExit) as e:
            print(f"!! {f}: {e}")
    if files:
        print(f"Готово: {ok} из {len(files)}")

    try:
        import unity
        print("Unity:", unity.call("refresh", timeout=120))
    except Exception:
        print("Unity не ответил — подхватит картинки, когда окно редактора получит фокус.")


if __name__ == "__main__":
    main()
