using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Зрение персонажа — по духу как линия видимости (LOS) в Barotrauma.
//
//  * Сквозь стены не видно: от «глаз» персонажа бросаются лучи, и всё, что за
//    первой твёрдой преградой (стена, пол, потолок, закрытая дверь), закрыто
//    чёрным.
//  * Спереди (куда повёрнут персонаж) видно полностью.
//  * Сзади видно только то, что и так в прямой видимости (интерьер отсека),
//    но приглушённо — чёрная вуаль с прозрачностью dimAlpha. Между «спереди»
//    и «сзади» переход плавный по углу.
//
// Рисуется одним динамическим мешем поверх мира (ниже UI): «вуаль» — веер
// треугольников от глаз до точек попадания лучей, «тьма» — полоса от точек
// попадания до далёкого кольца. Без стенсилов и без render-фич, поэтому
// работает с любым рендерером.
public class VisionMask : MonoBehaviour
{
    public Material material;                   // непрозрачность задаёт вертексный цвет

    [Header("Глаза и обзор")]
    public Vector2 eyeOffset = new Vector2(0f, 0.75f);   // от центра капсулы
    public float viewRadius = 40f;              // дальше кольца тьмы не рисуем (с запасом больше кадра)
    public float frontHalfAngle = 75f;          // сектор, видимый полностью (в каждую сторону от взгляда)
    public float frontFade = 45f;               // за ним — плавный переход в «сзади»
    public bool followCursor = false;           // false: по положению персонажа, true: по курсору
    public float lookSpeed = 14f;               // только для followCursor: как быстро взгляд следует за курсором

    [Header("Вид")]
    [Range(0f, 1f)] public float dimAlpha = 0.62f;       // насколько приглушено «сзади»
    [Range(0f, 1f)] public float shadowAlpha = 1f;       // тьма за стенами
    public float wallPeek = 0.12f;                       // сколько стены видно у точки попадания

    [Header("Лучи")]
    public int uniformRays = 180;               // равномерных; остальные — на углы преград
    public float cornerRange = 24f;             // углы преград ищем только рядом

    Transform bodyT;
    Ragdoll2D ragdoll;

    Mesh mesh;
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Color32> cols = new List<Color32>();
    readonly List<int> tris = new List<int>();

    readonly List<Collider2D> occluders = new List<Collider2D>();
    readonly HashSet<Collider2D> blockers = new HashSet<Collider2D>();
    Bounds[] occBounds;

    readonly List<float> angles = new List<float>();
    readonly RaycastHit2D[] buf = new RaycastHit2D[24];
    ContactFilter2D filter;
    float lookAngle;                            // градусы
    bool lookInit;

    void Start()
    {
        bodyT = transform.Find("Collider");
        ragdoll = GetComponent<Ragdoll2D>();

        // Что считается преградой: статика без Rigidbody, не триггер и не марш.
        // Марш прозрачен для взгляда (стена за ним — нет), а предметы и
        // сам персонаж не заслоняют ничего.
        foreach (var c in FindObjectsByType<Collider2D>(FindObjectsInactive.Exclude))
        {
            if (c.isTrigger || c.attachedRigidbody) continue;
            if (c.GetComponentInParent<Stairs>() || c.GetComponent<StairHatch>()) continue;
            occluders.Add(c);
            blockers.Add(c);
        }
        occBounds = new Bounds[occluders.Count];
        for (int i = 0; i < occluders.Count; i++) occBounds[i] = occluders[i].bounds;

        filter = new ContactFilter2D { useTriggers = false };

        var go = new GameObject("VisionMask");
        go.transform.SetParent(transform, false);
        go.transform.position = Vector3.zero;
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material ? material : FallbackMaterial();
        mr.sortingOrder = 500;                  // поверх мира, UI рисуется отдельно
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        mesh = new Mesh { name = "VisionMesh" };
        mesh.MarkDynamic();
        mf.sharedMesh = mesh;
    }

    static Material FallbackMaterial()
    {
        var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
        return new Material(sh);
    }

    void LateUpdate()
    {
        if (!bodyT || mesh == null) return;

        Vector2 eye = (Vector2)bodyT.position + eyeOffset;
        UpdateLook(eye);

        // Преграды, внутри которых глаза (стена толщиной в 0.35 при проходе по
        // марсу сквозь перекрытие): иначе все лучи упрутся в неё с нулевой
        // дистанции, и экран на миг станет чёрным.
        var inside = new HashSet<Collider2D>();
        foreach (var c in Physics2D.OverlapPointAll(eye))
            if (c && blockers.Contains(c)) inside.Add(c);

        CollectAngles(eye);

        var points = new List<Vector2>(angles.Count);
        foreach (float a in angles)
        {
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            points.Add(eye + dir * Cast(eye, dir, inside));
        }

        BuildMesh(eye, points);
    }

    // Куда смотрит персонаж. По умолчанию — по ЕГО положению: куда повёрнуто
    // тело (Ragdoll2D.Facing, плавное -1..1), а не куда показывает курсор.
    // Facing=1 → 0° (вправо), -1 → 180° (влево), 0 → 90° (вверх, в середине
    // разворота) — взгляд проходит дугу вместе с корпусом и не зависит от
    // камеры. followCursor возвращает старое поведение по курсору.
    void UpdateLook(Vector2 eye)
    {
        if (!followCursor)
        {
            float f = ragdoll ? ragdoll.Facing : 1f;
            lookAngle = 90f - Mathf.Clamp(f, -1f, 1f) * 90f;
            lookInit = true;
            return;
        }

        float target = ragdoll && ragdoll.dir < 0 ? 180f : 0f;

        var cam = Camera.main;
        if (cam && Mouse.current != null)
        {
            Vector2 s = Mouse.current.position.ReadValue();
            Vector2 aim = cam.ScreenToWorldPoint(new Vector3(s.x, s.y, Mathf.Abs(cam.transform.position.z)));
            Vector2 d = aim - eye;
            if (d.sqrMagnitude > 0.04f) target = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        }

        if (!lookInit) { lookAngle = target; lookInit = true; }
        lookAngle = Mathf.LerpAngle(lookAngle, target, 1f - Mathf.Exp(-lookSpeed * Time.deltaTime));
    }

    // Углы лучей: равномерная сетка + по два луча на каждый угол близкой
    // преграды (чуть левее и правее) — иначе края теней ступенчатые.
    void CollectAngles(Vector2 eye)
    {
        angles.Clear();
        int n = Mathf.Max(24, uniformRays);
        for (int i = 0; i < n; i++) angles.Add(i * (Mathf.PI * 2f / n) - Mathf.PI);

        const float eps = 0.0012f;
        int occN = occBounds == null ? 0 : Mathf.Min(occBounds.Length, occluders.Count);   // устойчиво к перекомпиляции во время Play
        for (int i = 0; i < occN; i++)
        {
            var b = occBounds[i];
            if (!occluders[i] || !occluders[i].enabled) continue;   // открытая дверь
            Vector2 c = b.center;
            if (Vector2.Distance(eye, c) - b.extents.magnitude > cornerRange) continue;

            for (int k = 0; k < 4; k++)
            {
                Vector2 corner = new Vector2(
                    (k & 1) == 0 ? b.min.x : b.max.x,
                    (k & 2) == 0 ? b.min.y : b.max.y);
                Vector2 d = corner - eye;
                if (d.sqrMagnitude < 0.0001f) continue;
                float a = Mathf.Atan2(d.y, d.x);
                angles.Add(Wrap(a - eps));
                angles.Add(Wrap(a + eps));
            }
        }
        angles.Sort();
    }

    static float Wrap(float a)
    {
        while (a > Mathf.PI) a -= Mathf.PI * 2f;
        while (a < -Mathf.PI) a += Mathf.PI * 2f;
        return a;
    }

    // Расстояние до первой преграды вдоль луча (или viewRadius).
    float Cast(Vector2 eye, Vector2 dir, HashSet<Collider2D> inside)
    {
        int n = Physics2D.Raycast(eye, dir, filter, buf, viewRadius);
        float best = viewRadius;
        for (int i = 0; i < n; i++)
        {
            var h = buf[i];
            if (!h.collider || h.distance >= best) continue;
            if (!blockers.Contains(h.collider) || inside.Contains(h.collider)) continue;
            best = h.distance;
        }
        return best;
    }

    // Прозрачность вуали по углу: 0 спереди, dimAlpha сзади, плавно между.
    float VeilAlpha(float angleRad)
    {
        float delta = Mathf.Abs(Mathf.DeltaAngle(angleRad * Mathf.Rad2Deg, lookAngle));
        float t = Mathf.Clamp01((delta - frontHalfAngle) / Mathf.Max(1f, frontFade));
        t = t * t * (3f - 2f * t);
        return dimAlpha * t;
    }

    void BuildMesh(Vector2 eye, List<Vector2> points)
    {
        verts.Clear(); cols.Clear(); tris.Clear();
        int count = points.Count;

        for (int i = 0; i < count; i++)
        {
            int j = (i + 1) % count;
            float a0 = angles[i];
            float a1 = angles[j];
            if (j == 0) a1 += Mathf.PI * 2f;     // замыкаем круг
            float mid = (a0 + a1) * 0.5f;

            Vector2 p0 = points[i], p1 = points[j];

            // --- вуаль «сзади»: треугольник глаза — p0 — p1 ---
            float va = VeilAlpha(mid);
            if (va > 0.004f) AddTri(eye, p0, p1, va);

            // --- тьма за преградой: четырёхугольник p0' p1' — внешнее кольцо ---
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            Vector2 in0 = Peek(eye, p0, d0);
            Vector2 in1 = Peek(eye, p1, d1);
            Vector2 out0 = eye + d0 * (viewRadius + 4f);
            Vector2 out1 = eye + d1 * (viewRadius + 4f);
            AddQuad(in0, out0, out1, in1, shadowAlpha);
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.bounds = new Bounds(eye, new Vector3(viewRadius * 2f + 10f, viewRadius * 2f + 10f, 1f));
    }

    // Точка попадания, чуть сдвинутая вглубь преграды: лицевая грань стены
    // остаётся видимой, а не срезается по самой линии луча. Если луч ничего не
    // встретил (дальний предел) — не двигаем.
    Vector2 Peek(Vector2 eye, Vector2 hit, Vector2 dir)
    {
        if ((hit - eye).magnitude >= viewRadius - 0.01f) return hit;
        return hit + dir * wallPeek;
    }

    void AddTri(Vector2 a, Vector2 b, Vector2 c, float alpha)
    {
        int s = verts.Count;
        var col = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        verts.Add(a); verts.Add(b); verts.Add(c);
        cols.Add(col); cols.Add(col); cols.Add(col);
        tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
    }

    void AddQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float alpha)
    {
        int s = verts.Count;
        var col = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
        // Обе стороны: порядок обхода зависит от направления луча, а Cull у
        // спрайтового шейдера выключен, но на всякий случай дублируем.
        tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
        tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
    }
}
