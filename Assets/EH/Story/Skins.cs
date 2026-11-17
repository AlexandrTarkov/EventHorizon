using UnityEngine;

// «Скины» — подмена цветных прямоугольников настоящими картинками БЕЗ правки
// кода и сцены: кладёшь PNG в Assets/Resources/Skins/… или Assets/Resources/Characters/…
// и при следующем запуске Play он подставляется сам.
//
//   Resources/Characters/<Роль>/<Часть>.png   — части тела NPC и игрока
//   Resources/Skins/<ключ>.png                — всё остальное (предметы, мебель, тайлы)
//
// Подробности и размеры — Docs/ШЕДЕВРУМ_промпты.md.
public static class Skins
{
    static Sprite unit;
    // Белый квадрат 1×1 юнит — основа всех цветных заглушек, создаваемых в рантайме.
    public static Sprite Unit()
    {
        if (unit) return unit;
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, Color.white); tex.Apply();
        tex.filterMode = FilterMode.Point;
        unit = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return unit;
    }

    // Пиксельный режим (пробник): есть Resources/pixel_mode.txt — части героев
    // берутся из Resources/PixelCharacters/<Роль>/, камера — Pixel Perfect 640×360.
    // Удалил файл — всё как раньше.
    static int pixelMode = -1;
    public static bool PixelMode
    {
        get
        {
            if (pixelMode < 0) pixelMode = Resources.Load<TextAsset>("pixel_mode") ? 1 : 0;
            return pixelMode == 1;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => pixelMode = -1;

    // Во сколько раз картинка части длиннее кости. Обычно — лёгкое перекрытие в
    // суставах. В пиксельном режиме конечности — капсулы со скруглёнными концами:
    // + радиус (полширины) с каждой стороны, круглый конец лежит на суставе.
    public static float LimbOverlap(string part, float width, float length)
    {
        bool limb = part == "Thigh" || part == "Leg" || part == "Arm" || part == "Forearm";
        if (PixelMode && limb) return 1f + width / Mathf.Max(0.01f, length);
        switch (part)
        {
            case "Thigh": return 1.14f;
            case "Leg": return 1.12f;
            case "Arm": return 1.14f;
            case "Forearm": return 1.12f;
            case "Torso": return 1.04f;
            case "Waist": return 1.06f;
            default: return 1f;
        }
    }

    // Пиксельные стопа и кисть сохраняют пропорции рисунка (ботинок выше, чем кость
    // стопы; кисть с манжетой длиннее, чем широка). Высота — по рисунку, а сдвиг
    // держит стопу низом на полу, а кисть — верхом на запястье. Возвращает сдвиг по Y.
    public static bool IsPixelArt(Sprite s) => PixelMode && s && Mathf.Approximately(s.pixelsPerUnit, 32f);

    // Пиксельная часть тела рисуется в СВОЁМ размере (пиксели картинки / 32), а не
    // растягивается по кости — иначе пиксели станут разного размера. Конечности
    // при этом чуть толще кости и длиннее её на ширину (скруглённые концы на
    // суставах), стопа стоит низом на полу, кисть висит верхом от запястья.
    // size на входе — размер кости; на выходе — размер картинки. Возвращает сдвиг по Y.
    public static float PixelFit(string part, Sprite s, ref Vector2 size)
    {
        Vector2 bone = size;
        size = s.rect.size / 32f;
        if (part == "Foot") return (size.y - bone.y) * 0.5f;
        if (part == "Hand") return -(size.y - bone.y) * 0.5f;
        return 0f;
    }

    public static Sprite Load(string path)
    {
        if (PixelMode && path.StartsWith("Characters/"))
        {
            var px = LoadRaw("PixelCharacters/" + path.Substring("Characters/".Length));
            if (px) return px;
            // Варианты (Head_blink…) в рисованном наборе не ищем — их там нет.
            if (path.Contains("_blink") || path.Contains("_talk") || path.Contains("_open")) return null;
        }
        if (PixelMode && path.StartsWith("Skins/"))
        {
            var px = LoadRaw("PixelSkins/" + path.Substring("Skins/".Length));
            if (px) return px;
        }
        return LoadRaw(path);
    }

    static Sprite LoadRaw(string path)
    {
        var s = Resources.Load<Sprite>(path);
        if (s) return s;
        // Если картинку не импортировали как Sprite (файл только что положен) — упакуем из Texture2D.
        var t = Resources.Load<Texture2D>(path);
        if (t) return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
        return null;
    }
}
