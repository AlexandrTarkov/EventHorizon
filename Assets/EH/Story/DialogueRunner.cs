using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Исполняет узлы текстового сценария (EhScript): реплики, выбор, условия,
// команды (@…). Один диалог за раз; остальные встают в очередь.
public class DialogueRunner : MonoBehaviour
{
    static DialogueRunner instance;
    public static bool Busy { get; private set; }
    public static int EndFrame = -10;     // кадр, когда закончился последний диалог

    static DialogueRunner I
    {
        get
        {
            if (!instance) instance = new GameObject("DialogueRunner").AddComponent<DialogueRunner>();
            return instance;
        }
    }

    readonly Queue<string> queue = new Queue<string>();
    string gotoTarget;
    bool ended;
    class Cursor { public List<Cmd> block; public int index; }
    readonly List<Cursor> cursors = new List<Cursor>();

    public static List<Cmd> CaptureContinuation()
    {
        var remaining = new List<Cmd>();
        if (!instance || !Busy) return remaining;
        for (int depth = instance.cursors.Count - 1; depth >= 0; depth--)
        {
            var cursor = instance.cursors[depth];
            int start = cursor.index + (depth == instance.cursors.Count - 1 ? 0 : 1);
            for (int i = start; i < cursor.block.Count; i++) remaining.Add(cursor.block[i]);
        }
        return remaining;
    }
    public static string[] CaptureQueue() => instance ? instance.queue.ToArray() : new string[0];
    public static void Resume(List<Cmd> remaining, string[] pending)
    {
        if ((remaining == null || remaining.Count == 0) && (pending == null || pending.Length == 0)) return;
        I.StartCoroutine(I.ResumeRoutine(remaining, pending));
    }
    IEnumerator ResumeRoutine(List<Cmd> remaining, string[] pending)
    {
        Busy = true; ended = false; gotoTarget = null;
        if (remaining != null) yield return RunBlock(remaining);
        if (!ended && gotoTarget != null) yield return RunNode(gotoTarget);
        StoryUI.I.HidePanel();
        if (pending != null) foreach (var name in pending) queue.Enqueue(name);
        if (queue.Count > 0) yield return Pump();
        else { Busy = false; EndFrame = Time.frameCount; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { instance = null; Busy = false; }

    // Жёсткий сброс (перезапуск дня): остановить всё и забыть очередь.
    public static void HardReset()
    {
        if (instance) { instance.StopAllCoroutines(); instance.queue.Clear(); Destroy(instance.gameObject); }
        instance = null;
        Busy = false;
    }

    // ---------- запуск ----------
    public static void Play(string node)
    {
        if (string.IsNullOrEmpty(node)) return;
        var r = I;
        r.queue.Enqueue(node);
        if (!Busy) r.StartCoroutine(r.Pump());
    }

    IEnumerator Pump()
    {
        Busy = true;
        while (queue.Count > 0)
        {
            string name = queue.Dequeue();
            ended = false; gotoTarget = null;
            yield return RunNode(name);
            StoryUI.I.HidePanel();
        }
        Busy = false;
        EndFrame = Time.frameCount;
    }

    IEnumerator RunNode(string name)
    {
        string current = name;
        int guard = 0;
        while (current != null && guard++ < 200)
        {
            var node = EhScript.Get(current);
            if (node == null) { Debug.LogWarning($"[EH-script] узел «{current}» не найден"); yield break; }
            gotoTarget = null;
            yield return RunBlock(node.body);
            if (ended) yield break;
            current = gotoTarget;
        }
    }

    // ---------- блок ----------
    IEnumerator RunBlock(List<Cmd> block)
    {
        var cursor = new Cursor { block = block };
        cursors.Add(cursor);
        try
        {
        for (; cursor.index < block.Count; cursor.index++)
        {
            var c = block[cursor.index];
            if (ended || gotoTarget != null) yield break;
            switch (c.kind)
            {
                case CmdKind.Say:
                    yield return StoryUI.I.Say(c.speaker, c.aside, c.text);
                    break;

                case CmdKind.Narr:
                    yield return StoryUI.I.Narrate(c.text);
                    break;

                case CmdKind.If:
                    if (GameState.Eval(c.cond)) yield return RunBlock(c.thenBlock);
                    else if (c.elseBlock != null) yield return RunBlock(c.elseBlock);
                    break;

                case CmdKind.Choice:
                    yield return RunChoice(c);
                    break;

                case CmdKind.Command:
                    yield return Exec(c);
                    break;
            }
        }
        }
        finally { cursors.Remove(cursor); }
    }

    IEnumerator RunChoice(Cmd c)
    {
        var visible = new List<Option>();
        var texts = new List<string>();
        foreach (var o in c.options)
            if (GameState.Eval(o.cond)) { visible.Add(o); texts.Add(o.text); }
        if (visible.Count == 0) yield break;

        yield return StoryUI.I.Choose(c.header, texts);
        var picked = visible[StoryUI.I.LastChoice];

        var branch = new List<Cmd>(picked.effects);
        branch.AddRange(picked.body);
        // Повторное чтение разговора не должно накапливать симпатию.
        string rewardKey = "choice." + c.file + ":" + c.line;
        if (GameState.Get(rewardKey) != 0) branch = WithoutRelations(branch);
        else GameState.Set(rewardKey, 1);
        yield return RunBlock(branch);
    }

    static List<Cmd> WithoutRelations(List<Cmd> source)
    {
        var result = new List<Cmd>();
        if (source == null) return result;
        foreach (var c in source)
        {
            if (c.kind == CmdKind.Command && c.name == "rel") continue;
            if (c.kind == CmdKind.If)
                result.Add(new Cmd { kind=c.kind, cond=c.cond, file=c.file, line=c.line,
                    thenBlock=WithoutRelations(c.thenBlock), elseBlock=WithoutRelations(c.elseBlock) });
            else if (c.kind == CmdKind.Choice)
            {
                var copy = new Cmd { kind=c.kind, header=c.header, file=c.file, line=c.line, options=new List<Option>() };
                foreach (var option in c.options)
                    copy.options.Add(new Option { text=option.text, cond=option.cond,
                        effects=WithoutRelations(option.effects), body=WithoutRelations(option.body) });
                result.Add(copy);
            }
            else result.Add(c);
        }
        return result;
    }

    // ---------- команды ----------
    public static IEnumerator PauseAwareWait(float seconds)
    {
        while (seconds > 0f) { if (!GameMenu.IsOpen) seconds -= Time.unscaledDeltaTime; yield return null; }
    }
    static void Warn(Cmd c, string msg) => Debug.LogWarning($"[EH-script] {c.file}:{c.line} — @{c.name}: {msg}");

    IEnumerator Exec(Cmd c)
    {
        string[] a = c.args;
        switch (c.name)
        {
            case "goto": gotoTarget = c.rest; break;
            case "call":
            {
                // Вложенный узел: свои goto внутри него не должны сбить наш.
                string savedGoto = gotoTarget;
                yield return RunNode(c.rest);
                if (!ended) gotoTarget = savedGoto;
                break;
            }
            case "end": ended = true; break;

            case "set":
                if (a.Length >= 2 && int.TryParse(a[1], out var sv)) GameState.Set(a[0], sv);
                else if (a.Length == 1) GameState.Set(a[0], 1);
                else Warn(c, "ожидалось «@set имя значение»");
                break;
            case "add":
                if (a.Length >= 2 && int.TryParse(a[1], out var av)) GameState.Add(a[0], av);
                else Warn(c, "ожидалось «@add имя число»");
                break;
            case "rel":
                if (a.Length >= 2 && int.TryParse(a[a.Length - 1].Replace("+", ""), out var rv))
                    GameState.AddRel(string.Join(" ", a, 0, a.Length - 1), rv);
                else Warn(c, "ожидалось «@rel Имя +1»");
                break;

            case "wait":
                if (a.Length >= 1 && float.TryParse(a[0].Replace(',', '.'), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var w))
                    yield return PauseAwareWait(w);
                else Warn(c, "ожидалось число секунд");
                break;
            case "wait_flag":
                while (GameState.Get(c.rest) <= 0) yield return null;
                break;

            case "fade":
            {
                bool toBlack = a.Length > 0 && a[0] == "out";
                float sec = a.Length > 1 ? Num(a[1], 1f) : 1f;
                yield return StoryUI.I.Fade(toBlack ? 1f : 0f, sec);
                break;
            }
            case "title":
            {
                var parts = c.rest.Split('|');
                yield return StoryUI.I.Title(parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : "", 1.6f);
                break;
            }
            case "loc": StoryUI.I.SetLocation(c.rest); break;
            case "toast": GameUI.Toast(c.rest, 6f); break;

            case "lock":
                Story.CutsceneLock = true;
                Story.FindPlayer();
                if (Story.Anim != null && Story.Ragdoll != null) Story.Anim.forcedFacing = Story.Ragdoll.dir;
                break;
            case "unlock":
                Story.CutsceneLock = false;
                Story.FindPlayer();
                if (Story.Anim != null) { Story.Anim.forcedFacing = 0; Story.Anim.externalInput = null; }
                break;

            case "teleport":
                if (a.Length >= 2)
                {
                    var m = StoryMarker.Find(a[1]);
                    if (m == null) { Warn(c, $"нет метки «{a[1]}»"); break; }
                    Teleport(a[0], m.transform.position);
                }
                else Warn(c, "ожидалось «@teleport Имя метка»");
                break;

            case "walk":
            case "walknowait":
                if (a.Length >= 2)
                {
                    var m = StoryMarker.Find(a[1]);
                    if (m == null) { Warn(c, $"нет метки «{a[1]}»"); break; }
                    if (c.name == "walk") yield return Walk(a[0], m.transform.position.x);
                    else StartCoroutine(Walk(a[0], m.transform.position.x));
                }
                else Warn(c, "ожидалось «@walk Имя метка»");
                break;

            case "face":
                if (a.Length >= 2) Face(a[0], a[1] == "left" ? -1 : 1);
                else Warn(c, "ожидалось «@face Имя left|right»");
                break;

            case "pose":
                if (a.Length >= 2)
                {
                    var ac = Actor.Find(a[0]);
                    if (ac && a[1] == "crouch_work" && a.Length >= 3) ac.WorkAtPanel(a[2]);
                    else if (ac) ac.SetSitting(a[1].StartsWith("sit"), a[1] == "sit_work");
                    else Warn(c, $"нет персонажа «{a[0]}»");
                }
                break;

            case "camera": SetCamera(c.rest); break;
            case "shake":
            {
                var cam = Camera.main ? Camera.main.GetComponent<CameraFollow2D>() : null;
                if (cam) cam.Shake(Num(a.Length > 0 ? a[0] : "0.5", 0.5f));
                break;
            }

            case "task":
                if (a.Length >= 2 && a[0] == "add" && a.Length >= 3)
                    Story.AddTask(a[1], c.rest.Substring(c.rest.IndexOf(a[1]) + a[1].Length).Trim());
                else if (a.Length >= 2 && a[0] == "done") Story.DoneTask(a[1]);
                else Warn(c, "ожидалось «@task add id Текст» или «@task done id»");
                break;

            case "when":
            {
                int arrow = c.rest.IndexOf("->");
                if (arrow > 0) Story.Watch(c.rest.Substring(0, arrow).Trim(), c.rest.Substring(arrow + 2).Trim());
                else Warn(c, "ожидалось «@when условие -> узел»");
                break;
            }

            case "event":
                yield return Story.Invoke(c.rest);
                break;

            case "say": // @say Имя: текст — реплика одной строкой внутри команды (на всякий случай)
                break;

            default:
                Warn(c, "неизвестная команда");
                break;
        }
    }

    static float Num(string s, float fallback)
        => float.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                          System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    // ---------- персонажи ----------
    static bool IsPlayer(string name) => name == "Стажёр" || name == "player";

    void Teleport(string who, Vector2 floor)
    {
        if (IsPlayer(who)) { Story.TeleportPlayer(floor); return; }
        var ac = Actor.Find(who);
        if (ac) ac.TeleportTo(floor);
        else Debug.LogWarning($"[EH-script] @teleport: нет персонажа «{who}»");
    }

    IEnumerator Walk(string who, float x)
    {
        if (IsPlayer(who))
        {
            Story.FindPlayer();
            if (Story.Anim == null) yield break;
            float timeout = 25f;
            while (Mathf.Abs(Story.Body.position.x - x) > 0.18f && timeout > 0f)
            {
                float dx = x - Story.Body.position.x;
                int d = dx > 0 ? 1 : -1;
                Story.Anim.forcedFacing = d;
                Story.Anim.externalInput = new Vector2(d * Mathf.Min(1f, 1.7f / Mathf.Max(0.01f, Story.Anim.walkSpeed)), 0f);
                timeout -= Time.deltaTime;
                yield return null;
            }
            Story.Anim.externalInput = null;
            yield break;
        }
        var ac = Actor.Find(who);
        if (ac) yield return ac.WalkTo(x);
        else Debug.LogWarning($"[EH-script] @walk: нет персонажа «{who}»");
    }

    void Face(string who, int dir)
    {
        if (IsPlayer(who)) { Story.FindPlayer(); if (Story.Anim != null) Story.Anim.forcedFacing = dir; return; }
        var ac = Actor.Find(who);
        if (ac) ac.Face(dir);
        else Debug.LogWarning($"[EH-script] @face: нет персонажа «{who}»");
    }

    public static void SetCamera(string target)
    {
        var cam = Camera.main ? Camera.main.GetComponent<CameraFollow2D>() : null;
        if (!cam) return;
        Story.FindPlayer();

        if (string.IsNullOrEmpty(target) || target == "player" || IsPlayer(target))
        {
            cam.target = Story.Body ? Story.Body.transform : cam.target;
            cam.cinematic = false;
            return;
        }
        var ac = Actor.Find(target);
        if (ac) { cam.target = ac.transform; cam.cinematic = true; return; }
        var m = StoryMarker.Find(target);
        if (m) { cam.target = m.transform; cam.cinematic = true; return; }
        Debug.LogWarning($"[EH-script] @camera: нет персонажа/метки «{target}»");
    }
}
