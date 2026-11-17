#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

// Сборка персонажа v2 по архитектуре Barotrauma.
//
// Отличия от старого билдера (важно):
//  * лимбы НЕ дети капсулы — иначе движение капсулы каждый кадр телепортирует
//    дочерние Rigidbody2D, и физика лимбов работает по мусорным данным;
//  * между капсулой и скелетом НЕТ сустава — скелет держится силами;
//  * все лимбы на отдельном слое и не сталкиваются ни с чем: вес несёт капсула.
public static class HumanoidBuilder
{
    const string LimbLayerName = "EH_Limb";
    const string PlayerLayerName = "EH_Player";   // отдельно от Default, чтобы предметы могли игнорить ИМЕННО игрока, не стены
    const string ItemLayerName = "EH_Item";
    const float TestFloor = -2.65f;      // пол одиночной тестовой площадки
    static Sprite _square;

    // Где стоит персонаж: на палубе станции, если она есть, иначе на тестовом полу.
    static float Floor => GameObject.Find("Station")
        ? StationLayout.DeckFloorY
        : TestFloor;

    // Куда его поставить по X — в Служебный отсек, там мостик и терминал.
    static float SpawnX => GameObject.Find("Station") ? StationLayout.XSluzh : 0f;

    [MenuItem("Event Horizon/Build Humanoid (Baro v2)")]
    public static void Build()
    {
        foreach (var n in new[] { "Character", "Ground", "Ragdoll", "ActiveRagdoll", "Humanoid" })
        {
            var old = GameObject.Find(n);
            if (old) Object.DestroyImmediate(old);
        }
        foreach (var it in Object.FindObjectsByType<Item2D>(FindObjectsInactive.Include))
            Object.DestroyImmediate(it.gameObject);
        foreach (var ui in Object.FindObjectsByType<HotbarUI>(FindObjectsInactive.Include))
            Object.DestroyImmediate(ui.gameObject);

        int layer = EnsureLayer(LimbLayerName);
        int playerLayer = EnsureLayer(PlayerLayerName);
        int itemLayer = EnsureLayer(ItemLayerName);

        // Тестовый пол нужен, только если станции в сцене нет: иначе он
        // прошил бы отсеки насквозь.
        bool hasStation = GameObject.Find("Station");
        if (!hasStation) MakeGround();

        var root = new GameObject("Humanoid");
        root.transform.position = Vector3.zero;   // корень НЕПОДВИЖЕН

        // --- капсула: единственное, что сталкивается с миром ---
        var colGo = new GameObject("Collider");
        colGo.layer = playerLayer;   // свой слой — чтобы предметы игнорили игрока, а не всех на Default
        colGo.transform.SetParent(root.transform, false);
        colGo.transform.position = new Vector2(SpawnX, Floor + 1.2f);
        var crb = colGo.AddComponent<Rigidbody2D>();
        crb.gravityScale = 2.5f;
        crb.freezeRotation = true;
        crb.mass = 20f;                            // много тяжелее лимбов
        crb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        crb.interpolation = RigidbodyInterpolation2D.Interpolate;   // за ней едет камера
        var cap = colGo.AddComponent<CapsuleCollider2D>();
        cap.direction = CapsuleDirection2D.Vertical;
        cap.size = new Vector2(0.5f, 2.4f);
        colGo.AddComponent<StairsTrigger>();   // ловит марши, сообщает контроллеру

        // --- скелет ---
        var limbs = new GameObject("Limbs");
        limbs.transform.SetParent(root.transform, false);
        var LT = limbs.transform;

        var torso = Limb(LT, "Torso", new Vector2(SpawnX, Floor + 1.92f), new Vector2(0.50f, 0.80f), 3f, C(0.52f, 0.56f, 0.62f), 3, layer);
        var waist = Limb(LT, "Waist", new Vector2(SpawnX, Floor + 1.37f), new Vector2(0.42f, 0.30f), 2.5f, C(0.48f, 0.52f, 0.58f), 3, layer);
        var head = Limb(LT, "Head", new Vector2(SpawnX, Floor + 2.545f), new Vector2(0.45f, 0.45f), 1f, C(0.78f, 0.68f, 0.52f), 4, layer);

        Join(torso, waist, new Vector2(0f, -0.40f), -25f, 25f);
        Join(head, torso, new Vector2(0f, -0.225f), -30f, 30f);

        for (int i = 0; i < 2; i++)
        {
            string s = i == 0 ? "_L" : "_R";
            float x = SpawnX + (i == 0 ? -1f : 1f) * 0.10f;
            int order = i == 0 ? 1 : 5;
            float shade = i == 0 ? 0.88f : 1f;   // дальняя сторона темнее

            var thigh = Limb(LT, "Thigh" + s, new Vector2(x, Floor + 0.945f), new Vector2(0.18f, 0.55f), 1.2f, C(0.40f, 0.43f, 0.49f) * shade, order, layer);
            var leg = Limb(LT, "Leg" + s, new Vector2(x, Floor + 0.395f), new Vector2(0.15f, 0.55f), 0.9f, C(0.36f, 0.39f, 0.45f) * shade, order, layer);
            var foot = Limb(LT, "Foot" + s, new Vector2(x, Floor + 0.06f), new Vector2(0.30f, 0.12f), 0.4f, C(0.30f, 0.33f, 0.38f) * shade, order, layer);

            // Вперёд нужен запас под БЕГ: там размах ноги ~42°, и при пределе 35
            // бедро упиралось бы в шарнир. Шагу (27°) это ничего не меняет.
            Join(thigh, waist, new Vector2(0f, 0.275f), -75f, 55f);
            Join(leg, thigh, new Vector2(0f, 0.275f), -105f, 0f);   // колено гнётся только назад
            Join(foot, leg, new Vector2(0f, 0.06f), -35f, 35f);

            // Вид сбоку: оба плеча по центру верхней части торса; дальнее за телом.
            float ax = SpawnX + ShoulderX;
            var arm = Limb(LT, "Arm" + s, new Vector2(ax, Floor + 1.97f), new Vector2(0.15f, 0.50f), 0.6f, C(0.46f, 0.50f, 0.56f) * shade, order, layer);
            var forearm = Limb(LT, "Forearm" + s, new Vector2(ax, Floor + 1.495f), new Vector2(0.13f, 0.45f), 0.5f, C(0.42f, 0.46f, 0.52f) * shade, order, layer);
            var hand = Limb(LT, "Hand" + s, new Vector2(ax, Floor + 1.19f), new Vector2(0.16f, 0.16f), 0.2f, C(0.74f, 0.64f, 0.50f) * shade, order, layer);

            Join(arm, torso, new Vector2(0f, 0.25f), -120f, 120f);
            Join(forearm, arm, new Vector2(0f, 0.225f), 0f, 130f);  // локоть гнётся только вперёд
            Join(hand, forearm, new Vector2(0f, 0.08f), -40f, 40f);
        }

        var rag = root.AddComponent<Ragdoll2D>();
        rag.thighLength = 0.55f; rag.legLength = 0.55f;
        rag.armLength = 0.50f; rag.forearmLength = 0.45f;
        rag.hipOffset = new Vector2(0.10f, -0.15f);
        rag.shoulderOffset = new Vector2(ShoulderX, 0.30f);

        root.AddComponent<HumanoidAnimController>();
        root.AddComponent<HandInventory>();
        root.AddComponent<VisionMask>().material = EHEditorVisuals.VisionMat();

        // Что подбирать: плейсхолдеры разного размера и веса.
        // Фонарик — отдельный предмет: берётся в руку, там включается на F.
        var torch = MakeItem("Фонарик", 1.0f, new Vector2(0.42f, 0.14f), C(0.95f, 0.82f, 0.30f), 0.35f, itemLayer);
        torch.AddComponent<FlashlightTool>();
        torch.GetComponent<Item2D>().gripAngle = -90f;

        var wrench = MakeItem("Гаечный ключ", 2.0f, new Vector2(0.36f, 0.10f), C(0.62f, 0.64f, 0.68f), 0.5f, itemLayer);
        wrench.GetComponent<Item2D>().flagOnPickup = "взял_ключ";
        wrench.GetComponent<Item2D>().gripAngle = -90f;
        MakeItem("Планшет", 3.2f, new Vector2(0.30f, 0.40f), C(0.30f, 0.48f, 0.55f), 0.4f, itemLayer);
        MakeItem("Огнетушитель", 4.4f, new Vector2(0.22f, 0.52f), C(0.62f, 0.24f, 0.20f), 1.2f, itemLayer);

        // Ключ-карта лежит на верхней палубе в Инженерном — чтобы до неё надо
        // было дойти по лестнице. Открывает дверь в узле 2 (см. StationBuilder).
        if (hasStation)
        {
            var cardSize = new Vector2(0.28f, 0.18f);
            float upperFloor = StationLayout.DeckFloorY + StationLayout.DeckGapY;
            // Аптечка — в Медотсеке (верхний ярус, правее лаборатории), за дверью с картой.
            var medSize = new Vector2(0.42f, 0.30f);
            MakeItemAt(StationLayout.MedkitName,
                       new Vector2(StationLayout.XLab + 1.8f, upperFloor + medSize.y * 0.5f + 0.02f),
                       medSize, C(0.92f, 0.94f, 0.94f), 0.6f, itemLayer);

            MakeItemAt(StationLayout.KeycardName,
                       new Vector2(StationLayout.XSluzh - 5.1f, upperFloor + cardSize.y * 0.5f + 0.02f),
                       cardSize, C(0.95f, 0.78f, 0.25f), 0.1f, itemLayer);
        }

        var hotbar = new GameObject("HotbarUI");
        hotbar.AddComponent<HotbarUI>();

        // Камера едет за капсулой — иначе персонаж уходит за край кадра.
        var cam = Camera.main;
        if (cam)
        {
            var follow = cam.GetComponent<CameraFollow2D>() ?? cam.gameObject.AddComponent<CameraFollow2D>();
            follow.target = colGo.transform;
        }

        Selection.activeGameObject = root;

        // Помечаем сцену изменённой, иначе Unity считает, что сохранять нечего,
        // и Ctrl+S молча ничего не пишет — после перезапуска сцена пустая.
        if (!Application.isPlaying)
            EditorSceneManager.MarkSceneDirty(root.scene);

        Debug.Log("Event Horizon: персонаж v2 собран. НЕ забудь Ctrl+S (вне Play), " +
                  "иначе после перезапуска Unity сцена будет пустой. " +
                  "Управление: A/D (стрелки) ходьба, Shift бег, E взять, 1-5 слот, G бросить. Прыжка нет.");
    }

    const float ShoulderX = 0f;  // плечевые суставы по центру торса

    static Color C(float r, float g, float b) => new Color(r, g, b);

    static Rigidbody2D Limb(Transform parent, string name, Vector2 pos, Vector2 size, float mass, Color c, int order, int layer)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;

        var box = go.AddComponent<BoxCollider2D>();
        box.size = size;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.mass = mass;
        rb.gravityScale = 1f;
        rb.linearDamping = 0.5f;
        rb.angularDamping = 3f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        // Физика идёт 50 раз в секунду, экран — чаще. Без интерполяции лимбы
        // видно «ступеньками», и это читается как мелкая дрожь.
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        // Дальняя (левая) сторона темнее и в картинках — так же, как у цветных заглушек.
        AddVis(go.transform, size, c, order, LimbSkin(name), true, name.EndsWith("_L") ? new Color(0.78f, 0.78f, 0.82f) : Color.white);
        return rb;
    }

    // anchor — точка сустава в ЛОКАЛЬНЫХ координатах ребёнка.
    // lo/hi задаём В СИСТЕМЕ КОСТИ: плюс = кость доворачивается ВПЕРЁД по
    // взгляду. HingeJoint2D же меряет угол как (родитель − ребёнок), знак у
    // него обратный — поэтому здесь пределы переворачиваются. Без этого сустав
    // разрешает ровно противоположное тому, что задумано: колени выгибаются
    // назад по-птичьи, IK борется с шарниром и проигрывает.
    //
    // Пределы у левой и правой конечности ОДИНАКОВЫЕ: вид сбоку, зеркалить
    // нельзя. При развороте персонажа их зеркалит Ragdoll2D.Flip() — разом все.
    static void Join(Rigidbody2D child, Rigidbody2D parent, Vector2 anchor, float lo, float hi)
    {
        var h = child.gameObject.AddComponent<HingeJoint2D>();
        h.connectedBody = parent;
        h.autoConfigureConnectedAnchor = true;
        h.anchor = anchor;
        h.useLimits = true;
        h.limits = new JointAngleLimits2D { min = -hi, max = -lo };
    }

    static GameObject MakeItem(string name, float x, Vector2 size, Color color, float mass, int layer)
        => MakeItemAt(name, new Vector2(SpawnX + x, Floor + size.y * 0.5f + 0.02f), size, color, mass, layer);

    static GameObject MakeItemAt(string name, Vector2 pos, Vector2 size, Color color, float mass, int layer)
    {
        var go = new GameObject("Item_" + name);
        go.layer = layer;
        go.transform.position = pos;

        var box = go.AddComponent<BoxCollider2D>();
        box.size = size;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        // Пол гладкий: без демпфирования выброшенный предмет уезжает юзом
        // на пару юнитов вместо того, чтобы лечь под ноги.
        rb.linearDamping = 0.6f;
        rb.angularDamping = 2f;

        var item = go.AddComponent<Item2D>();
        item.itemName = name;

        AddVis(go.transform, size, color, 6, ItemSkin(name));
        return go;
    }

    static void MakeGround()
    {
        var ground = new GameObject("Ground");
        ground.transform.position = new Vector2(0f, TestFloor - 0.2f);
        AddVis(ground.transform, new Vector2(30f, 0.4f), new Color(0.18f, 0.18f, 0.20f), 0);
        ground.AddComponent<BoxCollider2D>().size = new Vector2(30f, 0.4f);
    }

    // ---------- слой ----------
    static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name);
        if (existing >= 0) return existing;

        var tagManager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tagManager == null || tagManager.Length == 0) return 0;
        var so = new SerializedObject(tagManager[0]);
        var layers = so.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            var sp = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(sp.stringValue))
            {
                sp.stringValue = name;
                so.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
                return i;
            }
        }
        Debug.LogWarning("Event Horizon: свободных слоёв нет, лимбы останутся в Default.");
        return 0;
    }

    // ---------- визуал ----------
    static void AddVis(Transform parent, Vector2 size, Color c, int order, string skinKey = null, bool flip = false, Color? tintOverride = null)
    {
        var go = new GameObject("Vis");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Square();
        sr.sharedMaterial = Mat();
        sr.color = c;
        sr.sortingOrder = order;
        if (!string.IsNullOrEmpty(skinKey))
        {
            var sk = go.AddComponent<SkinSprite>();
            sk.key = skinKey;
            if (skinKey.StartsWith("Characters/Player/")) sk.fallbackKey = "Characters/Default/" + skinKey.Substring("Characters/Player/".Length);
            sk.flipWithFacing = flip;
            sk.tint = tintOverride ?? Color.white;
        }
    }

    // Ключ подмены картинкой для части тела: Resources/Characters/Player/<Часть>.png
    // (Thigh_L и Thigh_R берут один файл Thigh.png).
    static string LimbSkin(string limbName) => "Characters/Player/" + limbName.Split('_')[0];

    // Ключи картинок предметов: Resources/Skins/item_*.png
    static string ItemSkin(string itemName)
    {
        switch (itemName)
        {
            case "Фонарик": return "Skins/item_flashlight";
            case "Гаечный ключ": return "Skins/item_wrench";
            case "Планшет": return "Skins/item_tablet";
            case "Огнетушитель": return "Skins/item_extinguisher";
            case "Ключ-карта": return "Skins/item_keycard";
            case "Аптечка": return "Skins/item_medkit";
            default: return null;
        }
    }

    // Материал сохраняем АССЕТОМ: созданный в рантайме исчезает при входе в Play.
    static Material Mat() => EHEditorVisuals.Mat();   // один общий материал на всю игру

    // Спрайт тоже ассетом, и pixelsPerUnit задаём явно — иначе будет 100 и всё
    // окажется микроскопическим.
    static Sprite Square()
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
}
#endif
