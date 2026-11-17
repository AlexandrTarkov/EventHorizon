using UnityEngine;

// «Живой» экран терминала: светится сам, едва заметно мерцает, иногда
// вздрагивает помехой, по нему бежит полоса развёртки. Без питания — гаснет.
public class ScreenFX : MonoBehaviour
{
    public SpriteRenderer screen;
    public SpriteRenderer scan;          // полоса развёртки (дочерняя, в координатах экрана)
    public bool needsPower = true;
    public float scanPeriod = 2.6f;

    Color baseColor;
    float level = 1f;
    float glitch;
    float seed;
    float scanTop, scanBottom;

    void Start()
    {
        if (!screen) screen = GetComponent<SpriteRenderer>();
        baseColor = screen ? screen.color : Color.white;
        seed = Random.value * 100f;
        level = !needsPower || PowerGrid.Powered ? 1f : 0f;
        if (screen && screen.sprite)
        {
            float half = screen.sprite.bounds.extents.y;
            scanTop = half; scanBottom = -half;
        }
    }

    void Update()
    {
        if (!screen) return;
        bool on = !needsPower || PowerGrid.Powered;
        level = Mathf.MoveTowards(level, on ? 1f : 0f, Time.deltaTime * (on ? 1.5f : 4f));

        if (glitch > 0f) glitch -= Time.deltaTime;
        else if (Random.value < 0.0025f) glitch = Random.Range(0.05f, 0.14f);

        float flick = 0.93f + 0.07f * Mathf.PerlinNoise(Time.time * 6f, seed);
        if (glitch > 0f) flick *= Random.Range(0.55f, 1.15f);
        Color off = new Color(0.02f, 0.03f, 0.03f, 1f);
        Color c = Color.Lerp(off, baseColor * flick, level);
        c.a = 1f;
        screen.color = c;

        if (scan)
        {
            float u = Mathf.Repeat(Time.time / scanPeriod + seed, 1f);
            var p = scan.transform.localPosition;
            scan.transform.localPosition = new Vector3(p.x, Mathf.Lerp(scanTop, scanBottom, u), p.z);
            scan.color = new Color(0.6f, 1f, 0.85f, 0.10f * level);
        }
    }
}
