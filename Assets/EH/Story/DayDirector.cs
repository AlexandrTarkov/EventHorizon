using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Запускает день: стартовый узел сценария, тикает наблюдатели (@when),
// горячие клавиши разработчика:
//   F1  — справка по управлению (текст — world.txt, ключ «управление»)
//   F9  — перечитать тексты с диска (правки в Dialogue/*.txt без перезапуска)
//   F5  — начать день заново
//   F10 — показать/скрыть отладочную панель (флаги, симпатии)
//   F6  — перескочить на узел «Debug Node» (для проверки конкретной сцены)
//   F7  — автопрокрутка реплик (для быстрой проверки сюжета)
public class DayDirector : MonoBehaviour
{
    [Header("С какого узла начинается день")]
    public string startNode = "day1.start";
    public bool autoStart = true;

    [Header("Отладка")]
    public string debugNode = "";            // F6 запускает этот узел
    public bool showDebug = false;
    public bool autoAdvance = false;          // листать реплики само (F7 переключает)

    [Header("Станция падает: редкая лёгкая дрожь")]
    public bool tremors = true;
    public float tremorStrength = 0.1f;

    System.Collections.IEnumerator Tremors()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(25f, 50f));
            if (!tremors) continue;
            var cam = Camera.main ? Camera.main.GetComponent<CameraFollow2D>() : null;
            if (cam) cam.Shake(tremorStrength);
        }
    }

    void Start()
    {
        if (QualitySettings.vSyncCount == 0) QualitySettings.vSyncCount = 1;   // без этого редактор крутит сотни кадров в секунду
        StartCoroutine(Tremors());
        EhScript.EnsureLoaded();
        Story.FindPlayer();
        StoryUI.AutoAdvance = autoAdvance;
        GameMenu.Boot(this);
    }

    void Update()
    {
        if (GameMenu.IsOpen) return;
        Story.TickWatchers();

        var k = Keyboard.current;
        if (k == null) return;

        if (k.f9Key.wasPressedThisFrame)
        {
            EhScript.Reload();
            GameUI.Toast("Тексты перечитаны (F9)");
        }

        if (k.f1Key.wasPressedThisFrame && !DialogueRunner.Busy && !GameUI.Reading)
        {
            var help = EhScript.GetPages("управление");
            if (help != null) GameUI.Read(EhScript.GetTitle("управление", "Управление"), help);
        }
        if (k.f10Key.wasPressedThisFrame) showDebug = !showDebug;
        if (k.f7Key.wasPressedThisFrame) { StoryUI.AutoAdvance = !StoryUI.AutoAdvance; GameUI.Toast("Автопрокрутка реплик: " + (StoryUI.AutoAdvance ? "вкл" : "выкл") + " (F7)"); }
        if (k.f6Key.wasPressedThisFrame && !string.IsNullOrEmpty(debugNode)) DialogueRunner.Play(debugNode);
        if (k.f5Key.wasPressedThisFrame) Restart();
    }

    public static void Restart()
    {
        GameMenu.RestartWithoutMenu();
        GameState.ResetAll();
        Story.Tasks.Clear();
        Story.ClearWatchers();
        Story.CutsceneLock = false;
        DialogueRunner.HardReset();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void OnGUI()
    {
        if (!showDebug) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 14 };
        var sb = new System.Text.StringBuilder("== флаги ==\n");
        foreach (var kv in GameState.Flags) sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
        sb.Append("== симпатия ==\n");
        foreach (var kv in GameState.Relations) sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
        GUI.Box(new Rect(Screen.width - 330, 10, 320, Mathf.Min(Screen.height - 20, 40 + 18 * (GameState.Flags.Count + GameState.Relations.Count + 2))), "");
        GUI.Label(new Rect(Screen.width - 322, 14, 310, Screen.height - 30), sb.ToString(), style);
    }
}
