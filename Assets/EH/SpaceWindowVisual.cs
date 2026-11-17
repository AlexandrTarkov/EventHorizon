using System;
using UnityEngine;

// Оживляет исходный рисунок окна, не меняя PNG и материал.
[DisallowMultipleComponent]
public sealed class SpaceWindowVisual : MonoBehaviour
{
    public bool blackHole;
    [Range(4f, 24f)] public float framesPerSecond = 12f;
    public int RenderedFrames { get; private set; }
    public int RareEvents { get; private set; }
    SpriteRenderer view;
    Sprite original, animated;
    Texture2D texture;
    Color32[] source, frame;
    float[] heat, phase, velocity;
    int width, height;
    float clock, nextFrame, nextEvent, eventStart = -100f;
    System.Random random;
    struct Star { public int x, y; public float phase, rate; }
    Star[] stars;

    void Start()
    {
        view = GetComponent<SpriteRenderer>();
        original = view ? view.sprite : null;
        if (!original || !original.texture.isReadable)
        {
            Debug.LogWarning("Space window needs a readable source texture: " + name);
            enabled = false; return;
        }
        var rect = original.rect;
        width = Mathf.RoundToInt(rect.width); height = Mathf.RoundToInt(rect.height);
        var all = original.texture.GetPixels32();
        source = new Color32[width * height]; frame = new Color32[source.Length];
        for (int y = 0; y < height; y++)
            Array.Copy(all, (y + (int)rect.y) * original.texture.width + (int)rect.x, source, y * width, width);
        heat = new float[source.Length]; phase = new float[source.Length]; velocity = new float[source.Length];
        random = new System.Random(blackHole ? 4242 : 777);
        stars = new Star[blackHole ? 22 : 28];
        for (int i = 0; i < stars.Length; i++)
            stars[i] = new Star { x = random.Next(2, width - 2), y = random.Next(2, height - 2), phase = (float)random.NextDouble() * 6.28f, rate = 0.35f + (float)random.NextDouble() * 0.55f };
        // Центр тени определяется по яркому кольцу в существующем рисунке.
        float sum = 0f, sx = 0f, sy = 0f;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color32 c = source[y * width + x];
                float weight = Mathf.Max(0f, Brightness(c) - 48f) * Mathf.Abs(y / (float)height - 0.5f);
                sum += weight; sx += x * weight; sy += y * weight;
            }
        float cx = sum > 0f ? sx / sum : width * 0.65f;
        float cy = sum > 0f ? sy / sum : height * 0.5f;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                Color32 c = source[i];
                heat[i] = blackHole ? Mathf.Clamp01((Brightness(c) - 48f) / 160f) : 0f;
                float dx = (x - cx) / height, dy = (y - cy) / height;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                phase[i] = Mathf.Atan2(dy, dx) * 7f + radius * 85f;
                velocity[i] = 1.4f + 0.7f / (radius + 0.3f);
            }
        texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = name + "_animated", filterMode = original.texture.filterMode, wrapMode = TextureWrapMode.Clamp };
        animated = Sprite.Create(texture, new Rect(0, 0, width, height), original.pivot / new Vector2(width, height), original.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        animated.name = name + "_animated";
        view.sprite = animated;
        nextEvent = 18f + (float)random.NextDouble() * 12f;
        RenderFrame();
    }

    void Update()
    {
        clock += Time.deltaTime;
        if (clock >= nextEvent)
        {
            eventStart = clock;
            nextEvent = clock + 24f + (float)random.NextDouble() * 22f;
            RareEvents++;
        }
        if (!texture || !view.isVisible || clock < nextFrame || Time.deltaTime <= 0f) return;
        nextFrame = clock + 1f / Mathf.Max(1f, framesPerSecond);
        RenderFrame();
    }

    void RenderFrame()
    {
        for (int i = 0; i < source.Length; i++)
        {
            Color32 c = source[i];
            float stream = Mathf.Sin(phase[i] - clock * velocity[i]);
            float fine = Mathf.Sin(phase[i] * 2.3f + clock * 4.1f);
            float gain = 1f + heat[i] * (stream * 0.26f + fine * 0.09f);
            frame[i] = new Color32(Byte(c.r * gain), Byte(c.g * gain), Byte(c.b * gain), c.a);
        }
        for (int i = 0; i < stars.Length; i++)
        {
            var star = stars[i];
            int x = star.x;
            // У шаттла — очень медленный параллакс дальних звёзд.
            if (!blackHole) x = 1 + (star.x + (int)(clock * (i % 2 == 0 ? 0.35f : 0.15f))) % (width - 2);
            int index = star.y * width + x;
            // Звёзды не проходят поверх кольца, тени и силуэта станции.
            if (blackHole && (heat[index] > 0f || x > width * 0.42f && x < width * 0.85f && star.y > height * 0.2f && star.y < height * 0.8f)) continue;
            if (!blackHole && x > width * 0.7f && star.y > height * 0.6f) continue;
            float brightness = 0.5f + 0.5f * Mathf.Sin(clock * star.rate + star.phase);
            Add(x, star.y, new Color(0.12f, 0.17f, 0.23f) * (0.2f + brightness * 0.8f));
        }
        if (!blackHole)
        {
            // Навигационный маяк станции: короткий двойной импульс раз в 8 секунд.
            float pulse = Mathf.Repeat(clock, 8f);
            if (pulse < 0.16f || pulse > 0.35f && pulse < 0.51f)
                Add(Mathf.RoundToInt(width * 0.84f), Mathf.RoundToInt(height * 0.75f), new Color(0.45f, 0.16f, 0.05f));
        }
        float age = clock - eventStart;
        if (age >= 0f && age < 3.5f)
        {
            // Тусклая частица вблизи стекла, без вспышки на всё окно.
            int x = Mathf.RoundToInt(Mathf.Lerp(-4f, width + 4f, age / 3.5f));
            int y = Mathf.RoundToInt(height * (0.87f - age * 0.045f));
            float fade = Mathf.Sin(age / 3.5f * Mathf.PI);
            for (int k = 0; k < 4; k++) Add(x - k, y, new Color(0.24f, 0.30f, 0.34f) * fade * (1f - k / 4f));
        }
        // Слабое отражение стекла вдоль верхнего края и две короткие диагонали.
        for (int x = 1; x < width - 1; x++) Add(x, height - 2, new Color(0.015f, 0.022f, 0.03f));
        for (int k = 0; k < Mathf.Min(7, height / 8); k++)
        {
            Add(2 + k, height - 3 - k, new Color(0.025f, 0.032f, 0.04f));
            Add(width - 3 - k, 2 + k, new Color(0.018f, 0.024f, 0.03f));
        }
        texture.SetPixels32(frame); texture.Apply(false, false);
        RenderedFrames++;
    }

    void Add(int x, int y, Color color)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        int i = y * width + x; var c = frame[i];
        frame[i] = new Color32(Byte(c.r + color.r * 255f), Byte(c.g + color.g * 255f), Byte(c.b + color.b * 255f), c.a);
    }
    static byte Byte(float value) => (byte)Mathf.Clamp(value, 0f, 255f);
    static float Brightness(Color32 color) => color.r * 0.2126f + color.g * 0.7152f + color.b * 0.0722f;

    void OnDestroy()
    {
        if (view && view.sprite == animated) view.sprite = original;
        if (animated) Destroy(animated);
        if (texture) Destroy(texture);
    }
}
