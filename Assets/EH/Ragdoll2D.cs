using System.Collections.Generic;
using UnityEngine;

// Управляемая физическая кукла: лимбы сталкиваются с миром, а таз соединён
// с капсулой шарниром. Мышцы вращают суставы ограниченными моторами.
// Капсула стабилизирует корпус; положение стоп определяет опору на марше.
// Разворот плавно меняет цели IK и пределы суставов без телепортации костей.
public class Ragdoll2D : MonoBehaviour
{
    public enum L { Head, Torso, Waist, Thigh, Leg, Foot, Arm, Forearm, Hand }

    [Header("Пределы стабильности")]
    public float maxLimbSpeed = 14f;      // потолок целевой скорости лимба, м/с
    public float maxLimbImpulse = 30f;    // потолок импульса за кадр, кг*м/с
    public float maxAngularSpeed = 900f;  // потолок угловой скорости, град/с

    [Header("Ссылки (ищутся по именам при старте)")]
    public Rigidbody2D body;              // капсула-коллайдер
    public Rigidbody2D head, torso, waist;
    public Rigidbody2D[] thigh = new Rigidbody2D[2];
    public Rigidbody2D[] leg = new Rigidbody2D[2];
    public Rigidbody2D[] foot = new Rigidbody2D[2];
    public Rigidbody2D[] arm = new Rigidbody2D[2];
    public Rigidbody2D[] forearm = new Rigidbody2D[2];
    public Rigidbody2D[] hand = new Rigidbody2D[2];

    [Header("Длины звеньев (для IK)")]
    public float thighLength = 0.55f;
    public float legLength = 0.55f;
    public float armLength = 0.50f;
    public float forearmLength = 0.45f;

    [Header("Крепления")]
    public Vector2 hipOffset = new Vector2(0.10f, -0.15f);   // от центра таза
    // Оба плечевых сустава по центру торса по X (вид сбоку).
    public Vector2 shoulderOffset = new Vector2(0f, 0.30f);

    [Header("Разворот")]
    public float flipTime = 0.18f;              // за сколько корпус переходит на другую сторону

    [field: SerializeField] public int dir { get; private set; } = 1;         // куда ХОТИМ смотреть: 1 вправо, -1 влево
    [field: SerializeField] public float Facing { get; private set; } = 1f;   // где корпус НА САМОМ ДЕЛЕ, -1..1

    [SerializeField, HideInInspector] List<Rigidbody2D> limbs = new List<Rigidbody2D>();
    [SerializeField, HideInInspector] List<HingeJoint2D> joints = new List<HingeJoint2D>();
    [SerializeField, HideInInspector] List<JointAngleLimits2D> baseLimits = new List<JointAngleLimits2D>();
    [SerializeField, HideInInspector] HingeJoint2D[] shoulderJoint = new HingeJoint2D[2];

    // Смещение плечевого сустава зеркалится вместе с направлением корпуса.
    void ApplyShoulders()
    {
        var a = new Vector2(shoulderOffset.x * Facing, shoulderOffset.y);
        for (int i = 0; i < 2; i++)
            if (shoulderJoint[i]) shoulderJoint[i].connectedAnchor = a;
    }
    float lastFloorY;
    int limbLayer;
    int itemLayer;
    [SerializeField, HideInInspector] HingeJoint2D pelvisLink;
    public Vector2 PelvisOffset => pelvisLink ? pelvisLink.connectedAnchor : new Vector2(0f, 0.09f);
    public float MuscleStrength { get; set; } = 1f;
    public bool PhysicalMuscles { get; private set; } = true;
    public void SetPhysicalMode(bool physical)
    {
        if (pelvisLink) pelvisLink.enabled = physical;
        if (PhysicalMuscles == physical) return;
        PhysicalMuscles = physical;
        if (!physical)
            foreach (var joint in joints) if (joint) joint.useMotor = false;
    }
    [SerializeField, HideInInspector] CapsuleCollider2D capsuleShape;
    [SerializeField, HideInInspector] Vector2 capsuleSize, capsuleOffset;
    public void SetStairClearance(bool stairs)
    {
        if (!capsuleShape) return;
        const float clearance = 0.35f;
        // Нижняя часть капсулы не должна подпирать таз раньше подошв на склоне.
        Vector2 size = capsuleSize - (stairs ? Vector2.up * clearance : Vector2.zero);
        Vector2 offset = capsuleOffset + (stairs ? Vector2.up * clearance * 0.5f : Vector2.zero);
        if (capsuleShape.size != size) capsuleShape.size = size;
        if (capsuleShape.offset != offset) capsuleShape.offset = offset;
    }
    public float TotalMass
    {
        get { float m = body ? body.mass : 0f; foreach (var b in limbs) if (b) m += b.mass; return m; }
    }
    public Vector2 CenterOfMass
    {
        get
        {
            Vector2 p = body.worldCenterOfMass * body.mass;
            foreach (var b in limbs) if (b) p += b.worldCenterOfMass * b.mass;
            return p / Mathf.Max(0.01f, TotalMass);
        }
    }
    readonly ContactPoint2D[] supportContacts = new ContactPoint2D[16];
    public bool FeetSupported
    {
        get
        {
            for (int i=0; i<2; i++)
            {
                if (!foot[i]) continue;
                int n=foot[i].GetContacts(supportContacts);
                for (int c=0; c<n; c++) if (supportContacts[c].normal.y > 0.45f) return true;
            }
            return false;
        }
    }
    public float GravityMass
    {
        get { float m = body ? body.mass * body.gravityScale : 0f; foreach (var b in limbs) if (b) m += b.mass * b.gravityScale; return m; }
    }

    void Awake()
    {
        var limbsRoot = transform.Find("Limbs");
        body = transform.Find("Collider").GetComponent<Rigidbody2D>();

        head = F(limbsRoot, "Head"); torso = F(limbsRoot, "Torso"); waist = F(limbsRoot, "Waist");
        for (int i = 0; i < 2; i++)
        {
            string s = i == 0 ? "_L" : "_R";
            thigh[i] = F(limbsRoot, "Thigh" + s); leg[i] = F(limbsRoot, "Leg" + s); foot[i] = F(limbsRoot, "Foot" + s);
            arm[i] = F(limbsRoot, "Arm" + s); forearm[i] = F(limbsRoot, "Forearm" + s); hand[i] = F(limbsRoot, "Hand" + s);
        }

        limbs.Clear();
        foreach (var rb in limbsRoot.GetComponentsInChildren<Rigidbody2D>()) limbs.Add(rb);
        joints.Clear();
        baseLimits.Clear();
        foreach (var j in limbsRoot.GetComponentsInChildren<HingeJoint2D>())
        {
            joints.Add(j);
            baseLimits.Add(j.limits);      // как собраны: персонаж смотрит вправо
        }
        // Плечевые суставы ставим сами (точка зеркалится при развороте), а не по сборке.
        for (int i = 0; i < 2; i++)
        {
            shoulderJoint[i] = arm[i] ? arm[i].GetComponent<HingeJoint2D>() : null;
            if (shoulderJoint[i] && shoulderJoint[i].connectedBody == torso)
                shoulderJoint[i].autoConfigureConnectedAnchor = false;
            else shoulderJoint[i] = null;
        }
        ApplyShoulders();

        // Собственные лимбы, капсула и переносимые предметы не толкают друг
        // друга. Столкновения скелета с геометрией мира остаются физическими.
        limbLayer = limbsRoot.GetChild(0).gameObject.layer;
        itemLayer = LayerMask.NameToLayer("EH_Item");
        int playerLayer = body.gameObject.layer;

        if (limbLayer == 0)
        {
            Debug.LogError("Ragdoll2D: лимбы остались в слое Default — так нельзя, они бы " +
                           "сталкивались сами с собой и с капсулой. Пересобери персонажа, " +
                           "чтобы создался слой EH_Limb.");
        }
        else
        {
            Physics2D.IgnoreLayerCollision(limbLayer, limbLayer, true);
            Physics2D.IgnoreLayerCollision(limbLayer, playerLayer, true);
            if (itemLayer >= 0) Physics2D.IgnoreLayerCollision(limbLayer, itemLayer, true);
        }

        if (playerLayer != 0) Physics2D.IgnoreLayerCollision(playerLayer, playerLayer, true);

        // Их DefaultItemCollidesWith = Wall|Platform|Level|RepairableWall — БЕЗ
        // Character и БЕЗ самого Item. То есть предмет на полу физически не
        // существует ни для игрока, ни для других предметов, только для мира.
        // Отсюда: сквозь лежащий гаечный ключ проходишь насквозь, и вещи не
        // расталкивают друг друга в кучу.
        if (itemLayer >= 0)
        {
            Physics2D.IgnoreLayerCollision(itemLayer, playerLayer, true);
            Physics2D.IgnoreLayerCollision(itemLayer, itemLayer, true);
        }

        lastFloorY = body.position.y - 1.2f;

        var controller = GetComponent<HumanoidAnimController>();
        var capsule = body.GetComponent<CapsuleCollider2D>();
        capsuleShape = capsule;
        capsuleSize = capsule.size;
        capsuleOffset = capsule.offset;
        float bottom = capsule.size.y * 0.5f - capsule.offset.y;
        Vector2 pelvisOffset = new Vector2(0f, (controller ? controller.waistPosition : 1.29f) - bottom);
        pelvisLink = waist.GetComponent<HingeJoint2D>();
        if (!pelvisLink) pelvisLink = waist.gameObject.AddComponent<HingeJoint2D>();
        pelvisLink.connectedBody = body;
        pelvisLink.autoConfigureConnectedAnchor = false;
        pelvisLink.anchor = Vector2.zero;
        pelvisLink.connectedAnchor = pelvisOffset;
        pelvisLink.useLimits = true;
        pelvisLink.limits = new JointAngleLimits2D { min = -12f, max = 12f };
        pelvisLink.enableCollision = false;

        Physics2D.velocityIterations = Mathf.Max(Physics2D.velocityIterations, 16);
        Physics2D.positionIterations = Mathf.Max(Physics2D.positionIterations, 8);
    }

    bool restoreCollisionPairs;
    void OnEnable() => restoreCollisionPairs = true;
    void FixedUpdate()
    {
        if (!restoreCollisionPairs) return;
        restoreCollisionPairs = false;
        foreach (var stairs in Stairs.All) if (stairs) stairs.SetSolid(this, stairs.IsSolid(this));
        foreach (var hatch in StairHatch.All) if (hatch) hatch.SetDropping(this, hatch.StateFor(this).dropping);
    }

    void OnDestroy()
    {
        foreach (var stairs in Stairs.All) if (stairs) stairs.Forget(this);
        foreach (var hatch in StairHatch.All) if (hatch) hatch.Forget(this);
    }

    static Rigidbody2D F(Transform root, string n)
    {
        var t = root.Find(n);
        return t ? t.GetComponent<Rigidbody2D>() : null;
    }

    // Все коллайдеры персонажа — капсула + каждый лимб. Персонаж физичен
    // целиком и без исключений (никаких isTrigger/IgnoreLayerCollision на
    // слои), поэтому когда лестнице (Stairs.SetSolid) нужно включить/выключить
    // коллизию игрока со своей плитой и плитами пола/потолка, ей нужен весь
    // список — зацепиться может любой кусок тела, не только капсула.
    List<Collider2D> allColliders;
    public IReadOnlyList<Collider2D> AllColliders
    {
        get
        {
            if (allColliders == null)
            {
                allColliders = new List<Collider2D> { body.GetComponent<Collider2D>() };
                foreach (var b in limbs)
                    if (b) allColliders.Add(b.GetComponent<Collider2D>());
            }
            return allColliders;
        }
    }

    // ---------- базовые операции над лимбом ----------

    // Тянем тело к точке. Аналог их MoveLimb: считаем желаемую скорость от
    // рассогласования и гасим текущую. И скорость, и импульс ограничены —
    // без потолков физику разносит на первом же большом рывке.
    //
    // targetVelocity — скорость, с которой едет САМА ЦЕЛЬ (упреждение). Без неё
    // регулятор всегда отстаёт на «скорость / force»: при ходьбе 3 м/с и force 15
    // это 0.2 юнита, весь верх тела волочится позади и корпус откидывает назад.
    public void MoveLimb(Rigidbody2D b, Vector2 target, float force, float responsiveness = 1f,
                         Vector2 targetVelocity = default)
    {
        if (!b) return;
        Vector2 desired = Vector2.ClampMagnitude((target - b.position) * force, maxLimbSpeed) + targetVelocity;
        Vector2 impulse = (desired - b.linearVelocity) * b.mass * Mathf.Clamp01(responsiveness);
        b.AddForce(Vector2.ClampMagnitude(impulse, maxLimbImpulse), ForceMode2D.Impulse);
    }

    // Доворот к углу. Меняем угловую скорость постепенно (torque = насколько
    // резко), иначе суставы накачивают энергию и скелет начинает трясти.
    public void SmoothRotate(Rigidbody2D b, float targetDeg, float torque)
    {
        if (!b) return;
        float diff = Mathf.DeltaAngle(b.rotation, targetDeg);
        if (!PhysicalMuscles)
        {
            float legacyVelocity = Mathf.Clamp(diff * 10f, -maxAngularSpeed, maxAngularSpeed);
            b.angularVelocity = Mathf.MoveTowards(b.angularVelocity, legacyVelocity,
                torque * 60f * Time.fixedDeltaTime);
            return;
        }
        torque *= Mathf.Clamp(MuscleStrength, 0.25f, 1f);
        float speedLimit = Mathf.Min(maxAngularSpeed, 360f);
        float desired = Mathf.Clamp(diff * 10f, -speedLimit, speedLimit);
        var hinge = b.GetComponent<HingeJoint2D>();
        if (hinge && hinge.connectedBody)
        {
            hinge.useMotor = true;
            hinge.motor = new JointMotor2D
            {
                motorSpeed = hinge.connectedBody.angularVelocity - desired,
                maxMotorTorque = Mathf.Max(0f, torque * 4f)
            };
        }
        else
        {
            float muscle = (diff * Mathf.Deg2Rad * 40f - b.angularVelocity * Mathf.Deg2Rad * 5f) * torque;
            b.AddTorque(Mathf.Clamp(muscle, -torque * 8f, torque * 8f), ForceMode2D.Force);
        }
    }

    // Наши кости смотрят вдоль локальной оси -Y. Направление кости при угле t:
    // (sin t, -cos t). Отсюда обратное преобразование.
    public static float AngleOf(Vector2 d) => Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg;
    public static Vector2 DirOf(float deg)
    {
        float r = deg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(r), -Mathf.Cos(r));
    }

    // Двухзвенный IK. Вместо того чтобы тянуть голень за стопой (её мотает),
    // считаем углы обоих звеньев аналитически и доворачиваем моментом —
    // так делает их FootIK. bendForward: колено выходит вперёд, локоть назад.
    public void TwoBoneIK(Rigidbody2D upper, Rigidbody2D lower, Vector2 root, Vector2 target,
                          float l1, float l2, bool bendForward, float torque)
    {
        Vector2 diff = target - root;
        float d = Mathf.Clamp(diff.magnitude, 0.05f, (l1 + l2) * 0.995f);
        float cos = Mathf.Clamp((d * d + l1 * l1 - l2 * l2) / (2f * d * l1), -1f, 1f);
        float a = Mathf.Acos(cos) * Mathf.Rad2Deg;          // отклонение бедра от прямой
        float baseAngle = AngleOf(diff);
        float bend = (bendForward ? 1f : -1f) * Facing;

        float upperAngle = baseAngle + a * bend;
        Vector2 joint = root + DirOf(upperAngle) * l1;
        float lowerAngle = AngleOf(target - joint);

        SmoothRotate(upper, upperAngle, torque);
        SmoothRotate(lower, lowerAngle, torque);
    }

    // Точка в мире по локальному смещению от лимба (учитывает его поворот).
    public Vector2 LocalPoint(Rigidbody2D b, Vector2 local, bool mirrorX = true)
    {
        if (mirrorX) local.x *= Facing;
        float r = b.rotation * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return b.position + new Vector2(local.x * c - local.y * s, local.x * s + local.y * c);
    }

    public Vector2 HipPos(int side)
    {
        Vector2 o = hipOffset;
        o.x *= side == 0 ? -1f : 1f;
        return LocalPoint(waist, o, false);
    }

    public Vector2 HipJointPos(int side)
    {
        var joint = thigh[side].GetComponent<HingeJoint2D>();
        return joint && joint.connectedBody ? LocalPoint(joint.connectedBody, joint.connectedAnchor, false) : HipPos(side);
    }

    public Vector2 HipJointOffset(int side)
    {
        var joint = thigh[side].GetComponent<HingeJoint2D>();
        return joint ? joint.connectedAnchor : hipOffset;
    }

    public Vector2 ShoulderPos(int side)
    {
        // Оба плеча в одной точке, вперёд по взгляду (side не важен — вид сбоку).
        return LocalPoint(torso, shoulderOffset, true);
    }

    // ---------- разворот ----------

    // Здесь мы СОЗНАТЕЛЬНО расходимся с оригиналом. Их Ragdoll.Flip зеркалит
    // скелет за один кадр — позиции, углы, скорости, пределы суставов; это
    // рывок, а на лестнице телепортированные в плиту лимбы выбрасывает вместе
    // с капсулой. Поэтому сторона у нас дробная (Facing): цели конечностей
    // считаются по ней, пределы суставов ПЕРЕТЕКАЮТ в зеркальные, а лимбы никто
    // не телепортирует — они сами переезжают силами.
    // Мгновенно переставить весь скелет вместе с капсулой (сюжетные скачки).
    public void Teleport(Vector2 bodyCenter)
    {
        Vector2 d = bodyCenter - body.position;
        body.position = bodyCenter;
        body.linearVelocity = Vector2.zero;
        foreach (var b in limbs)
        {
            if (!b) continue;
            b.position += d;
            b.linearVelocity = Vector2.zero;
            b.angularVelocity = 0f;
        }
        lastFloorY = bodyCenter.y - 1.2f;
    }

    public void FaceDirection(int wanted)
    {
        if (wanted != 0) dir = wanted;
    }

    // Раз за физический кадр, из контроллера (порядок Awake между компонентами
    // не гарантирован).
    public void UpdateFacing(float dt)
    {
        Facing = Mathf.MoveTowards(Facing, dir, dt / Mathf.Max(0.01f, flipTime) * 2f);
        ApplyShoulders();

        float t = (1f - Facing) * 0.5f;      // 0 — смотрим вправо, 1 — влево
        for (int i = 0; i < joints.Count; i++)
        {
            var j = joints[i];
            if (!j) continue;
            var b = baseLimits[i];
            j.limits = new JointAngleLimits2D
            {
                min = Mathf.Lerp(b.min, -b.max, t),
                max = Mathf.Lerp(b.max, -b.min, t)
            };
        }
    }

    // ---------- пол ----------

    // Фолбэк на последний уровень обязателен: без него цель уезжает вниз и
    // персонаж утаскивает себя сквозь пол.
    // Нормаль пола под ногами — по ней контроллер ведёт движение вдоль склона.
    public Vector2 FloorNormal { get; private set; } = Vector2.up;

    // Коллайдеры, которые луч пола обязан пропускать: Physics2D.IgnoreCollision
    // действует на контакты, но НЕ на лучи. Без этого марш, прозрачный для
    // игрока, всё равно считался бы «полом», а плита потолка, сквозь которую
    // он лезет, — тоже. Заполняет Stairs.SetSolid.
    readonly HashSet<Collider2D> floorIgnored = new HashSet<Collider2D>();

    public void SetFloorIgnored(Collider2D c, bool ignored)
    {
        if (ignored) floorIgnored.Add(c);
        else floorIgnored.Remove(c);
    }

    int FloorMask
    {
        get
        {
            // Лимбы мимо: они физичные и стоят на полу сами, но «полом»
            // персонажа считает капсула, а не собственная нога под лучом.
            // Предметы мимо по той же причине, что и раньше: раз они физически
            // не касаются игрока, встать на лежащий ящик нельзя.
            int mask = ~0;
            if (body && body.gameObject.layer != 0) mask &= ~(1 << body.gameObject.layer);
            if (limbLayer != 0) mask &= ~(1 << limbLayer);
            if (itemLayer >= 0) mask &= ~(1 << itemLayer);
            return mask;
        }
    }

    bool SkipFloorHit(RaycastHit2D hit)
    {
        // Луч стартует ВНУТРИ капсулы, поэтому первым хитом будет она сама.
        if (!hit.collider || hit.collider.attachedRigidbody == body
            || hit.collider.isTrigger || floorIgnored.Contains(hit.collider)) return true;

        // Сетчатый пол над ногами (стоим на лестнице под ним) полом не считается:
        // он односторонний, снизу его проходят насквозь.
        if (hit.collider.GetComponent<StairHatch>() && hit.point.y > body.position.y - 1.2f + 0.25f) return true;
        return false;
    }

    public float FloorY(out bool found)
    {
        var hits = Physics2D.RaycastAll(body.position + Vector2.up * 0.3f, Vector2.down, 12f, FloorMask);
        foreach (var hit in hits)
        {
            if (SkipFloorHit(hit)) continue;
            lastFloorY = hit.point.y;
            FloorNormal = hit.normal;
            found = true;
            return lastFloorY;
        }
        found = false;
        return lastFloorY;
    }

    // Высота пола под произвольным X (для стопы, вынесенной вперёд на склоне:
    // там поверхность выше, чем под капсулой, и цель стопы «по полу капсулы»
    // оказывалась бы внутри плиты, а стопа теперь физичная и упёрлась бы в неё).
    public float FloorAt(float x, float fallback)
    {
        var hits = Physics2D.RaycastAll(new Vector2(x, body.position.y + 0.3f), Vector2.down, 12f, FloorMask);
        foreach (var hit in hits)
        {
            if (SkipFloorHit(hit)) continue;
            return hit.point.y;
        }
        return fallback;
    }

    // Страховка от разлёта: если лимб улетел далеко от капсулы — возвращаем.
    public void ClampToBody(float maxDistance)
    {
        foreach (var b in limbs)
        {
            if (!b) continue;
            Vector2 d = b.position - body.position;
            if (d.sqrMagnitude > maxDistance * maxDistance)
                b.position = body.position + d.normalized * maxDistance;
        }
    }
}
