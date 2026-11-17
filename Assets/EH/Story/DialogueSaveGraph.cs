using System;
using System.Collections.Generic;
using System.IO;

// Плоские индексы вместо рекурсивного Cmd: JSON Unity ограничен глубиной 10.
[Serializable]
public class DialogueSaveGraph
{
    [Serializable] public class Entry
    {
        public CmdKind kind;
        public string speaker, aside, text, name, rest, cond, header, file;
        public int line;
        public int[] thenBlock, elseBlock;
        public List<Choice> options = new List<Choice>();
    }
    [Serializable] public class Choice { public string text, cond; public int[] effects, body; }
    public List<Entry> commands = new List<Entry>();
    public int[] root;

    public static DialogueSaveGraph Pack(List<Cmd> block)
    {
        var graph = new DialogueSaveGraph(); graph.root = graph.Encode(block); return graph;
    }
    int[] Encode(List<Cmd> block)
    {
        if (block == null) return new int[0];
        var ids = new int[block.Count];
        for (int i = 0; i < block.Count; i++)
        {
            var c = block[i];
            var e = new Entry { kind = c.kind, speaker = c.speaker, aside = c.aside, text = c.text,
                name = c.name, rest = c.rest, cond = c.cond, header = c.header, file = c.file, line = c.line };
            ids[i] = commands.Count; commands.Add(e);
            e.thenBlock = Encode(c.thenBlock); e.elseBlock = Encode(c.elseBlock);
            if (c.options != null) foreach (var option in c.options)
                e.options.Add(new Choice { text = option.text, cond = option.cond, effects = Encode(option.effects), body = Encode(option.body) });
        }
        return ids;
    }
    public List<Cmd> Unpack() => Decode(root, 0);
    List<Cmd> Decode(int[] ids, int depth)
    {
        if (commands == null || root == null || depth > 64) throw new InvalidDataException("Повреждено состояние диалога");
        var block = new List<Cmd>();
        if (ids == null) return block;
        foreach (int id in ids)
        {
            if (id < 0 || id >= commands.Count || commands[id] == null) throw new InvalidDataException("Повреждён индекс команды диалога");
            var e = commands[id];
            var c = new Cmd { kind = e.kind, speaker = e.speaker, aside = e.aside, text = e.text,
                name = e.name, rest = e.rest ?? "", cond = e.cond, header = e.header, file = e.file, line = e.line,
                thenBlock = Decode(e.thenBlock, depth + 1), elseBlock = Decode(e.elseBlock, depth + 1), options = new List<Option>() };
            c.args = c.rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (e.options != null) foreach (var option in e.options)
                c.options.Add(new Option { text = option.text, cond = option.cond, effects = Decode(option.effects, depth + 1), body = Decode(option.body, depth + 1) });
            block.Add(c);
        }
        return block;
    }
}
