using UnityEngine;

// Генератор — источник питания для PowerGrid. Пока ЗАГЛУШКА: простой
// выключатель. Топливо, выработка, поломки и прочее — когда дойдём до механики
// генератора; сеть и лампы уже на него смотрят.
//
// Состояние пишется в флаг «генератор_работает» (1/0) — сценарий может на него
// реагировать (@when …).
public class Generator : Interactable
{
    public bool startRunning = true;
    public SpriteRenderer indicator;        // лампочка состояния (ставит билдер)

    public bool Running { get; private set; }

    static readonly Color OnColor = new Color(0.3f, 1f, 0.5f);
    static readonly Color OffColor = new Color(1f, 0.25f, 0.2f);

    // Работающий генератор мелко дрожит (корпус и решётка), остановленный — замирает.
    Transform[] shakers;
    Vector3[] shakeBase;
    float run;    // 0..1, плавный разгон и остановка

    protected override void Awake()
    {
        base.Awake();
        Running = startRunning;
        run = Running ? 1f : 0f;
        var list = new System.Collections.Generic.List<Transform>();
        foreach (Transform ch in transform) if (ch.name == "Корпус" || ch.name == "Решётка") list.Add(ch);
        shakers = list.ToArray();
        shakeBase = new Vector3[shakers.Length];
        for (int i = 0; i < shakers.Length; i++) shakeBase[i] = shakers[i].localPosition;
        Refresh();
    }

    void Update()
    {
        run = Mathf.MoveTowards(run, Running ? 1f : 0f, Time.deltaTime * 0.8f);
        float t = Time.time;
        Vector3 off = new Vector3(Mathf.Sin(t * 61f) * 0.006f, Mathf.Sin(t * 47f + 1f) * 0.008f, 0f) * run;
        for (int i = 0; i < shakers.Length; i++) if (shakers[i]) shakers[i].localPosition = shakeBase[i] + off;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        PowerGrid.Register(this);
    }

    protected override void OnDisable()
    {
        PowerGrid.Unregister(this);
        base.OnDisable();
    }

    public override string Prompt(HandInventory who)
        => NtoStationSystem.Instance?"[ПКМ] распределение резерва — "+displayName:"[E] " + (Running ? "остановить" : "запустить") + " — " + displayName;

    public override void Use(HandInventory who)
    {
        if(NtoStationSystem.Instance){NtoStationSystem.Instance.OpenPower();return;}
        SetRunning(!Running);
        Sfx.Play(Running ? "gen_on" : "gen_off");
        GameUI.Toast(Running ? "Генератор запущен" : "Генератор остановлен — станция обесточена");
    }

    // Программно (сюжетные сбои): без сообщений.
    public void SetRunning(bool value)
    {
        Running = value;
        Refresh();
    }

    void Refresh()
    {
        GameState.Set("генератор_работает", Running ? 1 : 0);
        SetBaseColor(indicator, Running ? OnColor : OffColor);
    }
}
