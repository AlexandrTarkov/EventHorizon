#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEditor;

// Сюжетный слой мира Дня 1: шаттл, окно с чёрной дырой, метки, персонажи,
// ремонтный щиток, зона финала, директор дня. Вызывается из StationBuilder
// (всё живёт под Station/Сюжет и пересобирается вместе со станцией).
//
// Где что стоит — константы наверху: правишь цифру, пересобираешь мир.
public static class StoryBuilder
{
    static readonly List<KeyValuePair<string, Vector2>> markers = new List<KeyValuePair<string, Vector2>>();

    static float Deck => StationLayout.DeckFloorY;
    static float Upper => StationLayout.DeckFloorY + StationLayout.DeckGapY;
    static float Lower => StationLayout.DeckFloorY - StationLayout.DeckGapY;

    // Окно с чёрной дырой в Служебном: центр и размер.
    static readonly Vector2 WindowCenter = new Vector2(17.6f, 2.35f);
    static readonly Vector2 WindowSize = new Vector2(5.2f, 3.0f);

    public static void Build(Transform parent)
    {
        markers.Clear();
        var root = new GameObject("Сюжет").transform;
        root.SetParent(parent, false);

        BuildShuttle(root);
        BuildBlackHoleWindow(root);
        BuildMarkers(root);
        BuildActors(root);
        BuildRepairPanel(root);
        BuildSigns(root);
        BuildFinaleArea(root);
        BuildDirector(root);
        WriteMarkerDoc();
    }

    // ---------- шаттл ----------
    static void BuildShuttle(Transform root)
    {
        float xs = StationLayout.XShuttle;

        Window(root, "Иллюминатор_шаттла", new Vector2(xs - 3.0f, 2.2f), new Vector2(3.4f, 1.9f),
               GeneratedArt.ShuttleWindow(), "window_shuttle");

        Seat(root, "Кресло_инженера", new Vector2(xs + 0f, Deck));
        Seat(root, "Кресло_медика", new Vector2(xs - 2.3f, Deck));
        Seat(root, "Кресло_пилота", new Vector2(xs + 3.2f, Deck));

        // Открытый блок предохранителей — над ним возится Инженер (декор).
        var fuse = EHEditorVisuals.Panel(root, "Блок_предохранителей", new Vector2(xs + 1.6f, Deck + 1.25f),
            new Vector2(0.9f, 1.1f), Color.white, 1, "prop_shuttle_fusebox", false, StationArt.WallBox());
        LightingBuilder.Glow(root, new Vector2(xs + 1.6f, Deck + 1.5f), new Color(1f, 0.65f, 0.25f), 1.8f, 0.5f, false);

        // Бортжурнал — можно прочитать, если подойти.
        StationBuilder.BuildTerminal(root, "Бортжурнал", new Vector2(xs + 4.1f, Deck), "Бортжурнал", "шаттл_панель");

        // Дверь стыковки — в стене между шаттлом и шлюзом, закрыта до события «стыковка».
        var door = StationBuilder.BuildDoor(root, "Дверь_стыковки", new Vector2(xs + 5f, Deck), "", "шлюз_шаттл", "шлюз_стыкован");
        door.displayName = "Шлюз стыковки";
        door.lockedMessage = "Шлюз ещё не состыкован";
    }

    static void Seat(Transform root, string name, Vector2 floorPos)
    {
        var go = new GameObject(name).transform;
        go.SetParent(root, false);
        // Есть картинка кресла целиком (спинка + сиденье + опора) — одна панель:
        // подушка на высоте ~0.6 м, таз сидящего чуть впереди спинки.
        if (Resources.Load<Texture2D>("Skins/prop_seat"))
        {
            EHEditorVisuals.Panel(go, "Кресло", floorPos + new Vector2(0.07f, 0.625f), new Vector2(1.34f, 1.25f), Color.white, 1, "prop_seat");
            return;
        }
        EHEditorVisuals.Panel(go, "Сиденье", floorPos + new Vector2(0f, 0.28f), new Vector2(0.85f, 0.5f), new Color(0.24f, 0.27f, 0.32f), 1);
        EHEditorVisuals.Panel(go, "Спинка", floorPos + new Vector2(-0.36f, 0.8f), new Vector2(0.2f, 1.0f), new Color(0.2f, 0.23f, 0.28f), 1);
    }

    // Окно (звёзды и т.п.): без освещения, светится само; рамка по периметру.
    static void Window(Transform root, string name, Vector2 center, Vector2 size, Sprite sprite, string skinKey)
    {
        var sr = EHEditorVisuals.Panel(root, name, center, Vector2.one, Color.white, -1);
        sr.sprite = sprite;
        sr.sharedMaterial = EHEditorVisuals.UnlitMat();
        var b = sprite.bounds.size;
        sr.transform.localScale = new Vector3(size.x / b.x, size.y / b.y, 1f);
        var sk = sr.gameObject.AddComponent<SkinSprite>();
        sk.key = "Skins/" + skinKey;
        sk.fitSize = size;

        Color frame = new Color(0.1f, 0.11f, 0.14f);
        float f = 0.16f;
        EHEditorVisuals.Panel(root, name + "_рамка_в", center + new Vector2(0f, size.y * 0.5f + f * 0.5f), new Vector2(size.x + f * 2f, f), frame, 0);
        EHEditorVisuals.Panel(root, name + "_рамка_н", center - new Vector2(0f, size.y * 0.5f + f * 0.5f), new Vector2(size.x + f * 2f, f), frame, 0);
        EHEditorVisuals.Panel(root, name + "_рамка_л", center - new Vector2(size.x * 0.5f + f * 0.5f, 0f), new Vector2(f, size.y), frame, 0);
        EHEditorVisuals.Panel(root, name + "_рамка_п", center + new Vector2(size.x * 0.5f + f * 0.5f, 0f), new Vector2(f, size.y), frame, 0);
    }

    // ---------- панорамное окно с чёрной дырой (Служебный) ----------
    static void BuildBlackHoleWindow(Transform root)
    {
        Window(root, "Окно_чёрная_дыра", WindowCenter, WindowSize, GeneratedArt.BlackHoleWindow(), "window_blackhole");
        // Тёплый отсвет от диска на комнату — не на питании: дыра светит сама.
        LightingBuilder.Glow(root, WindowCenter + new Vector2(0f, -0.3f), Color.white, 6.5f, 0.55f, false);
    }

    // ---------- метки ----------
    static void Mk(Transform root, string id, float x, float y)
    {
        var go = new GameObject("Метка_" + id);
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(x, y, 0f);
        go.AddComponent<StoryMarker>().id = id;
        markers.Add(new KeyValuePair<string, Vector2>(id, new Vector2(x, y)));
    }

    static void BuildMarkers(Transform root)
    {
        float xs = StationLayout.XShuttle;

        // шаттл
        Mk(root, "шаттл_игрок", xs + 2.3f, Deck);
        Mk(root, "шаттл_инженер", xs + 0.0f, Deck);
        Mk(root, "шаттл_медик", xs - 2.3f, Deck);
        Mk(root, "шаттл_капитан", xs - 3.5f, Deck);
        Mk(root, "шаттл_центр", xs - 0.5f, Deck);
        Mk(root, "шаттл_выход", xs + 4.2f, Deck);

        // шлюз станции (сразу за дверью стыковки)
        Mk(root, "шлюз_1", -2.4f, Deck);   // капитан — впереди
        Mk(root, "шлюз_2", -3.2f, Deck);
        Mk(root, "шлюз_3", -3.9f, Deck);
        Mk(root, "шлюз_4", -4.5f, Deck);

        // главный отсек — у панорамного окна
        Mk(root, "окно_игрок", 15.2f, Deck);
        Mk(root, "окно_медик", 16.2f, Deck);
        Mk(root, "окно_инженер", 17.7f, Deck);
        Mk(root, "окно_капитан", 18.7f, Deck);
        Mk(root, "окно_учёный", 19.8f, Deck);
        Mk(root, "окно_центр", WindowCenter.x, 1.2f);

        // где кто стоит в свободной части дня
        Mk(root, "хаб_капитан", 19.0f, Deck);
        Mk(root, "хаб_учёный", 17.9f, Deck);
        Mk(root, "хаб_инженер", 8.0f, Upper);
        Mk(root, "хаб_медик", 27.0f, Deck);
    }

    // ---------- персонажи ----------
    static ScriptTalk.Entry E(string cond, string node) => new ScriptTalk.Entry { cond = cond, node = node };

    static void BuildActors(Transform root)
    {
        float xs = StationLayout.XShuttle;
        var mat = EHEditorVisuals.Mat();

        var eng = MakeActor(root, "Инженер", new Vector2(xs, Deck), new Color(0.82f, 0.52f, 0.2f), mat);
        eng.entries.Add(E("щиток_починен", "eng.after"));
        eng.entries.Add(E("взял_задание_инженер", "eng.reminder"));
        eng.entries.Add(E("", "eng.task"));
        eng.markerWhile = "!взял_задание_инженер";

        var med = MakeActor(root, "Медик", new Vector2(xs - 2.3f, Deck), new Color(0.88f, 0.92f, 0.92f), mat);
        med.requireItem = StationLayout.MedkitName;
        med.giveNode = "med.give";
        med.giveFlag = "аптечка_передана";
        med.entries.Add(E("аптечка_передана", "med.after"));
        med.entries.Add(E("взял_задание_медик", "med.reminder"));
        med.entries.Add(E("", "med.task"));
        med.markerWhile = "!взял_задание_медик || item.Аптечка && !аптечка_передана";

        var cap = MakeActor(root, "Капитан", new Vector2(xs - 3.5f, Deck), new Color(0.22f, 0.3f, 0.5f), mat);
        cap.entries.Add(E("", "cap.talk"));

        var sci = MakeActor(root, "Учёный", new Vector2(17.9f, Deck), new Color(0.5f, 0.42f, 0.6f), mat);
        sci.entries.Add(E("питание_ок", "sci.after"));
        sci.entries.Add(E("питание_упало", "sci.reminder"));
        sci.entries.Add(E("", "sci.task"));
        sci.markerWhile = "!питание_упало";
    }

    static ScriptTalk MakeActor(Transform root, string name, Vector2 floorPos, Color suit, Material mat)
    {
        var go = new GameObject("NPC_" + name);
        go.transform.SetParent(root, false);
        go.transform.position = floorPos;

        var a = go.AddComponent<Actor>();
        a.actorName = name;
        a.suit = suit;
        a.material = mat;

        var t = go.AddComponent<ScriptTalk>();
        t.displayName = name;
        t.verb = "поговорить";
        t.zoneCenter = new Vector2(0f, 1.4f);
        t.zoneSize = new Vector2(1.8f, 2.8f);
        return t;
    }

    // ---------- ремонтный щиток в Инженерном ----------
    static void BuildRepairPanel(Transform root)
    {
        var pos = new Vector2(StationLayout.XSluzh - 7.7f, Upper);
        var go = new GameObject("Щиток_Инженерный");
        go.transform.SetParent(root, false);
        go.transform.position = pos;

        EHEditorVisuals.Panel(go.transform, "Корпус", pos + new Vector2(0f, 0.9f), new Vector2(0.9f, 1.2f), Color.white, 1, "prop_repair_panel", false, StationArt.WallBox());
        // Лампа-индикатор над щитком: красная — сломан, зелёная — починен.
        var lamp = EHEditorVisuals.Emissive(go.transform, "Лампа", pos + new Vector2(0f, 1.62f), new Vector2(0.14f, 0.14f), new Color(1f, 0.25f, 0.2f), 3, StationArt.Bulb());
        LightingBuilder.Glow(go.transform, pos + new Vector2(0f, 1.62f), new Color(1f, 0.3f, 0.2f), 1.8f, 0.45f, false);

        var r = go.AddComponent<Repairable>();
        r.displayName = "Щиток";
        r.verb = "чинить";
        r.requireTool = "Гаечный ключ";
        r.seconds = 4f;
        r.doneFlag = "щиток_починен";
        r.doneNode = "eng.fixed";
        r.indicator = lamp;
        r.zoneCenter = new Vector2(0f, 0.9f);
        r.zoneSize = new Vector2(1.5f, 1.8f);
    }

    // ---------- таблички ----------
    static void BuildSigns(Transform root)
    {
        StationBuilder.BuildTerminal(root, "Табличка_Жилой", new Vector2(StationLayout.XZhiloy - 6.5f, Deck), "Табличка", "жилой_табличка");
        StationBuilder.BuildTerminal(root, "Табличка_Склад", new Vector2(StationLayout.XSklad - 2.5f, Deck), "Табличка", "склад_табличка");
        StationBuilder.BuildTerminal(root, "Табличка_Обзорная", new Vector2(StationLayout.XZhiloy - 3.2f, Upper), "Табличка", "обзорная_табличка");
    }

    // ---------- финал: возвращение к окну ----------
    static void BuildFinaleArea(Transform root)
    {
        var go = new GameObject("Зона_финала");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(WindowCenter.x, 1.5f, 0f);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(4.6f, 3f);
        var a = go.AddComponent<ScriptArea>();
        a.node = "day1.finale";
        a.require = "финал_доступен";
    }

    // ---------- директор дня ----------
    static void BuildDirector(Transform root)
    {
        var go = new GameObject("DayDirector");
        go.transform.SetParent(root, false);
        var d = go.AddComponent<DayDirector>();
        d.startNode = "day1.start";
        d.debugNode = "day1.hub";           // F6: перескочить в свободную часть дня (для проверки)
        go.AddComponent<AudioSource>().playOnAwake = false;
        go.AddComponent<AmbientHum>();
    }

    // ---------- справочник меток ----------
    static void WriteMarkerDoc()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Карта меток (создаётся автоматически при сборке станции)");
        sb.AppendLine();
        sb.AppendLine("Метки используются в сценарии: `@walk Инженер шаттл_выход`, `@teleport Стажёр окно_игрок`, `@camera окно_центр`.");
        sb.AppendLine("Чтобы сдвинуть метку — поменяй цифры в `Assets/Editor/StoryBuilder.cs` (`BuildMarkers`) и пересобери мир (Event Horizon → Rebuild All).");
        sb.AppendLine();
        sb.AppendLine("| id | x | y |");
        sb.AppendLine("|---|---|---|");
        foreach (var m in markers) sb.AppendLine($"| `{m.Key}` | {m.Value.x:F1} | {m.Value.y:F1} |");

        string dir = Path.Combine(Application.dataPath, "..", "Docs");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "КАРТА_меток.md"), sb.ToString(), new UTF8Encoding(false));
    }
}
#endif
