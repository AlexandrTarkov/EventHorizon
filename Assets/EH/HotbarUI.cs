using UnityEngine;
using UnityEngine.UI;

// Хотбар: пять ячеек внизу экрана. Собирается кодом, чтобы не таскать префабы,
// пока всё на плейсхолдерах.
//
// Заметка на будущее: интерфейс в игре задуман диегетическим (статус станции —
// через терминалы, без HUD). Хотбар — сознательное исключение; когда дойдём до
// финального вида, его можно увести в тот же язык (пояс с инструментами и т.п.).
public class HotbarUI : MonoBehaviour
{
    public HandInventory inventory;

    [Header("Вид")]
    public int cellSize = 56;
    public int cellGap = 8;
    public int bottomMargin = 24;

    Image[] cells;
    Image[] icons;
    Text hint;
    Button menuButton,dropButton,journalButton;

    static readonly Color Idle = new Color(0.10f, 0.11f, 0.13f, 0.75f);
    static readonly Color Active = new Color(0.55f, 0.62f, 0.72f, 0.95f);

    void Start()
    {
        if (!inventory) inventory = FindAnyObjectByType<HandInventory>();
        Build();
    }

    void Build()
    {
        var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        int n = inventory ? inventory.Slots.Length : 5;
        cells = new Image[n];
        icons = new Image[n];

        float totalWidth = n * cellSize + (n - 1) * cellGap;
        float startX = -totalWidth * 0.5f + cellSize * 0.5f;

        for (int i = 0; i < n; i++)
        {
            var cell = NewImage("Slot" + (i + 1), canvasGo.transform, Idle);
            var rt = cell.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(cellSize, cellSize);
            rt.anchoredPosition = new Vector2(startX + i * (cellSize + cellGap), bottomMargin);
            cells[i] = cell;
            int slot=i;
            cell.raycastTarget=true;
            cell.gameObject.AddComponent<Button>().onClick.AddListener(()=>{
                if(!Story.InputLocked&&!GameUI.Reading) inventory.Select(slot);
            });

            var icon = NewImage("Icon", cell.transform, Color.clear);
            var irt = icon.rectTransform;
            irt.anchorMin = new Vector2(0.5f, 0.5f);
            irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.sizeDelta = new Vector2(cellSize * 0.55f, cellSize * 0.55f);
            irt.anchoredPosition = Vector2.zero;
            icons[i] = icon;
        }
        var drop=MouseUi.AddButton(canvasGo.transform,"Выбросить",Vector2.zero,new Vector2(170,48),()=>inventory.DropInHand());
        dropButton=drop;
        var dropRect=(RectTransform)drop.transform;
        dropRect.anchorMin=dropRect.anchorMax=dropRect.pivot=new Vector2(.5f,0);
        dropRect.anchoredPosition=new Vector2(totalWidth*.5f+110,bottomMargin);
        var menu=MouseUi.AddButton(canvasGo.transform,"Меню",Vector2.zero,new Vector2(170,48),()=>GameMenu.OpenPause());
        menuButton=menu;
        var menuRect=(RectTransform)menu.transform;
        menuRect.anchorMin=menuRect.anchorMax=menuRect.pivot=Vector2.zero;
        menuRect.anchoredPosition=new Vector2(35,bottomMargin);
        journalButton=MouseUi.AddButton(canvasGo.transform,"Журнал",Vector2.zero,new Vector2(170,48),()=>NtoStationPanel.Open(NtoStationPanel.Page.Journal));
        var journalRect=(RectTransform)journalButton.transform;
        journalRect.anchorMin=journalRect.anchorMax=journalRect.pivot=Vector2.zero;
        journalRect.anchoredPosition=new Vector2(225,bottomMargin);

        hint = NewText("Hint", canvasGo.transform);
        if (hint)
        {
            var hrt = hint.rectTransform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0f);
            hrt.pivot = new Vector2(0.5f, 0f);
            hrt.sizeDelta = new Vector2(1000f, 32f);
            hrt.anchoredPosition = new Vector2(0f, bottomMargin + cellSize + 10f);
        }
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Text NewText(string name, Transform parent)
    {
        var font = MouseUi.Font;
        if (!font) return null;                       // без шрифта просто нет подсказки

        var go = new GameObject(name, typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = 20;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color(0.8f, 0.85f, 0.9f, 0.9f);
        t.raycastTarget = false;
        return t;
    }

    // Длинные предметы (ключ, фонарик) — по диагонали, чтобы влезли в квадратную ячейку.
    static float ArtAngle(Item2D item)
    {
        var b = item.Icon.bounds.size;
        return b.x > b.y * 1.6f ? 35f : 0f;
    }

    // Когда рядом несколько целей — подсказка про [Ctrl] и номер выбранной.
    string ChoiceSuffix() => inventory.ChoiceCount > 1
        ? "   [Ctrl] другой (" + (inventory.ChoiceIndex + 1) + "/" + inventory.ChoiceCount + ")"
        : "";

    void Update()
    {
        if (!inventory || cells == null) return;
        menuButton.gameObject.SetActive(!DialogueRunner.Busy);
        journalButton.gameObject.SetActive(!DialogueRunner.Busy&&!GameMenu.IsOpen&&GameState.Get("нто_смена_началась")>0);
        dropButton.interactable=!Story.InputLocked&&!GameUI.Reading&&inventory.InHand;

        for (int i = 0; i < cells.Length; i++)
        {
            bool active = i == inventory.ActiveSlot;
            var want = active ? UIStyle.SlotActive() : UIStyle.Slot();
            if (cells[i].sprite != want) { cells[i].sprite = want; cells[i].type = Image.Type.Sliced; }
            cells[i].color = Color.white;
            var item = inventory.Slots[i];
            if (!item) { icons[i].color = Color.clear; continue; }
            if (item.HasArt)
            {
                // Иконка — сама картинка предмета, повёрнутая длинной стороной по диагонали.
                if (icons[i].sprite != item.Icon) { icons[i].sprite = item.Icon; icons[i].preserveAspect = true; }
                icons[i].color = Color.white;
                icons[i].rectTransform.localEulerAngles = new Vector3(0f, 0f, ArtAngle(item));
                icons[i].rectTransform.sizeDelta = new Vector2(cellSize * 0.86f, cellSize * 0.86f);
            }
            else
            {
                icons[i].sprite = null;
                icons[i].color = item.Color;
                icons[i].rectTransform.localEulerAngles = Vector3.zero;
                icons[i].rectTransform.sizeDelta = new Vector2(cellSize * 0.55f, cellSize * 0.55f);
            }
        }

        if (hint)
        {
            if (GameUI.Reading || Story.InputLocked) hint.text = "";
            else if (inventory.Usable) hint.text = inventory.UsePrompt.Replace("[E]","[ПКМ]");
            else if (inventory.Nearby) hint.text = "[ЛКМ] взять — " + inventory.Nearby.itemName;
            else if (inventory.InHand)
                hint.text = inventory.InHand.itemName+"   ·   Колёсико — сменить слот"
                            + (string.IsNullOrEmpty(inventory.InHand.heldHint) ? "" : "   " + inventory.InHand.heldHint.Replace("[F]","[ПКМ]"));
            else hint.text = "";
        }
    }
}
