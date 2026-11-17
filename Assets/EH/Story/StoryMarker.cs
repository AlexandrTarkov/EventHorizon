using System.Collections.Generic;
using UnityEngine;

// Именованная точка в мире: сюда ходят и ставятся персонажи, на неё смотрит камера.
// Ставится билдером; id пишется в сценарии (@walk Инженер шаттл_выход).
public class StoryMarker : MonoBehaviour
{
    public string id;
    static readonly List<StoryMarker> all = new List<StoryMarker>();

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    public static StoryMarker Find(string id)
    {
        foreach (var m in all) if (m && m.id == id) return m;
        return null;
    }

    public static IReadOnlyList<StoryMarker> All => all;

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, 0.15f);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 0.6f);
    }
}

// (файл разнесён из Actor.cs; Unity должен привязать скрипт к классу по имени файла)
