using UnityEngine;

// Висит на объекте с SpriteRenderer: если есть Resources/Skins/<key>.png, подменяет
// спрайт и подгоняет его под размер исходного прямоугольника.
//   tile = true  — тайловая текстура (стены, пол): повторяется, а не растягивается.
//   flipWithFacing — для частей игрока: зеркалится вместе с разворотом (Ragdoll2D.Facing).
[DisallowMultipleComponent]
public class SkinSprite : MonoBehaviour
{
    public string key;
    public string fallbackKey;       // запасной файл, если для key картинки нет (например Characters/Default/Head)
    public bool tile;
    public bool flipWithFacing;
    public bool externalVariants;
    public Vector2 fitSize;          // если не ноль — размер, под который подгоняется картинка (иначе берётся из localScale)
    public Color tint = Color.white;
    // Для тайлов: размер ОДНОЙ плитки в мире. Картинка может быть любого разрешения —
    // плитка масштабируется под эту высоту (или ширину). 0 — как есть (100 px = 1 м).
    public float tileHeight;
    public float tileWidth;

    SpriteRenderer sr;
    Ragdoll2D facingSource;

    // Варианты картинки (если лежат рядом с основной, того же размера):
    //   Head_blink — моргание, Head_talk — рот открыт (пока печатается реплика героя),
    //   Hand_open  — раскрытая кисть (тянется к кнопке/двери, если в руке пусто).
    public string speakerName = "Стажёр";
    Sprite mainSprite, blinkSprite, talkSprite, openSprite;
    float nextBlink, blinkUntil;
    HandInventory hands;

    // Сторона конечности: +1 правая (_R), -1 левая (_L), 0 — корпус/голова.
    // Ближней к камере считается та, что со стороны взгляда: смотрим вправо —
    // спереди правые, влево — левые. Порядок отрисовки и затемнение дальней
    // стороны переключаются при развороте, иначе после поворота «дальняя» рука
    // рисуется поверх тела.
    int side;
    int nearOrder = 5, farOrder = 1;
    Color nearTint = Color.white, farTint = new Color(0.78f, 0.78f, 0.82f);
    bool textured;

    // Перекрытие в суставах: картинка чуть длиннее кости, чтобы при сгибе не было щелей.
    // Внутри одной стороны верхний сегмент рисуется поверх нижнего (рукав на предплечье,
    // штанина на ботинке), таз — поверх низа торса.
    static int Layer(string part) => part switch
    {
        "Thigh" => 3, "Leg" => 2, "Foot" => 1, "Arm" => 3, "Forearm" => 2, "Hand" => 1,
        "Waist" => 2, "Torso" => 1, "Head" => 3, _ => 0
    };

    void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        if (!sr) return;

        if (flipWithFacing)
        {
            facingSource = GetComponentInParent<Ragdoll2D>();
            string limb = transform.parent ? transform.parent.name : "";
            side = limb.EndsWith("_R") ? 1 : limb.EndsWith("_L") ? -1 : 0;
            if (side != 0 && facingSource)
            {
                // Как собрано: правая сторона ближняя (смотрим вправо).
                if (side > 0) { nearOrder = sr.sortingOrder; nearTint = tint; }
                else          { farOrder = sr.sortingOrder; farTint = tint; }
                // Рука целиком поверх ближней ноги; дальняя рука за дальней ногой.
                // При равном sortingOrder глубина сегментов прятала кисть за бедром.
                if (limb.StartsWith("Arm_") || limb.StartsWith("Forearm_") || limb.StartsWith("Hand_"))
                {
                    nearOrder = 6;
                    farOrder = 0;
                }
            }
        }
        if (string.IsNullOrEmpty(key)) return;

        var s = Skins.Load(key);
        if (!s && !string.IsNullOrEmpty(fallbackKey)) s = Skins.Load(fallbackKey);
        if (!s) return;
        textured = true;

        Vector2 fit = fitSize.sqrMagnitude > 0f ? fitSize : new Vector2(Mathf.Abs(transform.localScale.x), Mathf.Abs(transform.localScale.y));
        string part = key.Substring(key.LastIndexOf('/') + 1);
        if (key.StartsWith("Characters/"))
        {
            float dy = 0f;
            if (Skins.IsPixelArt(s)) dy = Skins.PixelFit(part, s, ref fit);
            else fit.y *= Skins.LimbOverlap(part, fit.x, fit.y);
            // Тот же sortingOrder, порядок внутри — по глубине (ближе к камере = поверх).
            var p = transform.localPosition;
            transform.localPosition = new Vector3(p.x, p.y + dy, -0.001f * Layer(part));
        }
        sr.sprite = s;
        mainSprite = s;
        if (key == "Skins/window_blackhole" || key == "Skins/window_shuttle")
        {
            var space = GetComponent<SpaceWindowVisual>();
            if (!space) space = gameObject.AddComponent<SpaceWindowVisual>();
            space.blackHole = key == "Skins/window_blackhole";
            externalVariants = true; // динамическим спрайтом окна владеет SpaceWindowVisual
        }
        if (key.StartsWith("Characters/"))
        {
            if (part == "Head") { blinkSprite = Variant(key + "_blink", s); talkSprite = Variant(key + "_talk", s); }
            if (part == "Hand" && side >= 0) { openSprite = Variant(key + "_open", s); hands = GetComponentInParent<HandInventory>(); }
            nextBlink = Time.time + Random.Range(1.5f, 5f);
        }
        // Тайлы отсеков (стены, пол) сохраняют подкраску билдера — цвет отсека;
        // остальные картинки рисуются как есть.
        if (!tile) sr.color = tint;

        // Пиксель-арт (32 px на метр) не масштабируем на дробные коэффициенты — иначе
        // пиксели станут разного размера. Тайлы — в родном размере, предметы — тоже
        // (их рисуют чуть крупнее реальных, ради читаемости).
        bool pixelArt = Mathf.Approximately(s.pixelsPerUnit, 32f) && !key.StartsWith("Characters/");
        if (pixelArt && !tile && key.StartsWith("Skins/item_"))
        {
            transform.localScale = new Vector3(Mathf.Sign(transform.localScale.x), Mathf.Sign(transform.localScale.y), 1f);
            return;
        }

        if (tile)
        {
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            var b = s.bounds.size;
            float k = pixelArt ? 1f
                    : tileHeight > 0f ? tileHeight / Mathf.Max(0.0001f, b.y)
                    : tileWidth > 0f ? tileWidth / Mathf.Max(0.0001f, b.x) : 1f;
            sr.size = fit / k;
            transform.localScale = new Vector3(Mathf.Sign(transform.localScale.x) * k, Mathf.Sign(transform.localScale.y) * k, 1f);
        }
        else
        {
            var b = s.bounds.size;
            transform.localScale = new Vector3(fit.x / Mathf.Max(0.0001f, b.x) * Mathf.Sign(transform.localScale.x),
                                               fit.y / Mathf.Max(0.0001f, b.y) * Mathf.Sign(transform.localScale.y), 1f);
        }

    }

    // Вариант годится, только если он того же размера — иначе часть «прыгнет» при смене.
    static Sprite Variant(string variantKey, Sprite main)
    {
        var v = Skins.Load(variantKey);
        return v && v.rect.size == main.rect.size ? v : null;
    }

    void UpdateVariant()
    {
        if (!mainSprite) return;
        Sprite want = mainSprite;
        if (blinkSprite || talkSprite)
        {
            float t = Time.time;
            if (t >= nextBlink) { blinkUntil = t + 0.13f; nextBlink = t + Random.Range(2.5f, 6f); }
            bool talking = talkSprite && DialogueRunner.Busy && StoryUI.Talking && StoryUI.Speaking == speakerName;
            if (talking && Mathf.Repeat(t * 9f, 2f) < 1f) want = talkSprite;
            else if (blinkSprite && t < blinkUntil) want = blinkSprite;
        }
        else if (openSprite && hands)
        {
            if (hands.Reaching && !hands.InHand) want = openSprite;
        }
        if (sr.sprite != want) sr.sprite = want;
    }

    void LateUpdate()
    {
        if (sr && !externalVariants) UpdateVariant();
        if (!flipWithFacing || !sr || !facingSource) return;
        bool left = facingSource.Facing < 0f;
        if (textured) sr.flipX = left;
        if (side != 0)
        {
            bool near = (side > 0) != left;
            sr.sortingOrder = near ? nearOrder : farOrder;
            if (textured) sr.color = near ? nearTint : farTint;
        }
    }
}

// (файл разнесён из Skins.cs; Unity должен привязать скрипт к классу по имени файла)
