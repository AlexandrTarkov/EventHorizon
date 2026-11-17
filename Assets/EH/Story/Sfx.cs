using System.Collections.Generic;
using UnityEngine;

// Звуки-заглушки, синтезируемые кодом (файлов нет): двери, генератор, тревога,
// подбор, ремонт. Когда появятся настоящие — положи AudioClip в
// Assets/Resources/Sfx/<имя>.wav (имена ниже), и он заменит синтез.
//
//   door, door_deny, pickup, drop, terminal, tick, ok, gen_on, gen_off, alarm, boom, blip
public static class Sfx
{
    public static float Master = 0.55f;

    static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
    static AudioSource src;
    const int Rate = 22050;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { cache.Clear(); src = null; }

    public static void Play(string name, float volume = 1f)
    {
        if (Master <= 0.001f) return;
        if (!src)
        {
            var go = new GameObject("Sfx");
            src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.playOnAwake = false;
        }
        var clip = Get(name);
        if (clip) src.PlayOneShot(clip, Mathf.Clamp01(volume) * Master);
    }

    static AudioClip Get(string name)
    {
        if (cache.TryGetValue(name, out var c) && c) return c;
        c = Resources.Load<AudioClip>("Sfx/" + name) ?? Synth(name);
        cache[name] = c;
        return c;
    }

    // ---------- синтез ----------
    static float noiseSeed = 1f;
    static float Noise()
    {
        noiseSeed = Mathf.Repeat(noiseSeed * 16807f + 0.1234f, 2147483647f);
        return (noiseSeed / 2147483647f) * 2f - 1f;
    }

    delegate float Wave(float t, float dur);

    static AudioClip Make(string name, float dur, Wave w)
    {
        int n = Mathf.Max(1, (int)(dur * Rate));
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(w(i / (float)Rate, dur), -1f, 1f);
        var clip = AudioClip.Create("sfx_" + name, n, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    static float Env(float t, float dur, float attack = 0.01f)
        => Mathf.Clamp01(t / attack) * Mathf.Clamp01((dur - t) / Mathf.Max(0.01f, dur * 0.6f));

    static float Sine(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);

    static AudioClip Synth(string name)
    {
        switch (name)
        {
            case "door":      // шипение пневматики + низкий ход створки
                return Make(name, 0.5f, (t, d) => (Noise() * 0.22f * Mathf.Exp(-t * 5f) + Sine(Mathf.Lerp(150f, 70f, t / d), t) * 0.35f) * Env(t, d, 0.02f));
            case "door_deny": // короткий глухой зуммер
                return Make(name, 0.22f, (t, d) => Mathf.Sign(Sine(110f, t)) * 0.22f * Env(t, d, 0.01f));
            case "pickup":
                return Make(name, 0.12f, (t, d) => (Sine(880f, t) * (t < 0.05f ? 1f : 0f) + Sine(1320f, t) * (t >= 0.05f ? 1f : 0f)) * 0.3f * Env(t, d, 0.005f));
            case "drop":
                return Make(name, 0.14f, (t, d) => (Noise() * 0.25f + Sine(120f, t) * 0.5f) * Mathf.Exp(-t * 28f));
            case "terminal":
                return Make(name, 0.16f, (t, d) => (Noise() * 0.18f * Mathf.Exp(-t * 90f) + Sine(660f, t) * 0.25f * (t > 0.03f ? 1f : 0f)) * Env(t, d, 0.004f));
            case "tick":
                return Make(name, 0.05f, (t, d) => (Noise() * 0.3f + Sine(2100f, t) * 0.4f) * Mathf.Exp(-t * 90f));
            case "ok":
                return Make(name, 0.42f, (t, d) =>
                {
                    float f = t < 0.12f ? 660f : t < 0.24f ? 880f : 1100f;
                    return Sine(f, t) * 0.28f * Env(t, d, 0.004f);
                });
            case "gen_on":    // раскрутка
                return Make(name, 1.6f, (t, d) => (Sine(Mathf.Lerp(38f, 92f, t / d), t * 1f) * 0.45f + Noise() * 0.07f) * Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((d - t) / 0.5f));
            case "gen_off":   // затухание
                return Make(name, 1.3f, (t, d) => (Sine(Mathf.Lerp(88f, 30f, t / d), t) * 0.45f + Noise() * 0.05f) * Mathf.Clamp01(1f - t / d));
            case "alarm":     // два тона, три раза
                return Make(name, 1.5f, (t, d) =>
                {
                    float seg = Mathf.Repeat(t, 0.5f);
                    float f = seg < 0.25f ? 780f : 580f;
                    return Sine(f, t) * 0.2f * (seg < 0.46f ? 1f : 0f) * Env(seg, 0.5f, 0.01f);
                });
            case "boom":      // стыковка: глухой удар и скрежет
                return Make(name, 0.9f, (t, d) => (Sine(52f, t) * 0.7f + Noise() * 0.25f * Mathf.Exp(-t * 10f)) * Mathf.Exp(-t * 4.5f));
            case "blip":      // начало реплики — едва слышный щелчок
                return Make(name, 0.035f, (t, d) => Sine(1250f, t) * 0.12f * Env(t, d, 0.003f));
            default:
                return null;
        }
    }
}
