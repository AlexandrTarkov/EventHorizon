using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Эффекты станции: пыль в воздухе каждого отсека, искры (ремонт, сбой
// питания), короткая вспышка света от искр. Висит на корне Station; материалы
// и спрайт точки ставит StationBuilder (так шейдеры гарантированно попадут
// в билд). FXHub.Sparks(...) можно звать откуда угодно.
public class FXHub : MonoBehaviour
{
    public Material unlit;     // искры светятся сами
    public Material lit;       // пыль видна только в свете ламп
    public Sprite dot;

    [Header("Пыль")]
    public float dustPerSquareMeter = 0.35f;
    public Color dustColor = new Color(0.85f, 0.88f, 0.9f, 0.22f);

    static FXHub inst;
    public static FXHub I => inst ? inst : (inst = FindFirstObjectByType<FXHub>());

    ParticleSystem sparks;
    Light2D flash;
    float flashLevel;
    bool lastPowered = true;

    void Awake()
    {
        inst = this;
        lastPowered = PowerGrid.Powered;
    }

    void Start()
    {
        foreach (var r in FindObjectsByType<Room>(FindObjectsInactive.Exclude))
            if (r.innerSize.x > 2.5f) MakeDust(r);
    }

    void Update()
    {
        if (flash)
        {
            flashLevel = Mathf.MoveTowards(flashLevel, 0f, Time.deltaTime * 6f);
            flash.intensity = flashLevel * (0.7f + 0.3f * Random.value);
            flash.enabled = flashLevel > 0.01f;
        }

        // Сбой и возврат питания — искры у генератора и у пары ламп рядом с игроком.
        bool p = PowerGrid.Powered;
        if (p != lastPowered)
        {
            lastPowered = p;
            var g = FindFirstObjectByType<Generator>();
            if (g) Sparks((Vector2)g.transform.position + new Vector2(0.3f, 1.1f), 26);
            var body = Story.Body;
            if (body)
            {
                int n = 0;
                foreach (var l in FindObjectsByType<PoweredLight>(FindObjectsInactive.Exclude))
                {
                    if (n >= 2) break;
                    if (Vector2.Distance(l.transform.position, body.position) < 7f && Random.value < 0.6f)
                    {
                        Sparks((Vector2)l.transform.position + Vector2.up * 1.0f, 10);
                        n++;
                    }
                }
            }
        }
    }

    // ---------- искры ----------
    public static void Sparks(Vector2 pos, int count = 10)
    {
        var h = I;
        if (!h) return;
        h.EnsureSparks();
        var ep = new ParticleSystem.EmitParams { position = new Vector3(pos.x, pos.y, -0.1f), applyShapeToPosition = true };
        h.sparks.Emit(ep, count);
        h.flash.transform.position = pos;
        h.flashLevel = Mathf.Max(h.flashLevel, Mathf.Clamp(count / 12f, 0.4f, 1.6f));
    }

    void EnsureSparks()
    {
        if (sparks) return;
        var go = new GameObject("Искры");
        go.transform.SetParent(transform, false);
        sparks = go.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = sparks.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.gravityModifier = 1.3f;
        main.maxParticles = 400;
        main.startColor = new Color(1f, 0.85f, 0.45f);

        var em = sparks.emission; em.enabled = true; em.rateOverTime = 0f;
        var sh = sparks.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.05f;

        var col = sparks.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0.5f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var sz = sparks.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        var r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.07f;
        r.lengthScale = 1.6f;
        r.sortingOrder = 9;
        if (unlit) r.sharedMaterial = unlit;
        if (dot)
        {
            var ts = sparks.textureSheetAnimation;
            ts.enabled = true;
            ts.mode = ParticleSystemAnimationMode.Sprites;
            ts.AddSprite(dot);
        }

        var lgo = new GameObject("Вспышка");
        lgo.transform.SetParent(transform, false);
        flash = lgo.AddComponent<Light2D>();
        flash.lightType = Light2D.LightType.Point;
        flash.color = new Color(1f, 0.7f, 0.35f);
        flash.pointLightOuterRadius = 2.6f;
        flash.pointLightInnerRadius = 0.1f;
        flash.intensity = 0f;
        flash.enabled = false;
    }

    // ---------- пыль ----------
    void MakeDust(Room room)
    {
        var rect = room.Inner;
        var go = new GameObject("Пыль_" + room.roomName);
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(rect.center.x, rect.center.y, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float area = rect.width * rect.height;
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 10f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.05f);
        main.startColor = dustColor;
        main.maxParticles = Mathf.CeilToInt(area * dustPerSquareMeter * 1.3f) + 4;

        var em = ps.emission; em.rateOverTime = area * dustPerSquareMeter / 11f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(rect.width, rect.height * 0.92f, 0.01f);

        // Медленный дрейф, как в стоячем воздухе.
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.08f; noise.frequency = 0.25f; noise.scrollSpeed = 0.05f;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.015f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.sortingOrder = 7;
        if (lit) r.sharedMaterial = lit;
        if (dot)
        {
            var ts = ps.textureSheetAnimation;
            ts.enabled = true;
            ts.mode = ParticleSystemAnimationMode.Sprites;
            ts.AddSprite(dot);
        }
        ps.Play();
    }
}
