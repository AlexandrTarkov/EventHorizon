using UnityEngine;
using UnityEngine.InputSystem;

// Ходьба по схеме Barotrauma (концепт и имена параметров — их, код наш).
//
// Суть подхода: суставы НЕ крутятся моторами. Вместо этого каждый лимб —
// физическое тело, которое СИЛАМИ тянется к целевой точке, а торсом/головой/
// стопами рулит контроллер:
//   * торс и голова висят на заданной ВЫСОТЕ НАД ЗЕМЛЁЙ (TorsoPosition/HeadPosition)
//     и доворачиваются моментом (TorsoTorque/HeadTorque);
//   * стопы — IK: целевые точки бегут по шаг-циклу (StepSize, CycleSpeed),
//     нога подтягивается к ним (FootMoveStrength) и доворачивается (FootAngle/FootTorque);
//   * тело слегка подбрасывает на шаге (StepLiftAmount/Offset/Frequency);
//   * кисти тянутся к своим точкам в противофазе ногам (HandMoveAmount/HandMoveStrength).
[RequireComponent(typeof(Rigidbody2D))]
public class BaroAnimController : MonoBehaviour
{
    [Header("Движение")]
    public float movementSpeed = 3f;
    public float backwardsMovementMultiplier = 0.75f;
    public float acceleration = 25f;
    public float cycleSpeed = 2.2f;             // как быстро крутится шаг-цикл

    [Header("Осанка — высота над землёй")]
    public float torsoPosition = 1.85f;
    public float headPosition = 2.75f;
    public float torsoMoveStrength = 4f;        // мягкая поддержка, не рвущая шею/таз
    public float headMoveStrength = 0f;         // голову держит шея

    [Header("Осанка — углы")]
    public float torsoAngle = 0f;               // градусы
    public float headAngle = 0f;
    public float torsoTorque = 50f;
    public float headTorque = 50f;
    public float torsoLeanAmount = 0.12f;       // наклон вперёд при ходьбе
    public float headLeanAmount = 0.08f;

    [Header("Шаг (IK стоп)")]
    public Vector2 stepSize = new Vector2(0.38f, 0.22f);
    public float footMoveStrength = 9f;
    public float footAngle = 0f;
    public float footTorque = 12f;
    public float legBendTorque = 3f;
    public float footLiftHorizontalFactor = 0.25f;
    public float hipWidth = 0.1f;

    [Header("Подъём тела на шаге")]
    public float stepLiftAmount = 0.06f;
    public float stepLiftOffset = 0.5f;
    public float stepLiftFrequency = 2f;
    public float stepLiftHeadMultiplier = 1f;

    [Header("Руки")]
    public Vector2 handMoveAmount = new Vector2(0.32f, 0.12f);
    public float handMoveStrength = 4f;
    public float armMoveStrength = 2f;
    public float handPosition = 1.5f;           // высота кистей над землёй

    [Header("Отладка — отключай прямо в Play, чтобы найти виновника")]
    public bool driveTorso = true;
    public bool driveLegs = true;
    public bool driveArms = true;

    [Header("Пределы стабильности")]
    public float maxLimbSpeed = 6f;             // потолок целевой скорости лимба
    public float maxLimbForce = 18f;            // потолок силы на лимб (чтобы не рвать суставы)
    public float maxAngularSpeed = 180f;        // потолок угловой скорости, град/с

    Rigidbody2D col;                            // главный коллайдер-«тело»
    Rigidbody2D torso, head, footL, footR, shinL, shinR, handL, handR, armL, armR;
    float walkPos;                              // фаза шаг-цикла
    float dir = 1f;                             // куда смотрим
    float lastGroundY;

    void Awake()
    {
        col = GetComponent<Rigidbody2D>();
        torso = Find("Torso"); head = Find("Head");
        footL = Find("Foot_L"); footR = Find("Foot_R");
        shinL = Find("Shin_L"); shinR = Find("Shin_R");
        handL = Find("Forearm_L"); handR = Find("Forearm_R");
        armL = Find("UpperArm_L"); armR = Find("UpperArm_R");
        lastGroundY = transform.position.y - 1.9f;

        // Больше итераций решателя — суставы держат крепче и не расползаются.
        Physics2D.velocityIterations = Mathf.Max(Physics2D.velocityIterations, 16);
        Physics2D.positionIterations = Mathf.Max(Physics2D.positionIterations, 8);
    }

    Rigidbody2D Find(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name == n) return t.GetComponent<Rigidbody2D>();
        return null;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // --- ввод и движение главного коллайдера ---
        float h = 0f;
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) h -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) h += 1f;
        }

        // Идём ли задом наперёд — сравниваем с ПРЕДЫДУЩИМ направлением взгляда.
        bool backwards = h != 0f && Mathf.Sign(h) != dir;
        float speed = movementSpeed * (backwards ? backwardsMovementMultiplier : 1f);
        if (Mathf.Abs(h) > 0.01f) dir = Mathf.Sign(h);

        float vx = Mathf.MoveTowards(col.linearVelocity.x, h * speed, acceleration * dt);
        col.linearVelocity = new Vector2(vx, col.linearVelocity.y);

        // --- земля под персонажем ---
        float groundY = GroundY();

        // --- шаг-цикл крутится пропорционально реальной скорости ---
        float moveAmount = Mathf.Clamp01(Mathf.Abs(vx) / Mathf.Max(0.01f, movementSpeed));
        walkPos += dt * cycleSpeed * Mathf.Abs(vx);

        // подъём тела на шаге
        float lift = Mathf.Sin(walkPos * stepLiftFrequency + stepLiftOffset * Mathf.PI)
                     * stepLiftAmount * moveAmount;

        float cx = col.position.x;
        float lean = torsoLeanAmount * moveAmount * dir;

        // --- торс и голова ---
        // Позицию держат САМИ суставы (торс подвешен к капсуле, голова на шее) —
        // тянуть их силой к абсолютной точке нельзя, иначе шарниры растягивает
        // и тело расползается. Силой правим только угол, позицию — мягко подстраховываем.
        if (driveTorso && torso)
        {
            SmoothRotate(torso, torsoAngle - lean * 40f, torsoTorque);
            MoveLimb(torso, new Vector2(cx + lean, groundY + torsoPosition + lift), torsoMoveStrength);
        }
        if (driveTorso && head)
        {
            float hLean = headLeanAmount * moveAmount * dir;
            SmoothRotate(head, headAngle - hLean * 40f, headTorque);
        }

        // --- стопы: IK по шаг-циклу ---
        if (driveLegs)
        {
            Foot(0, footL, shinL, cx, groundY, walkPos, -hipWidth, moveAmount);
            Foot(1, footR, shinR, cx, groundY, walkPos + Mathf.PI, hipWidth, moveAmount);
        }

        // --- кисти: в противофазе ногам ---
        if (driveArms)
        {
            Hand(handL, armL, cx, groundY, walkPos + Mathf.PI, moveAmount, -0.22f);
            Hand(handR, armR, cx, groundY, walkPos, moveAmount, 0.22f);
        }
    }

    // Состояние опоры для каждой стопы.
    readonly float[] plantedX = new float[2];
    readonly bool[] wasSwing = { true, true };

    // Одна нога. КЛЮЧЕВОЕ: в фазе ОПОРЫ стопа стоит неподвижно В МИРЕ.
    // Если вести её относительно тела, она скребёт по полу и трение
    // отталкивает тело назад — именно это и сносило персонажа.
    void Foot(int i, Rigidbody2D foot, Rigidbody2D shin, float cx, float groundY, float phase, float hipX, float moveAmount)
    {
        if (!foot) return;

        float flift = Mathf.Max(0f, Mathf.Cos(phase)) * stepSize.y * moveAmount;
        bool swing = flift > 0.001f;

        float tx;
        if (swing)
        {
            // Перенос: целимся вперёд, в точку следующей постановки.
            tx = cx + hipX * dir + (stepSize.x + flift * footLiftHorizontalFactor) * moveAmount * dir;
            wasSwing[i] = true;
        }
        else
        {
            // Опора: запоминаем место касания и держим стопу там же.
            if (wasSwing[i]) { plantedX[i] = foot.position.x; wasSwing[i] = false; }
            tx = plantedX[i];
        }

        Vector2 target = new Vector2(tx, groundY + 0.06f + flift);
        MoveLimb(foot, target, footMoveStrength);
        SmoothRotate(foot, footAngle, footTorque);

        // Голень тянем к стопе — колено само сгибается через сустав.
        if (shin)
            MoveLimb(shin, Vector2.Lerp(shin.position, target + Vector2.up * 0.3f, 0.5f), legBendTorque);
    }

    // shoulderX — своя сторона плеча. Тянуть обе руки к осевой линии нельзя:
    // из-за зеркальных пределов локтя это даёт паразитный момент и валит торс.
    void Hand(Rigidbody2D hand, Rigidbody2D arm, float cx, float groundY, float phase, float moveAmount, float shoulderX)
    {
        if (!hand) return;
        float baseX = cx + shoulderX * dir;
        float hx = Mathf.Sin(phase) * handMoveAmount.x * moveAmount * dir;
        float hy = Mathf.Abs(Mathf.Cos(phase)) * handMoveAmount.y * moveAmount;
        MoveLimb(hand, new Vector2(baseX + hx, groundY + handPosition + hy), handMoveStrength);
        if (arm) MoveLimb(arm, new Vector2(baseX + hx * 0.5f, groundY + handPosition + 0.5f), armMoveStrength);
    }

    // Тянем тело к точке: сервопривод по скорости (аналог их MoveLimb).
    // Скорость и сила ОГРАНИЧЕНЫ — иначе на большом рассогласовании физику разносит.
    void MoveLimb(Rigidbody2D b, Vector2 target, float strength)
    {
        Vector2 desiredVel = Vector2.ClampMagnitude((target - b.position) * strength, maxLimbSpeed);
        Vector2 f = (desiredVel - b.linearVelocity) * b.mass;
        b.AddForce(Vector2.ClampMagnitude(f, maxLimbForce), ForceMode2D.Force);
    }

    // Доворот к углу (аналог их SmoothRotate). Целевая угловая скорость ограничена,
    // и меняем её постепенно — без этого суставы накачивают энергию.
    void SmoothRotate(Rigidbody2D b, float targetDeg, float torque)
    {
        float diff = Mathf.DeltaAngle(b.rotation, targetDeg);
        float desired = Mathf.Clamp(diff * 4f, -maxAngularSpeed, maxAngularSpeed);
        b.angularVelocity = Mathf.MoveTowards(b.angularVelocity, desired, torque * 60f * Time.fixedDeltaTime);
    }

    // Ищем пол лучом вниз, пропуская собственные части.
    // Если не нашли — держим ПОСЛЕДНИЙ известный уровень (иначе цель уезжает вниз
    // и тело само себя утаскивает сквозь пол).
    float GroundY()
    {
        var hits = Physics2D.RaycastAll(col.position + Vector2.up * 0.5f, Vector2.down, 10f);
        foreach (var hit in hits)
        {
            if (!hit.collider) continue;
            var t = hit.collider.transform;
            if (t == transform || t.IsChildOf(transform)) continue;
            lastGroundY = hit.point.y;
            return lastGroundY;
        }
        return lastGroundY;
    }
}
