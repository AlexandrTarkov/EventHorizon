using UnityEngine;
using UnityEngine.InputSystem;

// Физическое движение «в духе Barotrauma»: корень — Rigidbody2D (гравитация,
// инерция, столкновения). Ходьбу задаём через скорость с разгоном (даёт вес).
// Ноги/рука анимируются по РЕАЛЬНОЙ скорости тела — реагируют на толчки и скольжение.
[RequireComponent(typeof(Rigidbody2D))]
public class CharacterBody : MonoBehaviour
{
    public float moveSpeed = 4f;    // целевая скорость ходьбы
    public float accel = 28f;       // разгон/торможение — чем меньше, тем «тяжелее»
    public float stepRate = 2.4f;   // как быстро перебирает ногами на скорости
    public float legAmp = 32f;      // размах ног (градусы)
    public float armAmp = 22f;      // размах руки

    Rigidbody2D rb;
    Transform rig, thighL, shinL, thighR, shinR, uArm, fArm;
    float phase, faceDir = 1f;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rig = transform.Find("Rig");
        thighL = F("Thigh_L"); shinL = F("Shin_L");
        thighR = F("Thigh_R"); shinR = F("Shin_R");
        uArm = F("UpperArm"); fArm = F("Forearm");
    }

    Transform F(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name == n) return t;
        return null;
    }

    // Анимация — в Update, по фактической скорости тела.
    void Update()
    {
        float vx = rb.linearVelocity.x;
        if (Mathf.Abs(vx) > 0.05f) faceDir = Mathf.Sign(vx);
        if (rig) rig.localScale = new Vector3(faceDir, 1f, 1f);

        float speed01 = Mathf.Clamp01(Mathf.Abs(vx) / moveSpeed);
        phase += Time.deltaTime * (Mathf.Abs(vx) * stepRate);
        float s = Mathf.Sin(phase) * speed01;

        Set(thighL, s * legAmp);
        Set(shinL, -Mathf.Max(0f, -s) * legAmp);
        Set(thighR, -s * legAmp);
        Set(shinR, -Mathf.Max(0f, s) * legAmp);
        Set(uArm, -s * armAmp);
        Set(fArm, 0f);
    }

    // Движение — в FixedUpdate, физикой.
    void FixedUpdate()
    {
        float h = 0f;
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) h -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) h += 1f;
        }

        // Плавно тянем горизонтальную скорость к цели (инерция = «вес»).
        // Вертикаль (гравитация/падение) не трогаем.
        float target = h * moveSpeed;
        float nx = Mathf.MoveTowards(rb.linearVelocity.x, target, accel * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector2(nx, rb.linearVelocity.y);
    }

    static void Set(Transform t, float z)
    {
        if (t) t.localRotation = Quaternion.Euler(0f, 0f, z);
    }
}
