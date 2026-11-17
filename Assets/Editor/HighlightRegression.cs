#if UNITY_EDITOR
using System;
using UnityEngine;

public static class HighlightRegression
{
    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run in Play mode");
        var generator = UnityEngine.Object.FindFirstObjectByType<Generator>();
        if (!generator) throw new InvalidOperationException("Generator not found");
        generator.SetHighlight(false);
        var renderers = generator.GetComponentsInChildren<SpriteRenderer>();
        var colors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++) colors[i] = renderers[i].color;
        bool running = generator.Running;
        try
        {
            for (int cycle = 0; cycle < 100; cycle++)
            {
                generator.SetHighlight(true);
                generator.SetRunning(!generator.Running);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == generator.indicator) continue;
                    var b = colors[i];
                    Check(renderers[i].color, new Color(b.r * 1.5f, b.g * 1.5f, b.b * 1.5f, b.a));
                }
                generator.SetHighlight(false);
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != generator.indicator) Check(renderers[i].color, colors[i]);
                if (generator.indicator)
                    Check(generator.indicator.color, generator.Running
                        ? new Color(0.3f, 1f, 0.5f) : new Color(1f, 0.25f, 0.2f));
            }
        }
        finally
        {
            generator.SetHighlight(false);
            generator.SetRunning(running);
        }
        return "PASS: 100 highlighted generator toggles; body color stable, alpha preserved, indicator updates";
    }

    static void Check(Color actual, Color expected)
    {
        if (Mathf.Abs(actual.r - expected.r) > 0.0001f || Mathf.Abs(actual.g - expected.g) > 0.0001f
            || Mathf.Abs(actual.b - expected.b) > 0.0001f || Mathf.Abs(actual.a - expected.a) > 0.0001f)
            throw new InvalidOperationException($"Color mismatch: {actual} != {expected}");
    }
}
#endif
