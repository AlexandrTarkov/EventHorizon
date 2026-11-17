#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class StationPalette
{
    public static readonly Color Wall = new Color(0.72f, 0.72f, 0.72f);
    public static readonly Color Background = new Color(0.52f, 0.52f, 0.52f);

    // Обновляет существующую сцену без пересборки геометрии и персонажей.
    [MenuItem("Event Horizon/Apply Gray Room Palette")]
    public static void Apply()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play before applying room palette"); return; }
        int rooms = 0, sprites = 0, lamps = 0;
        foreach (var def in StationLayout.Rooms())
        {
            var room = GameObject.Find("Отсек_" + def.name);
            if (!room) continue;
            rooms++;
            Color oldWall = Color.Lerp(new Color(0.78f, 0.80f, 0.84f), StationLayout.ColorOf(def.kind), 0.22f);
            Color oldInner = Color.Lerp(new Color(0.66f, 0.70f, 0.74f), StationLayout.ColorOf(def.kind), 0.35f) * 0.82f;
            Color[] from = { oldWall, oldInner, oldWall * 0.95f, oldWall * 0.55f, oldWall * (0.95f * 0.85f), Color.Lerp(Color.white, oldWall, 0.4f), Color.Lerp(Color.white, oldWall, 0.25f) };
            Color[] to = { Wall, Background, Wall * 0.95f, Wall * 0.55f, Wall * (0.95f * 0.85f), Color.Lerp(Color.white, Wall, 0.4f), Color.Lerp(Color.white, Wall, 0.25f) };
            foreach (var sr in room.GetComponentsInChildren<SpriteRenderer>(true))
                for (int i = 0; i < from.Length; i++)
                    if (Mathf.Abs(sr.color.r - from[i].r) < 0.001f && Mathf.Abs(sr.color.g - from[i].g) < 0.001f && Mathf.Abs(sr.color.b - from[i].b) < 0.001f)
                    {
                        Undo.RecordObject(sr, "Gray room palette");
                        Color color = to[i]; color.a = sr.color.a; sr.color = color;
                        sprites++; break;
                    }
        }
        foreach (var light in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (light.name == "Global Light 2D")
            {
                Undo.RecordObject(light, "Neutral ambient");
                light.color = new Color(0.68f, 0.68f, 0.68f);
            }
            else if (light.name.StartsWith("Лампа_"))
            {
                Undo.RecordObject(light, "Neutral room lamp"); light.color = Color.white;
                var power = light.GetComponent<PoweredLight>();
                if (power)
                {
                    Undo.RecordObject(power, "Neutral room lamp");
                    power.onColor = Color.white; power.glowOn = Color.white;
                    if (power.glow) { Undo.RecordObject(power.glow, "Neutral lamp tube"); power.glow.color = Color.white; }
                }
                lamps++;
            }
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"Gray room palette: rooms={rooms}, sprites={sprites}, lamps={lamps}");
    }
}
#endif
