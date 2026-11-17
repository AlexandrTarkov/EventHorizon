using UnityEngine;
using UnityEngine.InputSystem;

// Путь А: простая СКЕЛЕТНАЯ анимация ходьбы.
// Двигаем корень по X и качаем бёдра/голени/руку синусом.
// Физики нет — это чистая анимация иерархии костей.
public class CharacterWalk : MonoBehaviour
{
    public float moveSpeed = 3f;   // скорость ходьбы
    public float swingSpeed = 9f;  // как быстро перебирает ногами
    public float legAmp = 32f;     // размах ног (градусы)
    public float armAmp = 22f;     // размах руки

    Transform thighL, shinL, thighR, shinR, uArm, fArm;
    float phase, amp;

    void Awake()
    {
        thighL = Find("Thigh_L"); shinL = Find("Shin_L");
        thighR = Find("Thigh_R"); shinR = Find("Shin_R");
        uArm = Find("UpperArm"); fArm = Find("Forearm");
    }

    Transform Find(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name == n) return t;
        return null;
    }

    void Update()
    {
        float h = 0f;
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) h -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) h += 1f;
        }

        // Движение корня + разворот в сторону хода.
        transform.position += Vector3.right * (h * moveSpeed * Time.deltaTime);
        if (h != 0f) transform.localScale = new Vector3(Mathf.Sign(h), 1f, 1f);

        // Фаза шага идёт только в движении; амплитуда плавно гаснет в покое.
        amp = Mathf.MoveTowards(amp, h != 0f ? 1f : 0f, Time.deltaTime * 6f);
        if (h != 0f) phase += Time.deltaTime * swingSpeed;

        float s = Mathf.Sin(phase) * amp;
        Set(thighL, s * legAmp);
        Set(shinL, -Mathf.Max(0f, -s) * legAmp);   // голень подгибается на заносе
        Set(thighR, -s * legAmp);
        Set(shinR, -Mathf.Max(0f, s) * legAmp);
        Set(uArm, -s * armAmp);                    // рука в противофазе ногам
        Set(fArm, 0f);
    }

    static void Set(Transform t, float z)
    {
        if (t) t.localRotation = Quaternion.Euler(0f, 0f, z);
    }
}
