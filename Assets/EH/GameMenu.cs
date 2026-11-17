using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

public sealed class GameMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; } = true;
    public static GameMenu Instance { get; private set; }
    public const float AutoSaveInterval = 600f;
    public bool SessionActive { get; private set; }
    public float PlayedSeconds { get; private set; }
    public float AutoSaveElapsed { get; private set; }
    static int nextAction;
    static SaveGame.Data pendingLoad;
    DayDirector director;
    GameObject screen, controls, chapters;
    Text status, heading;
    Transform root;
    EventSystem eventSystem;
    SaveGame.Data available;
    bool confirmNew, loading;
    public bool ChaptersOpen { get; private set; }
    int openedFrame;
    float priorTimeScale = 1f;
    static readonly Color Ink = new Color(0.89f, 0.91f, 0.90f);
    static readonly Color Muted = new Color(0.59f, 0.65f, 0.67f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; IsOpen = true; nextAction = 0; pendingLoad = null; Time.timeScale = 1f; }

    public static void Boot(DayDirector owner)
    {
        var menu = new GameObject("GameMenu").AddComponent<GameMenu>();
        Instance = menu; menu.director = owner;
        IsOpen = true; Time.timeScale = 0f;
        menu.Build();
        menu.StartCoroutine(menu.Begin());
    }
    IEnumerator Begin()
    {
        // Дождаться Start у инвентаря, NPC и визуальных компонентов.
        loading = true;
        yield return null;
        int action = nextAction; nextAction = 0;
        if (action == 2 && pendingLoad != null)
        {
            var data = pendingLoad; pendingLoad = null;
            try
            {
                SaveGame.Restore(data);
                PlayedSeconds = data.playedSeconds;
                SessionActive = true; loading = false; Close();
                if(GameState.Get("день_завершён")>0) MouseChapterEnd.Show();
            }
            catch (Exception e)
            {
                SessionActive = false; loading = false;
                Story.CutsceneLock = false;
                Show(); status.text = "Не удалось загрузить игру: " + e.Message;
                Debug.LogWarning("[Save] " + status.text);
            }
        }
        else if (action == 1 || action == 3)
        {
            GameState.ResetAll(); Story.Tasks.Clear(); Story.ClearWatchers(); Story.CutsceneLock = false;
            DialogueRunner.HardReset();
            SessionActive = true; loading = false; Close();
            if (director.autoStart) DialogueRunner.Play(director.startNode);
            yield return null;
            SaveNow(false);
        }
        else { loading = false; Show(); }
    }

    void Update()
    {
        if (loading) return;
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && Time.frameCount > openedFrame
            && !GameUI.Reading && Time.frameCount > GameUI.ClosedFrame + 1)
        {
            if (!IsOpen && SessionActive) Show();
            else if (IsOpen && confirmNew) { confirmNew = false; Show(); }
            else if (IsOpen && ChaptersOpen) { ChaptersOpen = false; Show(); }
            else if (IsOpen && SessionActive) Close();
        }
        if (!SessionActive || IsOpen || Time.timeScale <= 0f) return;
        PlayedSeconds += Time.unscaledDeltaTime;
        AutoSaveElapsed += Time.unscaledDeltaTime;
        if (AutoSaveElapsed >= AutoSaveInterval)
        {
            if (!SaveNow(false)) AutoSaveElapsed = AutoSaveInterval - 30f;
        }
    }

    public static void OpenPause() { if (Instance && Instance.SessionActive) Instance.Show(); }
    public static void RestartWithoutMenu() { nextAction = 3; IsOpen = true; Time.timeScale = 0f; }
    public void NewGame()
    {
        if (!confirmNew && (SessionActive || SaveGame.Read() != null)) { confirmNew = true; Show(); return; }
        Reload(1);
    }
    public void OpenChapters() { ChaptersOpen = true; confirmNew = false; Show(); }
    public void CloseChapters() { ChaptersOpen = false; Show(); }
    void ShowHelp() { GameUI.Read("Как играть",EhScript.GetPages("управление")); }
    public void StartChapter(int chapter)
    {
        if (chapter != 1) return;
        ChaptersOpen = false;
        NewGame();
    }
    public void ContinueGame()
    {
        if (SessionActive) { Close(); return; }
        var data = SaveGame.Read();
        if (data == null) { status.text = string.IsNullOrEmpty(SaveGame.LastError) ? "Сохранений пока нет." : SaveGame.LastError; return; }
        pendingLoad = data; Reload(2);
    }
    public bool SaveNow(bool notify = true)
    {
        if (!SessionActive || loading) return false;
        bool saved = SaveGame.Write(PlayedSeconds);
        if (saved)
        {
            AutoSaveElapsed = 0f;
            if (notify) { if (IsOpen) status.text = "Игра сохранена · " + DateTime.Now.ToString("HH:mm"); else GameUI.Toast("Игра сохранена"); }
        }
        else
        {
            if (IsOpen) status.text = SaveGame.LastError;
            else GameUI.Toast(SaveGame.LastError, 8f);
        }
        return saved;
    }
    public void MainMenu()
    {
        if (SessionActive && !SaveNow()) return;
        Reload(0);
    }
    public void ExitGame()
    {
        if (SessionActive && !SaveNow()) return;
        SessionActive = false;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
    void OnApplicationQuit() { if (SessionActive && !loading) SaveNow(false); }
    void Reload(int action)
    {
        loading = true; SessionActive = false; nextAction = action;
        IsOpen = true; Time.timeScale = 0f;
        DialogueRunner.HardReset();
        Story.ClearWatchers(); Story.Tasks.Clear();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
    void Close()
    {
        IsOpen = false; confirmNew = false; ChaptersOpen = false; screen.SetActive(false);
        Time.timeScale = priorTimeScale > 0f ? priorTimeScale : 1f;
        openedFrame = Time.frameCount;
        GameUI.ClosedFrame = Time.frameCount;
    }
    void Show()
    {
        if (!IsOpen) priorTimeScale = Time.timeScale;
        IsOpen = true; Time.timeScale = 0f; openedFrame = Time.frameCount;
        screen.SetActive(true);
        foreach (Transform child in controls.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        foreach (Transform child in chapters.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        chapters.SetActive(ChaptersOpen && !confirmNew);
        available = SaveGame.Read();
        heading.text = SessionActive ? "Пауза" : "";
        if (confirmNew)
        {
            heading.text = "Новая игра";
            status.text = "Начать заново? Текущий прогресс будет заменён.";
            AddButton("Начать новую игру", 0, NewGame, true);
            AddButton("Назад", 1, () => { confirmNew = false; Show(); });
        }
        else if (ChaptersOpen)
        {
            heading.text = "Главы";
            status.text = "Глава 1 доступна. Главы 2–7 закрыты.";
            AddButton("Назад", 0, CloseChapters);
            for (int i = 1; i <= 7; i++)
            {
                int chapter = i;
                var button = AddButton(i == 1 ? "Глава 1   /   Подлёт" : "Глава " + i, i - 1,
                    () => StartChapter(chapter), i == 1, i == 1, chapters.transform);
                if (i > 1) AddLock(button.transform);
            }
        }
        else if (SessionActive)
        {
            status.text = "Автосохранение каждые 10 минут игры.";
            AddButton("Продолжить", 0, ContinueGame, true);
            AddButton("Сохранить игру", 1, () => SaveNow());
            AddButton("Главы", 2, OpenChapters);
            AddButton("Как играть", 3, ShowHelp);
            AddButton("Выйти в главное меню", 4, MainMenu);
            AddButton("Выйти из игры", 5, ExitGame);
        }
        else
        {
            string date = available != null && DateTime.TryParse(available.savedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var savedAt)
                ? savedAt.ToLocalTime().ToString("dd.MM.yyyy · HH:mm") : "";
            status.text = available == null ? (string.IsNullOrEmpty(SaveGame.LastError) ? "Сохранений пока нет." : SaveGame.LastError)
                : "День " + available.day + " · " + date + (string.IsNullOrEmpty(SaveGame.LastError) ? "" : "\n" + SaveGame.LastError);
            AddButton("Продолжить", 0, ContinueGame, available != null, available != null);
            AddButton("Начать игру", 1, NewGame, available == null);
            AddButton("Главы", 2, OpenChapters);
            AddButton("Как играть", 3, ShowHelp);
            AddButton("Выйти из игры", 4, ExitGame);
        }
    }

    void Build()
    {
        screen = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        screen.transform.SetParent(transform, false);
        var canvas = screen.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
        var scaler = screen.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = 0.5f;
        root = screen.transform;
        var background = new GameObject("SpaceBackdrop", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        background.transform.SetParent(root, false);
        Rect((RectTransform)background.transform, Vector2.zero, Vector2.one);
        var art = background.GetComponent<RawImage>();
        art.texture = Resources.Load<Texture2D>("Menu/main_background");
        art.raycastTarget = false;
        if (art.texture)
        {
            var fit = background.GetComponent<AspectRatioFitter>();
            fit.aspectRatio = art.texture.width / (float)art.texture.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        }
        var logo = Resources.Load<Texture2D>("Menu/title_logo");
        if (logo)
        {
            var titleObject = new GameObject("Title", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            titleObject.transform.SetParent(root, false);
            var title = titleObject.GetComponent<RawImage>();
            title.texture = logo;
            title.raycastTarget = false;
            Rect(title.rectTransform, new Vector2(0.075f, 0.85f), new Vector2(0.435f, 0.85f));
            var fit = titleObject.GetComponent<AspectRatioFitter>();
            fit.aspectRatio = logo.width / (float)logo.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
        }
        else
        {
            var title = Label("Title", root, "ГОРИЗОНТ СОБЫТИЙ", 64, Ink);
            Rect(title.rectTransform, new Vector2(0.075f, 0.79f), new Vector2(0.92f, 0.91f));
        }
        heading = Label("Heading", root, "", 25, Muted);
        Rect(heading.rectTransform, new Vector2(0.078f, 0.68f), new Vector2(0.40f, 0.74f));
        controls = new GameObject("Buttons", typeof(RectTransform)); controls.transform.SetParent(root, false);
        Rect((RectTransform)controls.transform, new Vector2(0.075f, 0.24f), new Vector2(0.29f, 0.62f));
        chapters = new GameObject("Chapters", typeof(RectTransform)); chapters.transform.SetParent(root, false);
        Rect((RectTransform)chapters.transform, new Vector2(0.46f, 0.21f), new Vector2(0.90f, 0.70f));
        status = Label("Status", root, "", 20, Muted);
        Rect(status.rectTransform, new Vector2(0.078f, 0.14f), new Vector2(0.50f, 0.23f));
        var line = Image("FooterLine", root, new Color(0.20f, 0.24f, 0.25f));
        Rect(line.rectTransform, new Vector2(0.075f, 0.09f), new Vector2(0.925f, 0.091f));
        eventSystem = EventSystem.current;
        if (!eventSystem)
        {
            var input = new GameObject("MenuInput", typeof(EventSystem), typeof(InputSystemUIInputModule));
            input.transform.SetParent(transform, false);
            input.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            eventSystem = input.GetComponent<EventSystem>();
        }
    }
    Button AddButton(string caption, int row, UnityEngine.Events.UnityAction action, bool primary = false, bool interactable = true, Transform parent = null)
    {
        var image = Image(caption, parent ? parent : controls.transform, Color.white);
        var rect = image.rectTransform; rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f); rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(0f, -row * 66f); rect.sizeDelta = new Vector2(parent ? 680f : 410f, 54f);
        var button = image.gameObject.AddComponent<MenuButton>();
        button.targetGraphic = image;
        button.interactable = interactable;
        button.onClick.AddListener(action);
        var label = Label("Label", image.transform, caption, 24, Ink);
        Rect(label.rectTransform, Vector2.zero, Vector2.one); label.rectTransform.offsetMin = new Vector2(22f, 0f);
        var marker = Image("FocusMark", image.transform, Color.white);
        Rect(marker.rectTransform, new Vector2(0f, 0.19f), new Vector2(0f, 0.81f));
        marker.rectTransform.offsetMin = new Vector2(7f, 0f);
        marker.rectTransform.offsetMax = new Vector2(10f, 0f);
        marker.raycastTarget = false;
        button.Configure(label, marker, primary);
        if (eventSystem && interactable && (primary || eventSystem.currentSelectedGameObject == null)) eventSystem.SetSelectedGameObject(button.gameObject);
        return button;
    }
    static void AddLock(Transform parent)
    {
        var body = Image("LockBody", parent, Muted);
        var r = body.rectTransform; r.anchorMin = r.anchorMax = new Vector2(1f, 0.5f); r.sizeDelta = new Vector2(16f, 13f); r.anchoredPosition = new Vector2(-28f, -3f);
        var hoop = Image("LockHoop", parent, Muted);
        r = hoop.rectTransform; r.anchorMin = r.anchorMax = new Vector2(1f, 0.5f); r.sizeDelta = new Vector2(12f, 12f); r.anchoredPosition = new Vector2(-28f, 7f);
        var cutout = Image("LockOpening", hoop.transform, new Color(0.025f, 0.04f, 0.05f));
        Rect(cutout.rectTransform, new Vector2(0.2f, 0f), new Vector2(0.8f, 0.75f));
        body.raycastTarget = hoop.raycastTarget = cutout.raycastTarget = false;
    }
    static Image Image(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>(); image.color = color; return image;
    }
    static Text Label(string name, Transform parent, string value, int size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>(); text.font = MouseUi.Font;
        text.text = value; text.fontSize = size; text.color = color; text.raycastTarget = false;
        text.alignment = TextAnchor.MiddleLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }
    static void Rect(RectTransform rect, Vector2 min, Vector2 max) { rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    void OnDestroy() { if (Instance == this) Instance = null; }
}
