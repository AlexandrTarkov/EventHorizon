#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

// Общие визуал-помощники для редакторных билдеров.
// Спрайт-квадрат и Unlit-материал сохраняются АССЕТАМИ: созданные в рантайме
// исчезают при входе в Play. ppu задаём явно (иначе 100 — всё микроскопическое),
// материал — URP 2D Unlit (не нужен свет, цвет виден всегда).
public static class EHEditorVisuals
{
    static Sprite _square;
    static Material _mat;

    // Материал освещаемый (Sprite-Lit): на него действуют Light2D. Файл зовётся
    // PlaceholderUnlit.mat по старой памяти — имя не меняем, иначе слетят ссылки
    // у всех уже собранных объектов; меняется только шейдер внутри.
    public static Material Mat()
    {
        const string path = "Assets/PlaceholderUnlit.mat";
        var lit = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");

        if (!_mat) _mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!_mat)
        {
            _mat = new Material(lit ?? Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(_mat, path);
            AssetDatabase.SaveAssets();
        }
        else if (lit && _mat.shader != lit)
        {
            _mat.shader = lit;
            EditorUtility.SetDirty(_mat);
            AssetDatabase.SaveAssets();
        }
        return _mat;
    }

    // Материал без освещения — для «экранов»: окно с чёрной дырой, звёзды (светятся сами).
    public static Material UnlitMat()
    {
        const string path = "Assets/EH_Unlit.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
        m = new Material(sh);
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        return m;
    }

    // Материал для меша зрения (VisionMask): без света, цвет и прозрачность
    // берутся из вершин. Ассетом — чтобы шейдер попал в билд.
    public static Material VisionMat()
    {
        const string path = "Assets/EH_VisionOverlay.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
        m = new Material(sh);
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        return m;
    }

    public static Sprite Square()
    {
        if (_square) return _square;
        const string path = "Assets/PlaceholderSquare.png";
        if (!System.IO.File.Exists(path))
        {
            var tex = new Texture2D(8, 8);
            var px = new Color[64];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px); tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (imp != null && (imp.textureType != TextureImporterType.Sprite || imp.spritePixelsPerUnit != 8))
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 8;
            imp.filterMode = FilterMode.Point;
            imp.SaveAndReimport();
        }
        _square = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return _square;
    }

    // Цветной прямоугольник (только визуал). Центр в worldPos, размер в юнитах
    // через localScale — спрайт единичный.
    //   skin — ключ подмены картинкой: Assets/Resources/Skins/<skin>.png подставится сам
    //          (см. SkinSprite); tile — картинка повторяется, а не растягивается.
    //   art  — запасная процедурная картинка (StationArt) вместо однотонного квадрата;
    //          с tile — повторяется по площади, без — растягивается на size.
    public static SpriteRenderer Panel(Transform parent, string name, Vector2 worldPos, Vector2 size, Color color, int order,
                                       string skin = null, bool tile = false, Sprite art = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = Mat();
        sr.color = color;
        sr.sortingOrder = order;
        if (art)
        {
            sr.sprite = art;
            if (tile)
            {
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.tileMode = SpriteTileMode.Continuous;
                sr.size = size;
                go.transform.localScale = Vector3.one;
            }
            else
            {
                var b = art.bounds.size;
                go.transform.localScale = new Vector3(size.x / b.x, size.y / b.y, 1f);
            }
        }
        else
        {
            sr.sprite = Square();
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
        }
        if (!string.IsNullOrEmpty(skin))
        {
            var sk = go.AddComponent<SkinSprite>();
            sk.key = "Skins/" + skin;
            sk.tile = tile;
            if (art) sk.fitSize = size;
        }
        return sr;
    }

    // Твёрдый прямоугольник: корень с коллайдером нужного размера + дочерний
    // визуал (так тайловая текстура не ломает размер коллайдера).
    public static GameObject Solid(Transform parent, string name, Vector2 worldPos, Vector2 size, Color color, int order,
                                   string skin = null, bool tile = false, Sprite art = null)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;
        root.AddComponent<BoxCollider2D>().size = size;
        Panel(root.transform, "Vis", worldPos, size, color, order, skin, tile, art);
        return root;
    }

    // Светящийся спрайт (без освещения): трубки ламп, индикаторы.
    public static SpriteRenderer Emissive(Transform parent, string name, Vector2 worldPos, Vector2 size, Color color, int order, Sprite art)
    {
        var sr = Panel(parent, name, worldPos, size, color, order, null, false, art);
        sr.sharedMaterial = UnlitMat();
        return sr;
    }
}
#endif
