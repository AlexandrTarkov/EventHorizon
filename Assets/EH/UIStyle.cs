using UnityEngine;
using UnityEngine.UI;

// Общий вид интерфейса в духе Barotrauma: тёмно-зелёная почти чёрная панель,
// тонкий светлый кант, утопленная внутренняя линия, винты по углам и светлая
// планка-заголовок сверху. Спрайты рисуются кодом (9-slice), поэтому любая
// панель любого размера тянется без искажений.
public static class UIStyle
{
    static Sprite frame, slot, slotActive, bar;

    public static readonly Color Ink = new Color(0.86f, 0.92f, 0.88f);
    public static readonly Color Accent = new Color(0.45f, 0.85f, 0.7f);

    public static Sprite Frame() => frame ? frame : (frame = MakeFrame());
    public static Sprite Slot() => slot ? slot : (slot = MakeSlot(false));
    public static Sprite SlotActive() => slotActive ? slotActive : (slotActive = MakeSlot(true));
    public static Sprite Bar() => bar ? bar : (bar = MakeBar());

    // Повесить рамку на Image: тянется по 9-slice, цвет — из картинки.
    public static void ApplyFrame(Image img, float alpha = 0.96f)
    {
        img.sprite = Frame();
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 1f;
        img.color = new Color(1f, 1f, 1f, alpha);
    }

    static Texture2D NewTex(int w, int h)
        => new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

    static Sprite MakeFrame()
    {
        const int n = 64, b = 14;
        var t = NewTex(n, n);
        var fill = new Color(0.035f, 0.06f, 0.06f, 0.94f);
        var rim = new Color(0.34f, 0.44f, 0.41f, 1f);
        var rimDark = new Color(0.12f, 0.16f, 0.15f, 1f);
        var inner = new Color(0.02f, 0.03f, 0.03f, 1f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Color c = fill;
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                if (d == 0) c = rimDark;
                else if (d <= 2) c = rim;
                else if (d == 3) c = rimDark;
                else if (d == 6) c = inner;
                // Планка-заголовок сверху.
                if (y >= n - 3 - 5 && y < n - 3 && x > 3 && x < n - 4) c = Color.Lerp(c, new Color(0.2f, 0.27f, 0.25f, 1f), 0.8f);
                // Срезанные углы.
                if (x + y < 3 || (n - 1 - x) + y < 3 || x + (n - 1 - y) < 3 || (n - 1 - x) + (n - 1 - y) < 3) c = new Color(0, 0, 0, 0);
                t.SetPixel(x, y, c);
            }
        // Винты в углах.
        foreach (var p in new[] { new Vector2Int(8, 8), new Vector2Int(n - 9, 8), new Vector2Int(8, n - 9), new Vector2Int(n - 9, n - 9) })
            for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                {
                    float r = Mathf.Sqrt(x * x + y * y);
                    if (r > 2.2f) continue;
                    float lit = Mathf.Clamp01(0.5f + (-x + y) * 0.15f);
                    t.SetPixel(p.x + x, p.y + y, Color.Lerp(new Color(0.15f, 0.18f, 0.17f), new Color(0.55f, 0.62f, 0.6f), lit));
                }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    static Sprite MakeSlot(bool active)
    {
        const int n = 48, b = 10;
        var t = NewTex(n, n);
        var fill = active ? new Color(0.09f, 0.14f, 0.13f, 0.95f) : new Color(0.04f, 0.055f, 0.055f, 0.82f);
        var hi = active ? new Color(0.62f, 0.86f, 0.74f, 1f) : new Color(0.3f, 0.36f, 0.35f, 1f);
        var lo = active ? new Color(0.25f, 0.42f, 0.36f, 1f) : new Color(0.1f, 0.12f, 0.12f, 1f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Color c = fill;
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                // Утопленная ячейка: тёмная кромка сверху-слева, светлая снизу-справа.
                if (d <= 1) c = (x < n / 2 && y > n / 2) || x <= 1 || y >= n - 2 ? lo : hi;
                else if (d == 2) c = Color.Lerp(fill, Color.black, 0.5f);
                if (x + y < 2 || (n - 1 - x) + y < 2 || x + (n - 1 - y) < 2 || (n - 1 - x) + (n - 1 - y) < 2) c = new Color(0, 0, 0, 0);
                t.SetPixel(x, y, c);
            }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    static Sprite MakeBar()
    {
        const int w = 16, h = 16, b = 4;
        var t = NewTex(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = 0.75f + (y / (float)(h - 1)) * 0.25f;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                t.SetPixel(x, y, edge ? new Color(1f, 1f, 1f, 0.6f) : new Color(v, v, v, 1f));
            }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }
}
