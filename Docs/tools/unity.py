#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Клиент моста EHBridge (Assets/Editor/EHBridge.cs): управление открытым редактором Unity.

    python unity.py ping
    python unity.py play | stop | pause [0|1] | refresh | save
    python unity.py wait                      ждать конца компиляции/импорта (и переподключения после перезагрузки домена)
    python unity.py menu "Event Horizon/Rebuild All (Station + Humanoid + Save)"
    python unity.py log [since]               консоль; в конце печатает next=N для следующего вызова
    python unity.py shot [файл.png] [scale]   скриншот окна Game
    python unity.py camshot [файл.png] [scale] рендер камеры 1920×1080 (окно Game не нужно, без UI)
    python unity.py key f6 [press|down|up] [ms]
    python unity.py hold d 1.5                держать клавишу 1.5 с
    python unity.py get  <объект> <компонент> <поле>
    python unity.py set  <объект> <компонент> <поле> <значение>
    python unity.py invoke <тип> <метод> [аргумент] [объект]
    python unity.py tree [объект]

Только стандартная библиотека Python.
"""
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TOKEN_FILE = os.path.join(PROJECT, "Library", "EHBridge.token")
BASE = "http://127.0.0.1:17861/"


def call(cmd, timeout=60, **params):
    with open(TOKEN_FILE, encoding="utf-8") as f:
        params["token"] = f.read().strip()
    url = BASE + cmd + "?" + urllib.parse.urlencode({k: v for k, v in params.items() if v is not None})
    try:
        with urllib.request.urlopen(url, timeout=timeout) as r:
            return r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        return f"HTTP {e.code}: {e.read().decode('utf-8', 'replace')}"


def wait(limit=300):
    """Ждёт, пока редактор ответит и закончит компиляцию/импорт."""
    t0 = time.time()
    idle = 0
    while time.time() - t0 < limit:
        try:
            r = call("ping", timeout=5)
            if "compiling=False" in r and "updating=False" in r:
                idle += 1
                if idle >= 2:
                    return r
            else:
                idle = 0
        except Exception:
            idle = 0
        time.sleep(1)
    return "timeout"


def main():
    a = sys.argv[1:]
    if not a:
        print(__doc__)
        return
    c, rest = a[0], a[1:]
    arg = lambda i: rest[i] if len(rest) > i else None

    if c == "wait":
        print(wait())
    elif c in ("ping", "play", "stop", "refresh", "save"):
        print(call(c, timeout=180))
    elif c == "pause":
        print(call("pause", on=arg(0) or "1"))
    elif c == "menu":
        print(call("menu", timeout=600, path=rest[0]))
    elif c == "log":
        print(call("log", since=arg(0) or "0"))
    elif c == "shot":
        print(call("shot", path=os.path.abspath(arg(0)) if arg(0) else None, scale=arg(1)))
    elif c == "camshot":      # снимок с камеры в текстуру — не нужно видимое окно Game (без интерфейса)
        print(call("shot", path=os.path.abspath(arg(0)) if arg(0) else None, scale=arg(1), cam="1"))
    elif c == "key":
        print(call("key", k=rest[0], act=arg(1) or "press", ms=arg(2)))
    elif c == "hold":
        print(call("key", k=rest[0], act="down"))
        time.sleep(float(arg(1) or 1))
        print(call("key", k=rest[0], act="up"))
    elif c == "get":
        print(call("get", obj=rest[0], comp=rest[1], member=rest[2]))
    elif c == "set":
        print(call("set", obj=rest[0], comp=rest[1], member=rest[2], value=rest[3]))
    elif c == "invoke":
        print(call("invoke", timeout=120, type=rest[0], method=rest[1], arg=arg(2), obj=arg(3)))
    elif c == "tree":
        print(call("tree", obj=arg(0)))
    else:
        print("неизвестная команда:", c)
        print(__doc__)


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    main()
