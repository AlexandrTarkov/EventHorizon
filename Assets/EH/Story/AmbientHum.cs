using UnityEngine;

// Фоновый гул станции — синтезируется кодом (файлов звука нет). Громкость и
// тембр зависят от питания: есть ток — ровный гул, нет — глухое затухание.
// Когда появятся настоящие звуки, просто назначь Clip у AudioSource — гул заменится.
[RequireComponent(typeof(AudioSource))]
public class AmbientHum : MonoBehaviour
{
    public float poweredVolume = 0.16f;
    public float unpoweredVolume = 0.05f;
    public float smooth = 1.5f;

    AudioSource src;

    void Awake()
    {
        src = GetComponent<AudioSource>();
        src.loop = true;
        src.spatialBlend = 0f;
        if (!src.clip) src.clip = MakeClip();
        src.volume = poweredVolume;
        src.Play();
    }

    void Update()
    {
        float target = PowerGrid.Powered ? poweredVolume : unpoweredVolume;
        src.volume = Mathf.MoveTowards(src.volume, target, Time.deltaTime * poweredVolume / smooth);
        src.pitch = Mathf.MoveTowards(src.pitch, PowerGrid.Powered ? 1f : 0.82f, Time.deltaTime * 0.15f);
    }

    // 2 секунды, частоты — кратные 0.5 Гц, поэтому цикл бесшовный.
    static AudioClip MakeClip()
    {
        const int rate = 22050;
        const float len = 2f;
        int n = (int)(rate * len);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float s = 0.55f * Mathf.Sin(2f * Mathf.PI * 55f * t)
                    + 0.30f * Mathf.Sin(2f * Mathf.PI * 110.5f * t)
                    + 0.18f * Mathf.Sin(2f * Mathf.PI * 164f * t)
                    + 0.08f * Mathf.Sin(2f * Mathf.PI * 331f * t);
            float wobble = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 1.5f * t);   // медленная «дрожь» вентиляции
            data[i] = s * wobble * 0.5f;
        }
        var clip = AudioClip.Create("station_hum", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
