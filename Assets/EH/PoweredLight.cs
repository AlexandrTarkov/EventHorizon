using UnityEngine;
using UnityEngine.Rendering.Universal;

// Лампа на электросети. Есть питание — горит как задано; нет — плавно гаснет
// до тусклой аварийной подсветки (или до нуля, если emergencyIntensity = 0), а
// в момент переключения мигает.
[RequireComponent(typeof(Light2D))]
public class PoweredLight : MonoBehaviour
{
    [Header("С питанием (если 0 — берётся из Light2D при старте)")]
    public float onIntensity = 0f;
    public Color onColor = Color.white;

    [Header("Без питания")]
    public float emergencyIntensity = 0.15f;
    public Color emergencyColor = new Color(1f, 0.16f, 0.1f);

    [Header("Переход")]
    public float fadeTime = 0.6f;
    public float flickerTime = 0.7f;
    [Range(0f, 1f)] public float emergencyPulse = 0.35f;   // насколько аварийная лампа «дышит» без питания

    [Header("Светящаяся трубка плафона (необязательно)")]
    public SpriteRenderer glow;
    public Color glowOn = Color.white;

    Light2D lamp;
    float level = 1f;                // 1 — полное питание, 0 — аварийный режим
    bool lastPowered = true;
    float flickerUntil;

    void Awake()
    {
        lamp = GetComponent<Light2D>();
        if (onIntensity <= 0f)
        {
            onIntensity = lamp.intensity;
            onColor = lamp.color;
        }
        lastPowered = PowerGrid.Powered;
        level = lastPowered ? 1f : 0f;
        Apply(1f);
    }

    void Update()
    {
        bool powered = PowerGrid.Powered;
        if (powered != lastPowered)
        {
            lastPowered = powered;
            flickerUntil = Time.time + flickerTime;
        }

        level = Mathf.MoveTowards(level, powered ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, fadeTime));

        // Мигание: на время flickerTime лампа случайно проваливается.
        float flicker = Time.time < flickerUntil && Random.value < 0.4f ? 0.2f : 1f;
        Apply(flicker);
    }

    void Apply(float flicker)
    {
        lamp.color = Color.Lerp(emergencyColor, onColor, level);
        float pulse = 1f - emergencyPulse * (1f - level) * (0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f));
        float economy=Mathf.Lerp(1f,NtoStationSystem.LightScale,level);
        lamp.intensity = Mathf.Lerp(emergencyIntensity, onIntensity, level) * flicker * pulse * economy;
        if (glow)
        {
            Color off = emergencyIntensity > 0f ? emergencyColor * 0.55f : new Color(0.08f, 0.08f, 0.09f);
            Color c = Color.Lerp(off, glowOn, level) * (flicker < 1f ? 0.35f : 1f) * pulse * economy;
            c.a = 1f;
            glow.color = c;
        }
    }
}
