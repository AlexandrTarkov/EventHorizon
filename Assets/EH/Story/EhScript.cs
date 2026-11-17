using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// Текстовый формат сценария (см. Docs/ДИАЛОГИ_как_менять_реплики.md).
//
//   == узел              начало узла
//   Имя: (тон) текст     реплика
//   (текст)              ремарка
//   @команда аргументы   команда
//   ? заголовок          выбор; варианты — строки «- текст | @эффекты»
//   @if условие / @else  условный блок (вложенность — отступом)
//
// Все *.txt из Assets/Resources/Dialogue/ читаются разом. Файлы, имя которых
// начинается с «world», — «сырые» тексты (терминалы, записки): узел = ключ,
// страницы разделяются строкой «---».
public enum CmdKind { Say, Narr, Command, Choice, If }

[System.Serializable]
public class Cmd
{
    public CmdKind kind;
    public string speaker, aside, text;     // Say / Narr
    public string name, rest;               // Command: имя без @, остаток строки
    public string[] args;                   // остаток, разбитый по пробелам
    public string cond;                     // If
    public List<Cmd> thenBlock, elseBlock;
    public List<Option> options;            // Choice
    public string header;                   // Choice
    public string file; public int line;
}

[System.Serializable]
public class Option
{
    public string text, cond;
    public List<Cmd> effects = new List<Cmd>();
    public List<Cmd> body = new List<Cmd>();
}

public class Node
{
    public string name, file;
    public List<Cmd> body = new List<Cmd>();
}

public static class EhScript
{
    public static readonly Dictionary<string, Node> Nodes = new Dictionary<string, Node>();
    public static readonly Dictionary<string, string[]> Pages = new Dictionary<string, string[]>();
    public static readonly Dictionary<string, string> Titles = new Dictionary<string, string>();   // первая строка текста — заголовок
    static readonly Dictionary<string, Color> speakerColors = new Dictionary<string, Color>();
    static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { loaded = false; }

    public static void EnsureLoaded() { if (!loaded) Reload(); }

    // Перечитать все тексты. В редакторе — прямо с диска (чтобы F9 видел
    // правки без реимпорта), в билде — из Resources.
    public static void Reload()
    {
        Nodes.Clear(); Pages.Clear(); Titles.Clear(); speakerColors.Clear();
        loaded = true;
        int files = 0;

#if UNITY_EDITOR
        string dir = Path.Combine(Application.dataPath, "Resources", "Dialogue");
        if (Directory.Exists(dir))
        {
            foreach (var f in Directory.GetFiles(dir, "*.txt"))
            {
                Load(Path.GetFileName(f), File.ReadAllText(f, Encoding.UTF8));
                files++;
            }
        }
#else
        foreach (var ta in Resources.LoadAll<TextAsset>("Dialogue"))
        {
            Load(ta.name + ".txt", ta.text);
            files++;
        }
#endif
        Debug.Log($"[EH-script] загружено файлов: {files}, узлов: {Nodes.Count}, текстов: {Pages.Count}");
    }

    static void Warn(string file, int line, string msg) => Debug.LogWarning($"[EH-script] {file}:{line} — {msg}");

    public static Color SpeakerColor(string name)
    {
        EnsureLoaded();
        return speakerColors.TryGetValue(name, out var c) ? c : new Color(0.85f, 0.88f, 0.9f);
    }

    public static Node Get(string name)
    {
        EnsureLoaded();
        return Nodes.TryGetValue(name, out var n) ? n : null;
    }

    public static string GetTitle(string key, string fallback)
    {
        EnsureLoaded();
        return Titles.TryGetValue(key, out var t) && t.Length > 0 ? t : fallback;
    }

    public static string[] GetPages(string key)
    {
        EnsureLoaded();
        return Pages.TryGetValue(key, out var p) ? p : null;
    }

    // ---------- разбор файла ----------

    struct L { public int indent; public string text; public int no; }

    static void Load(string file, string content)
    {
        string baseName = Path.GetFileNameWithoutExtension(file);
        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        if (baseName == "_speakers") { LoadSpeakers(file, lines); return; }
        if (baseName.StartsWith("world")) { LoadRaw(file, lines); return; }

        var all = new List<L>();
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            string trimmed = raw.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
            int indent = 0;
            foreach (char ch in raw) { if (ch == ' ') indent++; else if (ch == '\t') indent += 4; else break; }
            all.Add(new L { indent = indent, text = trimmed, no = i + 1 });
        }

        // Разбить на узлы.
        int p = 0;
        while (p < all.Count)
        {
            if (!all[p].text.StartsWith("==")) { Warn(file, all[p].no, "строка вне узла (до первого «== имя») — пропущена"); p++; continue; }

            var node = new Node { name = all[p].text.Substring(2).Trim(), file = file };
            p++;
            int start = p;
            while (p < all.Count && !all[p].text.StartsWith("==")) p++;
            var slice = all.GetRange(start, p - start);

            int idx = 0;
            node.body = ParseBlock(file, slice, ref idx, slice.Count > 0 ? slice[0].indent : 0);
            if (Nodes.ContainsKey(node.name)) Warn(file, all[start > 0 ? start - 1 : 0].no, $"узел «{node.name}» уже есть — перезаписан");
            Nodes[node.name] = node;
        }
    }

    static void LoadSpeakers(string file, string[] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.Length == 0 || t.StartsWith("#")) continue;
            int eq = t.IndexOf('=');
            if (eq <= 0) { Warn(file, i + 1, "ожидалось «Имя = #RRGGBB»"); continue; }
            string name = t.Substring(0, eq).Trim();
            if (ColorUtility.TryParseHtmlString(t.Substring(eq + 1).Trim(), out var c)) speakerColors[name] = c;
            else Warn(file, i + 1, "не понял цвет");
        }
    }

    // «Сырые» тексты: узел = ключ, страницы через «---», пустые строки внутри страницы сохраняются.
    static void LoadRaw(string file, string[] lines)
    {
        string key = null;
        var pages = new List<string>();
        var cur = new StringBuilder();

        void FlushPage()
        {
            string s = cur.ToString().Trim('\n', ' ');
            if (s.Length > 0) pages.Add(s);
            cur.Length = 0;
        }
        void FlushKey()
        {
            if (key == null) return;
            FlushPage();
            // Первая строка первой страницы — заголовок окна.
            if (pages.Count > 0)
            {
                var first = pages[0].Split('\n');
                Titles[key] = first[0].Trim();
                string rest = string.Join("\n", first, 1, first.Length - 1).Trim('\n', ' ');
                if (rest.Length == 0) pages.RemoveAt(0); else pages[0] = rest;
            }
            Pages[key] = pages.ToArray();
            pages.Clear();
        }

        foreach (var raw in lines)
        {
            string t = raw.TrimEnd();
            if (t.TrimStart().StartsWith("==")) { FlushKey(); key = t.TrimStart().Substring(2).Trim(); continue; }
            if (key == null) continue;
            if (t.Trim() == "---") { FlushPage(); continue; }
            if (t.TrimStart().StartsWith("#")) continue;
            cur.Append(t).Append('\n');
        }
        FlushKey();
    }

    static List<Cmd> ParseBlock(string file, List<L> ls, ref int i, int indent)
    {
        var block = new List<Cmd>();
        while (i < ls.Count && ls[i].indent >= indent)
        {
            var l = ls[i];
            string t = l.text;

            if (t.StartsWith("@if ") || t == "@if")
            {
                var c = new Cmd { kind = CmdKind.If, cond = t.Substring(3).Trim(), file = file, line = l.no };
                i++;
                c.thenBlock = ParseChild(file, ls, ref i, l.indent);
                if (i < ls.Count && ls[i].indent == l.indent && ls[i].text == "@else")
                {
                    i++;
                    c.elseBlock = ParseChild(file, ls, ref i, l.indent);
                }
                if (i < ls.Count && ls[i].indent == l.indent && ls[i].text == "@end") i++;
                block.Add(c);
                continue;
            }

            if (t == "?" || t.StartsWith("? "))
            {
                var c = new Cmd { kind = CmdKind.Choice, header = t.Length > 1 ? t.Substring(1).Trim() : "", options = new List<Option>(), file = file, line = l.no };
                i++;
                if (i < ls.Count && ls[i].text.StartsWith("- ") && ls[i].indent >= l.indent)
                {
                    int optIndent = ls[i].indent;
                    while (i < ls.Count && ls[i].indent == optIndent && ls[i].text.StartsWith("- "))
                    {
                        var ol = ls[i];
                        var opt = new Option();
                        string body = ol.text.Substring(2);
                        string[] parts = body.Split('|');
                        opt.text = parts[0].Trim();
                        for (int k = 1; k < parts.Length; k++)
                        {
                            foreach (var eff in parts[k].Split(';'))
                            {
                                string e = eff.Trim();
                                if (e.Length == 0) continue;
                                if (e.StartsWith("@if ")) { opt.cond = e.Substring(3).Trim(); continue; }
                                if (e.StartsWith("@")) opt.effects.Add(MakeCommand(file, ol.no, e));
                                else Warn(file, ol.no, "после «|» ожидались команды «@…»: " + e);
                            }
                        }
                        i++;
                        opt.body = ParseChild(file, ls, ref i, optIndent);
                        c.options.Add(opt);
                    }
                }
                else Warn(file, l.no, "после «?» нет вариантов («- текст»)");
                block.Add(c);
                continue;
            }

            if (t.StartsWith("@"))
            {
                block.Add(MakeCommand(file, l.no, t));
                i++;
                continue;
            }

            if (t.StartsWith("("))
            {
                // Ремарка — всё между первой «(» и последней «)»; хвост после неё
                // (например пометка [ЧЕРНОВИК]) остаётся в тексте.
                int lastClose = t.LastIndexOf(')');
                string inner = lastClose > 0 ? t.Substring(1, lastClose - 1) + t.Substring(lastClose + 1) : t.Substring(1);
                block.Add(new Cmd { kind = CmdKind.Narr, text = inner.Trim(), file = file, line = l.no });
                i++;
                continue;
            }

            int colon = t.IndexOf(':');
            if (colon > 0 && IsSpeakerName(t.Substring(0, colon)))
            {
                string speaker = t.Substring(0, colon).Trim();
                string rest = t.Substring(colon + 1).Trim();
                string aside = "";
                if (rest.StartsWith("("))
                {
                    int close = rest.IndexOf(')');
                    if (close > 0) { aside = rest.Substring(1, close - 1).Trim(); rest = rest.Substring(close + 1).Trim(); }
                }
                block.Add(new Cmd { kind = CmdKind.Say, speaker = speaker, aside = aside, text = rest, file = file, line = l.no });
                i++;
                continue;
            }

            Warn(file, l.no, "не понял строку (ожидалось «Имя: текст», «(ремарка)» или «@команда»): " + t);
            i++;
        }
        return block;
    }

    // Имя говорящего: 1–3 слова без знаков препинания.
    static bool IsSpeakerName(string s)
    {
        s = s.Trim();
        if (s.Length == 0 || s.Length > 32) return false;
        foreach (char ch in s) if (!(char.IsLetterOrDigit(ch) || ch == ' ' || ch == '_' || ch == '-')) return false;
        return s.Split(' ').Length <= 3;
    }

    // Вложенный блок: строки с отступом БОЛЬШЕ родительского.
    static List<Cmd> ParseChild(string file, List<L> ls, ref int i, int parentIndent)
    {
        if (i < ls.Count && ls[i].indent > parentIndent)
            return ParseBlock(file, ls, ref i, ls[i].indent);
        return new List<Cmd>();
    }

    static Cmd MakeCommand(string file, int line, string text)
    {
        string t = text.Substring(1).Trim();
        int sp = t.IndexOf(' ');
        string name = sp < 0 ? t : t.Substring(0, sp);
        string rest = sp < 0 ? "" : t.Substring(sp + 1).Trim();
        return new Cmd
        {
            kind = CmdKind.Command, name = name.ToLowerInvariant(), rest = rest,
            args = rest.Length == 0 ? new string[0] : rest.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries),
            file = file, line = line
        };
    }
}
