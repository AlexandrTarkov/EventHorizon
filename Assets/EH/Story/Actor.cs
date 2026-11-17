using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Сценарный фасад NPC: команды, позы, внимание и варианты спрайтов.
// Движение и суставы выполняет NpcPhysics с общим контроллером игрока.
// Первоначальный Vis скрывается после сборки физического скелета.
//
// Текстуры: Resources/Characters/<Роль>/<Часть>.png (например Characters/Инженер/Head).
// Нет файла роли — берётся Characters/Default/<Часть>, нет и его — цветной прямоугольник.
public class Actor : MonoBehaviour
{
    public string actorName = "Инженер";
    public Color suit = new Color(0.8f, 0.5f, 0.2f);
    public Color skin = new Color(0.78f, 0.66f, 0.52f);
    public Material material;
    public float walkSpeed = 1.7f;

    public static readonly List<Actor> All = new List<Actor>();
    public static Actor Find(string name)
    {
        foreach (var a in All) if (a && a.actorName == name) return a;
        return null;
    }

    public bool Sitting { get; private set; }
    public int Facing { get; private set; } = 1;
    public bool Moving { get; private set; }

    Transform vis;                  // зеркалится по Facing, стоит на полу
    Transform hipL, hipR, kneeL, kneeR, shoulderL, shoulderR, elbowL, elbowR, torsoT, headT;
    Transform footL, footR;
    float phase;
    float breathe;

    public NpcPhysics Physics { get; private set; }
    int walkVersion;
    void OnEnable() { All.Add(this); if (Physics) Physics.enabled = true; }
    void OnDisable() { All.Remove(this); walkVersion++; Moving = false; if (Physics) Physics.enabled = false; }

    void Awake() => Build();

    // ---------- сборка куклы ----------
    static Sprite Unit() => Skins.Unit();

    Transform Pivot(string name, Transform parent, Vector2 local)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = local;
        return t;
    }

    static int Layer(string part) => part switch
    {
        "Thigh" => 3, "Leg" => 2, "Foot" => 1, "Arm" => 3, "Forearm" => 2, "Hand" => 1,
        "Waist" => 2, "Torso" => 1, "Head" => 3, _ => 0
    };

    // Часть: спрайт-прямоугольник (или текстура) с центром в local относительно parent.
    SpriteRenderer Part(string part, Transform parent, Vector2 local, Vector2 size, Color color, int order)
    {
        var go = new GameObject(part);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Unit();
        sr.color = color;
        if (material) sr.sharedMaterial = material;
        sr.sortingOrder = order;

        var skinSprite = Skins.Load("Characters/" + actorName + "/" + part) ?? Skins.Load("Characters/Default/" + part);
        if (skinSprite)
        {
            sr.sprite = skinSprite;
            // Дальние конечности (order 2) темнее, как у игрока.
            sr.color = order <= 2 ? new Color(0.78f, 0.78f, 0.82f) : Color.white;
            var b = skinSprite.bounds.size;
            // Картинка чуть длиннее кости — в суставах не видно щелей; внутри
            // одного слоя верхний сегмент поверх нижнего (по глубине z).
            float dy = 0f;
            if (Skins.IsPixelArt(skinSprite)) dy = Skins.PixelFit(part, skinSprite, ref size);
            else size.y *= Skins.LimbOverlap(part, size.x, size.y);
            go.transform.localPosition = new Vector3(local.x, local.y + dy, -0.001f * Layer(part));
            go.transform.localScale = new Vector3(size.x / Mathf.Max(0.0001f, b.x), size.y / Mathf.Max(0.0001f, b.y), 1f);
        }
        else go.transform.localScale = new Vector3(size.x, size.y, 1f);
        return sr;
    }

    void Build()
    {
        if (vis) return;
        vis = new GameObject("Vis").transform;
        vis.SetParent(transform, false);
        vis.localPosition = Vector3.zero;

        Color suitDark = suit * 0.82f; suitDark.a = 1f;
        Color pants = suit * 0.65f; pants.a = 1f;

        // Таз и торс стоят на бёдрах; ноги — иерархия бедро → голень → стопа.
        Part("Waist", vis, new Vector2(0f, 1.29f), new Vector2(0.42f, 0.30f), pants, 3);
        torsoT = Pivot("TorsoPivot", vis, new Vector2(0f, 1.44f));
        Part("Torso", torsoT, new Vector2(0f, 0.40f), new Vector2(0.50f, 0.80f), suit, 3);
        headT = Pivot("HeadPivot", torsoT, new Vector2(0f, 0.80f));
        headSR = Part("Head", headT, new Vector2(0f, 0.22f), new Vector2(0.45f, 0.45f), skin, 4);

        // Дальние конечности темнее и позади.
        hipL = Pivot("HipL", vis, new Vector2(-0.10f, 1.14f));
        BuildLeg(hipL, out kneeL, out footL, pants * 0.8f, 2);
        hipR = Pivot("HipR", vis, new Vector2(0.10f, 1.14f));
        BuildLeg(hipR, out kneeR, out footR, pants, 3);

        // Вид сбоку: оба плеча в центре верхней части торса (как у игрока).
        shoulderL = Pivot("ShoulderL", torsoT, new Vector2(0f, 0.70f));
        BuildArm(shoulderL, out elbowL, suitDark * 0.85f, 2);
        shoulderR = Pivot("ShoulderR", torsoT, new Vector2(0f, 0.70f));
        handSR = BuildArm(shoulderR, out elbowR, suitDark, 4);
        headMain = headSR.sprite; handMain = handSR.sprite;
        headBlink = Variant("Head_blink", headMain); headTalk = Variant("Head_talk", headMain);
        handOpen = Variant("Hand_open", handMain);
    }

    void BuildLeg(Transform hip, out Transform knee, out Transform foot, Color c, int order)
    {
        Part("Thigh", hip, new Vector2(0f, -0.275f), new Vector2(0.18f, 0.55f), c, order);
        knee = Pivot("Knee", hip, new Vector2(0f, -0.55f));
        Part("Leg", knee, new Vector2(0f, -0.275f), new Vector2(0.15f, 0.55f), c * 0.95f, order);
        foot = Pivot("Ankle", knee, new Vector2(0f, -0.55f));
        Part("Foot", foot, new Vector2(0.08f, -0.03f), new Vector2(0.30f, 0.12f), c * 0.6f, order);
    }

    SpriteRenderer BuildArm(Transform shoulder, out Transform elbow, Color c, int order)
    {
        Part("Arm", shoulder, new Vector2(0f, -0.25f), new Vector2(0.15f, 0.50f), c, order);
        elbow = Pivot("Elbow", shoulder, new Vector2(0f, -0.50f));
        Part("Forearm", elbow, new Vector2(0f, -0.225f), new Vector2(0.13f, 0.45f), c * 0.95f, order);
        return Part("Hand", elbow, new Vector2(0f, -0.52f), new Vector2(0.16f, 0.16f), skin, order);
    }

    // ---------- управление ----------
    // Разворот плавный: кукла «поворачивается» через профиль (масштаб по X идёт
    // через ноль), а не зеркалится за кадр. instant — для расстановки сцены.
    public void Face(int dir, bool instant = false)
    {
        if (dir == 0) return;
        Facing = dir > 0 ? 1 : -1;
        scriptFacing = Facing;
        if (instant || !Application.isPlaying) SnapFacing();
    }

    // Повернуться к собеседнику, не меняя «домашнего» направления: когда игрок
    // уйдёт, кукла встанет так, как её поставил сценарий.
    public void TurnTo(int dir)
    {
        if (dir != 0) Facing = dir > 0 ? 1 : -1;
    }

    void SnapFacing()
    {
        visFacing = Facing;
        if (vis) vis.localScale = new Vector3(Facing, 1f, 1f);
    }

    // Сидя руки по умолчанию лежат на коленях; work — тянутся вперёд и
    // «копаются» (Инженер в блоке предохранителей).
    public bool SitWork { get; private set; }
    public Vector2 WalkDestination { get; private set; }
    public bool Crouching { get; private set; }
    public Transform WorkPanel { get; private set; }
    public void WorkAtPanel(string objectName)
    {
        var panel = GameObject.Find(objectName);
        if (!panel) { Debug.LogWarning("NPC work panel missing: " + objectName); return; }
        float floor = transform.position.y;
        TeleportTo(new Vector2(panel.transform.position.x - 0.85f, floor));
        Face(1, true);
        Sitting = false; SitWork = false;
        Crouching = true; WorkPanel = panel.transform;
    }
    public void SetSitting(bool sit, bool work = false)
    {
        if (sit) CancelWalking();
        Crouching = false; WorkPanel = null;
        Sitting = sit; SitWork = sit && work;
    }
    internal void CancelWalking()
    {
        walkVersion++; Moving = false;
        if (Physics) Physics.StopMoving();
    }

    public void TeleportTo(Vector2 floor)
    {
        Crouching = false; WorkPanel = null;
        walkVersion++;
        if (Physics) Physics.Teleport(floor);
        transform.position = floor;
        Moving = false;
        swingBlend = 0f;
        SnapFacing();
    }

    public IEnumerator WalkTo(float x)
    {
        WalkDestination = new Vector2(x, transform.position.y);
        int version = ++walkVersion;
        Moving = true; Sitting = false; Crouching = false; WorkPanel = null;
        try
        {
            while (!Physics && version == walkVersion && isActiveAndEnabled) yield return null;
            if (Physics && version == walkVersion) yield return Physics.WalkX(x, () => version == walkVersion);
        }
        finally
        {
            if (version == walkVersion) { Moving = false; if (Physics) Physics.StopMoving(); }
        }
    }

    public IEnumerator WalkTo(Vector2 floor)
    {
        WalkDestination = floor;
        int version = ++walkVersion;
        Moving = true; Sitting = false; Crouching = false; WorkPanel = null;
        try
        {
            while (!Physics && version == walkVersion && isActiveAndEnabled) yield return null;
            if (Physics && version == walkVersion) yield return Physics.WalkFloor(floor, () => version == walkVersion);
        }
        finally
        {
            if (version == walkVersion) { Moving = false; if (Physics) Physics.StopMoving(); }
        }
    }
    public void WalkToNoWait(float x) => StartCoroutine(WalkTo(x));
    public void MoveToFloor(Vector2 floor) => StartCoroutine(WalkTo(floor));

    // ---------- анимация ----------
    float visFacing = 1f;     // текущий масштаб по X (плавный разворот)
    int scriptFacing = 1;     // куда поставил сценарий — сюда возвращаемся, когда игрок ушёл
    float swingBlend;         // 0 — стоит, 1 — идёт (без рывка между позами)
    float talkBlend;          // говорит ли сейчас (жест рукой, кивки)

    // Варианты картинок (пиксельная кукла): моргание, рот открыт, раскрытая ладонь.
    SpriteRenderer headSR, handSR;
    Sprite headMain, headBlink, headTalk, handMain, handOpen;
    float nextBlink, blinkUntil;

    Sprite Variant(string part, Sprite main)
    {
        if (!main || main == Unit()) return null;
        var v = Skins.Load("Characters/" + actorName + "/" + part) ?? Skins.Load("Characters/Default/" + part);
        return v && v.rect.size == main.rect.size ? v : null;
    }

    void UpdateVariants(bool talking)
    {
        float t = Time.time;
        if (headSR && headMain)
        {
            if (t >= nextBlink) { blinkUntil = t + 0.13f; nextBlink = t + Random.Range(2.5f, 6f); }
            Sprite h = headMain;
            if (headTalk && talking && StoryUI.Talking && Mathf.Repeat(t * 9f, 2f) < 1f) h = headTalk;
            else if (headBlink && t < blinkUntil) h = headBlink;
            if (headSR.sprite != h) headSR.sprite = h;
        }
        if (handSR && handMain)
        {
            // Жест говорящего — открытой ладонью, а не кулаком.
            Sprite hd = handOpen && talkBlend > 0.4f ? handOpen : handMain;
            if (handSR.sprite != hd) handSR.sprite = hd;
        }
    }
    float lookBlend;
    float seed;
    float behindTimer;
    static Ragdoll2D player;

    void Start()
    {
        seed = Random.value * 50f;
        Physics = gameObject.AddComponent<NpcPhysics>();
        Physics.Initialize(this);
        vis.gameObject.SetActive(false);
        headSR = Physics.Ragdoll.head.GetComponentInChildren<SpriteRenderer>();
        handSR = Physics.Ragdoll.hand[1].GetComponentInChildren<SpriteRenderer>();
        headMain = headSR.sprite; handMain = handSR.sprite;
        headBlink = Variant("Head_blink", headMain); headTalk = Variant("Head_talk", headMain);
        handOpen = Variant("Hand_open", handMain);
        var talk = GetComponent<ScriptTalk>();
        if (talk) talk.SetVisualRenderers(Physics.Rig.GetComponentsInChildren<SpriteRenderer>());
    }

    void Update()
    {
        if (!vis) return;
        float dt = Time.deltaTime;
        float t = Time.time + seed;

        swingBlend = Mathf.MoveTowards(swingBlend, Moving ? 1f : 0f, dt * 5f);
        if (swingBlend > 0f) phase += dt * walkSpeed * 5.2f;
        breathe += dt * 1.6f;

        bool talking = DialogueRunner.Busy && StoryUI.Speaking == actorName;
        UpdateVariants(talking);
        talkBlend = Mathf.MoveTowards(talkBlend, talking ? 1f : 0f, dt * 4f);

        UpdateAttention(dt);
        if (Physics && Physics.Ready)
        {
            Physics.SetExpression(lookAngle * lookBlend + talkBlend * Mathf.Sin(t * 6.5f) * 2f, talkBlend);
            return;
        }

        // Плавный разворот: через «ребро» (минимум 12% ширины, чтобы не исчезал).
        visFacing = Mathf.MoveTowards(visFacing, Facing, dt * 9f);
        float sx = (visFacing >= 0f ? 1f : -1f) * Mathf.Max(0.12f, Mathf.Abs(visFacing));
        vis.localScale = new Vector3(sx, 1f, 1f);

        float swing = swingBlend;
        float a = Mathf.Sin(phase) * 28f * swing;
        float b = Mathf.Sin(phase + Mathf.PI) * 28f * swing;

        // Жест говорящего: ближняя рука поднимается и «объясняет», локоть гнётся.
        float gS = talkBlend * (22f + 14f * Mathf.Sin(t * 2.3f) + 6f * Mathf.Sin(t * 5.1f));
        float gE = talkBlend * (40f + 25f * Mathf.Sin(t * 3.7f + 1f));

        if (Sitting)
        {
            // Сидит: таз ниже, бёдра вперёд, голени вниз.
            vis.localPosition = new Vector3(0f, -0.52f, 0f);
            hipL.localRotation = Quaternion.Euler(0, 0, 88f);
            hipR.localRotation = Quaternion.Euler(0, 0, 92f);
            kneeL.localRotation = Quaternion.Euler(0, 0, -86f);
            kneeR.localRotation = Quaternion.Euler(0, 0, -90f);
            footL.localRotation = Quaternion.Euler(0, 0, -2f);
            footR.localRotation = Quaternion.Euler(0, 0, -2f);
            if (SitWork)
            {
                // Руки вперёд, кисти мелко «работают».
                shoulderL.localRotation = Quaternion.Euler(0, 0, 25f + Mathf.Sin(t * 3.1f) * 3f);
                shoulderR.localRotation = Quaternion.Euler(0, 0, 40f + gS * 0.15f + Mathf.Sin(t * 2.3f + 1f) * 4f);
                elbowL.localRotation = Quaternion.Euler(0, 0, 50f + Mathf.Sin(t * 4.7f) * 6f);     // локоть гнётся ВПЕРЁД (+), как у игрока
                elbowR.localRotation = Quaternion.Euler(0, 0, 55f + gE * 0.15f + Mathf.Sin(t * 6.1f) * 7f);
            }
            else
            {
                // Руки лежат на бёдрах: плечо почти вниз, предплечье вперёд-вниз.
                // Плечо ~1.6 м над полом, локоть у пояса; суммарный наклон руки ~40°
                // от вертикали — кисть ложится на бедро (~0.75 м), а не висит над ним.
                shoulderL.localRotation = Quaternion.Euler(0, 0, 4f);
                shoulderR.localRotation = Quaternion.Euler(0, 0, 8f + gS * 0.8f);
                elbowL.localRotation = Quaternion.Euler(0, 0, 32f);
                elbowR.localRotation = Quaternion.Euler(0, 0, 36f + gE * 0.3f);
            }
        }
        else
        {
            vis.localPosition = Vector3.zero;
            // В покое — едва заметное переминание с ноги на ногу.
            float shift = Mathf.Sin(t * 0.45f) * 1.6f * (1f - swing);
            hipL.localRotation = Quaternion.Euler(0, 0, a + shift);
            hipR.localRotation = Quaternion.Euler(0, 0, b - shift);
            // Колено сгибается только назад, на выносе ноги вперёд.
            float kL = -Mathf.Max(0f, Mathf.Cos(phase)) * 42f * swing;
            float kR = -Mathf.Max(0f, -Mathf.Cos(phase)) * 42f * swing;
            kneeL.localRotation = Quaternion.Euler(0, 0, kL);
            kneeR.localRotation = Quaternion.Euler(0, 0, kR);
            footL.localRotation = Quaternion.Euler(0, 0, -(a + shift + kL));
            footR.localRotation = Quaternion.Euler(0, 0, -(b - shift + kR));
            float idleArm = Mathf.Sin(t * 0.7f) * 2f * (1f - swing);
            shoulderL.localRotation = Quaternion.Euler(0, 0, -b * 0.8f + 4f + idleArm);
            shoulderR.localRotation = Quaternion.Euler(0, 0, -a * 0.8f - 4f - idleArm + gS);
            elbowL.localRotation = Quaternion.Euler(0, 0, 12f + Mathf.Abs(b) * 0.4f);
            elbowR.localRotation = Quaternion.Euler(0, 0, 12f + Mathf.Abs(a) * 0.4f + gE);
        }

        // Дыхание: корпус едва заметно «дышит» и качается при ходьбе.
        float bob = Mathf.Sin(breathe) * 0.012f + Mathf.Abs(Mathf.Sin(phase)) * 0.04f * swingBlend;
        torsoT.localPosition = new Vector3(0f, 1.44f + bob, 0f);
        float idleSway = Mathf.Sin(t * 0.4f) * 1.2f * (1f - swingBlend);
        torsoT.localRotation = Quaternion.Euler(0, 0, Sitting ? 4f : -3f * swingBlend + idleSway + talkBlend * 1.5f * Mathf.Sin(t * 1.7f));

        // Голова: дыхание + кивки, пока говорит, + взгляд на игрока.
        float nod = talkBlend * Mathf.Sin(t * 6.5f) * (StoryUI.Typing ? 3f : 1f);
        headT.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(breathe * 0.6f) * 1.5f + nod + lookAngle * lookBlend);
    }

    float lookAngle;

    // Игрок рядом и спереди — голова поворачивается к нему. Подошёл сзади, а сцена
    // не идёт — через секунду оборачивается; ушёл — встаёт как стоял.
    void UpdateAttention(float dt)
    {
        if (!player) { Story.FindPlayer(); player = Story.Ragdoll; }
        if (!player || !player.head) { lookBlend = Mathf.MoveTowards(lookBlend, 0f, dt * 2f); return; }

        Vector2 me = Physics && Physics.Ready ? Physics.Ragdoll.head.position : headT.position;
        Vector2 p = player.head.position;
        float dx = p.x - me.x, dy = p.y - me.y;
        float dist = Mathf.Sqrt(dx * dx + dy * dy);
        bool near = dist < 5f && Mathf.Abs(dy) < 2.5f;
        bool inFront = dx * Facing > 0.25f;

        bool free = !Moving && !Sitting && !Crouching && !DialogueRunner.Busy;
        if (free && near && !inFront && dist < 2.6f)
        {
            behindTimer += dt;
            if (behindTimer > 0.8f) { Facing = dx > 0 ? 1 : -1; behindTimer = 0f; }
        }
        else behindTimer = 0f;
        if (free && !near && Facing != scriptFacing) Facing = scriptFacing;

        float want = near && inFront ? 1f : 0f;
        lookBlend = Mathf.MoveTowards(lookBlend, want, dt * 2.5f);
        if (inFront)
            lookAngle = Mathf.Clamp(Mathf.Atan2(dy, Mathf.Abs(dx)) * Mathf.Rad2Deg, -14f, 14f);
    }
}
