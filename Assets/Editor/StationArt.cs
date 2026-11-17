#if UNITY_EDITOR
using UnityEngine;

// Процедурная графика станции в духе Barotrauma: серый потёртый металл (цвет
// даёт подкраска отсека и свет), детали — трубы, кабели, вентрешётки,
// жёлто-чёрные полосы, плафоны, двери. Всё рисуется кодом в Assets/Art/Generated
// и служит запасным видом: если в Resources/Skins лежит картинка с тем же
// ключом (room_background, room_floor, prop_door…), подставится она.
//
// Номер версии в имени файла: поменял рисование — подними версию, и файл
// перерисуется (старые PNG можно удалить).
public static class StationArt
{
    const string V = "_v1";

    public static Sprite WallPanels() => GeneratedArt.Make("st_wallpanels" + V, 256, 256, DrawWallPanels);
    public static Sprite FloorPlate() => GeneratedArt.Make("st_floor" + V, 256, 36, DrawFloorPlate);
    public static Sprite Bulkhead() => GeneratedArt.Make("st_bulkhead" + V, 36, 256, DrawBulkhead);
    public static Sprite Pipe() => GeneratedArt.Make("st_pipe" + V, 128, 22, DrawPipe);
    public static Sprite Cables() => GeneratedArt.Make("st_cables" + V, 320, 72, DrawCables);
    public static Sprite Vent() => GeneratedArt.Make("st_vent" + V, 72, 52, DrawVent);
    public static Sprite Hazard() => GeneratedArt.Make("st_hazard" + V, 64, 16, DrawHazard);
    public static Sprite LampHousing() => GeneratedArt.Make("st_lamp" + V, 112, 20, DrawLampHousing);
    public static Sprite LampTube() => GeneratedArt.Make("st_lamptube" + V, 96, 10, DrawLampTube);
    public static Sprite Door() => GeneratedArt.Make("st_door" + V, 48, 640, DrawDoor);
    public static Sprite DoorPost() => GeneratedArt.Make("st_doorpost" + V, 16, 128, DrawDoorPost);
    public static Sprite Locker() => GeneratedArt.Make("st_locker" + V, 72, 196, DrawLocker);
    public static Sprite Crate() => GeneratedArt.Make("st_crate" + V, 96, 72, DrawCrate);
    public static Sprite Dot() => GeneratedArt.Make("st_dot" + V, 16, 16, DrawDot);
    public static Sprite Bulb() => GeneratedArt.Make("st_bulb" + V, 24, 24, DrawBulb);
    public static Sprite TerminalBody() => GeneratedArt.Make("st_terminal" + V, 90, 110, DrawTerminalBody);
    public static Sprite TerminalScreen() => GeneratedArt.Make("st_screen" + V, 124, 80, DrawTerminalScreen);
    public static Sprite ScanLine() => GeneratedArt.Make("st_scan" + V, 16, 16, DrawScanLine);
    public static Sprite GeneratorBody() => GeneratedArt.Make("st_generator" + V, 160, 160, DrawGenerator);
    public static Sprite WallBox() => GeneratedArt.Make("st_wallbox" + V, 90, 120, DrawWallBox);

    // ---------- примитивы ----------
    static float Hash(int x, int y, int s)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + s * 2246822519u);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    // Гладкий шум (value noise), период tw×th для бесшовности.
    static float Noise(float x, float y, int s, int tw = 0, int th = 0)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int X0 = x0, X1 = x0 + 1, Y0 = y0, Y1 = y0 + 1;
        if (tw > 0) { X0 = ((X0 % tw) + tw) % tw; X1 = ((X1 % tw) + tw) % tw; }
        if (th > 0) { Y0 = ((Y0 % th) + th) % th; Y1 = ((Y1 % th) + th) % th; }
        float a = Hash(X0, Y0, s), b = Hash(X1, Y0, s), c = Hash(X0, Y1, s), d = Hash(X1, Y1, s);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // Фрактальный шум: «грязь» и неровность краски. scale — размер пятен в пикселях.
    static float Grime(int x, int y, int w, int h, float scale, int s)
    {
        float v = 0, amp = 0.55f, sum = 0;
        for (int o = 0; o < 4; o++)
        {
            float sc = scale / (1 << o);
            int tw = Mathf.Max(1, Mathf.RoundToInt(w / sc)), th = Mathf.Max(1, Mathf.RoundToInt(h / sc));
            v += Noise(x / (w / (float)tw), y / (h / (float)th), s + o * 17, tw, th) * amp;
            sum += amp; amp *= 0.5f;
        }
        return v / sum;
    }

    static void Set(Color32[] px, int w, int h, int x, int y, Color c)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        px[y * w + x] = c;
    }

    static void Blend(Color32[] px, int w, int h, int x, int y, Color c, float a)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        Color o = px[y * w + x];
        Color r = Color.Lerp(o, c, a);
        r.a = Mathf.Max(o.a, a * c.a);
        px[y * w + x] = r;
    }

    static Color Grey(float v, float a = 1f) => new Color(v, v * 1.01f, v * 1.04f, a);

    // Заклёпка: светлая сверху-слева, тёмная тень снизу-справа.
    static void Rivet(Color32[] px, int w, int h, int cx, int cy, float r = 2.2f)
    {
        for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
            {
                float d = Mathf.Sqrt(x * x + y * y);
                if (d <= r)
                {
                    float lit = Mathf.Clamp01(0.55f + (-x + y) * 0.12f);
                    Set(px, w, h, cx + x, cy + y, Grey(Mathf.Lerp(0.35f, 0.78f, lit)));
                }
                else if (d <= r + 1.2f && x + -y > 0)
                    Blend(px, w, h, cx + x, cy + y, Grey(0.08f), 0.45f);
            }
    }

    static void Fill(Color32[] px, Color c) { for (int i = 0; i < px.Length; i++) px[i] = c; }

    // ---------- стеновые панели (бесшовный тайл) ----------
    static void DrawWallPanels(Color32[] px, int w, int h)
    {
        const int cell = 128;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int cx = x / cell, cy = y / cell;
                int lx = x % cell, ly = y % cell;
                float panelTone = 0.47f + (Hash(cx, cy, 7) - 0.5f) * 0.06f;
                float g = Grime(x, y, w, h, 64f, 3);
                float fine = Grime(x, y, w, h, 8f, 11);
                // Подтёки сверху вниз и потемнение к низу панели.
                float streak = Noise(x / 3f, 0, 21, w / 3, 0) * (1f - ly / (float)cell) * 0.05f;
                float v = panelTone + (g - 0.5f) * 0.10f + (fine - 0.5f) * 0.05f - streak - (1f - ly / (float)cell) * 0.03f;

                // Шов между панелями (тёмный) + кромка: светлая сверху/слева, тёмная снизу/справа.
                if (lx < 2 || ly < 2) v = 0.16f;
                else if (lx == 2 || ly == cell - 1) v += 0.10f;
                else if (lx == cell - 1 || ly == 2) v -= 0.08f;
                // Внутренняя рамка-фаска (утопленная средняя часть панели).
                int inset = 14;
                bool inner = lx > inset && lx < cell - inset && ly > inset && ly < cell - inset;
                if (inner) v -= 0.025f;
                if (lx == inset && ly > inset && ly < cell - inset) v -= 0.07f;
                if (ly == cell - inset && lx > inset && lx < cell - inset) v -= 0.07f;
                if (lx == cell - inset && ly > inset && ly < cell - inset) v += 0.06f;
                if (ly == inset && lx > inset && lx < cell - inset) v += 0.06f;

                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        // Заклёпки по углам каждой панели.
        for (int cy = 0; cy < h / cell; cy++)
            for (int cx = 0; cx < w / cell; cx++)
            {
                int x0 = cx * cell, y0 = cy * cell;
                Rivet(px, w, h, x0 + 7, y0 + 7); Rivet(px, w, h, x0 + cell - 7, y0 + 7);
                Rivet(px, w, h, x0 + 7, y0 + cell - 7); Rivet(px, w, h, x0 + cell - 7, y0 + cell - 7);
            }
        // Пара табличек-маркировок (светлые прямоугольники).
        for (int i = 0; i < 2; i++)
        {
            int bx = 30 + i * 140, by = 70 + i * 120 % 256;
            for (int y = 0; y < 7; y++) for (int x = 0; x < 26; x++)
                    Blend(px, w, h, bx + x, by + y, Grey(0.72f), y == 0 || x == 0 ? 0.25f : 0.35f);
        }
    }

    // ---------- плита пола/потолка (бесшовна по X) ----------
    static void DrawFloorPlate(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 32f, 5);
                float v = 0.42f + (g - 0.5f) * 0.12f;
                if (y >= h - 3) v = 0.75f - (h - 1 - y) * 0.1f;          // верхняя кромка — блик
                else if (y >= h - 9)                                       // рифлёный настил
                {
                    bool bump = ((x + (y % 2) * 4) % 8) < 3;
                    v = bump ? 0.58f : 0.36f;
                }
                else if (y < 3) v = 0.15f;                                 // низ плиты
                if (x % 64 == 0) v -= 0.12f;                               // стык листов
                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        for (int x = 8; x < w; x += 32) Rivet(px, w, h, x, 13, 1.8f);
    }

    // ---------- переборка (бесшовна по Y) ----------
    static void DrawBulkhead(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 32f, 9);
                float edge = Mathf.Min(x, w - 1 - x) / (w * 0.5f);
                float v = 0.30f + edge * 0.18f + (g - 0.5f) * 0.1f;
                if (x == 0 || x == w - 1) v = 0.12f;
                if (y % 64 == 0) v -= 0.1f;
                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        for (int y = 16; y < h; y += 32) Rivet(px, w, h, w / 2, y, 2f);
    }

    // ---------- труба (бесшовна по X) ----------
    static void DrawPipe(Color32[] px, int w, int h)
    {
        Fill(px, new Color(0, 0, 0, 0));
        int r0 = 3, r1 = h - 4;                     // тело трубы
        for (int x = 0; x < w; x++)
        {
            bool flange = x % 64 < 6;
            int lo = flange ? 0 : r0, hi = flange ? h - 1 : r1;
            for (int y = lo; y <= hi; y++)
            {
                float t = (y - lo) / (float)(hi - lo);           // 0 низ, 1 верх
                float cyl = Mathf.Sin(t * Mathf.PI);
                float lit = Mathf.Pow(cyl, 0.6f) * 0.45f + t * 0.25f;
                float g = Grime(x, y, w, h, 16f, 31);
                float v = 0.18f + lit + (g - 0.5f) * 0.08f;
                if (flange) v -= 0.06f;
                // Ржавчина снизу.
                Color c = Grey(Mathf.Clamp01(v));
                float rust = Mathf.Clamp01((g - 0.62f) * 4f) * (1f - t);
                c = Color.Lerp(c, new Color(0.42f, 0.24f, 0.13f), rust * 0.7f);
                Set(px, w, h, x, y, c);
            }
            if (flange && x % 64 == 3) { Rivet(px, w, h, x, 3, 1.4f); Rivet(px, w, h, x, h - 4, 1.4f); }
        }
    }

    // ---------- пучок кабелей, провисающий между двумя креплениями ----------
    static void DrawCables(Color32[] px, int w, int h)
    {
        Fill(px, new Color(0, 0, 0, 0));
        Color[] tones = { Grey(0.16f), Grey(0.22f), new Color(0.25f, 0.12f, 0.1f), Grey(0.12f), new Color(0.12f, 0.18f, 0.22f) };
        for (int k = 0; k < tones.Length; k++)
        {
            float sag = 22f + k * 6f;
            float thick = 2.2f + (k % 2) * 0.8f;
            for (int x = 6; x < w - 6; x++)
            {
                float u = (x - w * 0.5f) / (w * 0.5f - 6);
                float yc = h - 10 - k * 1.5f - sag * (1f - u * u);
                for (int y = Mathf.FloorToInt(yc - thick - 1); y <= Mathf.CeilToInt(yc + thick + 1); y++)
                {
                    float d = Mathf.Abs(y - yc);
                    if (d > thick) continue;
                    Color c = tones[k];
                    if (y > yc + thick * 0.3f) c = Color.Lerp(c, Color.white, 0.18f);   // блик сверху
                    Blend(px, w, h, x, y, c, Mathf.Clamp01(thick - d + 0.4f));
                }
            }
        }
        // Хомуты-крепления по краям.
        for (int side = 0; side < 2; side++)
        {
            int x0 = side == 0 ? 0 : w - 12;
            for (int y = h - 16; y < h; y++)
                for (int x = x0; x < x0 + 12; x++)
                    Set(px, w, h, x, y, Grey(y == h - 16 ? 0.15f : 0.38f + (x - x0) * 0.01f));
        }
    }

    // ---------- вентиляционная решётка ----------
    static void DrawVent(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 12f, 41);
                float v;
                bool frame = x < 6 || x >= w - 6 || y < 6 || y >= h - 6;
                if (frame)
                {
                    v = 0.5f + (g - 0.5f) * 0.1f;
                    if (x == 0 || y == 0) v = 0.25f;
                    if (x == w - 1 || y == h - 1) v = 0.65f;
                }
                else
                {
                    int ly = (y - 6) % 7;
                    v = ly < 3 ? 0.07f : (ly == 6 ? 0.55f : 0.32f + (g - 0.5f) * 0.1f);   // щель / кромка ламели / ламель
                }
                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        Rivet(px, w, h, 3, 3, 1.5f); Rivet(px, w, h, w - 4, 3, 1.5f);
        Rivet(px, w, h, 3, h - 4, 1.5f); Rivet(px, w, h, w - 4, h - 4, 1.5f);
    }

    // ---------- жёлто-чёрные полосы (бесшовны по X) ----------
    static void DrawHazard(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool yellow = ((x + y) / 8) % 2 == 0;
                float g = Grime(x, y, w, h, 8f, 51);
                Color c = yellow ? new Color(0.85f, 0.68f, 0.12f) : new Color(0.08f, 0.08f, 0.08f);
                // Стёртая краска: проступает металл.
                if (g > 0.66f) c = Color.Lerp(c, Grey(0.45f), 0.7f);
                c *= 0.9f + (g - 0.5f) * 0.2f; c.a = 1f;
                if (y == 0 || y == h - 1) c = Grey(0.12f);
                Set(px, w, h, x, y, c);
            }
    }

    // ---------- плафон: корпус и светящаяся трубка ----------
    static void DrawLampHousing(Color32[] px, int w, int h)
    {
        Fill(px, new Color(0, 0, 0, 0));
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool body = y >= 6 || (x >= 6 && x < w - 6);
                if (!body) continue;
                float v = 0.22f + y * 0.015f;
                if (y >= h - 3) v = 0.12f;          // крепление к потолку
                if (y < 6 && x >= 8 && x < w - 8) v = 0.05f;   // проём под трубку
                Set(px, w, h, x, y, Grey(v));
            }
        Rivet(px, w, h, 4, 12, 1.3f); Rivet(px, w, h, w - 5, 12, 1.3f);
    }

    static void DrawLampTube(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ex = Mathf.Min(x, w - 1 - x) / 4f, ey = 1f - Mathf.Abs(y - (h - 1) * 0.5f) / (h * 0.5f);
                float a = Mathf.Clamp01(Mathf.Min(ex, 1f)) * Mathf.Clamp01(ey * 1.6f);
                Set(px, w, h, x, y, new Color(1f, 1f, 1f, a));
            }
    }

    // ---------- дверь-люк: рёбра, окошко, жёлто-чёрные полосы ----------
    static void DrawDoor(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 24f, 61);
                float v = 0.44f + (g - 0.5f) * 0.12f;
                // Вертикальные рёбра жёсткости.
                if (x % 16 == 7 || x % 16 == 8) v += 0.08f;
                if (x % 16 == 9) v -= 0.08f;
                // Стыки листов.
                if (y % 128 == 0) v = 0.2f;
                if (x < 2) v = 0.6f; if (x >= w - 2) v = 0.18f;
                Color c = Grey(Mathf.Clamp01(v));
                // Полосы опасности сверху и снизу створки.
                bool band = y < 40 || y >= h - 40;
                if (band && y % (h - 40) > 2)
                {
                    bool yellow = ((x + y) / 10) % 2 == 0;
                    c = yellow ? new Color(0.82f, 0.65f, 0.12f) : new Color(0.07f, 0.07f, 0.07f);
                    if (g > 0.68f) c = Color.Lerp(c, Grey(0.4f), 0.6f);
                    c.a = 1f;
                }
                Set(px, w, h, x, y, c);
            }
        // Окошко.
        int wy = (int)(h * 0.68f);
        for (int y = wy; y < wy + 70; y++)
            for (int x = 12; x < w - 12; x++)
            {
                bool rim = y < wy + 3 || y >= wy + 67 || x < 15 || x >= w - 15;
                Color c = rim ? Grey(0.2f) : new Color(0.08f, 0.14f, 0.16f);
                if (!rim && (x - y) % 23 < 3) c = new Color(0.25f, 0.35f, 0.38f);      // блик стекла
                Set(px, w, h, x, y, c);
            }
        for (int y = 52; y < h - 52; y += 64) { Rivet(px, w, h, 5, y, 1.6f); Rivet(px, w, h, w - 6, y, 1.6f); }
    }

    static void DrawDoorPost(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = 0.28f + Mathf.Sin(x / (float)(w - 1) * Mathf.PI) * 0.18f + (Grime(x, y, w, h, 16f, 71) - 0.5f) * 0.08f;
                Set(px, w, h, x, y, Grey(v));
            }
        for (int y = 16; y < h; y += 32) Rivet(px, w, h, w / 2, y, 1.6f);
    }

    // ---------- шкафчик ----------
    static void DrawLocker(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 24f, 81);
                float v = 0.46f + (g - 0.5f) * 0.12f - (1f - y / (float)h) * 0.06f;
                if (x < 3 || y < 3) v = 0.2f;
                if (x >= w - 3 || y >= h - 3) v = 0.62f;
                if (x == w / 2) v = 0.15f;                                    // две створки
                bool slat = y > h - 34 && y < h - 12 && ((y % 5) < 2) && (x % (w / 2) > 8) && (x % (w / 2) < w / 2 - 8);
                if (slat) v = 0.1f;
                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        for (int s = 0; s < 2; s++)
        {
            int hx = s == 0 ? w / 2 - 6 : w / 2 + 5;
            for (int y = h / 2 - 10; y < h / 2 + 10; y++) { Set(px, w, h, hx, y, Grey(0.7f)); Set(px, w, h, hx + 1, y, Grey(0.25f)); }
        }
    }

    // ---------- ящик ----------
    static void DrawCrate(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 16f, 91);
                Color c = new Color(0.36f, 0.38f, 0.33f) * (0.9f + (g - 0.5f) * 0.3f);
                bool frame = x < 6 || x >= w - 6 || y < 6 || y >= h - 6;
                if (frame) c = Grey(0.3f + (g - 0.5f) * 0.1f);
                if (x == 0 || y == 0) c = Grey(0.12f);
                if (x == w - 1 || y == h - 1) c = Grey(0.55f);
                // Диагональная распорка.
                float d = Mathf.Abs((x - 6) / (float)(w - 12) - (y - 6) / (float)(h - 12));
                if (!frame && d < 0.05f) c = Grey(0.32f);
                c.a = 1f;
                Set(px, w, h, x, y, c);
            }
        // Маркировка.
        for (int y = h / 2 + 6; y < h / 2 + 16; y++)
            for (int x = 14; x < 44; x++)
                Set(px, w, h, x, y, ((x + y) / 4) % 2 == 0 ? new Color(0.8f, 0.62f, 0.12f) : new Color(0.1f, 0.1f, 0.1f));
        Rivet(px, w, h, 3, 3, 1.3f); Rivet(px, w, h, w - 4, 3, 1.3f); Rivet(px, w, h, 3, h - 4, 1.3f); Rivet(px, w, h, w - 4, h - 4, 1.3f);
    }

    // ---------- мягкая точка (пыль, искры) и лампочка-индикатор ----------
    static void DrawDot(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = new Vector2(x - (w - 1) * 0.5f, y - (h - 1) * 0.5f).magnitude / (w * 0.5f);
                Set(px, w, h, x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
    }

    static void DrawBulb(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = new Vector2(x - (w - 1) * 0.5f, y - (h - 1) * 0.5f).magnitude;
                if (d > w * 0.5f - 0.5f) { Set(px, w, h, x, y, new Color(0, 0, 0, 0)); continue; }
                bool rim = d > w * 0.5f - 3f;
                float hl = Mathf.Clamp01(1f - new Vector2(x - w * 0.35f, y - h * 0.65f).magnitude / (w * 0.3f));
                Color c = rim ? Grey(0.25f) : Color.Lerp(Grey(0.85f), Color.white, hl);
                Set(px, w, h, x, y, c);
            }
    }

    // ---------- терминал: тумба с наклонной панелью ----------
    static void DrawTerminalBody(Color32[] px, int w, int h)
    {
        Fill(px, new Color(0, 0, 0, 0));
        int slopeTop = h - 6, slopeBot = h - 50;       // наклонная часть с экраном
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool body = y < slopeBot || x < w - 4 - (y - slopeBot) * 0.25f;
                if (y > slopeTop) body = false;
                if (!body) continue;
                float g = Grime(x, y, w, h, 16f, 101);
                float v = 0.34f + (g - 0.5f) * 0.12f;
                if (y >= slopeBot) v += 0.06f;                       // панель светлее
                if (y == slopeBot || y == slopeBot - 1) v = 0.15f;   // стык
                if (x < 2) v = 0.5f;
                if (y < 4) v = 0.12f;
                if (y > 8 && y < 26 && x > 14 && x < w - 14 && (y % 4) < 2) v = 0.12f;   // решётка снизу
                Set(px, w, h, x, y, Grey(Mathf.Clamp01(v)));
            }
        // Кнопки под экраном.
        Color[] btn = { new Color(0.9f, 0.3f, 0.2f), new Color(0.95f, 0.75f, 0.2f), new Color(0.3f, 0.85f, 0.55f) };
        for (int i = 0; i < 3; i++)
            for (int y = slopeBot - 18; y < slopeBot - 12; y++)
                for (int x = 16 + i * 12; x < 22 + i * 12; x++) Set(px, w, h, x, y, btn[i] * 0.85f);
        Rivet(px, w, h, 6, 8, 1.4f); Rivet(px, w, h, w - 7, 8, 1.4f);
    }

    static void DrawTerminalScreen(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = new Color(0.03f, 0.1f, 0.09f);
                bool frame = x < 3 || y < 3 || x >= w - 3 || y >= h - 3;
                if (frame) c = new Color(0.12f, 0.14f, 0.15f);
                // Строки текста.
                int row = (h - 10 - y) / 7;
                bool textRow = y < h - 8 && y > 32 && (h - 10 - y) % 7 < 3;
                if (!frame && textRow && x > 8 && x < 8 + (int)(Hash(row, 0, 5) * 70f + 30f) && Hash(x / 4, row, 9) > 0.18f)
                    c = new Color(0.35f, 0.95f, 0.75f);
                // График снизу.
                if (!frame && y < 30 && y > 6 && x > 8 && x < w - 8)
                {
                    float gy = 14f + Mathf.Sin(x * 0.18f) * 5f + Mathf.Sin(x * 0.5f + 1f) * 3f;
                    if (Mathf.Abs(y - gy) < 1.2f) c = new Color(0.4f, 1f, 0.8f);
                    else if (y == 7 || x == 9) c = new Color(0.15f, 0.4f, 0.32f);
                }
                if (!frame && y % 2 == 0) c *= 0.85f;   // строки развёртки
                c.a = 1f;
                Set(px, w, h, x, y, c);
            }
    }

    static void DrawScanLine(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = Mathf.Exp(-Mathf.Pow((y - h * 0.5f) / (h * 0.18f), 2f));
                Set(px, w, h, x, y, new Color(1f, 1f, 1f, a));
            }
    }

    // ---------- генератор ----------
    static void DrawGenerator(Color32[] px, int w, int h)
    {
        Fill(px, new Color(0, 0, 0, 0));
        Color yellow = new Color(0.78f, 0.62f, 0.18f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 20f, 111);
                Color c = new Color(0, 0, 0, 0);
                bool baseRail = y < 14;
                bool core = y >= 14 && y < h - 30 && x >= 18 && x < w - 18;
                bool capL = y >= 26 && y < h - 42 && x < 22;
                bool capR = y >= 26 && y < h - 42 && x >= w - 22;
                bool top = y >= h - 30 && y < h - 8 && x >= 40 && x < w - 40;
                if (baseRail) c = Grey(0.28f + (g - 0.5f) * 0.1f);
                if (core) c = Grey(0.4f + (g - 0.5f) * 0.12f);
                if (capL || capR) c = yellow * (0.85f + (g - 0.5f) * 0.3f);
                if (top) c = yellow * (0.8f + (g - 0.5f) * 0.3f);
                // Ржавчина и стёртая краска.
                if (c.a > 0 && g > 0.68f) c = Color.Lerp(c, new Color(0.38f, 0.22f, 0.12f), 0.5f);
                // Решётка охлаждения в центре.
                if (core && x > 56 && x < w - 56 && y > 40 && y < h - 46 && (y % 6) < 3) c = Grey(0.1f);
                if (c.a > 0) { c.a = 1f; Set(px, w, h, x, y, c); }
            }
        // Трубки сверху.
        for (int x = 20; x < 44; x++) for (int y = h - 26; y < h - 18; y++) Set(px, w, h, x, y, Grey(0.5f - Mathf.Abs(y - (h - 22)) * 0.05f));
        for (int x = w - 44; x < w - 20; x++) for (int y = h - 26; y < h - 18; y++) Set(px, w, h, x, y, Grey(0.5f - Mathf.Abs(y - (h - 22)) * 0.05f));
        for (int i = 0; i < 6; i++) Rivet(px, w, h, 24 + i * 22, 7, 1.6f);
    }

    // ---------- настенный щиток с открытой створкой и проводами ----------
    static void DrawWallBox(Color32[] px, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = Grime(x, y, w, h, 16f, 121);
                Color c = Grey(0.36f + (g - 0.5f) * 0.1f);
                bool inside = x > 10 && x < w - 8 && y > 10 && y < h - 10;
                if (inside) c = Grey(0.12f);
                if (x < 2 || y < 2) c = Grey(0.55f);
                if (x >= w - 2 || y >= h - 2) c = Grey(0.15f);
                c.a = 1f;
                Set(px, w, h, x, y, c);
            }
        // Предохранители и провода.
        for (int i = 0; i < 4; i++)
            for (int y = h - 40; y < h - 22; y++)
                for (int x = 18 + i * 15; x < 26 + i * 15; x++)
                    Set(px, w, h, x, y, i == 2 ? new Color(0.5f, 0.15f, 0.1f) : Grey(0.62f));
        Color[] wires = { new Color(0.75f, 0.2f, 0.15f), new Color(0.2f, 0.45f, 0.75f), new Color(0.85f, 0.7f, 0.2f) };
        for (int k = 0; k < 3; k++)
            for (int y = 14; y < h - 42; y++)
            {
                int x = 24 + k * 16 + (int)(Mathf.Sin(y * 0.09f + k) * 5f);
                Set(px, w, h, x, y, wires[k]);
                Set(px, w, h, x + 1, y, wires[k] * 0.7f);
            }
        Rivet(px, w, h, 5, 5, 1.4f); Rivet(px, w, h, w - 6, 5, 1.4f); Rivet(px, w, h, 5, h - 6, 1.4f); Rivet(px, w, h, w - 6, h - 6, 1.4f);
    }
}
#endif
