using UnityEngine;
using UnityEngine.InputSystem;

// Управляемая физическая походка. На ровном полу шаг следует пройденному пути.
// На лестнице контактный цикл переносит стопу и затем вес на новую опору.
// Корпус связан со скелетом физически; силы мышц ограничены, после приземления
// жёсткость позы восстанавливается постепенно.
[RequireComponent(typeof(Ragdoll2D))]
public class HumanoidAnimController : MonoBehaviour
{
    // Скорость и длина шага связаны: за полцикла (2*StepSize.x пути) нога должна
    // успеть перенестись. Слишком быстро при коротком шаге — нога физически не
    // догоняет, остаётся позади, и походка читается как «задом наперёд».
    // Поэтому у бега свой, более широкий шаг, а не просто увеличенная скорость.
    // Прыжка нет намеренно — как в оригинале.
    [Header("Движение")]
    public float walkSpeed = 2.0f;
    public float runSpeed = 3.4f;
    public float backwardsSpeedMultiplier = 0.55f;  // спиной вперёд — медленнее
    public float acceleration = 30f;
    public float runBlendTime = 0.25f;          // за сколько походка переходит в бег
    public float cycleSpeed = 1f;               // множитель темпа шага

    // Куда повёрнут корпус, решает КУРСОР, а не направление ходьбы: можно идти
    // спиной, не отворачиваясь. Мёртвая зона нужна, чтобы у самого персонажа
    // курсор не щёлкал стороной туда-сюда — разворот зеркалит весь скелет.
    [Header("Взгляд")]
    public bool faceMouse = true;
    public bool controlledExternally; // NPC получают только сценарный ввод.
    public float faceDeadzone = 0.3f;

    // Прыжка нет, поэтому лестничные марши — единственный способ сменить ярус.
    // Марш — настоящая твёрдая плита, персонаж идёт по ней обычной физикой
    // (A/D). W рядом с маршем делает его твёрдым для игрока, и пока стоишь на
    // нём — он остаётся твёрдым; S — провалиться сквозь. См. Stairs.cs.
    [Header("Лестницы")]
    public float stairsEngageMargin = 0.5f;     // с какого расстояния перед подножием W «вооружает» марш
    public float stairsFeetBelow = 0.15f;       // насколько ниже ступеней могут быть ноги, чтобы W сработал
    public float stairsFeetAbove = 1.2f;        // насколько выше ступеней
    public float stairsStayBelow = 0.5f;        // допуск «ещё стою на марше» вниз
    public float stairsStayAbove = 1.2f;        // и вверх
    [Range(1f, 3f)] public float stairTempo = 1.8f;
    [Range(1f, 2f)] public float stairAscentSpeedMultiplier = 1.25f;
    public bool physicalStairSupport = true;
    public bool physicalFootFriction = true;

    [Header("Наклон")]
    public float maxSlopeAngle = 55f;
    public float slopeStickForce = 12f;         // прижим к склону, чтобы не отрывало на переломах

    // Высоты чуть НИЖЕ, чем собран скелет: ноги должны стоять с лёгким сгибом
    // в колене. Если тянуть таз на всю длину ноги, IK упирается в предел и
    // персонаж идёт на прямых ходулях.
    [Header("Осанка — высота над полом")]
    public float waistPosition = 1.29f;
    public float torsoPosition = 1.84f;
    public float headPosition = 2.47f;
    // В покое ноги почти прямые: таз поднимается на standLift (сгиб в колене ~20°
    // вместо ~45° на ходу). Без этого стоящий персонаж выглядел присевшим.
    public float standLift = 0.12f;
    public float standBlendSpeed = 3f;

    [Header("Осанка — углы и наклон")]
    public float waistAngle = 0f;
    public float torsoAngle = 0f;              // 0 = прямая спина
    public float headAngle = 0f;
    public float torsoLeanAmount = 0.06f;      // СДВИГ вперёд при ходьбе, не угол
    public float runTorsoLeanAmount = 0.16f;   // на бегу корпус уходит вперёд сильнее
    public float headLeanAmount = 0.04f;

    [Header("Силы удержания")]
    public float torsoMoveStrength = 15f;
    public float headMoveStrength = 12f;
    public float torsoTorque = 25f;
    public float headTorque = 25f;
    public float limbResponsiveness = 0.6f;    // 1 = жёстко ведём, 0.3 = мягко

    // X — насколько далеко уходит стопа вперёд/назад. Y — насколько высоко
    // поднимается стопа в фазе переноса.
    [Header("Шаг")]
    public Vector2 stepSize = new Vector2(0.50f, 0.04f);
    public Vector2 runStepSize = new Vector2(0.72f, 0.07f);
    public float legStraightness = 0.98f;      // используется только когда нога висит в воздухе (не на земле)
    public float footMoveStrength = 28f;
    public float footAngle = 0f;
    public float footTorque = 10f;
    public float legTorque = 35f;              // сила доворота бедра/голени по IK
    public float footHeight = 0.06f;           // от центра стопы до лодыжки
    public float handHeight = 0.08f;           // от центра кисти до запястья

    [Header("Подъём тела на шаге")]
    public float stepLiftAmount = 0.05f;
    public float runStepLiftMultiplier = 1.8f;
    public float stepLiftOffset = 0.5f;
    public float stepLiftFrequency = 2f;
    public float stepLiftHeadMultiplier = 1f;

    [Header("Руки")]
    public float handPosition = 1.2f;          // высота кистей над полом в покое
    public Vector2 handMoveAmount = new Vector2(0.30f, 0.10f);
    public float runHandMoveAmount = 0.48f;    // на бегу руки машут шире
    public float handMoveStrength = 12f;
    public float armTorque = 18f;

    // Куда тянуть правую кисть вместо махов. Ставит HandInventory, когда в руке
    // предмет; null — рука свободна и качается.
    [System.NonSerialized] public Vector2? rightHandTarget;

    [Header("Отладка — щёлкать можно прямо в Play")]
    public bool driveTorso = true;
    public bool driveLegs = true;
    public bool driveArms = true;

    Ragdoll2D ragdoll;
    Rigidbody2D body;
    float walkPos;
    bool onGround;
    float standBlend = 1f;   // 1 — стоит (ноги прямее), 0 — идёт
    float runBlend;    // 0 — шагом, 1 — бегом; всё остальное смешивается по нему
    Vector2 gaitStep;
    float gaitDirection = 1f;
    float slopeGait;
    Vector2 previousBodyPosition;
    bool feetInitialized;
    StairSupportGait stairSupport;
    public bool PhysicalStairSupportActive => stairSupport != null && stairSupport.Active;
    public string StairSupportPhase => stairSupport == null ? "Off" : stairSupport.Active ? stairSupport.Phase.ToString() : "Off";
    public int StairSupportSteps => stairSupport == null ? 0 : stairSupport.CompletedSteps;
    public int StairSupportLeg => stairSupport == null ? -1 : stairSupport.SupportLeg;
    float recovery = 1f;
    bool previouslyGrounded;
    public string PhysicalState => !onGround ? "Falling" : recovery < 1f ? "Recovering" : PhysicalStairSupportActive ? "Stairs" : "Grounded";

    // Текущие параметры походки — смесь «шагом» и «бегом».
    float CurSpeed => Mathf.Lerp(walkSpeed, runSpeed, runBlend);
    Vector2 CurStep => Vector2.Lerp(stepSize, runStepSize, runBlend);
    float CurHandSwing => Mathf.Lerp(handMoveAmount.x, runHandMoveAmount, runBlend);
    float CurLean => Mathf.Lerp(torsoLeanAmount, runTorsoLeanAmount, runBlend);
    float CurStepLift => stepLiftAmount * Mathf.Lerp(1f, runStepLiftMultiplier, runBlend);

    void Awake()
    {
        ragdoll = GetComponent<Ragdoll2D>();
        body = transform.Find("Collider").GetComponent<Rigidbody2D>();
        stairSupport = new StairSupportGait(ragdoll, body);
    }

    void OnDisable()
    {
        stairSupport?.Release();
        freeDescent = null;
        if (ragdoll) ragdoll.SetStairClearance(false);
        if (body && defaultGravity >= 0f) body.gravityScale = defaultGravity;
    }

    // Все марши по умолчанию прозрачны для игрока. В Start, а не в Awake:
    // нужны уже готовые коллайдеры и AllColliders у Ragdoll2D.
    void Start()
    {
        foreach (var s in FindObjectsByType<Stairs>(FindObjectsInactive.Exclude))
            s.SetSolid(ragdoll, false);     // дальше UpdateStairs сам решает, где марш твёрдый
    }

    // Ставит HandInventory, пока открыта панель чтения: персонаж стоит.
    [System.NonSerialized] public bool inputLocked;
    // Сюжетные сцены ведут игрока сами: externalInput — «нажатые» A/D/W/S,
    // forcedFacing — куда смотреть вместо курсора (0 — курсор как обычно).
    [System.NonSerialized] public Vector2? externalInput;
    // Mouse routes distinguish crossing the upper grating from entering a descent.
    [System.NonSerialized] public bool? externalStairDescent;
    [System.NonSerialized] public int forcedFacing;
    [System.NonSerialized] public bool externalRun;

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // --- 1. ввод и капсула ---
        float h = 0f, v = 0f;
        bool wantRun = false;
        var k = Keyboard.current;
        if (k != null && !controlledExternally)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) h -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) h += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) v -= 1f;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) v += 1f;
            wantRun = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
        }
        if (inputLocked) { h = 0f; v = 0f; wantRun = false; }
        if (externalRun) wantRun = true;
        // Внешний ввод (сюжетные сцены, автотесты) главнее клавиатуры и заморозки.
        if (externalInput.HasValue) { h = externalInput.Value.x; v = externalInput.Value.y; }

        // --- 2. лестница, пол и разворот ---
        // Лестница ДО пола: она меняет, что луч пола считает полом.
        UpdateStairs(v);
        UpdateGratings(v);
        float floor = ragdoll.FloorY(out _);
        onGround = body.position.y - bodyBottomOffset <= floor + 0.28f
            || (ragdoll.FeetSupported && body.position.y - bodyBottomOffset < floor + 1.2f);
        if (onGround && !previouslyGrounded) { recovery = 0f; feetInitialized = false; }
        previouslyGrounded = onGround;
        recovery = Mathf.MoveTowards(recovery, onGround ? 1f : 0.25f, dt * 3f);

        ragdoll.FaceDirection(WantedFacing(h));
        ragdoll.UpdateFacing(dt);
        int dir = ragdoll.dir;           // куда хотим смотреть (для логики «спиной»)
        float fac = ragdoll.Facing;      // где корпус сейчас (для целей конечностей)

        // Идём спиной вперёд, если тянем в сторону, обратную взгляду.
        bool moving = Mathf.Abs(h) > 0.01f;
        bool backwards = moving && Mathf.Sign(h) != dir;

        // Переход шаг→бег плавный: скорость, шаг, наклон и мах рук едут вместе,
        // иначе походка меняется рывком на одном кадре. Спиной не бегают.
        bool running = wantRun && moving && !backwards && onGround;
        runBlend = Mathf.MoveTowards(runBlend, running ? 1f : 0f,
                                     dt / Mathf.Max(0.01f, runBlendTime));

        float speed = CurSpeed * (backwards ? backwardsSpeedMultiplier : 1f);

        // Марш — обычная твёрдая наклонная поверхность: по нему идут той же
        // ходьбой, что и по полу (ApplyMovement ведёт тело вдоль склона).
        float vx = ApplyMovement(h * speed, dt);
        ragdoll.SetPhysicalMode(stairSupport.Active || (!onGround && !FreeStairDescentActive));
        ragdoll.MuscleStrength = stairSupport.Active ? 1f : Mathf.Lerp(0.35f, 1f, recovery);

        float movement = Mathf.Clamp01(Mathf.Abs(vx) / Mathf.Max(0.01f, speed));

        float travelDirection = Mathf.Abs(vx) > 0.05f ? Mathf.Sign(vx) : gaitDirection;
        if (!feetInitialized || (body.position - previousBodyPosition).sqrMagnitude > 1f
            || (movement > 0.05f && travelDirection != gaitDirection))
        {
            for (int i = 0; i < 2; i++)
            {
                plantedX[i] = ragdoll.foot[i].position.x;
                wasSwing[i] = false;
            }
            feetInitialized = true;
        }
        previousBodyPosition = body.position;
        gaitDirection = travelDirection;
        slopeGait = onGround ? Mathf.InverseLerp(4f, 30f, Vector2.Angle(ragdoll.FloorNormal, Vector2.up)) : 0f;
        gaitStep = CurStep;
        if (backwards) gaitStep.x *= 0.65f;
        gaitStep = Vector2.Lerp(gaitStep,
            new Vector2(Mathf.Min(gaitStep.x, 0.30f), Mathf.Max(gaitStep.y, 0.20f)), slopeGait);

        // Фаза от ПУТИ: за полцикла (pi) тело проходит ровно два StepSize.x,
        // поэтому опорная стопа стоит там, где её поставили, и не скребёт.
        walkPos += Mathf.Abs(vx) * dt * (Mathf.PI / Mathf.Max(0.05f, 2f * gaitStep.x)) * cycleSpeed;

        float lift = Mathf.Sin(walkPos * stepLiftFrequency + stepLiftOffset * Mathf.PI)
                     * CurStepLift * movement;
        standBlend = Mathf.MoveTowards(standBlend, movement < 0.05f && onGround && !stairSupport.Active && !FreeStairDescentActive ? 1f : 0f, dt * standBlendSpeed);
        lift = stairSupport.Active ? -0.04f : lift + standLift * Mathf.SmoothStep(0f, 1f, standBlend);

        float cx = body.position.x;
        float poseFloor = onGround ? floor : body.position.y - bodyBottomOffset;
        if (stairSupport.Active) { cx = ragdoll.waist.position.x; poseFloor = ragdoll.waist.position.y - waistPosition; lift = 0f; }

        // --- 3. корпус ---
        if (driveTorso)
        {
            // Наклон — по направлению ДВИЖЕНИЯ, а не взгляда: шагая спиной,
            // корпус отклоняется назад, а не вперёд по курсору.
            float moveSign = Mathf.Clamp(vx / Mathf.Max(0.01f, speed), -1f, 1f);
            float lean = CurLean * moveSign;
            float hLean = headLeanAmount * moveSign;
            if (backwards) { lean *= 0.4f; hLean *= 0.4f; }     // спиной корпус почти не откидываем
            if (stairSupport.Active)
            {
                lean = Mathf.Sign(h) * (moving ? 0.12f : 0f);
                hLean = lean * 0.5f;
            }

            if (!stairSupport.Active)
                MoveLimb(ragdoll.waist, new Vector2(cx, poseFloor + waistPosition + lift), torsoMoveStrength, BodyVel);
            MoveLimb(ragdoll.torso, new Vector2(cx + lean, poseFloor + torsoPosition + lift), torsoMoveStrength, BodyVel);
            MoveLimb(ragdoll.head, new Vector2(cx + lean + hLean,
                     poseFloor + headPosition + lift * stepLiftHeadMultiplier), headMoveStrength, BodyVel);

            ragdoll.SmoothRotate(ragdoll.waist, waistAngle * fac, torsoTorque * recovery);
            float stairLean = stairSupport.Active && moving ? -Mathf.Sign(h) * 6f : 0f;
            ragdoll.SmoothRotate(ragdoll.torso, torsoAngle * fac + stairLean, torsoTorque);
            ragdoll.SmoothRotate(ragdoll.head, headAngle * fac, headTorque);
        }

        // --- 4. ноги ---
        if (driveLegs)
        {
            if (onGround)
            {
                Leg(0, walkPos, floor, movement);
                Leg(1, walkPos + Mathf.PI, floor, movement);
            }
            else
            {
                // В воздухе шаг-цикла нет: ноги просто висят прямыми под тазом.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 hip = ragdoll.HipPos(i);
                    Vector2 ankle = hip + Ragdoll2D.DirOf(5f * fac) * LegReach;
                    ragdoll.TwoBoneIK(ragdoll.thigh[i], ragdoll.leg[i], hip, ankle,
                                      ragdoll.thighLength, ragdoll.legLength, true, legTorque);
                    MoveLimb(ragdoll.foot[i], ankle - Vector2.up * footHeight, footMoveStrength * 0.5f);
                    ragdoll.SmoothRotate(ragdoll.foot[i], footAngle * fac, footTorque);
                }
            }
        }

        // --- 5. руки ---
        if (driveArms)
        {
            Arm(0, walkPos + Mathf.PI, poseFloor, movement);
            Arm(1, walkPos, poseFloor, movement);
        }

        ragdoll.ClampToBody(3f);
    }

    // Низ капсулы относительно её центра — считаем один раз по коллайдеру.
    float _bottom = float.NaN;
    float bodyBottomOffset
    {
        get
        {
            if (float.IsNaN(_bottom))
            {
                var cap = body.GetComponent<CapsuleCollider2D>();
                _bottom = cap ? cap.size.y * 0.5f - cap.offset.y : 1.2f;
            }
            return _bottom;
        }
    }

    // ---------- лестницы и решётки ----------

    bool sLatch;          // S, которой провалились сквозь решётку, ещё не считается командой «слезть с марша»
    Stairs engaged;       // марш, на котором стоим (или который «вооружили» по W) — для тестов и отладки

    public Stairs EngagedStairs => engaged;
    Stairs freeDescent;
    public bool FreeStairDescentActive => freeDescent;

    bool InDescentRange(Stairs s, Vector2 feet)
    {
        return s && !s.StateFor(ragdoll).dropped && feet.x >= s.MinX - 0.35f && feet.x <= s.MaxX + 0.35f
            && Mathf.Abs(feet.y - s.SurfaceYAt(feet.x)) < 0.8f
            && ((feet.x - s.bottom.x) * s.Ascend > 0.1f || feet.y > s.bottom.y + 0.3f);
    }

    // (раньше StairsTrigger сообщал «рядом с маршем»; теперь контроллер сам смотрит
    // на все марши — методы оставлены, чтобы не ломать компонент на капсуле)
    public void SetStairs(Stairs s) { }
    public void ClearStairs(Stairs s) { }

    // Правила (подробно — Stairs.cs):
    //   * марш ВСЕГДА твёрдый и сам подхватывает — кроме нижнего этажа, где он
    //     начинается: там прозрачен, пока не нажмёшь W у подножия СПЕРЕДИ;
    //   * S на склоне — слезть (марш прозрачен, падаешь на пол ниже).
    void UpdateStairs(float v)
    {
        Vector2 feet = new Vector2(body.position.x, body.position.y - bodyBottomOffset);
        if (freeDescent && !InDescentRange(freeDescent, feet)) freeDescent = null;
        Stairs current = null;
        if (v >= -0.01f) sLatch = false;     // S отпущена — снова можно слезать

        foreach (var s in Stairs.All)
        {
            if (!s) continue;
            var state = s.StateFor(ragdoll);
            s.TrackSides(ragdoll, feet);

            bool atBottom = s.AtBottomLevel(feet);
            bool onRamp = s.OnRamp(feet);

            // «Вооружение» по W: только на нижнем этаже, спереди от подножия.
            if (atBottom)
            {
                if (v > 0.01f && s.CanMount(ragdoll, feet, stairsEngageMargin)) state.armed = true;
                else if (state.armed && (v < -0.01f || !s.NearFoot(feet, 1.0f))) state.armed = false;
            }
            else state.armed = false;

            // S на склоне — слезть.
            if (onRamp && v < -0.01f && !sLatch && !state.dropped) { state.dropped = true; state.droppedAt = Time.time; }
            if (state.dropped)
            {
                // Прозрачен, пока не приземлимся на пол ниже (или не уйдём в сторону):
                // раньше марш возвращался твёрдым посреди падения и зажимал тело внутри.
                bool farAside = feet.x < s.MinX - 1.5f || feet.x > s.MaxX + 1.5f;
                if (atBottom || farAside || Time.time - state.droppedAt > 8f) state.dropped = false;
            }

            bool committed = (stairSupport != null && stairSupport.Active && stairSupport.CurrentStairs == s) || freeDescent == s;
            bool wantSolid = !state.dropped && (state.armed || !atBottom || committed);
            if (wantSolid != state.solid) s.SetSolid(ragdoll, wantSolid);

            bool upperEntry = state.solid && !state.dropped && !atBottom
                && feet.x >= s.MinX - 0.25f && feet.x <= s.MaxX + 0.25f
                && Mathf.Abs(feet.y - s.SurfaceYAt(feet.x)) < 0.5f;
            // По решётке можно пройти мимо. Вход сверху — по S либо уже ниже палубы.
            upperEntry &= committed || v < -0.01f || feet.y < s.top.y - 0.1f;
            if (onRamp || state.armed || upperEntry || (committed && !state.dropped)) current = s;
        }
        engaged = current;
    }

    // Сетчатый пол в проёмах: S, пока стоишь на нём, — провалиться вниз.
    readonly System.Collections.Generic.List<StairHatch> droppedHatches = new System.Collections.Generic.List<StairHatch>();

    void UpdateGratings(float v)
    {
        Vector2 feet = new Vector2(body.position.x, body.position.y - bodyBottomOffset);

        // Проверяем габариты всех конечностей: руки и голова тоже проходят проём.
        var capB = body.GetComponent<Collider2D>().bounds;
        foreach (var c in ragdoll.AllColliders) if (c) capB.Encapsulate(c.bounds);
        capB.Expand(new Vector3(0.15f, 0.15f, 0f));

        bool descending = freeDescent;
        if (v < -0.01f || descending)
        {
            foreach (var h in StairHatch.All)
            {
                if (!h || h.StateFor(ragdoll).dropping) continue;
                var bnd = h.Bounds;
                if (v >= -0.01f && Mathf.Abs(bnd.max.y - freeDescent.top.y) > 0.5f) continue;
                if (!descending && (feet.x < bnd.min.x - 0.15f || feet.x > bnd.max.x + 0.15f)) continue;
                if (!capB.Intersects(bnd)) continue;
                h.SetDropping(ragdoll, true);
                droppedHatches.Add(h);
                // «Защёлка» S нужна, только если стоял НА решётке (чтобы эта же S не слезла и с марша).
                if (feet.y >= bnd.max.y - 0.2f) sLatch = true;
            }
        }

        // «Эластично»: пока тело хоть немного пересекается с решёткой, коллизию не возвращаем —
        // иначе можно застрять в ней. Возвращаем, когда вышли целиком (или отошли в сторону).
        for (int i = droppedHatches.Count - 1; i >= 0; i--)
        {
            var h = droppedHatches[i];
            if (!h) { droppedHatches.RemoveAt(i); continue; }
            var bnd = h.Bounds;
            bool overlapping = capB.Intersects(bnd);
            bool left = feet.x < bnd.min.x - 0.6f || feet.x > bnd.max.x + 0.6f;
            if (!overlapping && (Time.time - h.StateFor(ragdoll).droppedAt > 0.2f || left))
            {
                h.SetDropping(ragdoll, false);
                droppedHatches.RemoveAt(i);
            }
        }
    }

    // ---------- движение по склону ----------

    float defaultGravity = -1f;
    readonly ContactPoint2D[] contacts = new ContactPoint2D[8];

    // Прыжка нет, поэтому наверх ведут только лестничные марши — а марш это
    // наклонная поверхность под 47°. Просто задавать горизонтальную скорость
    // здесь нельзя: гравитация стаскивает капсулу вниз быстрее, чем она
    // взбирается. Поэтому на склоне ведём тело ВДОЛЬ поверхности и отключаем
    // гравитацию, подменяя её прижимом к склону.
    //
    // Возвращает горизонтальную скорость — по ней считается шаг-цикл.
    float ApplyMovement(float targetSpeed, float dt)
    {
        if (defaultGravity < 0f) defaultGravity = body.gravityScale;
        if (stairSupport == null) stairSupport = new StairSupportGait(ragdoll, body);
        bool supported = stairSupport.Active;
        Stairs supportStairs = engaged ? engaged : freeDescent ? freeDescent : stairSupport.CurrentStairs;
        Vector2 feet = body.position - Vector2.up * bodyBottomOffset;
        bool keepDescent = freeDescent == supportStairs && Mathf.Abs(targetSpeed) <= 0.05f;
        freeDescent = externalStairDescent!=false && supportStairs && supportStairs.IsSolid(ragdoll) && InDescentRange(supportStairs, feet)
            && (targetSpeed * supportStairs.Ascend < -0.05f || keepDescent) ? supportStairs : null;
        if (stairSupport.Tick(physicalStairSupport && !freeDescent ? supportStairs : null, onGround,
                             targetSpeed, dt, bodyBottomOffset, footHeight, defaultGravity))
            return body.linearVelocity.x;
        if (supported) feetInitialized = false;

        // Нормаль берём не только из луча под центром: у подножия марша под
        // центром ещё ровная площадка, а капсула уже упирается в склон. Самый
        // крутой «земной» контакт (не круче maxSlopeAngle) тоже считается полом.
        Vector2 n = ragdoll.FloorNormal;
        float slope = Vector2.Angle(n, Vector2.up);
        int count = body.GetContacts(contacts);
        for (int i = 0; i < count; i++)
        {
            if (contacts[i].collider.isTrigger) continue;
            float a = Vector2.Angle(contacts[i].normal, Vector2.up);
            if (a > slope && a <= maxSlopeAngle) { slope = a; n = contacts[i].normal; }
        }
        bool onSlope = onGround && slope > 3f && slope <= maxSlopeAngle;

        if (!onSlope)
        {
            body.gravityScale = defaultGravity;
            float vx = Mathf.MoveTowards(body.linearVelocity.x, targetSpeed, acceleration * dt);
            if (onGround)
            {
                body.linearVelocity = new Vector2(vx, body.linearVelocity.y);
                return vx;
            }
            body.AddForce(Vector2.right * ((vx - body.linearVelocity.x) / dt * ragdoll.TotalMass), ForceMode2D.Force);
            return body.linearVelocity.x;
        }

        // Касательная к склону, направленная вправо.
        Vector2 tangent = new Vector2(n.y, -n.x);
        if (tangent.x < 0f) tangent = -tangent;

        body.gravityScale = 0f;
        float cur = Vector2.Dot(body.linearVelocity, tangent);
        cur = Mathf.MoveTowards(cur, targetSpeed, acceleration * dt);

        // Небольшой прижим к поверхности: на переломе (низ марша, край площадки)
        // тело иначе отрывается и начинает подпрыгивать.
        Vector2 vel = tangent * cur - n * slopeStickForce * dt;
        body.linearVelocity = vel;
        return vel.x;
    }

    // Сторона, в которую должен быть развёрнут корпус. Мышь главнее ходьбы;
    // без мыши (или с выключенным faceMouse) поворачиваемся по движению.
    int WantedFacing(float h)
    {
        if (forcedFacing != 0) return forcedFacing;
        if (!controlledExternally && faceMouse && Mouse.current != null && CameraFollow2D.CursorInGame())
        {
            var cam = Camera.main;
            if (cam)
            {
                Vector2 p = Mouse.current.position.ReadValue();
                Vector3 world = cam.ScreenToWorldPoint(
                    new Vector3(p.x, p.y, Mathf.Abs(cam.transform.position.z)));
                float dx = world.x - body.position.x;
                if (Mathf.Abs(dx) > faceDeadzone) return dx > 0f ? 1 : -1;
                return ragdoll.dir;                       // курсор у самого тела — не дёргаемся
            }
        }
        return Mathf.Abs(h) > 0.01f ? (int)Mathf.Sign(h) : ragdoll.dir;
    }

    void MoveLimb(Rigidbody2D b, Vector2 target, float force, Vector2 targetVelocity = default)
        => ragdoll.MoveLimb(b, target, force, limbResponsiveness, targetVelocity);

    // Скорость, с которой едут цели, привязанные к телу.
    // Включая вертикаль: при падении и на склоне конечности едут вместе с телом, а не
    // отстают («вываливание» при провале через решётку).
    Vector2 BodyVel => new Vector2(body.linearVelocity.x, Mathf.Clamp(body.linearVelocity.y, -10f, 10f));

    // Вытянутая длина конечности: чуть меньше суммы звеньев, чтобы IK не
    // упирался в свой предел и сустав не дрожал на пределе. Используется
    // только когда нога/рука не ставится на цель у земли (в воздухе, или
    // рука держит предмет) — на ходьбе колено/локоть гнутся сами, по IK.
    float LegReach => (ragdoll.thighLength + ragdoll.legLength) * legStraightness;
    float ArmReach => (ragdoll.armLength + ragdoll.forearmLength) * legStraightness;

    // Опорная стопа должна стоять НЕПОДВИЖНО В МИРЕ. Если вести её
    // относительно тела, она скребёт по полу и тормозит движение —
    // это и был их главный источник бага со сносом персонажа.
    readonly float[] plantedX = new float[2];
    readonly bool[] wasSwing = { true, true };

    // Одна нога. Цель стопы — точка У ЗЕМЛИ (не на дуге от бедра), поэтому
    // колено гнётся само — IK решает его угол по реальному расстоянию
    // бедро-лодыжка, как их FootIK. В фазе опоры стопа держится в
    // запомненной точке касания (plantedX), в фазе переноса едет к точке
    // следующей постановки.
    void Leg(int i, float phase, float floor, float movement)
    {
        if (stairSupport.Active)
        {
            stairSupport.DriveLeg(i, legTorque, footMoveStrength, limbResponsiveness);
            return;
        }
        float dir = ragdoll.Facing;
        Vector2 step = gaitStep;
        float c = Mathf.Cos(phase);
        float lift = Mathf.Max(0f, c) * step.y * movement;
        bool swing = lift > 0.001f;

        float cx = body.position.x;
        float tx;
        if (swing)
        {
            if (!wasSwing[i]) { plantedX[i] = ragdoll.foot[i].position.x; wasSwing[i] = true; }
            float landing = cx + step.x * gaitDirection * movement;
            float u = (Mathf.Sin(phase) + 1f) * 0.5f;     // 0 в начале переноса, 1 в конце
            tx = Mathf.Lerp(plantedX[i], landing, u);
        }
        else
        {
            if (wasSwing[i]) { plantedX[i] = ragdoll.foot[i].position.x; wasSwing[i] = false; }
            // Стоим на месте — ноги плавно сходятся под таз.
            if (movement < 0.05f)
                plantedX[i] = Mathf.Lerp(plantedX[i], cx + ragdoll.hipOffset.x * (i == 0 ? -1f : 1f),
                                          Time.fixedDeltaTime * 6f);
            tx = plantedX[i];
        }

        // Пол берём под самой стопой, не под капсулой: на марше поверхность
        // впереди выше, и цель «по полу капсулы» лежала бы внутри плиты, а
        // стопа физичная — упёрлась бы в неё и боролась с IK.
        float groundAtFoot = ragdoll.FloorAt(tx, floor);
        Vector2 target = new Vector2(tx, groundAtFoot + footHeight + lift);
        Vector2 hip = ragdoll.HipPos(i);
        Vector2 ankle = target + Vector2.up * footHeight;

        // В покое ноги держим жёстче, а стопу тянем слабо и прямо под голень:
        // иначе она, притянутая к точке шага, становится на ребро (упирается в
        // предел голеностопа), подпирает лодыжку, и колени гнутся — «полуприсед».
        float stand = swing ? 0f : Mathf.SmoothStep(0f, 1f, standBlend);
        float torque = legTorque * Mathf.Lerp(1f, 2.5f, stand);

        // Колено вперёд — у ОБЕИХ ног одинаково (вид сбоку зеркалить нельзя).
        ragdoll.TwoBoneIK(ragdoll.thigh[i], ragdoll.leg[i], hip, ankle,
                          ragdoll.thighLength, ragdoll.legLength, true, torque);

        if (stand > 0f)
        {
            Vector2 shinEnd = ragdoll.LocalPoint(ragdoll.leg[i], new Vector2(0f, -ragdoll.legLength * 0.5f), false);
            target.x = Mathf.Lerp(target.x, shinEnd.x, stand);
        }

        // Опорная стопа стоит в мире (цель неподвижна), переносимая обгоняет
        // тело — отсюда упреждение, иначе стопа волочится позади при ходьбе.
        Vector2 footVel = swing ? new Vector2(body.linearVelocity.x * 2f, 0f) : Vector2.zero;
        if (swing && slopeGait > 0f)
        {
            float phaseSpeed = Mathf.Abs(body.linearVelocity.x) * Mathf.PI / Mathf.Max(0.05f, 2f * step.x) * cycleSpeed;
            footVel.y = (body.linearVelocity.y * 2f - Mathf.Sin(phase) * phaseSpeed * step.y * movement) * slopeGait;
        }
        MoveLimb(ragdoll.foot[i], target, footMoveStrength * Mathf.Lerp(1f, 0.3f, stand), footVel);
        ragdoll.SmoothRotate(ragdoll.foot[i], footAngle * dir, footTorque * Mathf.Lerp(1f, 3f, stand));
    }

    // Рука качается в противофазе своей ноге, к точке у бедра — локоть тоже
    // гнётся сам через IK, не держится в струну. Если руке задана цель
    // (держит предмет), она тянется туда вместо маха.
    void Arm(int i, float phase, float floor, float movement)
    {
        float dir = ragdoll.Facing;
        Vector2 shoulder = ragdoll.ShoulderPos(i);
        Vector2 wrist;

        if (i == 1 && rightHandTarget.HasValue)
        {
            // Дальше вытянутой руки не дотянуться — цель поджимаем к досягаемости.
            Vector2 d = rightHandTarget.Value - shoulder;
            wrist = shoulder + Vector2.ClampMagnitude(d, ArmReach);
        }
        else
        {
            float hx = Mathf.Sin(phase) * CurHandSwing * movement * dir;
            float hy = Mathf.Abs(Mathf.Cos(phase)) * handMoveAmount.y * movement;
            wrist = new Vector2(shoulder.x + hx, floor + handPosition + hy) + Vector2.up * handHeight;
        }

        // Локоть назад — тоже одинаково у обеих рук.
        ragdoll.TwoBoneIK(ragdoll.arm[i], ragdoll.forearm[i], shoulder, wrist,
                          ragdoll.armLength, ragdoll.forearmLength, false, armTorque);
        MoveLimb(ragdoll.hand[i], wrist - Vector2.up * handHeight, handMoveStrength, BodyVel);
    }
}
