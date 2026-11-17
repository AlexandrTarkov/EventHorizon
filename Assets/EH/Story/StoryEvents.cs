using System.Collections;
using UnityEngine;

// События, которые сценарий вызывает командой «@event имя». Чтобы добавить своё —
// допиши одну строку в Register(): либо простое действие, либо корутину.
public static class StoryEvents
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        // стыковка шаттла: толчок и тряска камеры
        Story.RegisterEvent("стыковка", Docking);

        // открыть дверь шлюза шаттла (doorId = «шлюз_шаттл»)
        Story.RegisterEvent("открыть_шлюз", () =>
        {
            var d = Door.Find("шлюз_шаттл");
            if (d) d.Open();
            else Debug.LogWarning("[EH-script] нет двери с doorId «шлюз_шаттл»");
        });

        // просадка питания: все генераторы встают
        Story.RegisterEvent("сбой_питания", () =>
        {
            SetGenerators(false);
            Sfx.Play("gen_off");
            Sfx.Play("alarm", 0.8f);
            Shake(0.35f);
            GameUI.Toast("Питание нестабильно — свет гаснет");
        });
        Story.RegisterEvent("питание_вернулось", () => { SetGenerators(true); Sfx.Play("gen_on"); });

        // конец дня: затемнение и надпись
        Story.RegisterEvent("конец_дня", EndOfDay);
    }

    static void SetGenerators(bool running)
    {
        foreach (var g in Object.FindObjectsByType<Generator>(FindObjectsInactive.Exclude)) g.SetRunning(running);
    }

    static void Shake(float amount)
    {
        var cam = Camera.main ? Camera.main.GetComponent<CameraFollow2D>() : null;
        if (cam) cam.Shake(amount);
    }

    static IEnumerator Docking()
    {
        Sfx.Play("boom");
        Shake(0.9f);
        GameUI.Toast("Стыковка…");
        yield return new WaitForSecondsRealtime(0.5f);
        Shake(0.35f);
        yield return new WaitForSecondsRealtime(0.4f);
    }

    static IEnumerator EndOfDay()
    {
        yield return StoryUI.I.Fade(1f, 2.5f);
        yield return StoryUI.I.Title("День " + GameState.Day + " завершён", "", 3.5f);
        GameState.Set("день_завершён", 1);
        MouseChapterEnd.Show();
    }
}
