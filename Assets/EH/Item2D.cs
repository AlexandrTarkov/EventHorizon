using UnityEngine;

// Предмет, который можно поднять в руку. Пока плейсхолдер: цветной
// прямоугольник с физикой, лежит на полу и подбирается по [E].
[RequireComponent(typeof(Rigidbody2D))]
public class Item2D : MonoBehaviour
{
    [Header("Описание")]
    public string itemName = "Предмет";

    [Header("Как лежит в руке")]
    public Vector2 gripOffset = new Vector2(0f, -0.12f);  // от кисти к центру предмета
    public float gripAngle = 0f;                          // поворот в руке, градусы (−90 — длинной стороной вдоль предплечья)

    [Header("Флаг, который ставится при подборе (необязательно)")]
    public string flagOnPickup = "";

    [Header("Подсказка, пока предмет в руке")]
    public string heldHint = "";                          // например «[F] фонарик»

    public Rigidbody2D Body { get; private set; }
    public string SaveId { get; private set; }
    public bool Held { get; private set; }

    SpriteRenderer vis;
    Color baseColor;
    int homeLayer;

    void Awake()
    {
        SaveId = SaveGame.ObjectId(transform);
        Body = GetComponent<Rigidbody2D>();
        vis = GetComponentInChildren<SpriteRenderer>();
        if (vis) baseColor = vis.color;
        homeLayer = gameObject.layer;
    }

    // Картинка из Skins могла подставиться после нашего Awake — берём цвет заново.
    void Start()
    {
        if (vis) baseColor = vis.color;
    }

    public Color Color => baseColor;
    public Sprite Icon => vis ? vis.sprite : null;
    // Есть ли у предмета настоящая картинка (не однотонный квадрат-заглушка).
    public bool HasArt => vis && vis.sprite && vis.sprite.texture && vis.sprite.texture.width > 16;

    // Подсветка ближайшего предмета — вместо надписи над головой.
    public void SetHighlight(bool on)
    {
        if (!vis) return;
        vis.color = on ? baseColor * 1.6f : baseColor;
    }

    // В руке предмет НЕ симулируется физикой, а просто висит на кисти:
    // FixedJoint2D к лёгкой кисти заметно дёргает всю руку, а так рука ведёт
    // предмет, и ничего не разносит.
    public void AttachTo(Transform hand)
    {
        Held = true;
        Body.simulated = false;
        transform.SetParent(hand, true);
        transform.localPosition = gripOffset;
        transform.localRotation = Quaternion.Euler(0f, 0f, gripAngle);
    }

    public void Detach(Vector2 velocity)
    {
        Held = false;
        transform.SetParent(null, true);
        gameObject.layer = homeLayer;
        Body.simulated = true;
        Body.linearVelocity = velocity;
        Body.angularVelocity = Random.Range(-40f, 40f);   // лёгкий кувырок, не пропеллер
    }
}
