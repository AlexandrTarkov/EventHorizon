using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Весь интерфейс сюжета, строится кодом (в сцене ничего расставлять не нужно):
// панель реплики с «печатью», варианты выбора, затемнение, большой титр,
// подпись локации, список заданий.
public class StoryUI : MonoBehaviour
{
    static StoryUI instance;
    public static string DisplayedText => instance&&instance.panel&&instance.panel.activeSelf?instance.bodyText.text:"";
    public static int HistoryPosition => instance?instance.historyView:-1;
    public static int HistoryCount => instance?instance.history.Count:0;
    public static StoryUI I
    {
        get
        {
            if (!instance)
            {
                instance = new GameObject("StoryUI").AddComponent<StoryUI>();
                instance.Build();
            }
            return instance;
        }
    }

    [Header("Печать реплик")]
    public float charsPerSecond = 55f;

    // Режим «листать само» — для проверки сюжета и автотестов (DayDirector, F7).
    public static bool AutoAdvance;
    // Кто сейчас говорит и печатается ли реплика — по этому куклы жестикулируют.
    public static string Speaking = "";
    public static bool Typing;
    // «Говорит» — столько, сколько реплику примерно произносят (~15 знаков в секунду),
    // а не только пока она печатается: короткая строка печатается за доли секунды.
    static float talkUntil;
    public static bool Talking => Time.unscaledTime < talkUntil;
    public static int AutoChoice;      // какой вариант выбирать в авторежиме (0 — первый)

    Canvas canvas;
    GameObject panel;
    Text speakerText, bodyText, hintText;
    GameObject choiceRoot;
    readonly List<Text> choiceTexts = new List<Text>();
    sealed class HistoryLine { public string speaker,html;public Color color;public FontStyle style; }
    readonly List<HistoryLine> history=new List<HistoryLine>();
    int historyView=-1;
    bool nextRequested,previousRequested;
    Button previousLine,nextLine;
    Image fade;
    Text titleBig, titleSmall, locText, questText;

    static readonly Color Back = new Color(0.03f, 0.05f, 0.07f, 0.9f);
    static readonly Color Ink = new Color(0.88f, 0.92f, 0.9f);

    // ---------- сборка ----------
    void Build()
    {
        var cg = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler),typeof(GraphicRaycaster));
        cg.transform.SetParent(transform, false);
        canvas = cg.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 70;
        var sc = cg.GetComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        var root = cg.transform;

        // --- виньетка: мягкое затемнение по краям, как у Barotrauma ---
        var vg = new GameObject("Vignette", typeof(Image));
        vg.transform.SetParent(root, false);
        var vimg = vg.GetComponent<Image>();
        vimg.sprite = MakeVignette();
        vimg.color = new Color(1f, 1f, 1f, 0.9f);
        vimg.raycastTarget = false;
        var vrt = vimg.rectTransform; vrt.anchorMin = Vector2.zero; vrt.anchorMax = Vector2.one; vrt.offsetMin = vrt.offsetMax = Vector2.zero;

        // --- панель реплики ---
        panel = new GameObject("Dialogue", typeof(Image));
        panel.transform.SetParent(root, false);
        var pi = panel.GetComponent<Image>(); UIStyle.ApplyFrame(pi); pi.raycastTarget = false;
        var prt = pi.rectTransform;
        prt.anchorMin = new Vector2(0.5f, 0f); prt.anchorMax = new Vector2(0.5f, 0f); prt.pivot = new Vector2(0.5f, 0f);
        prt.sizeDelta = new Vector2(1500f, 300f);
        prt.anchoredPosition = new Vector2(0f, 105f);

        speakerText = NewText("Speaker", panel.transform, 34, TextAnchor.UpperLeft, Ink, FontStyle.Bold);
        Place(speakerText.rectTransform, new Vector2(36f, -20f), new Vector2(1400f, 46f));
        bodyText = NewText("Body", panel.transform, 32, TextAnchor.UpperLeft, Ink, FontStyle.Normal);
        Place(bodyText.rectTransform, new Vector2(36f, -74f), new Vector2(1428f, 150f));
        hintText = NewText("Hint", panel.transform, 22, TextAnchor.LowerRight, new Color(0.5f, 0.58f, 0.6f), FontStyle.Normal);
        Place(hintText.rectTransform, new Vector2(36f, -206f), new Vector2(1428f, 36f));
        hintText.gameObject.SetActive(false);
        MouseUi.AddButton(panel.transform,"Выйти в главное меню",new Vector2(36,-238),new Vector2(400,48),()=>{if(GameMenu.Instance)GameMenu.Instance.MainMenu();});
        previousLine=MouseUi.AddButton(panel.transform,"Предыдущее",new Vector2(820,-238),new Vector2(290,48),()=>previousRequested=true);
        nextLine=MouseUi.AddButton(panel.transform,"Далее",new Vector2(1140,-238),new Vector2(324,48),()=>nextRequested=true);
        panel.SetActive(false);

        // --- варианты (над панелью) ---
        choiceRoot = new GameObject("Choices", typeof(Image));
        choiceRoot.transform.SetParent(root, false);
        var ci = choiceRoot.GetComponent<Image>(); UIStyle.ApplyFrame(ci); ci.raycastTarget = false;
        var crt = ci.rectTransform;
        crt.anchorMin = new Vector2(0.5f, 0f); crt.anchorMax = new Vector2(0.5f, 0f); crt.pivot = new Vector2(0.5f, 0f);
        crt.anchoredPosition = new Vector2(0f, 105f);
        choiceRoot.SetActive(false);

        // --- затемнение ---
        var fg = new GameObject("Fade", typeof(Image));
        fg.transform.SetParent(root, false);
        fade = fg.GetComponent<Image>(); fade.color = new Color(0, 0, 0, 0); fade.raycastTarget = false;
        var frt = fade.rectTransform; frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = frt.offsetMax = Vector2.zero;

        // --- титр ---
        titleBig = NewText("TitleBig", root, 96, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        var tb = titleBig.rectTransform; tb.anchorMin = tb.anchorMax = new Vector2(0.5f, 0.5f); tb.sizeDelta = new Vector2(1600f, 130f); tb.anchoredPosition = new Vector2(0f, 40f);
        titleSmall = NewText("TitleSmall", root, 44, TextAnchor.MiddleCenter, new Color(0.8f, 0.85f, 0.88f), FontStyle.Italic);
        var ts = titleSmall.rectTransform; ts.anchorMin = ts.anchorMax = new Vector2(0.5f, 0.5f); ts.sizeDelta = new Vector2(1600f, 70f); ts.anchoredPosition = new Vector2(0f, -50f);
        titleBig.color = new Color(1, 1, 1, 0); titleSmall.color = new Color(1, 1, 1, 0);

        // --- подпись локации (справа сверху) ---
        locText = NewText("Location", root, 28, TextAnchor.UpperRight, new Color(0.7f, 0.78f, 0.8f, 0f), FontStyle.Italic);
        var lr = locText.rectTransform; lr.anchorMin = lr.anchorMax = new Vector2(1f, 1f); lr.pivot = new Vector2(1f, 1f);
        lr.sizeDelta = new Vector2(900f, 40f); lr.anchoredPosition = new Vector2(-40f, -30f);

        // --- задания (слева сверху) ---
        questText = NewText("Quests", root, 26, TextAnchor.UpperLeft, new Color(0.82f, 0.88f, 0.85f), FontStyle.Normal);
        var qr = questText.rectTransform; qr.anchorMin = qr.anchorMax = new Vector2(0f, 1f); qr.pivot = new Vector2(0f, 1f);
        qr.sizeDelta = new Vector2(900f, 400f); qr.anchoredPosition = new Vector2(40f, -30f);
    }

    static Sprite MakeVignette()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - n * 0.5f) / (n * 0.5f), dy = (y - n * 0.5f) / (n * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1.45f, d)) * 0.55f;
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }

    static void Place(RectTransform rt, Vector2 topLeft, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeft;
        rt.sizeDelta = size;
    }

    static Text NewText(string name, Transform parent, int size, TextAnchor anchor, Color color, FontStyle style)
    {
        var go = new GameObject(name, typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = MouseUi.Font;
        t.fontSize = size; t.alignment = anchor; t.color = color; t.fontStyle = style;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = true;
        return t;
    }

    // ---------- реплики ----------
    static bool AdvancePressed()
    {
        if (GameMenu.IsOpen || GameUI.Reading || Time.frameCount <= GameUI.ClosedFrame + 1) return false;
        if(I.nextRequested) {I.nextRequested=false;return true;}
        if (AutoAdvance) return true;
        var k = Keyboard.current; var m = Mouse.current;
        return (k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame))
               || (m != null && m.leftButton.wasPressedThisFrame&&!MouseWorldControl.PointerOverUI());
    }

    public IEnumerator Say(string speaker, string aside, string text)
    {
        choiceRoot.SetActive(false);
        panel.SetActive(true);

        Sfx.Play("blip", 0.6f);
        Color c = EhScript.SpeakerColor(speaker);
        Speaking = speaker ?? "";
        talkUntil = Time.unscaledTime + Mathf.Clamp((text ?? "").Length / 15f, 0.6f, 4f);
        speakerText.text = speaker;
        speakerText.color = c;
        speakerText.fontStyle = FontStyle.Bold;

        string asideHtml = string.IsNullOrEmpty(aside) ? "" : "<i><color=#9fb0b3>(" + aside + ")</color></i> ";
        yield return Type(asideHtml, text);
    }

    public IEnumerator Narrate(string text)
    {
        choiceRoot.SetActive(false);
        panel.SetActive(true);
        speakerText.text = "";
        Speaking = "";
        yield return Type("<i><color=#aebcbf>", text, "</color></i>");
    }

    IEnumerator Type(string prefix, string text, string suffix = "")
    {
        nextRequested=previousRequested=false;
        history.Add(new HistoryLine{speaker=speakerText.text,html=prefix+text+suffix,color=speakerText.color,style=speakerText.fontStyle});
        historyView=history.Count-1;
        hintText.text = "";
        float shown = 0f;
        bodyText.text = prefix + suffix;
        Typing = true;
        yield return null;                                   // кнопка, открывшая диалог, не листает его же

        while (shown < text.Length)
        {
            if (GameMenu.IsOpen || Time.frameCount <= GameUI.ClosedFrame + 1) { yield return null; continue; }
            if (AdvancePressed()) { shown = text.Length; break; }
            shown += charsPerSecond * Time.unscaledDeltaTime;
            bodyText.text = prefix + text.Substring(0, Mathf.Min(text.Length, (int)shown)) + suffix;
            yield return null;
        }
        bodyText.text = prefix + text + suffix;
        Typing = false;

        yield return null;
        while(true) {
            if(GameMenu.IsOpen) {yield return null;continue;}
            if(previousRequested) {
                previousRequested=false;
                if(historyView>0) {historyView--;ShowHistory();}
                yield return null;continue;
            }
            if(AdvancePressed()) {
                if(historyView<history.Count-1) {historyView++;ShowHistory();yield return null;continue;}
                break;
            }
            yield return null;
        }
        hintText.text = "";
    }
    void ShowHistory()
    {
        var line=history[historyView];speakerText.text=line.speaker;speakerText.color=line.color;speakerText.fontStyle=line.style;
        bodyText.text=line.html;Speaking=line.speaker;talkUntil=Time.unscaledTime+.5f;
    }

    public void HidePanel()
    {
        Speaking = ""; Typing = false; talkUntil = 0f;
        panel.SetActive(false);
        choiceRoot.SetActive(false);
        history.Clear();historyView=-1;nextRequested=previousRequested=false;
    }

    public string Location => locText ? locText.text : "";
    public void ClearOverlay() { HidePanel(); titleBig.text = ""; titleSmall.text = ""; fade.color = new Color(0f, 0f, 0f, 0f); }

    public int LastChoice { get; private set; }

    public IEnumerator Choose(string header, List<string> options)
    {
        panel.SetActive(true);
        speakerText.text = "";
        bodyText.text = string.IsNullOrEmpty(header) ? "" : "<i>" + header + "</i>";
        hintText.text = "";

        while (choiceTexts.Count < options.Count)
        {
            var t = NewText("Opt" + choiceTexts.Count, choiceRoot.transform, 30, TextAnchor.MiddleLeft, Ink, FontStyle.Normal);
            choiceTexts.Add(t);
        }
        float rowH = 46f;
        var crt = (RectTransform)choiceRoot.transform;
        crt.sizeDelta = new Vector2(1500f, 24f + rowH * options.Count);
        crt.anchoredPosition = new Vector2(0f, 105f + 300f + 6f);
        for (int i = 0; i < choiceTexts.Count; i++)
        {
            bool on = i < options.Count;
            choiceTexts[i].gameObject.SetActive(on);
            if (!on) continue;
            var rt = choiceTexts[i].rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(1428f, rowH); rt.anchoredPosition = new Vector2(36f, -12f - rowH * i);
        }
        choiceRoot.SetActive(true);

        int sel = 0;
        yield return null;
        while (true)
        {
            if (GameMenu.IsOpen || Time.frameCount <= GameUI.ClosedFrame + 1) { yield return null; continue; }
            if (AutoAdvance) { sel = Mathf.Clamp(AutoChoice, 0, options.Count - 1); goto picked; }
            var k = Keyboard.current; var m = Mouse.current;

            if (k != null)
            {
                if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) sel = (sel - 1 + options.Count) % options.Count;
                if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) sel = (sel + 1) % options.Count;
                for (int i = 0; i < options.Count && i < 9; i++)
                    if (k[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) { sel = i; goto picked; }
                if (k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) goto picked;
            }
            if (m != null)
            {
                Vector2 mp = m.position.ReadValue();
                for (int i = 0; i < options.Count; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(choiceTexts[i].rectTransform, mp, null))
                    {
                        sel = i;
                        if (m.leftButton.wasPressedThisFrame) goto picked;
                    }
            }

            for (int i = 0; i < options.Count; i++)
            {
                bool on = i == sel;
                choiceTexts[i].text = (on ? "<b>▶ " : "   ") + (i + 1) + ". " + options[i] + (on ? "</b>" : "");
                choiceTexts[i].color = on ? new Color(1f, 0.95f, 0.7f) : new Color(0.75f, 0.8f, 0.8f);
            }
            yield return null;
        }
    picked:
        LastChoice = sel;
        choiceRoot.SetActive(false);
        yield return null;
    }

    // ---------- затемнение, титр, локация ----------
    public IEnumerator Fade(float target, float seconds)
    {
        float from = fade.color.a;
        if (seconds <= 0.01f) { SetFade(target); yield break; }
        for (float t = 0; t < seconds;)
        {
            if (GameMenu.IsOpen) { yield return null; continue; }
            SetFade(Mathf.Lerp(from, target, t / seconds));
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        SetFade(target);
    }

    void SetFade(float a) { var c = fade.color; c.a = a; fade.color = c; }

    public IEnumerator Title(string big, string small, float hold)
    {
        titleBig.text = big; titleSmall.text = small;
        yield return TitleAlpha(0f, 1f, 1.0f);
        yield return DialogueRunner.PauseAwareWait(hold);
        yield return TitleAlpha(1f, 0f, 1.0f);
    }

    IEnumerator TitleAlpha(float a, float b, float sec)
    {
        for (float t = 0; t < sec;)
        {
            if (GameMenu.IsOpen) { yield return null; continue; }
            float v = Mathf.Lerp(a, b, t / sec);
            titleBig.color = new Color(1, 1, 1, v);
            titleSmall.color = new Color(0.8f, 0.85f, 0.88f, v);
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        titleBig.color = new Color(1, 1, 1, b);
        titleSmall.color = new Color(0.8f, 0.85f, 0.88f, b);
    }

    Coroutine locRoutine;
    public void SetLocation(string text)
    {
        if (locRoutine != null) StopCoroutine(locRoutine);
        locRoutine = StartCoroutine(LocRoutine(text));
    }

    IEnumerator LocRoutine(string text)
    {
        locText.text = text;
        for (float t = 0; t < 0.6f; t += Time.unscaledDeltaTime) { locText.color = new Color(0.7f, 0.78f, 0.8f, t / 0.6f); yield return null; }
        yield return new WaitForSecondsRealtime(4f);
        for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { locText.color = new Color(0.7f, 0.78f, 0.8f, 1f - t / 1.5f); yield return null; }
        locText.color = new Color(0.7f, 0.78f, 0.8f, 0f);
    }

    // ---------- задания ----------
    void Update()
    {
        if(previousLine) {
            previousLine.gameObject.SetActive(!choiceRoot.activeSelf);
            nextLine.gameObject.SetActive(!choiceRoot.activeSelf);
            previousLine.interactable=!GameMenu.IsOpen&&!Typing&&historyView>0;
            nextLine.interactable=!GameMenu.IsOpen;
        }
        if (!questText) return;
        var sb = new System.Text.StringBuilder();
        foreach (var t in Story.Tasks)
        {
            if (t.done && Time.unscaledTime - t.doneAt > 6f) continue;
            if (t.done) sb.Append("<color=#6f8f80>✓ ").Append(t.text).Append("</color>\n");
            else sb.Append("▪ ").Append(t.text).Append('\n');
        }
        questText.text = sb.ToString();
    }
}
