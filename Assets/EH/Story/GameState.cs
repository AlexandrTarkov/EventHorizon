using System.Collections.Generic;
using UnityEngine;

// Состояние истории: флаги, скрытая симпатия персонажей, день.
// Флаги — просто целые по имени (0 = не задан). Их ставят текстовые сценарии
// (@set, @rel) и объекты мира (починил щиток, взял предмет…), а условия
// (@if, @when, видимость вариантов) читают.
public static class GameState
{
    public static readonly Dictionary<string, int> Flags = new Dictionary<string, int>();
    public static readonly Dictionary<string, int> Relations = new Dictionary<string, int>();
    public static int Day = 1;

    // Редактор с отключённой перезагрузкой домена хранит статику между Play.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetAll()
    {
        Flags.Clear();
        Relations.Clear();
        Day = 1;
    }

    public static int Get(string name) => Flags.TryGetValue(name, out var v) ? v : 0;
    public static void Set(string name, int value) => Flags[name] = value;
    public static void Add(string name, int delta) => Flags[name] = Get(name) + delta;

    public static int Rel(string who) => Relations.TryGetValue(who, out var v) ? v : 0;
    public static void AddRel(string who, int delta) => Relations[who] = Rel(who) + delta;

    // ---- условия: «флаг», «!флаг», «флаг>=2», «rel.Инженер>=1», «item.Аптечка»,
    //      а также «a && b» и «a || b» (&& сильнее ||).
    public static bool Eval(string cond)
    {
        if (string.IsNullOrWhiteSpace(cond)) return true;
        foreach (var orPart in cond.Split(new[] { "||" }, System.StringSplitOptions.None))
        {
            bool all = true;
            foreach (var andPart in orPart.Split(new[] { "&&" }, System.StringSplitOptions.None))
                if (!EvalAtom(andPart.Trim())) { all = false; break; }
            if (all) return true;
        }
        return false;
    }

    static readonly string[] Ops = { ">=", "<=", "==", "!=", ">", "<" };

    static bool EvalAtom(string a)
    {
        if (a.Length == 0) return true;
        if (a[0] == '!') return !EvalAtom(a.Substring(1).Trim());

        foreach (var op in Ops)
        {
            int i = a.IndexOf(op, System.StringComparison.Ordinal);
            if (i <= 0) continue;
            int l = Value(a.Substring(0, i).Trim());
            int r = Value(a.Substring(i + op.Length).Trim());
            switch (op)
            {
                case ">=": return l >= r;
                case "<=": return l <= r;
                case "==": return l == r;
                case "!=": return l != r;
                case ">": return l > r;
                default: return l < r;
            }
        }
        return Value(a) > 0;
    }

    // Значение имени: число, rel.Имя, item.Предмет (есть ли в хотбаре), иначе флаг.
    static int Value(string token)
    {
        if (int.TryParse(token, out var n)) return n;
        if (token.StartsWith("rel.")) return Rel(token.Substring(4));
        if (token.StartsWith("item."))
        {
            Story.FindPlayer();
            return Story.Player != null && Story.Player.Has(token.Substring(5)) ? 1 : 0;
        }
        return Get(token);
    }
}
