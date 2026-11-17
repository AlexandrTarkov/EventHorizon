using System.Collections.Generic;
using UnityEngine;

// Электросеть станции — пока одна общая цепь.
//
// Питание есть, если в сцене нет ни одного генератора (значит, системы питания
// ещё не вводили, и свет горит как раньше) ИЛИ хотя бы один генератор работает.
// Потребители (PoweredLight, Terminal) сами спрашивают PowerGrid.Powered —
// событий и подписок нет, так что добавить новый тип генератора или потребителя
// можно, не трогая остальное.
//
// Дальше на этом можно строить: топливо и выработка у Generator, несколько цепей
// (по отсекам), аварийное питание, перегрузку.
public static class PowerGrid
{
    static readonly List<Generator> generators = new List<Generator>();

    // Редактор с отключённой перезагрузкой домена хранит статику между запусками
    // Play — без сброса в списке остались бы уничтоженные генераторы.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => generators.Clear();

    public static bool Powered
    {
        get
        {
            bool any = false;
            foreach (var g in generators)
            {
                if (!g) continue;
                any = true;
                if (g.Running) return true;
            }
            return !any;   // генераторов нет совсем — считаем, что питание есть
        }
    }

    public static void Register(Generator g)
    {
        if (!generators.Contains(g)) generators.Add(g);
    }

    public static void Unregister(Generator g) => generators.Remove(g);
}
