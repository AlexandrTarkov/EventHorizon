using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Фонарик как предмет: лежит на полу, берётся в руку (E), в руке включается и
// выключается на [F]. Свет — конус из руки к курсору. Спрятан в слот — свет
// пропадает (предмет выключается целиком); брошенный включённым — лежит и
// светит вдоль себя.
[RequireComponent(typeof(Item2D))]
public class FlashlightTool : MonoBehaviour
{
    [Header("Свет")]
    public Color color = new Color(1f, 0.95f, 0.82f);
    public float intensity = 1.15f;
    public float radius = 9f;
    public float coneAngle = 55f;
    public float turnSpeed = 14f;       // как резко следит за курсором

    public bool On { get; private set; }
    public void RestoreOn(bool value) { On = value; if (lamp) lamp.enabled = value; }

    Item2D item;
    Light2D lamp;
    float angle;

    void Awake()
    {
        item = GetComponent<Item2D>();
        item.heldHint = "[F] фонарик";

        var go = new GameObject("Beam");
        go.transform.SetParent(transform, false);
        lamp = go.AddComponent<Light2D>();
        lamp.lightType = Light2D.LightType.Point;
        lamp.color = color;
        lamp.intensity = intensity;
        lamp.pointLightOuterRadius = radius;
        lamp.pointLightInnerRadius = 0.4f;
        lamp.pointLightOuterAngle = coneAngle;
        lamp.pointLightInnerAngle = coneAngle * 0.35f;
        lamp.falloffIntensity = 0.6f;
        lamp.enabled = false;
    }

    void Update()
    {
        var k = Keyboard.current;
        if (item.Held && k != null && k.fKey.wasPressedThisFrame && !GameUI.Reading && !Story.InputLocked)
            On = !On;

        lamp.enabled = On;
        if (!On) return;

        if (item.Held)
        {
            // В руке — целимся в курсор.
            var cam = Camera.main;
            if (cam && Mouse.current != null)
            {
                Vector2 s = Mouse.current.position.ReadValue();
                Vector2 aim = cam.ScreenToWorldPoint(new Vector3(s.x, s.y, Mathf.Abs(cam.transform.position.z)));
                Vector2 d = aim - (Vector2)lamp.transform.position;
                if (d.sqrMagnitude > 0.01f)
                {
                    // Конус Point-света смотрит вдоль локальной +Y, поэтому -90°.
                    float target = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f;
                    angle = Mathf.LerpAngle(angle, target, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
                }
            }
            lamp.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
        else
        {
            // Лежит на полу — светит вдоль своей длинной стороны.
            lamp.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            angle = lamp.transform.eulerAngles.z;
        }
    }
}
