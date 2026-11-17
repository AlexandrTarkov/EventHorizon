using UnityEngine;
using UnityEngine.InputSystem;

// Ремонт по-баротравмовски: нужен инструмент в руке, [E] ЗАЖАТЬ и держать, пока
// заполняется полоска. Отпустил или отошёл — прогресс сбрасывается.
public class Repairable : Interactable
{
    [Header("Ремонт")]
    public string requireTool = "Гаечный ключ";
    public float seconds = 4f;
    public string doneFlag = "";
    public string doneNode = "";       // сценарий после починки
    public string noToolNode = "";     // сценарий, если нет инструмента (иначе — короткая подсказка)
    public Color fixedColor = new Color(0.35f, 0.95f, 0.55f);
    public SpriteRenderer indicator;   // лампочка: красная, пока сломано

    public bool Fixed { get; private set; }
    public void RestoreFixed(bool value) { Fixed = value; progress = 0f; repairer = null; Refresh(); }

    HandInventory repairer;
    float progress;
    float sparkTimer;

    void Reset()
    {
        displayName = "Щиток";
        verb = "чинить";
        zoneSize = new Vector2(1.6f, 1.6f);
    }

    protected override void Awake()
    {
        base.Awake();
        Refresh();
    }

    public override string Prompt(HandInventory who)
    {
        if(NtoStationSystem.Instance&&NtoStationSystem.Instance.Owns(this))return NtoStationSystem.Instance.RepairPrompt(this);
        if (Fixed) return "— " + displayName + " (исправен)";
        bool hasTool = who.InHand && who.InHand.itemName == requireTool;
        return hasTool ? "[ПКМ] удерживать — чинить: " + displayName : "Нужно в руке: " + requireTool + " — " + displayName;
    }

    public override void Use(HandInventory who)
    {
        if(NtoStationSystem.Instance&&NtoStationSystem.Instance.BeforeRepairUse(this,who))return;
        if (Fixed) return;
        if (!(who.InHand && who.InHand.itemName == requireTool))
        {
            if (!string.IsNullOrEmpty(noToolNode)) DialogueRunner.Play(noToolNode);
            else GameUI.Toast("Нужен инструмент в руке: " + requireTool);
            return;
        }
        repairer = who;
        progress = 0f;
    }

    void Update()
    {
        if (repairer == null || Fixed) return;
        bool holding = repairer.UseHeld && !Story.InputLocked
                       && repairer.Usable == this
                       && repairer.InHand && repairer.InHand.itemName == requireTool;
        if (!holding)
        {
            repairer.actionTarget = null;
            repairer = null; progress = 0f;
            GameUI.SetProgress(-1f);
            return;
        }

        // Рука у щитка и «крутит» ключ; изредка — искры.
        Vector2 work = transform.TransformPoint(zoneCenter) + new Vector3(0f, 0.1f, 0f);
        float ang = Time.time * 9f;
        repairer.actionTarget = work + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 0.07f;
        sparkTimer -= Time.deltaTime;
        if (sparkTimer <= 0f)
        {
            sparkTimer = Random.Range(0.25f, 0.7f);
            if (Random.value < 0.7f) FXHub.Sparks(work + Random.insideUnitCircle * 0.15f, Random.Range(4, 10));
        }

        float before = progress;
        progress += Time.deltaTime / Mathf.Max(0.1f, seconds);
        if ((int)(before * 8f) != (int)(progress * 8f)) Sfx.Play("tick", 0.8f);
        GameUI.SetProgress(progress, "Ремонт…");
        if (progress < 1f) return;

        Fixed = true;
        if(NtoStationSystem.Instance)NtoStationSystem.Instance.PhysicalRepairDone(this);
        repairer.actionTarget = null;
        repairer = null;
        FXHub.Sparks(work, 16);
        GameUI.SetProgress(-1f);
        Sfx.Play("ok");
        GameUI.Toast("Исправлено: " + displayName);
        if (!string.IsNullOrEmpty(doneFlag)) GameState.Set(doneFlag, 1);
        Refresh();
        if (!string.IsNullOrEmpty(doneNode)) DialogueRunner.Play(doneNode);
    }

    void Refresh()
    {
        SetBaseColor(indicator, Fixed ? fixedColor : new Color(1f, 0.25f, 0.2f));
    }
}
