#if UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// Мост для управления редактором снаружи (клиент — Docs/tools/unity.py).
// Слушает ТОЛЬКО 127.0.0.1:17861, каждый запрос должен нести токен из
// Library/EHBridge.token (файл создаётся сам, в git не попадает).
//
//   /ping                         состояние редактора
//   /play  /stop  /pause?on=1     Play-режим
//   /refresh                      AssetDatabase.Refresh (подхватить правки и скомпилировать)
//   /menu?path=…                  выполнить пункт меню (например Rebuild All)
//   /save                         сохранить открытые сцены (вне Play)
//   /log?since=N                  консоль с номера N (ошибки — со стеком)
//   /shot?path=…&scale=1          скриншот окна Game (вне Play — рендер Camera.main)
//   /key?k=f6&act=press&ms=80     клавиша в игру: press | down | up
//   /get /set?obj=…&comp=…&member=…&value=…   поле/свойство компонента
//   /invoke?type=…&method=…&arg=…[&obj=…]      вызвать метод (статический или у компонента)
//   /tree?obj=…                   дети и компоненты объекта (без obj — корни сцены)
[InitializeOnLoad]
public static class EHBridge
{
    public const int Port = 17861;

    static HttpListener listener;
    static readonly ConcurrentQueue<Action> mainQueue = new ConcurrentQueue<Action>();
    static string token;

    static readonly object logLock = new object();
    static readonly List<string> logs = new List<string>();
    static int logBase;                         // номер logs[0]
    const int LogCap = 3000;

    static EHBridge()
    {
        token = LoadToken();
        EditorApplication.update += Pump;
        Application.logMessageReceivedThreaded += OnLog;
        CompilationPipeline.assemblyCompilationFinished += OnCompiled;
        AssemblyReloadEvents.beforeAssemblyReload += StopListener;
        EditorApplication.quitting += StopListener;
        EditorApplication.playModeStateChanged += OnPlayMode;
        StartListener();
    }

    // ---------- сервер ----------
    static string LoadToken()
    {
        string path = Path.Combine(Directory.GetCurrentDirectory(), "Library", "EHBridge.token");
        if (File.Exists(path)) return File.ReadAllText(path).Trim();
        string t = Guid.NewGuid().ToString("N");
        File.WriteAllText(path, t);
        return t;
    }

    static void StartListener()
    {
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            listener.Start();
            var l = listener;
            new Thread(() => Loop(l)) { IsBackground = true, Name = "EHBridge" }.Start();
        }
        catch (Exception e)
        {
            Debug.LogWarning("EHBridge: не удалось запустить сервер: " + e.Message);
            listener = null;
        }
    }

    static void StopListener()
    {
        try { listener?.Stop(); listener?.Close(); } catch { }
        listener = null;
    }

    static void Loop(HttpListener l)
    {
        while (l.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = l.GetContext(); }
            catch { break; }
            ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
        }
    }

    static void Handle(HttpListenerContext ctx)
    {
        int code = 200;
        string body;
        try
        {
            var q = ctx.Request.QueryString;
            if (q["token"] != token && ctx.Request.Headers["X-Token"] != token) { code = 403; body = "bad token"; }
            else body = Route(ctx.Request.Url.AbsolutePath.Trim('/'), q);
        }
        catch (Exception e) { code = 500; body = "error: " + e.GetType().Name + ": " + e.Message; }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(body ?? "");
            ctx.Response.StatusCode = code;
            ctx.Response.ContentType = "text/plain; charset=utf-8";
            ctx.Response.ContentLength64 = bytes.Length;
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            ctx.Response.Close();
        }
        catch { }
    }

    // Всё, что трогает Unity API, — только в главном потоке.
    static string OnMain(Func<string> f, int timeoutMs = 15000)
    {
        string res = null;
        Exception err = null;
        using (var done = new ManualResetEventSlim())
        {
            mainQueue.Enqueue(() =>
            {
                try { res = f(); }
                catch (Exception e) { err = e; }
                finally { try { done.Set(); } catch { } }
            });
            if (!done.Wait(timeoutMs)) return "timeout: редактор занят (компиляция, импорт или модальное окно)";
        }
        if (err != null) throw err;
        return res;
    }

    static void Pump()
    {
        while (mainQueue.TryDequeue(out var a)) a();
        PumpKeys();
    }

    // ---------- маршруты ----------
    static string Route(string path, System.Collections.Specialized.NameValueCollection q)
    {
        switch (path)
        {
            case "ping":
                return OnMain(() =>
                    $"playing={EditorApplication.isPlaying} paused={EditorApplication.isPaused} " +
                    $"compiling={EditorApplication.isCompiling} updating={EditorApplication.isUpdating} " +
                    $"scene={SceneManager.GetActiveScene().name} log={LogCount()}");

            case "play": return OnMain(() => { EditorApplication.isPlaying = true; return "ok"; });
            case "stop": return OnMain(() => { EditorApplication.isPlaying = false; return "ok"; });
            case "pause": return OnMain(() => { EditorApplication.isPaused = q["on"] != "0"; return "ok"; });
            case "refresh": return OnMain(() => { AssetDatabase.Refresh(); return "ok"; }, 120000);

            case "menu":
                return OnMain(() => EditorApplication.ExecuteMenuItem(q["path"]) ? "ok" : "нет такого пункта меню: " + q["path"], 300000);

            case "save":
                return OnMain(() =>
                {
                    if (EditorApplication.isPlaying) return "нельзя сохранять в Play";
                    return EditorSceneManager.SaveOpenScenes() ? "ok" : "не сохранилось";
                });

            case "log": return ReadLog(int.TryParse(q["since"], out var s) ? s : 0);
            case "shot": return Shot(q["path"], int.TryParse(q["scale"], out var sc) ? Mathf.Clamp(sc, 1, 4) : 1, q["cam"] == "1");
            case "key": return OnMain(() => PressKey(q["k"], q["act"] ?? "press", int.TryParse(q["ms"], out var ms) ? ms : 80));
            case "get": return OnMain(() => Member(q["obj"], q["comp"], q["member"], null));
            case "set": return OnMain(() => Member(q["obj"], q["comp"], q["member"], q["value"] ?? ""));
            case "invoke": return OnMain(() => Invoke(q["type"], q["method"], q["arg"], q["obj"]), 60000);
            case "tree": return OnMain(() => Tree(q["obj"]));
            default: return "неизвестная команда: " + path;
        }
    }

    // ---------- консоль ----------
    static int LogCount() { lock (logLock) return logBase + logs.Count; }

    static void AddLog(string line)
    {
        lock (logLock)
        {
            logs.Add(line);
            if (logs.Count > LogCap) { int drop = logs.Count - LogCap; logs.RemoveRange(0, drop); logBase += drop; }
        }
    }

    static void OnLog(string msg, string stack, LogType type)
    {
        string t = type == LogType.Log ? "log" : type == LogType.Warning ? "warn" : "ERROR";
        string line = t + ": " + msg;
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            var st = (stack ?? "").Split('\n').Where(x => x.Trim().Length > 0).Take(4);
            line += "\n    " + string.Join("\n    ", st);
        }
        AddLog(line);
    }

    static void OnCompiled(string asm, CompilerMessage[] msgs)
    {
        foreach (var m in msgs)
            if (m.type == CompilerMessageType.Error)
                AddLog($"COMPILE ERROR {Path.GetFileName(m.file)}({m.line}): {m.message}");
    }

    static string ReadLog(int since)
    {
        var sb = new StringBuilder();
        lock (logLock)
        {
            int start = Mathf.Max(since, logBase);
            for (int i = start; i < logBase + logs.Count; i++) sb.Append('[').Append(i).Append("] ").AppendLine(logs[i - logBase]);
            sb.Append("next=").Append(logBase + logs.Count);
        }
        return sb.ToString();
    }

    // ---------- скриншот ----------
    // cam=true — рендер Camera.main в текстуру 1920×1080·scale даже в Play: не нужно
    // видимое окно Game (Unity может быть свёрнут), но интерфейс поверх не попадает.
    static string Shot(string path, int scale, bool fromCamera = false)
    {
        if (string.IsNullOrEmpty(path)) path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "ehshot.png");
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (File.Exists(path)) File.Delete(path);

        bool playing = false;
        string res = OnMain(() =>
        {
            playing = EditorApplication.isPlaying && !fromCamera;
            if (playing)
            {
                // Снимает окно Game целиком, вместе с интерфейсом поверх.
                ScreenCapture.CaptureScreenshot(path, scale);
                EditorApplication.QueuePlayerLoopUpdate();
                return "ok";
            }
            var cam = Camera.main;
            if (!cam) return "нет Camera.main";
            int w = (fromCamera ? 1920 : 1280) * scale, h = (fromCamera ? 1080 : 720) * scale;
            var rt = RenderTexture.GetTemporary(w, h, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return "ok";
        });
        if (res != "ok") return res;
        if (!playing) return path;

        // В Play файл пишется в конце кадра — ждём его.
        for (int i = 0; i < 100; i++)
        {
            if (File.Exists(path))
            {
                try { using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) { } return path; }
                catch (IOException) { }
            }
            mainQueue.Enqueue(() => EditorApplication.QueuePlayerLoopUpdate());
            Thread.Sleep(60);
        }
        return "timeout: скриншот не записался (окно Game закрыто или свёрнуто?)";
    }

    // ---------- клавиатура ----------
    static readonly HashSet<Key> held = new HashSet<Key>();
    static readonly Dictionary<Key, (double t, int frame)> releaseAt = new Dictionary<Key, (double, int)>();
    static bool keysDirty;
    static InputSettings.EditorInputBehaviorInPlayMode? savedBehavior;

    static string PressKey(string name, string act, int ms)
    {
        if (!EditorApplication.isPlaying) return "клавиши работают только в Play";
        if (string.IsNullOrEmpty(name) || !Enum.TryParse(name, true, out Key key) || key == UnityEngine.InputSystem.Key.None)
            return "неизвестная клавиша: " + name + " (имена как в UnityEngine.InputSystem.Key: f6, e, d, leftShift, digit1, space, escape…)";

        // Ввод должен доходить до игры, даже когда окно Game не в фокусе.
        var s = InputSystem.settings;
        if (s.editorInputBehaviorInPlayMode != InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView)
        {
            savedBehavior = s.editorInputBehaviorInPlayMode;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }
        Application.runInBackground = true;

        switch (act)
        {
            case "down": held.Add(key); releaseAt.Remove(key); break;
            case "up": held.Remove(key); releaseAt.Remove(key); break;
            default:
                held.Add(key);
                releaseAt[key] = (EditorApplication.timeSinceStartup + ms / 1000.0, Time.frameCount);
                break;
        }
        keysDirty = true;
        PumpKeys();
        return "ok";
    }

    static void PumpKeys()
    {
        if (releaseAt.Count > 0)
        {
            double now = EditorApplication.timeSinceStartup;
            // Отпускаем не раньше чем через 2 кадра — иначе wasPressedThisFrame не успеет сработать.
            foreach (var k in releaseAt.Where(p => now >= p.Value.t && Time.frameCount > p.Value.frame + 1).Select(p => p.Key).ToList())
            {
                releaseAt.Remove(k);
                held.Remove(k);
                keysDirty = true;
            }
        }
        if (!keysDirty || !EditorApplication.isPlaying) return;
        keysDirty = false;
        var kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(kb, new KeyboardState(held.ToArray()));
    }

    static void OnPlayMode(PlayModeStateChange st)
    {
        // Свёрнутый/фоновый редактор иначе ставит Play на паузу — мост не смог бы
        // ни снимать, ни нажимать клавиши.
        if (st == PlayModeStateChange.EnteredPlayMode) Application.runInBackground = true;
        if (st != PlayModeStateChange.ExitingPlayMode) return;
        held.Clear(); releaseAt.Clear();
        if (savedBehavior.HasValue) { InputSystem.settings.editorInputBehaviorInPlayMode = savedBehavior.Value; savedBehavior = null; }
    }

    // ---------- объекты и поля ----------
    static GameObject FindObj(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var go = GameObject.Find(path);
        if (go) return go;
        // Поиск и среди выключенных объектов — по имени.
        return Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(g => g.scene.IsValid() && (g.name == path || GetPath(g) == path));
    }

    static string GetPath(GameObject g)
    {
        var t = g.transform;
        string p = t.name;
        while (t.parent) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    static Type FindType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(x => x != null).ToArray(); }
            var t = types.FirstOrDefault(x => x.FullName == name) ?? types.FirstOrDefault(x => x.Name == name);
            if (t != null) return t;
        }
        return null;
    }

    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    static string Member(string obj, string comp, string member, string value)
    {
        object target = null;
        Type type;
        var go = FindObj(obj);
        if (go)
        {
            var c = go.GetComponents<Component>().FirstOrDefault(x => x && (x.GetType().Name == comp || x.GetType().FullName == comp));
            if (!c) return $"у «{obj}» нет компонента {comp}";
            target = c; type = c.GetType();
        }
        else
        {
            type = FindType(comp);
            if (type == null) return $"не найден ни объект «{obj}», ни тип {comp}";
        }

        var f = type.GetField(member, Any);
        var p = f == null ? type.GetProperty(member, Any) : null;
        if (f == null && p == null) return $"у {type.Name} нет поля/свойства {member}";
        Type mt = f != null ? f.FieldType : p.PropertyType;

        if (value != null)
        {
            object v = Convert(value, mt);
            if (f != null) f.SetValue(target, v); else p.SetValue(target, v);
            if (target is UnityEngine.Object uo && !EditorApplication.isPlaying) EditorUtility.SetDirty(uo);
        }
        object cur = f != null ? f.GetValue(target) : p.GetValue(target);
        return Format(cur);
    }

    static object Convert(string s, Type t)
    {
        if (t == typeof(string)) return s;
        if (t == typeof(bool)) return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
        if (t.IsEnum) return Enum.Parse(t, s, true);
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        float[] n = s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, ci)).ToArray();
        if (t == typeof(Vector2)) return new Vector2(n[0], n[1]);
        if (t == typeof(Vector3)) return new Vector3(n[0], n[1], n.Length > 2 ? n[2] : 0f);
        if (t == typeof(Color)) return new Color(n[0], n[1], n[2], n.Length > 3 ? n[3] : 1f);
        return System.Convert.ChangeType(s, t, ci);
    }

    static string Format(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object o) return o ? $"{o.name} ({o.GetType().Name})" : "null";
        if (v is System.Collections.IEnumerable e && !(v is string))
            return "[" + string.Join(", ", e.Cast<object>().Take(50).Select(Format)) + "]";
        return System.Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }

    static string Invoke(string typeName, string method, string arg, string obj)
    {
        object target = null;
        Type type;
        var go = FindObj(obj);
        if (go)
        {
            var c = go.GetComponents<Component>().FirstOrDefault(x => x && (x.GetType().Name == typeName || x.GetType().FullName == typeName));
            if (!c) return $"у «{obj}» нет компонента {typeName}";
            target = c; type = c.GetType();
        }
        else
        {
            type = FindType(typeName);
            if (type == null) return "нет типа " + typeName;
        }

        // Несколько аргументов — через «|»: invoke?…&arg=1.5|0
        string[] parts = arg == null ? new string[0] : arg.Split('|');
        int argc = parts.Length;
        var m = type.GetMethods(Any).FirstOrDefault(x => x.Name == method && x.GetParameters().Length == argc
                                                          && (target != null || x.IsStatic));
        if (m == null) return $"нет метода {type.Name}.{method} с {argc} аргументом(ами)";
        var ps = m.GetParameters();
        object[] args = argc == 0 ? null : parts.Select((a, i) => Convert(a, ps[i].ParameterType)).ToArray();
        var r = m.Invoke(target, args);
        return m.ReturnType == typeof(void) ? "ok" : Format(r);
    }

    static string Tree(string obj)
    {
        var sb = new StringBuilder();
        if (string.IsNullOrEmpty(obj))
        {
            foreach (var r in SceneManager.GetActiveScene().GetRootGameObjects()) sb.AppendLine(r.name);
            return sb.ToString();
        }
        var go = FindObj(obj);
        if (!go) return "нет объекта " + obj;
        sb.AppendLine(GetPath(go) + (go.activeInHierarchy ? "" : "  (выключен)"));
        sb.AppendLine("компоненты: " + string.Join(", ", go.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name)));
        foreach (Transform ch in go.transform) sb.AppendLine("  " + ch.name);
        return sb.ToString();
    }
}
#endif
