using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Дверь между отсеками. Закрытая — твёрдая стена (для персонажа, его
// конечностей и вещей), открытая — проём; створка плавно уезжает вверх.
// Может быть заперта предметом-ключом (itemName у Item2D, в любом слоте
// хотбара) или сюжетом (Lock Flag: пока флаг не поставлен — заперта, что бы
// ни было в карманах). Закрыть, пока в проёме кто-то стоит или лежит вещь,
// нельзя: иначе плита выросла бы прямо в теле и вытолкнула его.
public class Door : Interactable
{
    [Header("Идентификатор (для сценария: @event открыть_шлюз и т.п.)")]
    public string doorId = "";

    [Header("Замок")]
    public string requiredItem = "";     // пусто — не заперта ключом
    public bool consumeKey = false;      // ключ-карта обычно остаётся
    public string lockFlag = "";         // не пусто — заперта, пока флаг не станет > 0
    public string lockedMessage = "";    // что показать, если заперта сюжетом

    [Header("Состояние")]
    public bool startOpen = false;
    public float slideTime = 0.35f;

    public Collider2D blocker;           // твёрдая плита (ставит билдер)
    public SpriteRenderer panel;         // что рисуем
    // Створка уезжает вверх целиком (под маску проёма), а не сжимается —
    // так рисунок двери не плющится. Ставит билдер вместе с маской.
    public bool slideUp;

    [Header("Лампа над дверью: красная — заперто, жёлтая — закрыто, зелёная — открыто")]
    public SpriteRenderer indicator;     // НЕ дочерний объект двери (подсветка [E] его не трогает)
    public Light2D indicatorLight;

    static readonly List<Door> all = new List<Door>();
    public static Door Find(string id)
    {
        foreach (var d in all) if (d && d.doorId == id) return d;
        return null;
    }

    public bool IsOpen => open;
    public bool IsUnlocked => unlocked;
    public void RestoreState(bool isOpen, bool isUnlocked)
    {
        unlocked = isUnlocked;
        if (slide != null) { StopCoroutine(slide); slide = null; }
        SetOpen(isOpen, true);
    }
    public static IReadOnlyList<Door> AllDoors => all;
    public bool TryOpenForNpc()
    {
        if (LockedByStory || NeedsKey) return false;
        if (!open) SetOpen(true);
        return true;
    }

    bool open;
    bool unlocked;
    Bounds shut;
    Vector3 panelBasePos, panelBaseScale;
    Coroutine slide;

    void Reset()
    {
        displayName = "Дверь";
        verb = "открыть";
        zoneSize = new Vector2(1.6f, 4f);
    }

    protected override void OnEnable() { base.OnEnable(); all.Add(this); }
    protected override void OnDisable() { all.Remove(this); base.OnDisable(); }

    protected override void Awake()
    {
        base.Awake();
        // У выключенного коллайдера границы нулевые, поэтому габариты считаем
        // заранее и по трансформу (bounds в Awake бывает ещё не обновлён).
        if (blocker is BoxCollider2D box)
        {
            Vector3 s = blocker.transform.lossyScale;
            shut = new Bounds(blocker.transform.TransformPoint(box.offset),
                              new Vector3(Mathf.Abs(box.size.x * s.x), Mathf.Abs(box.size.y * s.y), 1f));
        }
        else if (blocker) shut = blocker.bounds;

        if (panel) { panelBasePos = panel.transform.position; panelBaseScale = panel.transform.localScale; }
        SetOpen(startOpen, instant: true);
    }

    bool LockedByStory => !string.IsNullOrEmpty(lockFlag) && GameState.Get(lockFlag) <= 0;
    bool NeedsKey => !string.IsNullOrEmpty(requiredItem) && !unlocked;

    public override string Prompt(HandInventory who)
    {
        if (open) return "[E] закрыть — " + displayName;
        if (LockedByStory || (NeedsKey && !who.Has(requiredItem))) return "[E] открыть — " + displayName + " (заперто)";
        return "[E] открыть — " + displayName;
    }

    public override void Use(HandInventory who)
    {
        if (open) { TryClose(); return; }

        if (LockedByStory)
        {
            Sfx.Play("door_deny"); GameUI.Toast(string.IsNullOrEmpty(lockedMessage) ? "Заперто" : lockedMessage);
            return;
        }
        if (NeedsKey)
        {
            if (!who.Has(requiredItem))
            {
                Sfx.Play("door_deny"); GameUI.Toast("Заперто. Нужно: " + requiredItem);
                return;
            }
            unlocked = true;
            if (consumeKey) who.Consume(requiredItem);
            Sfx.Play("ok", 0.7f); GameUI.Toast(requiredItem + " подошла — дверь открыта");
        }
        SetOpen(true);
    }

    // Программное управление (сценарий, события) — без проверок замка.
    public void Open() { unlocked = true; SetOpen(true); }
    public void Close() { SetOpen(false); }

    void TryClose()
    {
        if (blocker)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            var hits = new List<Collider2D>();
            var b = shut;
            // Бокс чуть меньше плиты: соседний пол не считаем помехой.
            Physics2D.OverlapBox(b.center, b.size * 0.9f, 0f, filter, hits);
            foreach (var h in hits)
            {
                if (h && h != blocker && h.attachedRigidbody)
                {
                    GameUI.Toast("Что-то мешает закрыть дверь");
                    return;
                }
            }
        }
        SetOpen(false);
    }

    void SetOpen(bool value, bool instant = false)
    {
        open = value;
        // Открываясь, проём освобождается сразу; закрываясь — плита встаёт сразу
        // (проверка помех уже прошла), створка просто доезжает.
        if (blocker) blocker.enabled = !open;
        verb = open ? "закрыть" : "открыть";

        if (!instant && isActiveAndEnabled) Sfx.Play("door", 0.9f);

        if (!panel) return;
        if (instant || slideTime <= 0.01f || !isActiveAndEnabled) { ApplySlide(open ? 1f : 0f); return; }
        if (slide != null) StopCoroutine(slide);
        slide = StartCoroutine(Slide(open ? 1f : 0f));
    }

    float slideT;
    IEnumerator Slide(float target)
    {
        float from = slideT;
        for (float t = 0; t < slideTime; t += Time.deltaTime)
        {
            ApplySlide(Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / slideTime)));
            yield return null;
        }
        ApplySlide(target);
    }

    static readonly Color LampLocked = new Color(1f, 0.18f, 0.12f);
    static readonly Color LampClosed = new Color(1f, 0.72f, 0.15f);
    static readonly Color LampOpen = new Color(0.25f, 1f, 0.45f);
    Color lampColor = LampClosed;

    void Update()
    {
        if (!indicator && !indicatorLight) return;
        bool locked = LockedByStory || NeedsKey;
        Color want = open ? LampOpen : locked ? LampLocked : LampClosed;
        lampColor = Color.Lerp(lampColor, want, Time.deltaTime * 8f);
        // Запертая — медленно мигает.
        float blink = locked && !open ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 2.2f)) : 1f;
        if (indicator) { var c = lampColor * blink; c.a = 1f; indicator.color = c; }
        if (indicatorLight) { indicatorLight.color = lampColor; indicatorLight.intensity = 0.55f * blink; }
    }

    // 0 — закрыта, 1 — открыта: створка уезжает вверх (slideUp) или сжимается
    // до тонкой планки у потолка.
    void ApplySlide(float t)
    {
        slideT = t;
        if (slideUp)
        {
            panel.transform.position = panelBasePos + new Vector3(0f, shut.size.y * 0.94f * t, 0f);
            return;
        }
        float keep = Mathf.Lerp(1f, 0.08f, t);
        var s = panelBaseScale; s.y *= keep;
        panel.transform.localScale = s;
        float h = panelBaseScale.y;
        panel.transform.position = panelBasePos + new Vector3(0f, (h - h * keep) * 0.5f, 0f);
    }
}
