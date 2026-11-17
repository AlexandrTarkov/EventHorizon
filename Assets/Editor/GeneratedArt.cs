#if UNITY_EDITOR
using System.IO;
using UnityEngine;
using UnityEditor;

// Процедурная графика-заглушка: звёздное небо шаттла и окно с чёрной дырой.
// Рисуется кодом в PNG (Assets/Art/Generated/) — настоящие картинки потом кладутся
// в Resources/Skins/window_shuttle.png и window_blackhole.png и подменяют эти.
public static class GeneratedArt
{
    const string Dir = "Assets/Art/Generated";

    public static Sprite Grating() => Make("room_grating", 64, 35, DrawGrating);
    public static Sprite ShuttleWindow() => Make("window_shuttle", 512, 288, DrawShuttleWindow);
    public static Sprite BlackHoleWindow(bool refresh = false) => Make("window_blackhole", 768, 448, DrawBlackHole, refresh);

    internal delegate void Painter(Color32[] px, int w, int h);

    internal static Sprite Make(string name, int w, int h, Painter paint, bool refresh = false)
    {
        Directory.CreateDirectory(Dir);
        string path = Dir + "/" + name + ".png";
        if (refresh || !File.Exists(path))
        {
            var px = new Color32[w * h];
            paint(px, w, h);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (imp != null)
        {
            var st = new TextureImporterSettings();
            imp.ReadTextureSettings(st);
            bool wrong = imp.textureType != TextureImporterType.Sprite || imp.spritePixelsPerUnit != 100f
                         || st.spriteMeshType != SpriteMeshType.FullRect;
            if (wrong)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 100f;
                imp.mipmapEnabled = false;
                imp.filterMode = FilterMode.Bilinear;
                imp.ReadTextureSettings(st);
                st.spriteMeshType = SpriteMeshType.FullRect;   // нужен для тайлового режима
                imp.SetTextureSettings(st);
                imp.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // Сетчатый пол: прозрачная решётка (рамка сверху/снизу + перекрещенные прутья).
    static void DrawGrating(Color32[] px, int w, int h)
    {
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);
        var metal = new Color32(150, 160, 170, 255);
        var dark = new Color32(70, 78, 88, 255);
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++)
            {
                bool frame = y < 4 || y >= h - 4;
                bool barA = Mathf.Abs(((x + y * 0.8f) % 12f) - 6f) < 1.2f;
                bool barB = Mathf.Abs(((x - y * 0.8f + 1000f) % 12f) - 6f) < 1.2f;
                if (frame) px[y * w + x] = y == 0 || y == h - 1 ? dark : metal;
                else if (barA || barB) px[y * w + x] = metal;
            }
        }
    }

    // ---------- вспомогательное ----------
    static uint seed = 12345;
    static float Rand()
    {
        seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
        return (seed & 0xFFFFFF) / (float)0x1000000;
    }

    static void Stars(Color32[] px, int w, int h, int count, float maxBright)
    {
        for (int i = 0; i < count; i++)
        {
            int x = (int)(Rand() * w), y = (int)(Rand() * h);
            float b = Mathf.Pow(Rand(), 3f) * maxBright + 0.12f;
            byte v = (byte)Mathf.Clamp(b * 255f, 0, 255);
            Color32 c = new Color32(v, v, (byte)Mathf.Min(255, v + 18), 255);
            Put(px, w, h, x, y, c);
            if (b > 0.7f) { Put(px, w, h, x + 1, y, c); Put(px, w, h, x, y + 1, c); }
        }
    }

    static void Put(Color32[] px, int w, int h, int x, int y, Color32 c)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        px[y * w + x] = c;
    }

    static void Fill(Color32[] px, Color32 c) { for (int i = 0; i < px.Length; i++) px[i] = c; }

    // ---------- иллюминатор шаттла: звёзды и далёкая станция ----------
    static void DrawShuttleWindow(Color32[] px, int w, int h)
    {
        Fill(px, new Color32(3, 4, 10, 255));
        seed = 777;
        Stars(px, w, h, 520, 1f);

        // Станция — серая точка-«паук» справа внизу.
        int cx = (int)(w * 0.84f), cy = (int)(h * 0.74f);   // правый верхний угол — не за головами сидящих
        for (int dy = -5; dy <= 5; dy++)
            for (int dx = -9; dx <= 9; dx++)
            {
                bool body = Mathf.Abs(dx) < 4 && Mathf.Abs(dy) < 3;
                bool arm = Mathf.Abs(dy) < 1 && Mathf.Abs(dx) < 9 || Mathf.Abs(dx) < 1 && Mathf.Abs(dy) < 5;
                if (body || arm) Put(px, w, h, cx + dx, cy + dy, new Color32(150, 156, 166, 255));
            }
    }

    // ---------- панорамное окно: чёрная дыра ----------
    static void DrawBlackHole(Color32[] px, int w, int h)
    {
        Fill(px, new Color32(2, 3, 8, 255));
        seed = 4242;
        Stars(px, w, h, 900, 0.85f);

        float cx = w * 0.5f, cy = h * 0.5f;
        float r = h * 0.18f;                          // радиус тени

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / r, ny = (y - cy) / r;
                float d = Mathf.Sqrt(nx * nx + ny * ny);

                Color col = new Color(px[y * w + x].r / 255f, px[y * w + x].g / 255f, px[y * w + x].b / 255f, 1f);

                // мягкое белое свечение вокруг
                float glow = Mathf.Exp(-Mathf.Pow(Mathf.Max(0f, d - 1f) * 0.55f, 2f));
                col += Color.white * glow * 0.22f;

                // фотонное кольцо — тонкое яркое кольцо вокруг тени
                float ring = Mathf.Exp(-Mathf.Pow((d - 1.12f) * 14f, 2f));
                col += Color.white * ring * 1.1f;

                // линзированная дуга диска над тенью (верхняя половина)
                float arcR = 1.45f;
                float arc = Mathf.Exp(-Mathf.Pow((d - arcR) * 5.5f, 2f)) * Mathf.Clamp01(ny * 1.6f + 0.25f);
                col += Color.white * arc * 0.75f;

                // сам аккреционный диск — тонкая горизонтальная полоса, ярче к центру
                float band = Mathf.Exp(-Mathf.Pow(ny * 5.2f, 2f));
                float span = Mathf.Clamp01(1f - (Mathf.Abs(nx) - 1.0f) / 2.6f);
                float disc = band * span * (Mathf.Abs(nx) > 0.92f || ny < 0f ? 1f : 0f);   // верхняя половина внутри тени скрыта
                disc *= 0.95f;
                Color discCol = Color.Lerp(new Color(0.65f, 0.65f, 0.65f), Color.white, Mathf.Exp(-Mathf.Abs(nx) * 0.9f));
                col += discCol * disc;

                // тень (чёрный круг) — поверх всего, кроме переднего края диска (нижняя половина)
                float shadow = Mathf.Clamp01((1.0f - d) * 18f);
                float frontDisc = ny < 0f ? disc * 0.9f : 0f;
                col = Color.Lerp(col, new Color(0, 0, 0), shadow * (1f - Mathf.Clamp01(frontDisc)));

                px[y * w + x] = new Color32(
                    (byte)Mathf.Clamp(col.r * 255f, 0, 255),
                    (byte)Mathf.Clamp(col.g * 255f, 0, 255),
                    (byte)Mathf.Clamp(col.b * 255f, 0, 255), 255);
            }
        }
    }
}

// Картинки в Resources/Skins и Resources/Characters импортируются как Sprite
// автоматически (PPU 100, без mip-карт, Full Rect — для тайлов), чтобы не
// настраивать каждый файл руками.
public class SkinImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        string p = assetPath.Replace('\\', '/');
        bool pixel = p.Contains("/Resources/PixelCharacters/") || p.Contains("/Resources/PixelSkins/");
        if (!p.Contains("/Resources/Skins/") && !p.Contains("/Resources/Characters/") && !pixel) return;

        var imp = (TextureImporter)assetImporter;
        if (p.EndsWith("/window_blackhole.png") || p.EndsWith("/window_shuttle.png")) imp.isReadable = true;
        if (pixel)
        {
            // Пиксель-арт: без сглаживания и сжатия, 32 px на метр.
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 32f;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Clamp;
            var ps = new TextureImporterSettings();
            imp.ReadTextureSettings(ps);
            ps.spriteMeshType = SpriteMeshType.FullRect;
            ps.spriteAlignment = (int)SpriteAlignment.Center;
            imp.SetTextureSettings(ps);
            return;
        }
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 100f;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.filterMode = FilterMode.Bilinear;
        imp.wrapMode = TextureWrapMode.Repeat;     // для тайлов; на обычные спрайты не влияет
        var s = new TextureImporterSettings();
        imp.ReadTextureSettings(s);
        s.spriteMeshType = SpriteMeshType.FullRect;
        s.spriteAlignment = (int)SpriteAlignment.Center;
        imp.SetTextureSettings(s);
    }
}
#endif
