using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Хотбар на 5 слотов + рука, которая держит активный предмет.
//
// [E] — подобрать ближайшее (или убрать в слот, если рука занята и он занят);
// [1]..[5] — выбрать слот, предмет из него появляется в руке;
// [G] — бросить то, что в руке.
//
// Предмет в НЕактивном слоте выключен: он «в рюкзаке». В активном — висит на
// кисти и ездит вместе с ней, а рука ведётся к точке удержания.
[RequireComponent(typeof(Ragdoll2D))]
[RequireComponent(typeof(HumanoidAnimController))]
public class HandInventory : MonoBehaviour
{
    [Header("Хотбар")]
    public int slotCount = 5;

    [Header("Подбор")]
    public float pickupRadius = 1.6f;

    [Header("Как держим")]
    public Vector2 holdOffset = new Vector2(0.45f, 0.15f);  // от центра капсулы
    public float throwForce = 0.6f;                         // не бросок, а «выронить под ноги»
    public float throwLift = -0.1f;                         // доля силы вверх (минус = сразу вниз)
    public float throwInheritSpeed = 0.5f;                  // сколько скорости тела уносит предмет

    public Item2D[] Slots { get; private set; }
    public int ActiveSlot { get; private set; }
    public Item2D Nearby { get; private set; }
    public Item2D InHand => Slots != null ? Slots[ActiveSlot] : null;

    // Куда тянуть правую руку вместо обычного удержания: ремонт ставит точку
    // щитка (рука «крутит» ключ). null — как обычно.
    [System.NonSerialized] public Vector2? actionTarget;

    // Короткое «дотянуться» при [E]: рука идёт к двери/терминалу и возвращается.
    const float ReachTime = 0.45f;
    float reachUntil = -1f;
    Vector2 reachPoint;
    // Рука сейчас тянется к объекту (для раскрытой кисти).
    public bool Reaching => Time.time < reachUntil;

    // Дверь/терминал, которые сработают по [E] (если ближе любого предмета).
    public Interactable Usable { get; private set; }
    public string UsePrompt => Usable ? Usable.Prompt(this) : "";
    Interactable mouseUsing;
    public bool UseHeld => (Keyboard.current!=null&&Keyboard.current.eKey.isPressed)
        || (Mouse.current!=null&&Mouse.current.rightButton.isPressed&&!MouseWorldControl.PointerOverUI());
    public void DropInHand() { if(!Story.InputLocked&&!GameUI.Reading) Throw(); }
    public bool UseActiveItem()
    {
        var flashlight=InHand?InHand.GetComponent<FlashlightTool>():null;
        if(!flashlight) return false;
        flashlight.RestoreOn(!flashlight.On);return true;
    }

    // Есть ли предмет с таким именем где-то в хотбаре (рука тоже слот).
    public bool Has(string itemName)
    {
        foreach (var s in Slots) if (s && s.itemName == itemName) return true;
        return false;
    }

    // Убрать предмет из хотбара насовсем (расходуемый ключ).
    public void Consume(string itemName)
    {
        for (int i = 0; i < Slots.Length; i++)
        {
            if (Slots[i] && Slots[i].itemName == itemName)
            {
                Destroy(Slots[i].gameObject);
                Slots[i] = null;
                return;
            }
        }
    }

    Ragdoll2D ragdoll;
    HumanoidAnimController anim;
    Rigidbody2D body;
    readonly List<Collider2D> overlap = new List<Collider2D>();
    ContactFilter2D filter;

    void Awake()
    {
        ragdoll = GetComponent<Ragdoll2D>();
        anim = GetComponent<HumanoidAnimController>();
        body = transform.Find("Collider").GetComponent<Rigidbody2D>();
        Slots = new Item2D[Mathf.Max(1, slotCount)];
        filter = new ContactFilter2D { useTriggers = false };
    }

    // Точка перед грудью, куда тянется кисть с предметом.
    public Vector2 HoldPoint =>
        body.position + new Vector2(holdOffset.x * ragdoll.Facing, holdOffset.y);

    void Update()
    {
        var k = Keyboard.current;

        // Пока открыта панель чтения, персонаж стоит и на клавиши не реагирует.
        bool reading = GameUI.Reading || Story.InputLocked;
        anim.inputLocked = reading;
        if (reading)
        {
            // Пока идёт сцена/чтение, подсветка и подсказка «[E] …» не нужны.
            if (Nearby) Nearby.SetHighlight(false);
            if (Usable) Usable.SetHighlight(false);
            Nearby = null; Usable = null;
            return;
        }

        for (int i = 0; i < Slots.Length && i < 9; i++)
            if (k!=null&&k[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) Select(i);

        bool cycle = k!=null&&(k.leftCtrlKey.wasPressedThisFrame || k.rightCtrlKey.wasPressedThisFrame);
        ChooseTarget(cycle);
        if(mouseUsing && Mouse.current!=null && Mouse.current.rightButton.isPressed
            &&mouseUsing.DistanceTo(body.position)<=pickupRadius&&mouseUsing.DistanceTo(Aim())<.4f) {
            if(Nearby) Nearby.SetHighlight(false);
            if(Usable&&Usable!=mouseUsing) Usable.SetHighlight(false);
            Nearby=null;Usable=mouseUsing;
        } else mouseUsing=null;
        if (Nearby) Nearby.SetHighlight(true);
        if (Usable) Usable.SetHighlight(true);

        bool justClosed = Time.frameCount <= DialogueRunner.EndFrame + 1 || Time.frameCount <= GameUI.ClosedFrame + 1;
        bool keyboardUse=k!=null&&k.eKey.wasPressedThisFrame;
        if (keyboardUse && !justClosed)
        {
            if (Usable)
            {
                reachPoint = Usable.transform.TransformPoint(Usable.zoneCenter);
                reachUntil = Time.time + ReachTime;
                Usable.Use(this);
            }
            else if (Nearby)
            {
                reachPoint = Nearby.transform.position;
                reachUntil = Time.time + ReachTime;
                TryPickUp();
            }
        }
        if (k!=null&&k.gKey.wasPressedThisFrame) Throw();
        var mouse=Mouse.current;
        if(mouse!=null&&!justClosed&&!keyboardUse&&!MouseWorldControl.PointerOverUI()) {
            if(mouse.rightButton.wasPressedThisFrame) {
                var pointed=PointedUse();
                if(pointed) {
                    GetComponent<MouseWorldControl>()?.Cancel();
                    if(Usable&&Usable!=pointed) Usable.SetHighlight(false);
                    Usable=mouseUsing=pointed;
                    reachPoint=pointed.transform.TransformPoint(pointed.zoneCenter);reachUntil=Time.time+ReachTime;
                    pointed.Use(this);
                } else UseActiveItem();
            } else if(mouse.leftButton.wasPressedThisFrame) {
                var item=PointedItem();
                if(item) {
                    GetComponent<MouseWorldControl>()?.Cancel();
                    Nearby=item;reachPoint=item.transform.position;reachUntil=Time.time+ReachTime;
                    if(FreeSlot()<0) GameUI.Toast("Нет свободных слотов. Выбросите ненужный предмет.");
                    else TryPickUp();
                }
            }
            if(mouse.scroll.y.ReadValue()!=0) Select((ActiveSlot+(mouse.scroll.y.ReadValue()>0?-1:1)+Slots.Length)%Slots.Length);
        }

        // Рука занята — контроллер ведёт её к предмету, а не качает маятником.
        Vector2? target = InHand ? HoldPoint : (Vector2?)null;
        if (actionTarget.HasValue) target = actionTarget;
        else if (Time.time < reachUntil)
        {
            float p = 1f - (reachUntil - Time.time) / ReachTime;
            float wgt = Mathf.Sin(p * Mathf.PI);
            target = Vector2.Lerp(HoldPoint + Vector2.down * 0.3f, reachPoint, wgt);
        }
        anim.rightHandTarget = target;

        // Предмет в руке не «вверх ногами», когда персонаж смотрит влево (рука зеркалится).
        if (InHand)
        {
            var sc = InHand.transform.localScale;
            sc.y = ragdoll.Facing >= 0f ? Mathf.Abs(sc.y) : -Mathf.Abs(sc.y);
            InHand.transform.localScale = sc;
        }
    }

    // Куда целится игрок: точка под курсором. Как у Barotrauma, из всего, до
    // чего дотягивается тело, по [E] срабатывает то, что ближе к КУРСОРУ — так
    // предмет у двери или записка рядом с картой не перебивают друг друга.
    // Без мыши/камеры целимся в тело.
    Vector2 Aim()
    {
        var cam = Camera.main;
        if (cam && Mouse.current != null && CameraFollow2D.CursorInGame())
        {
            Vector2 s = Mouse.current.position.ReadValue();
            return cam.ScreenToWorldPoint(new Vector3(s.x, s.y, Mathf.Abs(cam.transform.position.z)));
        }
        return body.position;
    }
    Item2D PointedItem()
    {
        Vector2 point=Aim();
        foreach(var candidate in cands) {
            var item=candidate.item;if(!item||item.Held) continue;
            var renderer=item.GetComponentInChildren<SpriteRenderer>();
            if(renderer && renderer.bounds.SqrDistance(new Vector3(point.x,point.y,renderer.bounds.center.z))<.18f*.18f) return item;
        }
        return null;
    }
    Interactable PointedUse()
    {
        Vector2 point=Aim();
        Interactable best=null;float score=float.PositiveInfinity;
        foreach(var candidate in cands) if(candidate.use&&candidate.use.DistanceTo(point)<.3f) {
            float distance=((Vector2)candidate.use.transform.TransformPoint(candidate.use.zoneCenter)-point).sqrMagnitude;
            if(distance<score) {best=candidate.use;score=distance;}
        }
        return best;
    }

    // ---------- выбор цели для [E] ----------
    //
    // Кандидаты — всё, до чего дотягивается тело (pickupRadius): предметы на
    // полу и объекты вроде дверей. Порядок — по расстоянию до курсора, первый
    // срабатывает по [E]. Когда предметы лежат кучей (они не сталкиваются друг
    // с другом), курсором их не развести: [Ctrl] переключает на следующего
    // кандидата. Выбор держится, пока курсор остаётся примерно на том же месте
    // относительно тела; сдвинул курсор — снова выбирается ближайший к нему.
    struct Cand
    {
        public Item2D item;
        public Interactable use;
        public float score;
        public Object Key => item ? (Object)item : use;
    }

    readonly List<Cand> cands = new List<Cand>();
    Object manualKey;
    Vector2 manualOffset;                      // курсор относительно тела в момент выбора

    public int ChoiceCount => cands.Count;     // для подсказки «(2/3)»
    public int ChoiceIndex { get; private set; }

    void ChooseTarget(bool cycle)
    {
        if (Nearby) Nearby.SetHighlight(false);
        if (Usable) Usable.SetHighlight(false);
        Nearby = null;
        Usable = null;

        Vector2 aim = Aim();
        cands.Clear();

        foreach (var it in Interactable.All)
        {
            if (!it || it.DistanceTo(body.position) > pickupRadius) continue;
            cands.Add(new Cand { use = it, score = it.DistanceTo(aim) });
        }

        Physics2D.OverlapCircle(body.position, pickupRadius, filter, overlap);
        foreach (var c in overlap)
        {
            if (!c) continue;
            var item = c.GetComponentInParent<Item2D>();
            if (!item || item.Held || cands.Exists(x => x.item == item)) continue;
            cands.Add(new Cand { item = item, score = Vector2.Distance(item.transform.position, aim) });
        }

        if (cands.Count == 0) { manualKey = null; ChoiceIndex = 0; return; }
        cands.Sort((a, b) => a.score.CompareTo(b.score));

        int idx = 0;
        if (manualKey != null)
        {
            idx = cands.FindIndex(x => x.Key == manualKey);
            bool cursorMoved = (aim - body.position - manualOffset).sqrMagnitude > 0.5f * 0.5f;
            if (idx < 0 || cursorMoved) { manualKey = null; idx = 0; }
        }

        if (cycle && cands.Count > 1)
        {
            idx = (idx + 1) % cands.Count;
            manualKey = cands[idx].Key;
            manualOffset = aim - body.position;
        }

        ChoiceIndex = idx;
        Nearby = cands[idx].item;
        Usable = cands[idx].use;
    }

    void TryPickUp()
    {
        if (!Nearby) return;

        int slot = FreeSlot();
        if (slot < 0) return;              // всё занято — сначала выброси что-нибудь

        Nearby.SetHighlight(false);
        Sfx.Play("pickup");
        if (!string.IsNullOrEmpty(Nearby.flagOnPickup)) GameState.Set(Nearby.flagOnPickup, 1);
        Slots[slot] = Nearby;
        Nearby = null;

        if (slot == ActiveSlot) Equip(slot);
        else Stow(slot);
    }

    // Свободный слот: сначала пустая рука, потом первый пустой.
    int FreeSlot()
    {
        if (!Slots[ActiveSlot]) return ActiveSlot;
        for (int i = 0; i < Slots.Length; i++)
            if (!Slots[i]) return i;
        return -1;
    }

    public void Select(int slot)
    {
        if (slot < 0 || slot >= Slots.Length || slot == ActiveSlot) return;
        Stow(ActiveSlot);
        ActiveSlot = slot;
        Equip(ActiveSlot);
    }

    void Equip(int slot)
    {
        var item = Slots[slot];
        if (!item) return;
        item.gameObject.SetActive(true);
        item.AttachTo(ragdoll.hand[1].transform);   // правая кисть
    }

    public void RestoreSlots(Item2D[] items, int active)
    {
        System.Array.Clear(Slots, 0, Slots.Length);
        ActiveSlot = Mathf.Clamp(active, 0, Slots.Length - 1);
        for (int i = 0; i < Slots.Length && i < items.Length; i++)
        {
            Slots[i] = items[i];
            if (i == ActiveSlot) Equip(i); else Stow(i);
        }
    }

    void Stow(int slot)
    {
        var item = Slots[slot];
        if (!item) return;
        item.transform.SetParent(null, true);
        item.gameObject.SetActive(false);
    }

    void Throw()
    {
        var item = InHand;
        if (!item) return;
        Slots[ActiveSlot] = null;
        Sfx.Play("drop", 0.8f);

        Vector2 v = new Vector2(ragdoll.dir, throwLift).normalized * throwForce
                    + new Vector2(body.linearVelocity.x * throwInheritSpeed, 0f);
        item.Detach(v);
    }

    void OnDrawGizmosSelected()
    {
        var col = transform.Find("Collider");
        if (!col) return;
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.35f);
        Gizmos.DrawWireSphere(col.position, pickupRadius);
    }
}
