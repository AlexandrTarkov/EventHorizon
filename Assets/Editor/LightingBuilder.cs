#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Освещение станции. Вызывается из StationBuilder (свет живёт под корнем
// Station и пересобирается вместе с ним) — отдельного пункта меню нет.
//
// Идея: общий свет приглушён, поэтому отсеки читаются по собственным лампам, а
// коридоры между ними темнее. Свет не отбрасывает тени — пока нет настоящих
// стен и арта, это лишь настроение, а не геймплей.
public static class LightingBuilder
{
    // Общий свет сцены: тёмный и чуть холодный.
    static readonly Color Ambient = new Color(0.68f, 0.68f, 0.68f);
    const float AmbientIntensity = 0.38f;
    static readonly Color Void = new Color(0.012f, 0.016f, 0.03f);   // за пределами станции — глубокая темнота

    public static void Apply(Transform stationRoot)
    {
        EHEditorVisuals.Mat();   // убедиться, что материал освещаемый

        var global = GameObject.Find("Global Light 2D");
        if (global && global.TryGetComponent<Light2D>(out var g))
        {
            g.color = Ambient;
            g.intensity = AmbientIntensity;
        }

        var cam = Camera.main;
        if (cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Void;
        }

        var root = new GameObject("Свет").transform;
        root.SetParent(stationRoot, false);

        foreach (var def in StationLayout.Rooms()) RoomLamps(root, def);
    }

    // Лампы по потолку: одна на каждые ~6 м ширины, радиус с запасом, чтобы
    // соседние сливались в сплошное освещение, а не в пятна.
    static void RoomLamps(Transform parent, StationLayout.RoomDef def)
    {
        float width = def.size.x;
        int count = Mathf.Max(1, Mathf.RoundToInt(width / 6f));
        float step = width / count;
        float y = def.center.y + def.size.y - 1.1f;   // ниже потолка, иначе сама плита пересвечена

        Color tint = Color.white;

        for (int i = 0; i < count; i++)
        {
            float x = def.center.x - width * 0.5f + step * (i + 0.5f);
            var go = new GameObject($"Лампа_{def.name}_{i + 1}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, 0f);

            var l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = tint;
            l.intensity = def.kind == StationLayout.Kind.Endings ? 1.0f : 1.2f;
            l.pointLightOuterRadius = Mathf.Max(step * 0.9f, def.size.y * 1.1f);
            l.pointLightInnerRadius = 0.5f;
            l.pointLightOuterAngle = 360f;
            l.pointLightInnerAngle = 360f;
            l.falloffIntensity = 0.55f;

            // Плафон на потолке: корпус и светящаяся трубка (гаснет вместе с лампой).
            float top = def.center.y + def.size.y;
            EHEditorVisuals.Panel(go.transform, "Плафон", new Vector2(x, top - 0.1f), new Vector2(1.12f, 0.2f),
                Color.white, 1, "decor_lamp", false, StationArt.LampHousing());
            Color tubeOn = Color.Lerp(tint, Color.white, 0.5f);
            var tube = EHEditorVisuals.Emissive(go.transform, "Трубка", new Vector2(x, top - 0.18f), new Vector2(0.96f, 0.08f), tubeOn, 2, StationArt.LampTube());

            // На электросеть: без питания — тусклый аварийный красный.
            var pl = go.AddComponent<PoweredLight>();
            pl.onIntensity = l.intensity;
            pl.onColor = l.color;
            pl.emergencyIntensity = 0.14f;
            pl.glow = tube;
            pl.glowOn = tubeOn;
        }
    }

    // Небольшая лампочка-свечение: экраны терминалов, дверь.
    public static void Glow(Transform parent, Vector2 pos, Color color, float radius, float intensity, bool onGrid = true)
    {
        var go = new GameObject("Свечение");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light2D>();
        l.lightType = Light2D.LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.pointLightOuterRadius = radius;
        l.pointLightInnerRadius = 0.1f;
        l.pointLightOuterAngle = 360f;
        l.pointLightInnerAngle = 360f;
        l.falloffIntensity = 0.7f;

        // Экран терминала гаснет без питания совсем (аварийного свечения нет).
        if (onGrid)
        {
            var pl = go.AddComponent<PoweredLight>();
            pl.onIntensity = intensity;
            pl.onColor = color;
            pl.emergencyIntensity = 0f;
            pl.fadeTime = 0.3f;
        }
    }
}
#endif
