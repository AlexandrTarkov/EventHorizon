#if UNITY_EDITOR
using UnityEngine;

// ОПИСАНИЕ СТАНЦИИ — единственное место, где живут размеры и расположение.
// Это набросок: все цифры временные, менять их можно здесь, ничего не трогая
// в коде сборки. Когда придут настоящие размеры и текстуры — правится этот файл.
//
// Схема (поперечный разрез, вид сбоку):
//
//        [Инженерный]                        [Медотсек]
//             |                                  |
//   [Шлюз]-[у]-[Служебный]-[у]-[Жилой]-[у]-[Лаборатория]     ← главная палуба
//                    |                 |
//               [Кафетерий]         [Купол]
//
// «у» — узлы-стыки: короткие переходы между отсеками главной палубы.
// Модули сверху и снизу висят на этих узлах.
public static class StationLayout
{
    // --- общие размеры блокаута ---
    public const float DeckFloorY = 0f;       // пол главной палубы
    public const float RoomHeight = 4.2f;     // высота комнаты внутри
    public const float NodeWidth = 1.8f;      // ширина узла-стыка
    public const float WallThickness = 0.35f;
    // Между ярусами ОДНА плита: пол верхнего яруса = потолок нижнего, поэтому шаг
    // по высоте = высота комнаты + толщина плиты.
    public const float DeckGapY = RoomHeight + WallThickness;

    // Предмет-ключ от двери в узле 2 (имя должно совпадать у Item2D и Door).
    public const string KeycardName = "Ключ-карта";
    public const string MedkitName = "Аптечка";

    public enum Kind { Work, Common, Endings }

    // Цвета взяты из легенды схемы.
    public static Color ColorOf(Kind k) => k switch
    {
        Kind.Work => new Color(0.02f, 0.55f, 0.42f),
        Kind.Endings => new Color(0.65f, 0.24f, 0.12f),
        _ => new Color(0.42f, 0.44f, 0.46f),
    };

    public struct RoomDef
    {
        public string name;
        public string subtitle;    // что здесь по геймдизайну
        public Kind kind;
        public Vector2 center;     // центр ПОЛА комнаты в мире
        public Vector2 size;       // внутренние ширина × высота

        public RoomDef(string name, string subtitle, Kind kind, Vector2 center, Vector2 size)
        {
            this.name = name; this.subtitle = subtitle;
            this.kind = kind; this.center = center; this.size = size;
        }
    }

    // Ширины отсеков главной палубы. Меняя их, двигаешь всю станцию —
    // позиции считаются, а не забиты руками.
    const float WShluz = 10f, WSluzh = 14f, WZhiloy = 16f, WLab = 13f, WSklad = 9f, WShuttle = 10f;

    // X-координаты центров: отсеки идут слева направо, между ними узлы.
    public static readonly float XShluz = 0f;
    // Шаттл стоит вплотную к шлюзу слева; между ними — дверь стыковки (в стене шлюза).
    public static readonly float XShuttle = XShluz - WShluz * 0.5f - WallThickness - WShuttle * 0.5f + WallThickness;
    public static readonly float XNode1 = XShluz + WShluz * 0.5f + NodeWidth * 0.5f;
    public static readonly float XSluzh = XNode1 + NodeWidth * 0.5f + WSluzh * 0.5f;
    public static readonly float XNode2 = XSluzh + WSluzh * 0.5f + NodeWidth * 0.5f;
    public static readonly float XZhiloy = XNode2 + NodeWidth * 0.5f + WZhiloy * 0.5f;
    public static readonly float XNode3 = XZhiloy + WZhiloy * 0.5f + NodeWidth * 0.5f;
    public static readonly float XLab = XNode3 + NodeWidth * 0.5f + WLab * 0.5f;
    public static readonly float XNode4 = XLab + WLab * 0.5f + NodeWidth * 0.5f;
    public static readonly float XSklad = XNode4 + NodeWidth * 0.5f + WSklad * 0.5f;   // правый торец палубы

    public static RoomDef[] Rooms()
    {
        float deck = DeckFloorY;
        float upper = deck + DeckGapY;
        float lower = deck - DeckGapY;

        return new[]
        {
            // --- шаттл (стартовая сцена Дня 1) ---
            new RoomDef("Шаттл", "кабина, стыковка", Kind.Common,
                        new Vector2(XShuttle, deck), new Vector2(WShuttle, RoomHeight)),

            // --- главная палуба ---
            new RoomDef("Шлюз", "одна капсула", Kind.Endings,
                        new Vector2(XShluz, deck), new Vector2(WShluz, RoomHeight)),
            new RoomDef("Служебный", "мостик, терминал", Kind.Work,
                        new Vector2(XSluzh, deck), new Vector2(WSluzh, RoomHeight)),
            new RoomDef("Жилой", "каюты экипажа", Kind.Common,
                        new Vector2(XZhiloy, deck), new Vector2(WZhiloy, RoomHeight)),
            new RoomDef("Лаборатория", "дыра, приборы", Kind.Work,
                        new Vector2(XLab, deck), new Vector2(WLab, RoomHeight)),

            // --- узлы-стыки между отсеками палубы ---
            new RoomDef("Узел 1", "", Kind.Common,
                        new Vector2(XNode1, deck), new Vector2(NodeWidth, RoomHeight)),
            new RoomDef("Узел 2", "", Kind.Common,
                        new Vector2(XNode2, deck), new Vector2(NodeWidth, RoomHeight)),
            new RoomDef("Узел 3", "", Kind.Common,
                        new Vector2(XNode3, deck), new Vector2(NodeWidth, RoomHeight)),
            new RoomDef("Узел 4", "", Kind.Common,
                        new Vector2(XNode4, deck), new Vector2(NodeWidth, RoomHeight)),

            // --- правый торец палубы ---
            new RoomDef("Склад", "ящики, припасы", Kind.Common,
                        new Vector2(XSklad, deck), new Vector2(WSklad, RoomHeight)),

            // --- верхний ярус ---
            new RoomDef("Инженерный", "энергия, выход", Kind.Work,
                        new Vector2(XSluzh - 3f, upper), new Vector2(11f, RoomHeight)),
            new RoomDef("Медотсек", "травмы, врач", Kind.Work,
                        new Vector2(XLab - 2.5f, upper), new Vector2(11f, RoomHeight)),
            new RoomDef("Обзорная", "иллюминатор на дыру", Kind.Common,
                        new Vector2(XZhiloy + 0.9f, upper), new Vector2(11f, RoomHeight)),

            // --- нижний ярус ---
            new RoomDef("Кафетерий", "вечерние сцены", Kind.Common,
                        new Vector2(XNode2, lower), new Vector2(12f, RoomHeight)),
            new RoomDef("Купол", "окно на дыру", Kind.Common,
                        new Vector2(XNode3 + 1f, lower), new Vector2(10f, RoomHeight)),
            new RoomDef("Генераторная", "питание станции", Kind.Work,
                        new Vector2(XShluz + 0.5f, lower), new Vector2(13f, RoomHeight)),
        };
    }

    // Лестничные марши между ярусами. Прыжка в игре нет — это единственный
    // способ сменить палубу.
    //
    // xLow — где марш начинается ВНИЗУ; ascend = +1 (поднимается вправо) или -1.
    // Длина марша считается из наклона текстуры (~47°), задавать её не надо.
    public struct StairDef
    {
        public string name;
        public float xLow;
        public float fromY, toY;
        public int ascend;

        public StairDef(string name, float xLow, float fromY, float toY, int ascend)
        {
            this.name = name; this.xLow = xLow;
            this.fromY = fromY; this.toY = toY; this.ascend = ascend;
        }
    }

    public static StairDef[] Stairs()
    {
        float deck = DeckFloorY;
        float upper = deck + DeckGapY;
        float lower = deck - DeckGapY;

        return new[]
        {
            new StairDef("Лестница_Инженерный", XSluzh - 5.6f, deck, upper, +1),
            new StairDef("Лестница_Медотсек", XLab - 4.4f, deck, upper, +1),
            new StairDef("Лестница_Кафетерий", XNode2 - 1.2f, lower, deck, +1),
            new StairDef("Лестница_Купол", XNode3 - 2.7f, lower, deck, +1),
            new StairDef("Лестница_Обзорная", XZhiloy - 1.1f, deck, upper, +1),
            new StairDef("Лестница_Генераторная", XShluz - 3.5f, lower, deck, +1),
        };
    }
}
#endif
