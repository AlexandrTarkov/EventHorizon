using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Общий «пульт» истории: ссылки на игрока, блокировка ввода, список заданий,
// реестр событий (@event), условия-наблюдатели (@when).
public static class Story
{
    // ---------- игрок ----------
    public static HandInventory Player;
    public static HumanoidAnimController Anim;
    public static Ragdoll2D Ragdoll;
    public static Rigidbody2D Body;

    public static void FindPlayer()
    {
        if (Player) return;
        Player = UnityEngine.Object.FindFirstObjectByType<HandInventory>();
        if (!Player) return;
        Anim = Player.GetComponent<HumanoidAnimController>();
        Ragdoll = Player.GetComponent<Ragdoll2D>();
        Body = Player.transform.Find("Collider").GetComponent<Rigidbody2D>();
    }

    // Мгновенно поставить игрока: floor — точка на полу под ногами.
    public static void TeleportPlayer(Vector2 floor)
    {
        FindPlayer();
        if (!Player) return;
        Ragdoll.Teleport(floor + new Vector2(0f, 1.21f));
    }

    // ---------- блокировка ввода ----------
    public static bool CutsceneLock;                         // @lock / @unlock
    public static bool InputLocked => CutsceneLock || DialogueRunner.Busy || GameMenu.IsOpen;

    // ---------- задания ----------
    public class TaskItem { public string id, text; public bool done; public float doneAt; }
    public static readonly List<TaskItem> Tasks = new List<TaskItem>();

    public static void AddTask(string id, string text)
    {
        foreach (var t in Tasks) if (t.id == id) { t.text = text; t.done = false; return; }
        Tasks.Add(new TaskItem { id = id, text = text });
    }

    public static void DoneTask(string id)
    {
        foreach (var t in Tasks)
            if (t.id == id && !t.done) { t.done = true; t.doneAt = Time.unscaledTime; }
    }

    // ---------- события ----------
    static readonly Dictionary<string, Func<IEnumerator>> events = new Dictionary<string, Func<IEnumerator>>();

    public static void RegisterEvent(string name, Func<IEnumerator> handler) => events[name.ToLowerInvariant()] = handler;
    public static void RegisterEvent(string name, Action handler) => events[name.ToLowerInvariant()] = () => Run(handler);
    static IEnumerator Run(Action a) { a(); yield break; }

    public static IEnumerator Invoke(string name)
    {
        if (events.TryGetValue(name.ToLowerInvariant(), out var h)) return h();
        Debug.LogWarning($"[EH-script] @event «{name}» не зарегистрировано (см. StoryEvents.cs)");
        return Empty();
    }
    static IEnumerator Empty() { yield break; }

    // ---------- наблюдатели «@when условие -> узел» ----------
    [Serializable] public class Watcher { public string cond, node; }
    static readonly List<Watcher> watchers = new List<Watcher>();

    public static void Watch(string cond, string node) => watchers.Add(new Watcher { cond = cond, node = node });
    public static void ReplaceWatcher(string node,string condition)
    {
        watchers.RemoveAll(w=>w.node==node);
        Watch(condition,node);
    }

    public static void ClearWatchers() => watchers.Clear();
    public static List<Watcher> CaptureWatchers() => new List<Watcher>(watchers);
    public static void RestoreWatchers(List<Watcher> values) { watchers.Clear(); if (values != null) watchers.AddRange(values); }

    // Раз в кадр из DayDirector: сработавшие наблюдатели уходят в очередь диалогов.
    public static void TickWatchers()
    {
        for (int i = watchers.Count - 1; i >= 0; i--)
        {
            if (!GameState.Eval(watchers[i].cond)) continue;
            string node = watchers[i].node;
            watchers.RemoveAt(i);
            DialogueRunner.Play(node);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        Player = null; Anim = null; Ragdoll = null; Body = null;
        CutsceneLock = false;
        Tasks.Clear();
        watchers.Clear();
    }
}
