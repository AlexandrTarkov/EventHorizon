using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// ЭКСПЕРИМЕНТ: активный рагдолл «в духе Barotrauma» (не 1:1).
// Главное тело — вертикальная капсула (Rigidbody2D, freezeRotation): двигается и
// НЕ падает. К ней подвешены физические кости на HingeJoint2D. Моторы суставов
// сервоприводом (P-регулятор) тянут кости к целевым углам шаг-цикла: торс/шея
// держат осанку, бёдра/голени шагают, руки болтаются. Всё реагирует на толчки.
[RequireComponent(typeof(Rigidbody2D))]
public class ActiveRagdoll : MonoBehaviour
{
    public float moveSpeed = 3f;
    public float accel = 20f;
    public float stepRate = 7f;     // темп шага
    public float kp = 18f;          // жёсткость сервопривода
    public float maxTorque = 70f;   // сила моторов (держать против гравитации)

    Rigidbody2D rb;
    float walkPhase;

    class Drive { public HingeJoint2D j; public float baseA, amp, phase; }
    readonly List<Drive> drives = new List<Drive>();

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();

        foreach (var j in GetComponentsInChildren<HingeJoint2D>())
        {
            string n = j.gameObject.name;
            var d = new Drive { j = j, baseA = 0f, amp = 0f, phase = 0f };

            if (n.StartsWith("Thigh_L")) { d.amp = 32f; d.phase = 0f; }
            else if (n.StartsWith("Thigh_R")) { d.amp = 32f; d.phase = Mathf.PI; }
            else if (n.StartsWith("Shin_L")) { d.baseA = -18f; d.amp = 22f; d.phase = 0.6f; }
            else if (n.StartsWith("Shin_R")) { d.baseA = -18f; d.amp = 22f; d.phase = Mathf.PI + 0.6f; }
            else if (n.StartsWith("Torso") || n.StartsWith("Head") || n.StartsWith("Foot"))
            { /* держим прямо: baseA=0, amp=0 */ }
            else
                continue; // руки (UpperArm/Forearm) — без мотора, свободно болтаются

            var m = j.motor;
            m.maxMotorTorque = maxTorque;
            j.motor = m;
            j.useMotor = true;
            drives.Add(d);
        }
    }

    void FixedUpdate()
    {
        float h = 0f;
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) h -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) h += 1f;
        }

        float target = h * moveSpeed;
        float nx = Mathf.MoveTowards(rb.linearVelocity.x, target, accel * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector2(nx, rb.linearVelocity.y);

        float moving = Mathf.Clamp01(Mathf.Abs(nx) / moveSpeed);
        if (moving > 0.02f) walkPhase += stepRate * Time.fixedDeltaTime;

        // Сервопривод каждого сустава к целевому углу.
        foreach (var d in drives)
        {
            float tgt = d.baseA + Mathf.Sin(walkPhase + d.phase) * d.amp * moving;
            float err = tgt - d.j.jointAngle;
            var m = d.j.motor;
            m.motorSpeed = kp * err; // deg/сек, ограничено maxMotorTorque
            d.j.motor = m;
        }
    }
}
