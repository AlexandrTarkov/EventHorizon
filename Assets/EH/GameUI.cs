using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Два окошка, общие для всей игры: короткое сообщение внизу («Заперто») и
// панель чтения (терминал, записка, реплики). Строится кодом при первом
// обращении — в сцене ничего расставлять не нужно.
//
// Когда панель чтения открыта, GameUI.Reading == true: HandInventory на это
// время замораживает ввод персонажа.
public class GameUI : MonoBehaviour
{
    static GameUI instance;
    public static bool Reading => (instance && instance.panel && instance.panel.activeSelf) || NtoStationPanel.IsOpen;
    public static int ClosedFrame = -10;     // кадр закрытия панели чтения

    public static void Toast(string text, float seconds = 2.5f) => Get().ShowToast(text, seconds);
    public static void Read(string title, string[] pages) => Get().OpenPanel(title, pages);

    // Полоска прогресса (ремонт и т.п.): value 0..1, отрицательное — скрыть.
    public static void SetProgress(float value, string label = "") => Get().ShowProgress(value, label);

    static GameUI Get()
    {
        if (!instance)
        {
            instance = new GameObject("GameUI").AddComponent<GameUI>();
            instance.Build();
        }
        return instance;
    }

    GameObject panel, progressRoot, blocker;
    RectTransform progressFill;
    Text titleText, bodyText, footText, toastText, progressLabel;
    Button previousPage,nextPage;
    string[] pages;
    int page;
    int openedFrame = -1;
    float toastUntil;

    static readonly Color Back = new Color(0.05f, 0.07f, 0.09f, 0.94f);
    static readonly Color Ink = new Color(0.78f, 0.9f, 0.85f, 1f);

    void Build()
    {
        var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler),typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 250;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // --- сообщение: над хотбаром, по центру ---
        toastText = NewText("Toast", canvasGo.transform, 26, TextAnchor.MiddleCenter, Ink);
        var trt = toastText.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0f);
        trt.pivot = new Vector2(0.5f, 0f);
        trt.sizeDelta = new Vector2(1000f, 40f);
        trt.anchoredPosition = new Vector2(0f, 150f);
        toastText.gameObject.SetActive(false);

        blocker=new GameObject("Reading backdrop",typeof(Image));blocker.transform.SetParent(canvasGo.transform,false);
        var shade=blocker.GetComponent<Image>();shade.color=new Color(0,0,0,.6f);shade.raycastTarget=true;
        shade.rectTransform.anchorMin=Vector2.zero;shade.rectTransform.anchorMax=Vector2.one;
        shade.rectTransform.offsetMin=shade.rectTransform.offsetMax=Vector2.zero;blocker.SetActive(false);
        // --- панель чтения: по центру экрана ---
        panel = new GameObject("Panel", typeof(Image));
        panel.transform.SetParent(canvasGo.transform, false);
        var img = panel.GetComponent<Image>();
        UIStyle.ApplyFrame(img);
        img.raycastTarget = true;
        var prt = img.rectTransform;
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(1100f, 520f);

        titleText = NewText("Title", panel.transform, 30, TextAnchor.UpperLeft, new Color(0.45f, 0.85f, 0.7f));
        Place(titleText.rectTransform, new Vector2(40f, -28f), new Vector2(1020f, 44f));

        bodyText = NewText("Body", panel.transform, 28, TextAnchor.UpperLeft, Ink);
        Place(bodyText.rectTransform, new Vector2(40f, -92f), new Vector2(1020f, 340f));

        footText = NewText("Foot", panel.transform, 22, TextAnchor.LowerRight, new Color(0.5f, 0.58f, 0.6f));
        Place(footText.rectTransform, new Vector2(40f, -460f), new Vector2(1020f, 40f));
        footText.gameObject.SetActive(false);
        previousPage=MouseUi.AddButton(panel.transform,"Предыдущее",new Vector2(40,-455),new Vector2(300,44),()=>{if(page>0){page--;ShowPage();}});
        nextPage=MouseUi.AddButton(panel.transform,"Далее",new Vector2(380,-455),new Vector2(320,44),AdvancePage);
        MouseUi.AddButton(panel.transform,"Закрыть",new Vector2(740,-455),new Vector2(300,44),ClosePanel);

        panel.SetActive(false);

        // --- полоска прогресса: по центру, чуть ниже середины ---
        progressRoot = new GameObject("Progress", typeof(Image));
        progressRoot.transform.SetParent(canvasGo.transform, false);
        var pimg = progressRoot.GetComponent<Image>();
        UIStyle.ApplyFrame(pimg, 0.92f);
        pimg.raycastTarget = false;
        var prt2 = pimg.rectTransform;
        prt2.anchorMin = prt2.anchorMax = new Vector2(0.5f, 0.5f);
        prt2.sizeDelta = new Vector2(420f, 34f);
        prt2.anchoredPosition = new Vector2(0f, -170f);

        var fillGo = new GameObject("Fill", typeof(Image));
        fillGo.transform.SetParent(progressRoot.transform, false);
        var fimg = fillGo.GetComponent<Image>();
        fimg.sprite = UIStyle.Bar(); fimg.type = Image.Type.Sliced;
        fimg.color = new Color(0.4f, 0.9f, 0.7f, 0.95f);
        fimg.raycastTarget = false;
        progressFill = fimg.rectTransform;
        progressFill.anchorMin = new Vector2(0f, 0f); progressFill.anchorMax = new Vector2(0f, 1f);
        progressFill.pivot = new Vector2(0f, 0.5f);
        progressFill.offsetMin = new Vector2(6f, 6f); progressFill.offsetMax = new Vector2(6f, -6f);

        progressLabel = NewText("Label", progressRoot.transform, 22, TextAnchor.MiddleCenter, new Color(0.9f, 0.95f, 0.95f));
        var lrt = progressLabel.rectTransform;
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
        progressRoot.SetActive(false);
    }

    void ShowProgress(float value, string label)
    {
        if (value < 0f) { progressRoot.SetActive(false); return; }
        progressRoot.SetActive(true);
        progressLabel.text = label;
        progressFill.sizeDelta = new Vector2(414f * Mathf.Clamp01(value) - 6f, progressFill.sizeDelta.y);
    }

    static void Place(RectTransform rt, Vector2 topLeft, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeft;
        rt.sizeDelta = size;
    }

    static Text NewText(string name, Transform parent, int size, TextAnchor anchor, Color color)
    {
        var go = new GameObject(name, typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = MouseUi.Font;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        return t;
    }

    void ShowToast(string text, float seconds)
    {
        toastText.text = text;
        toastText.gameObject.SetActive(true);
        toastUntil = Time.unscaledTime + seconds;
    }

    void OpenPanel(string title, string[] p)
    {
        if (p == null || p.Length == 0) return;
        Sfx.Play("terminal");
        pages = p;
        page = 0;
        openedFrame = Time.frameCount;   // эта же [E] открыла панель — листать ею нельзя
        titleText.text = title;
        blocker.SetActive(true);
        panel.SetActive(true);
        if(UnityEngine.EventSystems.EventSystem.current) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        ShowPage();
    }

    void ShowPage()
    {
        bodyText.text = pages[page];
        previousPage.interactable=page>0;
        nextPage.GetComponentInChildren<Text>().text=page<pages.Length-1?"Далее":"Закрыть";
    }
    void ClosePanel() { panel.SetActive(false);blocker.SetActive(false);ClosedFrame=Time.frameCount; }
    void AdvancePage() { if(Time.frameCount==openedFrame)return;if(page<pages.Length-1){page++;ShowPage();}else ClosePanel(); }

    void Update()
    {
        if (toastText && toastText.gameObject.activeSelf && Time.unscaledTime > toastUntil)
            toastText.gameObject.SetActive(false);

        if (!panel || !panel.activeSelf) return;
        if (Time.frameCount == openedFrame) return;
        var k = Keyboard.current;
        if (k == null) return;

        if (k.escapeKey.wasPressedThisFrame) { ClosePanel(); return; }
        if (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)
        {
            if (page < pages.Length - 1) { page++; ShowPage(); }
            else ClosePanel();
        }
    }
}
