using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SaveGame
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void FlushGameSave();
#endif
    [Serializable] public class Pair { public string key; public int value; }
    [Serializable] public class Task { public string id, text; public bool done; }
    [Serializable] public class ActorState
    {
        public string name, panel;
        public Vector2 floor, destination;
        public int facing;
        public bool sitting, work, crouching, moving;
    }
    [Serializable] public class ItemState
    {
        public string id;
        public Vector2 position;
        public float rotation;
        public int slot = -1;
        public bool lightOn;
    }
    [Serializable] public class ObjectState { public string id; public bool value, extra; }
    [Serializable] public class Data
    {
        public string scene, savedAt, location, camera;
        public int day, activeSlot, facing, forcedFacing;
        public Vector2 playerFloor, externalInput;
        public bool cutscene, hasExternalInput;
        public float playedSeconds;
        public EventHorizon.Maintenance.MaintenanceSnapshot maintenance;
        public List<Pair> flags = new List<Pair>(), relations = new List<Pair>();
        public List<Task> tasks = new List<Task>();
        public List<ActorState> actors = new List<ActorState>();
        public List<ItemState> items = new List<ItemState>();
        public List<ObjectState> doors = new List<ObjectState>(), repairs = new List<ObjectState>(), generators = new List<ObjectState>(), areas = new List<ObjectState>();
        public List<Story.Watcher> watchers = new List<Story.Watcher>();
        [NonSerialized] public List<Cmd> continuation = new List<Cmd>();
        public DialogueSaveGraph dialogue;
        public string[] queue;
    }
    [Serializable] class Envelope { public int version = 1; public string payload, checksum; }
    public static string FilePath => Path.Combine(Application.persistentDataPath, "Saves", "progress.json");
    public static string LastError { get; private set; }

    // Индекс различает одинаково названные объекты; Item2D запоминает ID до подбора.
    public static string ObjectId(Transform value)
    {
        string result = "";
        while (value) { result = value.name + "[" + value.GetSiblingIndex() + "]/" + result; value = value.parent; }
        return result;
    }
    public static Data Capture(float playedSeconds)
    {
        Story.FindPlayer();
        if (!Story.Player || !Story.Body) throw new InvalidOperationException("Игрок не готов к сохранению");
        var data = new Data {
            scene = SceneManager.GetActiveScene().name, savedAt = DateTime.UtcNow.ToString("O"), day = GameState.Day,
            playedSeconds = playedSeconds, playerFloor = Story.Body.position - Vector2.up * 1.21f,
            activeSlot = Story.Player.ActiveSlot, facing = Story.Ragdoll.dir, forcedFacing = Story.Anim.forcedFacing,
            cutscene = Story.CutsceneLock, hasExternalInput = Story.Anim.externalInput.HasValue,
            externalInput = Story.Anim.externalInput ?? Vector2.zero, location = StoryUI.I.Location,
            watchers = Story.CaptureWatchers(), continuation = DialogueRunner.CaptureContinuation(), queue = DialogueRunner.CaptureQueue(), camera = "player"
        };
        foreach (var pair in GameState.Flags) data.flags.Add(new Pair { key = pair.Key, value = pair.Value });
        foreach (var pair in GameState.Relations) data.relations.Add(new Pair { key = pair.Key, value = pair.Value });
        foreach (var task in Story.Tasks) data.tasks.Add(new Task { id = task.id, text = task.text, done = task.done });
        var follow = Camera.main ? Camera.main.GetComponent<CameraFollow2D>() : null;
        if (follow && follow.cinematic)
        {
            foreach (var marker in StoryMarker.All) if (marker && marker.transform == follow.target) data.camera = marker.id;
            foreach (var actor in Actor.All) if (actor && actor.transform == follow.target) data.camera = actor.actorName;
        }
        foreach (var actor in Actor.All)
            if (actor) data.actors.Add(new ActorState { name = actor.actorName, floor = actor.transform.position, facing = actor.Facing,
                sitting = actor.Sitting, work = actor.SitWork, crouching = actor.Crouching, panel = actor.WorkPanel ? actor.WorkPanel.name : "",
                moving = actor.Moving, destination = actor.WalkDestination });
        foreach (var item in UnityEngine.Object.FindObjectsByType<Item2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            data.items.Add(new ItemState { id = item.SaveId, position = item.transform.position, rotation = item.transform.eulerAngles.z, slot = Array.IndexOf(Story.Player.Slots, item), lightOn = item.GetComponent<FlashlightTool>() && item.GetComponent<FlashlightTool>().On });
        foreach (var door in Door.AllDoors) if (door) data.doors.Add(new ObjectState { id = ObjectId(door.transform), value = door.IsOpen, extra = door.IsUnlocked });
        foreach (var repair in UnityEngine.Object.FindObjectsByType<Repairable>(FindObjectsSortMode.None)) data.repairs.Add(new ObjectState { id = ObjectId(repair.transform), value = repair.Fixed });
        foreach (var generator in UnityEngine.Object.FindObjectsByType<Generator>(FindObjectsSortMode.None)) data.generators.Add(new ObjectState { id = ObjectId(generator.transform), value = generator.Running });
        foreach (var area in UnityEngine.Object.FindObjectsByType<ScriptArea>(FindObjectsSortMode.None)) data.areas.Add(new ObjectState { id = ObjectId(area.transform), value = area.Fired });
        data.maintenance=NtoStationSystem.CaptureCurrent();
        data.dialogue = DialogueSaveGraph.Pack(data.continuation);
        return data;
    }

    public static void Restore(Data data)
    {
        Validate(data);
        DialogueRunner.HardReset();
        GameState.ResetAll(); GameState.Day = data.day;
        foreach (var pair in data.flags) GameState.Flags[pair.key] = pair.value;
        foreach (var pair in data.relations) GameState.Relations[pair.key] = pair.value;
        Story.Tasks.Clear();
        foreach (var task in data.tasks) Story.Tasks.Add(new Story.TaskItem { id = task.id, text = task.text, done = task.done, doneAt = Time.unscaledTime - 20f });
        Story.RestoreWatchers(data.watchers);
        foreach (var actorState in data.actors)
        {
            var actor = Actor.Find(actorState.name);
            if (!actor) continue;
            actor.TeleportTo(actorState.floor); actor.Face(actorState.facing, true);
            actor.SetSitting(actorState.sitting, actorState.work);
            if (actorState.crouching && !string.IsNullOrEmpty(actorState.panel)) actor.WorkAtPanel(actorState.panel);
            if (actorState.moving) actor.MoveToFloor(actorState.destination);
        }
        Story.FindPlayer(); Story.TeleportPlayer(data.playerFloor);
        Story.Ragdoll.FaceDirection(data.facing);
        Story.Anim.forcedFacing = data.forcedFacing;
        Story.Anim.externalInput = data.hasExternalInput ? data.externalInput : (Vector2?)null;
        var slots = new Item2D[Story.Player.Slots.Length];
        foreach (var item in UnityEngine.Object.FindObjectsByType<Item2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var state = data.items.Find(x => x.id == item.SaveId);
            if (state == null) { item.gameObject.SetActive(false); UnityEngine.Object.Destroy(item.gameObject); continue; }
            item.gameObject.SetActive(true); item.Detach(Vector2.zero);
            item.Body.position = state.position; item.Body.rotation = state.rotation; item.Body.angularVelocity = 0f;
            var flashlight = item.GetComponent<FlashlightTool>();
            if (flashlight) flashlight.RestoreOn(state.lightOn);
            if (state.slot >= 0 && state.slot < slots.Length) slots[state.slot] = item;
        }
        Story.Player.RestoreSlots(slots, data.activeSlot);
        foreach (var door in Door.AllDoors)
        {
            var state = data.doors.Find(x => x.id == ObjectId(door.transform));
            if (state != null) door.RestoreState(state.value, state.extra);
        }
        foreach (var repair in UnityEngine.Object.FindObjectsByType<Repairable>(FindObjectsSortMode.None))
        {
            var state = data.repairs.Find(x => x.id == ObjectId(repair.transform));
            if (state != null) repair.RestoreFixed(state.value);
        }
        foreach (var generator in UnityEngine.Object.FindObjectsByType<Generator>(FindObjectsSortMode.None))
        {
            var state = data.generators.Find(x => x.id == ObjectId(generator.transform));
            if (state != null) generator.SetRunning(state.value);
        }
        foreach (var area in UnityEngine.Object.FindObjectsByType<ScriptArea>(FindObjectsSortMode.None))
        {
            var state = data.areas.Find(x => x.id == ObjectId(area.transform));
            if (state != null) area.Fired = state.value;
        }
        NtoStationSystem.RestoreCurrent(data.maintenance);
        Story.CutsceneLock = data.cutscene;
        StoryUI.I.ClearOverlay(); StoryUI.I.SetLocation(data.location ?? "");
        DialogueRunner.SetCamera(data.camera);
        DialogueRunner.Resume(data.continuation, data.queue);
        if (GameState.Get("день_завершён") > 0 && (data.continuation == null || data.continuation.Count == 0))
            StoryUI.I.StartCoroutine(Story.Invoke("конец_дня"));
    }

    static void Validate(Data data)
    {
        if (data == null || data.scene != SceneManager.GetActiveScene().name || data.day < 1 || !Finite(data.playerFloor.x) || !Finite(data.playerFloor.y)
            || data.flags == null || data.relations == null || data.items == null || data.actors == null || data.tasks == null
            || data.doors == null || data.repairs == null || data.generators == null || data.areas == null || data.dialogue == null)
            throw new InvalidDataException("Сохранение несовместимо с этой сценой или повреждено");
    }
    static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    static string Hash(string value)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }
    public static bool Write(float playedSeconds)
    {
        try
        {
            string payload = JsonUtility.ToJson(Capture(playedSeconds));
            string json = JsonUtility.ToJson(new Envelope { payload = payload, checksum = Hash(payload) }, true);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = Encoding.UTF8.GetBytes(json); stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
            }
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, FilePath + ".bak");
            else File.Move(temp, FilePath);
#if UNITY_WEBGL && !UNITY_EDITOR
            FlushGameSave();
#endif
            LastError = "";
            Debug.Log("[Save] Сохранено: " + FilePath);
            return true;
        }
        catch (Exception e) { LastError = "Не удалось сохранить игру: " + e.Message; Debug.LogWarning("[Save] " + LastError); return false; }
    }
    public static Data Read()
    {
        LastError = "";
        foreach (string path in new[] { FilePath, FilePath + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path, Encoding.UTF8));
                if (envelope == null || envelope.version != 1 || string.IsNullOrEmpty(envelope.payload) || envelope.checksum != Hash(envelope.payload))
                    throw new InvalidDataException("Файл сохранения повреждён или имеет другую версию");
                var data = JsonUtility.FromJson<Data>(envelope.payload);
                Validate(data);
                data.continuation = data.dialogue.Unpack();
                LastError = path.EndsWith(".bak") ? "Основной файл повреждён. Доступна резервная копия." : "";
                return data;
            }
            catch (Exception e) { LastError = "Не удалось прочитать сохранение: " + e.Message; }
        }
        return null;
    }
}
