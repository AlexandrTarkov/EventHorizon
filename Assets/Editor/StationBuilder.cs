#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

// Блокаут станции по схеме отсеков. Все размеры — в StationLayout,
// здесь только построение: комната = пол + потолок + боковые стены,
// между ярусами вертикальные шахты-лестницы.
//
// Это НАБРОСОК. Когда придут настоящие размеры и текстуры: цифры правятся
// в StationLayout, спрайты подставляются вместо цветных прямоугольников,
// а логика (комнаты, переходы, лестницы) остаётся прежней.
public static class StationBuilder
{
    [MenuItem("Event Horizon/Build Station (blockout)")]
    public static void Build()
    {
        ImportStairsSprite();

        var old = GameObject.Find("Station");
        if (old) Object.DestroyImmediate(old);

        // Старый одиночный пол из тестовой сцены больше не нужен.
        var ground = GameObject.Find("Ground");
        if (ground) Object.DestroyImmediate(ground);

        var root = new GameObject("Station").transform;

        foreach (var def in StationLayout.Rooms()) BuildRoom(root, def);
        foreach (var def in StationLayout.Stairs()) BuildStairs(root, def);
        BuildProps(root);
        StoryBuilder.Build(root);
        LightingBuilder.Apply(root);
        StationInteriorDressing.Apply(root);

        // Эффекты: пыль в отсеках, искры, вспышки.
        var fx = root.gameObject.AddComponent<FXHub>();
        fx.unlit = EHEditorVisuals.UnlitMat();
        fx.lit = EHEditorVisuals.Mat();
        fx.dot = StationArt.Dot();

        Selection.activeGameObject = root.gameObject;
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(root.gameObject.scene);

        Debug.Log("Event Horizon: станция собрана (блокаут). Размеры — в StationLayout.cs. " +
                  "Лестница: зажми W рядом — она твёрдая, иди по ней A/D (отпустить W можно), " +
                  "S — провалиться сквозь неё. " +
                  "НЕ забудь Ctrl+S вне Play.");
    }

    static void BuildRoom(Transform parent, StationLayout.RoomDef def)
    {
        float t = StationLayout.WallThickness;
        var go = new GameObject("Отсек_" + def.name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(def.center.x, def.center.y, 0f);

        var room = go.AddComponent<Room>();
        room.roomName = def.name;
        room.innerSize = def.size;
        room.floorY = def.center.y;

        Color wall = StationPalette.Wall;
        Color inner = StationPalette.Background;

        float halfW = def.size.x * 0.5f;
        float topY = def.center.y + def.size.y;

        // Фон комнаты — только визуал, сквозь него ходят.
        var bg = EHEditorVisuals.Panel(go.transform, "Фон",
            new Vector2(def.center.x, def.center.y + def.size.y * 0.5f),
            new Vector2(def.size.x, def.size.y), inner, -2, "room_background", true, StationArt.WallPanels());
        TileSize(bg, StationLayout.RoomHeight);          // одна плитка стены — на всю высоту отсека

        Decor(go.transform, def, wall);

        // Пол и потолок — с проёмами там, где через них идут лестничные марши.
        float plateW = def.size.x + t * 2f;
        float plateX0 = def.center.x - plateW * 0.5f, plateX1 = def.center.x + plateW * 0.5f;
        BuildPlate(go.transform, "Пол", def.center.x, def.center.y - t * 0.5f, plateW, t, wall,
                   Holes(def.center.y, true, plateX0, plateX1));
        BuildCeiling(go.transform, def, topY, plateX0, plateX1, t, wall);

        // Боковые стены — только у ТОРЦОВ станции: между соседними отсеками
        // должен быть свободный проход, иначе персонаж упрётся в стену.
        bool leftEnd = Mathf.Approximately(def.center.x, StationLayout.XShuttle);   // слева теперь шаттл; стена шлюза заменена дверью стыковки
        bool rightEnd = Mathf.Approximately(def.center.x, StationLayout.XSklad);
        bool sideRoom = def.center.y != StationLayout.DeckFloorY;   // ярусы замкнуты с обеих сторон

        if (leftEnd || sideRoom)
            TileSize(EHEditorVisuals.Solid(go.transform, "Стена_Л",
                new Vector2(def.center.x - halfW - t * 0.5f, def.center.y + def.size.y * 0.5f),
                new Vector2(t, def.size.y), wall, 1, "room_wall", true, StationArt.Bulkhead()).transform, 0f, t);

        if (rightEnd || sideRoom)
            TileSize(EHEditorVisuals.Solid(go.transform, "Стена_П",
                new Vector2(def.center.x + halfW + t * 0.5f, def.center.y + def.size.y * 0.5f),
                new Vector2(t, def.size.y), wall, 1, "room_wall", true, StationArt.Bulkhead()).transform, 0f, t);
    }

    // Размер ОДНОЙ плитки тайла в мире (для картинок из Skins любого разрешения).
    static void TileSize(Component c, float height, float width = 0f)
    {
        var sk = c ? c.GetComponentInChildren<SkinSprite>() : null;
        if (!sk) return;
        sk.tileHeight = height;
        sk.tileWidth = width;
    }

    // ---------- декор отсека (в духе Barotrauma) ----------
    // Всё — только картинка за персонажем: трубы под потолком, провисшие кабели,
    // вентрешётки, плинтус, мебель по назначению отсека. Порядок -1 и чуть
    // дальше по Z — окна и лестничные марши (тот же порядок) рисуются поверх.
    const float DecorZ = 0.05f;

    static SpriteRenderer DecorPanel(Transform parent, string name, Vector2 pos, Vector2 size, Color color, int order, Sprite art, bool tile, string skin = null)
    {
        var sr = EHEditorVisuals.Panel(parent, name, pos, size, color, order, skin, tile, art);
        var p = sr.transform.position;
        sr.transform.position = new Vector3(p.x, p.y, order < 0 ? DecorZ : 0f);
        return sr;
    }

    static int StableHash(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in s) h = h * 31 + c;
            return h;
        }
    }

    static void Decor(Transform parent, StationLayout.RoomDef def, Color tint)
    {
        bool node = def.name.StartsWith("Узел");
        float x0 = def.center.x - def.size.x * 0.5f, x1 = def.center.x + def.size.x * 0.5f;
        float floor = def.center.y, top = floor + def.size.y;
        var rnd = new System.Random(StableHash(def.name));
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        var dec = new GameObject("Декор").transform;
        dec.SetParent(parent, false);

        Color metal = tint * 0.95f; metal.a = 1f;
        Color dark = tint * 0.55f; dark.a = 1f;

        // Плинтус: тёмная полоса по низу стены — «заземляет» комнату.
        DecorPanel(dec, "Плинтус", new Vector2(def.center.x, floor + 0.11f), new Vector2(def.size.x, 0.22f), dark, -1, StationArt.FloorPlate(), true);

        if (node)
        {
            // В узле-стыке — только пара вертикальных труб.
            DecorPanel(dec, "Труба_верт", new Vector2(def.center.x, floor + def.size.y * 0.5f), new Vector2(0.14f, def.size.y), metal, -1, StationArt.Bulkhead(), true);
            return;
        }

        // Трубы под потолком (в рабочих отсеках — две).
        DecorPanel(dec, "Труба_1", new Vector2(def.center.x, top - 0.3f), new Vector2(def.size.x, 0.2f), metal, -1, StationArt.Pipe(), true, "decor_pipe").GetComponent<SkinSprite>().tileHeight = 0.2f;
        if (def.kind == StationLayout.Kind.Work)
            DecorPanel(dec, "Труба_2", new Vector2(def.center.x, top - 0.55f), new Vector2(def.size.x, 0.13f), metal * 0.85f, -1, StationArt.Pipe(), true, "decor_pipe").GetComponent<SkinSprite>().tileHeight = 0.13f;

        // Провисшие кабели: 1–2 пучка.
        int cables = def.size.x > 10f ? 2 : 1;
        for (int i = 0; i < cables; i++)
        {
            float cw = R(2.4f, 3.8f);
            float cx = Mathf.Lerp(x0 + cw * 0.5f + 0.3f, x1 - cw * 0.5f - 0.3f, (i + R(0.2f, 0.8f)) / cables);
            DecorPanel(dec, "Кабели_" + i, new Vector2(cx, top - 0.62f), new Vector2(cw, 0.62f), Color.white * 0.9f, -1, StationArt.Cables(), false, "decor_cables");
        }

        // Вентрешётки (кроме отсеков с окнами).
        bool hasWindow = def.name == "Служебный" || def.name == "Шаттл";
        if (!hasWindow)
        {
            int vents = Mathf.Max(1, Mathf.FloorToInt(def.size.x / 5f));
            for (int i = 0; i < vents; i++)
            {
                float vx = Mathf.Lerp(x0 + 0.8f, x1 - 0.8f, (i + R(0.25f, 0.75f)) / vents);
                bool low = rnd.NextDouble() < 0.4;
                float vy = low ? floor + 0.55f : floor + R(2.6f, 3.1f);
                DecorPanel(dec, "Решётка_" + i, new Vector2(vx, vy), low ? new Vector2(0.62f, 0.42f) : new Vector2(0.72f, 0.52f), metal, -1, StationArt.Vent(), false, "decor_vent");
            }
        }

        // Мебель по назначению (на полу, за персонажем, перед стеной).
        switch (def.name)
        {
            case "Жилой":
                for (int i = 0; i < 3; i++) Locker(dec, new Vector2(def.center.x + 4.4f + i * 1.1f, floor), tint);
                break;
            case "Склад":
                CrateStack(dec, new Vector2(def.center.x + 1.6f, floor), tint, 3);
                CrateStack(dec, new Vector2(def.center.x + 3.0f, floor), tint, 2);
                break;
            case "Генераторная":
                CrateStack(dec, new Vector2(def.center.x - 6.0f, floor), tint, 2);
                Locker(dec, new Vector2(def.center.x - 4.9f, floor), tint);
                break;
            case "Инженерный":
                CrateStack(dec, new Vector2(def.center.x + 4.2f, floor), tint, 2);
                Locker(dec, new Vector2(def.center.x + 5.0f, floor), tint);
                break;
            case "Кафетерий":
                for (int i = 0; i < 2; i++) Locker(dec, new Vector2(def.center.x - 5.2f + i * 1.1f, floor), tint);
                break;
            case "Медотсек":
                Locker(dec, new Vector2(def.center.x + 4.6f, floor), tint);
                break;
        }
    }

    static void Locker(Transform parent, Vector2 floorPos, Color tint)
    {
        Color c = Color.Lerp(Color.white, tint, 0.4f); c.a = 1f;
        DecorPanel(parent, "Шкафчик", floorPos + new Vector2(0f, 1.4f), LockerSize, c, 0, StationArt.Locker(), false, "decor_locker");
    }

    static readonly Vector2 LockerSize = new Vector2(0.74f * 2.8f / 1.96f, 2.8f);

    [MenuItem("Event Horizon/Resize Lockers To Player Height")]
    public static void ResizeLockers()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play before resizing lockers"); return; }
        int count = 0;
        foreach (var room in Object.FindObjectsByType<Room>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var lockers = new List<SkinSprite>();
            foreach (var skin in room.GetComponentsInChildren<SkinSprite>(true))
                if (skin.key == "Skins/decor_locker") lockers.Add(skin);
            lockers.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            float previousX = float.NegativeInfinity;
            foreach (var skin in lockers)
            {
                var sr = skin.GetComponent<SpriteRenderer>();
                if (!sr || !sr.sprite) continue;
                Undo.RecordObjects(new Object[] { skin, skin.transform }, "Resize locker");
                skin.fitSize = LockerSize;
                var p = skin.transform.position;
                p.x = Mathf.Max(p.x, previousX + 1.1f);
                p.y = room.floorY + LockerSize.y * 0.5f;
                previousX = p.x;
                skin.transform.position = p;
                var bounds = sr.sprite.bounds.size;
                skin.transform.localScale = new Vector3(LockerSize.x / bounds.x, LockerSize.y / bounds.y, 1f);
                count++;
            }
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"Lockers resized: {count}, height={LockerSize.y}");
    }

    static void CrateStack(Transform parent, Vector2 floorPos, Color tint, int count)
    {
        Color c = Color.Lerp(Color.white, tint, 0.25f); c.a = 1f;
        for (int i = 0; i < count; i++)
        {
            float dx = (i % 2 == 0 ? 0f : 0.08f) - (i == 2 ? 0.05f : 0f);
            DecorPanel(parent, "Ящик_" + i, floorPos + new Vector2(dx, 0.34f + i * 0.68f), new Vector2(0.9f, 0.68f), c, 0, StationArt.Crate(), false, "decor_crate");
        }
    }

    // ---------- проёмы под лестницы ----------

    // Рост персонажа с головой-лимбом: сколько над ногами должно быть свободно.
    const float BodyClear = 2.9f;
    const float HoleMargin = 0.3f;

    // Длина марша по X (та же формула, что в BuildStairs).
    static float StairRun(StationLayout.StairDef d)
    {
        float rise = d.toY - d.fromY;
        float scale = rise * 100f / (SurfaceY0 - SurfaceY1);
        return (SpriteW - 1f) * 0.01f * scale;
    }

    // Проёмы (отрезки по X) в плите на уровне floorLevel: isFloor — это ПОЛ
    // комнаты (в него упирается верх марша), иначе ПОТОЛОК (его марш прошивает
    // снизу). Размеры считаем по росту персонажа и наклону марша: проём
    // начинается там, где голова доходит до плиты, и кончается там, где ноги
    // выше неё.
    static List<Vector2> Holes(float floorLevel, bool isFloor, float x0, float x1)
    {
        var result = new List<Vector2>();
        float t = StationLayout.WallThickness;

        foreach (var s in StationLayout.Stairs())
        {
            float rise = s.toY - s.fromY;
            float run = StairRun(s);
            float slope = rise / run;
            float a = s.ascend;
            float xHigh = s.xLow + run * a;

            float from, to;
            if (isFloor)
            {
                if (!Mathf.Approximately(s.toY, floorLevel)) continue;
                // Плита: от toY-t до toY. Голова упирается в её низ, пока ноги
                // не ниже (toY - t - BodyClear).
                from = s.xLow + a * ((rise - t - BodyClear) / slope - HoleMargin);
                to = xHigh + a * 0.8f;            // дальше — площадка-продолжение марша
            }
            else
            {
                if (!Mathf.Approximately(s.fromY, floorLevel)) continue;
                float ceilBottom = StationLayout.RoomHeight;       // над полом нижнего яруса
                from = s.xLow + a * ((ceilBottom - BodyClear) / slope - HoleMargin);
                to = s.xLow + a * ((ceilBottom + t) / slope + HoleMargin);
            }

            float lo = Mathf.Min(from, to), hi = Mathf.Max(from, to);
            lo = Mathf.Max(lo, x0); hi = Mathf.Min(hi, x1);
            if (hi - lo > 0.05f) result.Add(new Vector2(lo, hi));
        }
        return result;
    }

    // Потолок — только там, где над комнатой нет другого яруса: между ярусами одна
    // общая плита (она же пол верхнего). Полы всегда строятся, потолок вычитает
    // участки, закрытые чужим полом на той же высоте.
    static void BuildCeiling(Transform parent, StationLayout.RoomDef def, float topY, float x0, float x1, float t, Color color)
    {
        var covered = new List<Vector2>();
        foreach (var o in StationLayout.Rooms())
        {
            if (Mathf.Abs(o.center.y - (topY + t)) > 0.01f) continue;      // верх пола o лежит на нашем потолке
            float half = o.size.x * 0.5f + t;
            covered.Add(new Vector2(o.center.x - half, o.center.x + half));
        }
        covered.Sort((p, q) => p.x.CompareTo(q.x));

        float y = topY + t * 0.5f;
        float cursor = x0;
        int n = 0;
        foreach (var c in covered)
        {
            float lo = Mathf.Max(c.x, x0), hi = Mathf.Min(c.y, x1);
            if (hi <= lo) continue;
            if (lo - cursor > 0.01f) Piece(parent, "Потолок_" + (++n), cursor, lo, y, t, color);
            cursor = Mathf.Max(cursor, hi);
        }
        if (x1 - cursor > 0.01f) Piece(parent, "Потолок_" + (++n), cursor, x1, y, t, color);
    }

    // Плита (пол/потолок) с проёмами. Сплошные куски — обычные твёрдые панели;
    // в самом проёме — невидимый люк (коллайдер StairHatch): он держит игрока,
    // пока он не встал на марш, и пропускает, когда встал.
    static void BuildPlate(Transform parent, string name, float cx, float y, float width, float t,
                           Color color, List<Vector2> holes)
    {
        float x0 = cx - width * 0.5f, x1 = cx + width * 0.5f;

        holes.Sort((p, q) => p.x.CompareTo(q.x));
        // Слить пересекающиеся проёмы.
        var merged = new List<Vector2>();
        foreach (var h in holes)
        {
            if (merged.Count > 0 && h.x <= merged[merged.Count - 1].y)
                merged[merged.Count - 1] = new Vector2(merged[merged.Count - 1].x, Mathf.Max(merged[merged.Count - 1].y, h.y));
            else merged.Add(h);
        }

        if (merged.Count == 0)
        {
            TileSize(EHEditorVisuals.Solid(parent, name, new Vector2(cx, y), new Vector2(width, t), color, 0, PlateSkin(name), true, StationArt.FloorPlate()).transform, t);
            return;
        }

        float cursor = x0;
        int n = 0;
        foreach (var h in merged)
        {
            if (h.x - cursor > 0.01f) Piece(parent, name + "_" + (++n), cursor, h.x, y, t, color);
            Hatch(parent, name + "_люк_" + n, h.x, h.y, y, t);
            cursor = h.y;
        }
        if (x1 - cursor > 0.01f) Piece(parent, name + "_" + (++n), cursor, x1, y, t, color);
    }

    static void Piece(Transform parent, string name, float xa, float xb, float y, float t, Color color)
        => TileSize(EHEditorVisuals.Solid(parent, name, new Vector2((xa + xb) * 0.5f, y), new Vector2(xb - xa, t), color, 0, PlateSkin(name), true, StationArt.FloorPlate()).transform, t);

    static string PlateSkin(string name) => name.StartsWith("Пол") ? "room_floor" : "room_ceiling";

    // Сетчатый пол в проёме: односторонняя платформа (снизу проходится, сверху держит,
    // S — провалиться). Картинка — Skins/room_grating (тайл), пока нет — рисуется сетка-заглушка.
    static void Hatch(Transform parent, string name, float xa, float xb, float y, float t)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((xa + xb) * 0.5f, y, 0f);

        var col = go.AddComponent<BoxCollider2D>();
        col.size = new Vector2(xb - xa, t);
        col.usedByEffector = true;
        var eff = go.AddComponent<PlatformEffector2D>();
        eff.useOneWay = true;
        eff.surfaceArc = 170f;
        eff.useSideFriction = false;
        eff.useSideBounce = false;
        go.AddComponent<StairHatch>();

        var vis = new GameObject("Vis");
        vis.transform.SetParent(go.transform, false);
        var sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = GeneratedArt.Grating();
        sr.sharedMaterial = EHEditorVisuals.Mat();
        sr.drawMode = SpriteDrawMode.Tiled;
        sr.size = new Vector2(xb - xa, t);
        sr.sortingOrder = 2;
        var sk = vis.AddComponent<SkinSprite>();
        sk.key = "Skins/room_grating";
        sk.tile = true;
        sk.fitSize = new Vector2(xb - xa, t);
        sk.tileHeight = t;
    }

    // ---------- двери, терминалы, генератор (заглушки под настоящий арт) ----------
    // Тексты терминалов лежат в Assets/Resources/Dialogue/world.txt (по ключу).

    static void BuildProps(Transform parent)
    {
        float deck = StationLayout.DeckFloorY;
        float upper = deck + StationLayout.DeckGapY;
        float lower = deck - StationLayout.DeckGapY;

        // Терминал мостика — в Служебном, возле окна.
        BuildTerminal(parent, "Терминал_Мостик", new Vector2(StationLayout.XSluzh + 3f, deck), "Мостик", "терминал_мостик");

        // Записка в Инженерном — рядом с картой.
        BuildTerminal(parent, "Записка_Инженерный", new Vector2(StationLayout.XSluzh - 6.8f, upper), "Записка", "записка_инженерный");

        // Генераторная: заглушка-генератор (питание станции) и щит с пояснением.
        BuildGenerator(parent, "Генератор", new Vector2(StationLayout.XShluz + 4.4f, lower));
        BuildTerminal(parent, "Терминал_Щит", new Vector2(StationLayout.XShluz + 6.1f, lower), "Щит питания", "щит_питания");

        // Дверь на границе Служебного и узла 2: за ней жилой сектор и всё, что дальше
        // по палубе. НЕ в центре узла: лестница Кафетерия выходит на палубу правее, и
        // физичная голова при подъёме цеплялась бы за низ двери.
        BuildDoor(parent, "Дверь_Узел2",
                  new Vector2(StationLayout.XNode2 - StationLayout.NodeWidth * 0.5f, deck), StationLayout.KeycardName);
    }

    internal static GameObject BuildTerminal(Transform parent, string name, Vector2 floorPos, string display, string textKey)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = floorPos;

        // Тумба + экран. Без коллайдера: мимо проходят, пользуются по [E].
        EHEditorVisuals.Panel(go.transform, "Корпус", floorPos + new Vector2(0f, 0.55f), new Vector2(0.9f, 1.1f),
            Color.white, 1, "prop_terminal_body", false, StationArt.TerminalBody());
        var screen = EHEditorVisuals.Panel(go.transform, "Экран", floorPos + new Vector2(-0.04f, 0.83f), new Vector2(0.62f, 0.4f),
            Color.white, 2, "prop_terminal_screen", false, StationArt.TerminalScreen());
        screen.sharedMaterial = EHEditorVisuals.UnlitMat();     // экран светится сам
        // Дочерний к экрану (масштаб экрана 0.5): размер задаём в его координатах.
        var scan = EHEditorVisuals.Emissive(screen.transform, "Развёртка", screen.transform.position, new Vector2(1.24f, 0.1f),
            new Color(0.6f, 1f, 0.85f, 0.1f), 3, StationArt.ScanLine());
        var sfx = screen.gameObject.AddComponent<ScreenFX>();
        sfx.screen = screen;
        sfx.scan = scan;

        LightingBuilder.Glow(go.transform, floorPos + new Vector2(0f, 1.0f), new Color(0.35f, 0.95f, 0.75f), 2.6f, 0.9f);

        var t = go.AddComponent<Terminal>();
        t.displayName = display;
        t.verb = "читать";
        t.title = display;
        t.textKey = textKey;
        t.zoneCenter = new Vector2(0f, 0.8f);
        t.zoneSize = new Vector2(1.2f, 1.8f);
        return go;
    }

    static void BuildGenerator(Transform parent, string name, Vector2 floorPos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = floorPos;

        EHEditorVisuals.Panel(go.transform, "Корпус", floorPos + new Vector2(0f, 0.8f), new Vector2(1.6f, 1.6f),
            Color.white, 1, "prop_generator_body", false, StationArt.GeneratorBody());
        EHEditorVisuals.Panel(go.transform, "Решётка", floorPos + new Vector2(-0.25f, 0.65f), new Vector2(0.8f, 0.9f),
            new Color(0.8f, 0.8f, 0.8f), 2, "prop_generator_grille", false, StationArt.Vent());
        var lamp = EHEditorVisuals.Panel(go.transform, "Индикатор", floorPos + new Vector2(0.5f, 1.25f), new Vector2(0.22f, 0.22f),
            new Color(0.3f, 1f, 0.5f), 3);

        var g = go.AddComponent<Generator>();
        g.displayName = "Генератор";
        g.indicator = lamp;
        g.zoneCenter = new Vector2(0f, 0.9f);
        g.zoneSize = new Vector2(2.2f, 1.9f);
    }

    internal static Door BuildDoor(Transform parent, string name, Vector2 floorPos, string key, string doorId = "", string lockFlag = "")
    {
        float h = StationLayout.RoomHeight, w = 0.3f;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = floorPos + new Vector2(0f, h * 0.5f);

        var box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(w, h);

        var vis = EHEditorVisuals.Panel(go.transform, "Панель", go.transform.position, new Vector2(w, h),
            Color.white, 2, "prop_door", false, StationArt.Door());

        // Проём-маска: створка уезжает вверх и прячется за ней, а не плющится.
        var maskGo = new GameObject("Маска_проёма");
        maskGo.transform.SetParent(go.transform, false);
        maskGo.transform.position = go.transform.position;
        maskGo.transform.localScale = new Vector3(w + 0.1f, h, 1f);
        maskGo.AddComponent<SpriteMask>().sprite = EHEditorVisuals.Square();
        vis.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;

        // Косяки, полосы опасности над проёмом и на пороге, лампа-индикатор.
        Color post = new Color(0.75f, 0.77f, 0.8f);
        foreach (int side in new[] { -1, 1 })
            EHEditorVisuals.Panel(parent, name + "_косяк" + (side < 0 ? "Л" : "П"),
                floorPos + new Vector2(side * (w * 0.5f + 0.07f), h * 0.5f), new Vector2(0.14f, h), post, 3, null, true, StationArt.DoorPost());
        EHEditorVisuals.Panel(parent, name + "_полосы_верх", floorPos + new Vector2(0f, h - 0.07f), new Vector2(w + 0.6f, 0.14f),
            Color.white, 3, null, true, StationArt.Hazard());
        EHEditorVisuals.Panel(parent, name + "_полосы_порог", floorPos + new Vector2(0f, 0.035f), new Vector2(w + 0.9f, 0.07f),
            Color.white, 3, null, true, StationArt.Hazard());
        var lampPos = floorPos + new Vector2(-(w * 0.5f + 0.07f), h * 0.66f);
        var bulb = EHEditorVisuals.Emissive(parent, name + "_индикатор", lampPos, new Vector2(0.13f, 0.13f), new Color(1f, 0.72f, 0.15f), 4, StationArt.Bulb());
        var lgo = new GameObject(name + "_свет_индикатора");
        lgo.transform.SetParent(parent, false);
        lgo.transform.position = lampPos;
        var il = lgo.AddComponent<UnityEngine.Rendering.Universal.Light2D>();
        il.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Point;
        il.pointLightOuterRadius = 1.4f;
        il.pointLightInnerRadius = 0.05f;
        il.falloffIntensity = 0.7f;
        il.intensity = 0.55f;

        var d = go.AddComponent<Door>();
        d.displayName = "Дверь";
        d.verb = "открыть";
        d.requiredItem = key;
        d.doorId = doorId;
        d.lockFlag = lockFlag;
        d.blocker = box;
        d.panel = vis;
        d.slideUp = true;
        d.indicator = bulb;
        d.indicatorLight = il;
        d.zoneCenter = Vector2.zero;
        d.zoneSize = new Vector2(w + 0.4f, h);
        return d;
    }

    // --- геометрия текстуры марша (Assets/Art/Stairs_Light.png) ---
    // Замерено по пикселям: рабочая поверхность (верх плиты, без перил) идёт
    // от (0, 296.7) до (258, 16.0) при размере 259×338 — наклон ~47°.
    // Из этих чисел считается масштаб, длина марша и смещение поверхности,
    // поэтому подгонять размеры руками не нужно: меняется картинка — меняются
    // только эти четыре числа.
    const string StairsSprite = "Assets/Art/Stairs_Light.png";
    const float SpriteW = 259f, SpriteH = 338f;
    const float SurfaceY0 = 296.7f;   // низ рабочей поверхности, пиксели сверху
    const float SurfaceY1 = 16.0f;    // верх

    // Пивот спрайта — В ЛЕВОМ НИЖНЕМ УГЛУ: тогда позиция объекта = начало
    // марша, и не надо гадать со смещениями. PPU 100, чтобы масштаб считался
    // прямо из пикселей замера.
    static void ImportStairsSprite()
    {
        var imp = AssetImporter.GetAtPath(StairsSprite) as TextureImporter;
        if (imp == null) { Debug.LogError("Не найден спрайт лестницы: " + StairsSprite); return; }

        bool needs = imp.textureType != TextureImporterType.Sprite
                     || imp.spritePixelsPerUnit != 100f
                     || imp.spriteImportMode != SpriteImportMode.Single
                     || imp.spritePivot != Vector2.zero;
        if (!needs) return;

        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 100f;

        var settings = new TextureImporterSettings();
        imp.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.BottomLeft;
        settings.spritePivot = Vector2.zero;
        imp.SetTextureSettings(settings);
        imp.SaveAndReimport();
    }

    // Лестничный марш: спрайт + твёрдая наклонная плита + зона «рядом».
    // Дыр в перекрытиях нет: плиты пола/потолка целые, а пока марш твёрдый
    // для игрока, Stairs.SetSolid делает проходимыми только их.
    static void BuildStairs(Transform parent, StationLayout.StairDef def)
    {
        float rise = def.toY - def.fromY;

        // Масштаб РАВНОМЕРНЫЙ — текстуру не растягиваем, иначе металл поплывёт.
        float scale = rise * 100f / (SurfaceY0 - SurfaceY1);
        float run = (SpriteW - 1f) * 0.01f * scale;
        float surfaceLift = (SpriteH - SurfaceY0) * 0.01f * scale;  // от низа спрайта до начала поверхности

        float xLow = def.xLow;
        float xHigh = xLow + run * def.ascend;

        var go = new GameObject(def.name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(xLow, def.fromY, 0f);

        // --- визуал ---
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(StairsSprite);
        var vis = new GameObject("Марш");
        vis.transform.SetParent(go.transform, false);
        vis.transform.localPosition = new Vector3(0f, -surfaceLift, 0f);
        vis.transform.localScale = new Vector3(scale * def.ascend, scale, 1f);
        var sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sharedMaterial = EHEditorVisuals.Mat();
        sr.sortingOrder = -1;   // за персонажем: он идёт по ближней стороне марша

        // --- твёрдая плита марша ---
        // Настоящий коллайдер вдоль рабочей поверхности + плоские площадки-
        // продолжения у обоих торцов (ledge): на них ступаешь с пола и сходишь
        // наверху, пока плиты пола ещё проходимы. Для игрока плита по умолчанию
        // прозрачна и становится твёрдой по W (см. Stairs.SetSolid), для вещей
        // она твёрдая всегда — предмет на ней лежит.
        var stairs = go.AddComponent<Stairs>();
        stairs.bottom = new Vector2(xLow, def.fromY);
        stairs.top = new Vector2(xHigh, def.toY);

        const float thickness = 0.35f;
        float a = def.ascend, L = stairs.ledge;
        var ramp = go.AddComponent<PolygonCollider2D>();
        ramp.points = new[]
        {
            new Vector2(-L * a, 0f),
            new Vector2(0f, 0f),
            new Vector2(run * a, rise),
            new Vector2((run + L) * a, rise),
            new Vector2((run + L) * a, rise - thickness),
            new Vector2(run * a, rise - thickness),
            new Vector2(0f, -thickness),
            new Vector2(-L * a, -thickness),
        };
        stairs.ramp = ramp;

        // --- зона «рядом с маршем» (для StairsTrigger на капсуле игрока) ---
        var zone = go.AddComponent<BoxCollider2D>();
        zone.isTrigger = true;
        zone.offset = new Vector2(run * def.ascend * 0.5f, rise * 0.5f);
        zone.size = new Vector2(run + 1.4f, rise + 1.4f);
    }
}
#endif
