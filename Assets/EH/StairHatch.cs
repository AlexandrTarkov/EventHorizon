using System.Collections.Generic;
using UnityEngine;

// Сетчатый пол в проёме перекрытия над лестницей. Односторонняя платформа
// (PlatformEffector2D): снизу проходится насквозь (по лестнице поднимаешься
// сквозь неё), сверху держит. Провалиться вниз — нажать S, стоя на ней: на это
// время коллизия с ней отключается (как платформы у Barotrauma, Down). VisionMask
// решётку не считает преградой — через сетку виден соседний этаж.
public class StairHatch : MonoBehaviour
{
    public static readonly List<StairHatch> All = new List<StairHatch>();

    Collider2D col;
    public sealed class CharacterState { public bool dropping; public float droppedAt; }
    readonly Dictionary<Ragdoll2D, CharacterState> states = new();
    public CharacterState StateFor(Ragdoll2D who)
    {
        if (!states.TryGetValue(who, out var state)) states.Add(who, state = new CharacterState());
        return state;
    }
    public void Forget(Ragdoll2D who) => states.Remove(who);

    void OnEnable() { col = GetComponent<Collider2D>(); All.Add(this); }
    void OnDisable() => All.Remove(this);

    public Bounds Bounds => col ? col.bounds : new Bounds(transform.position, Vector3.zero);
    public Collider2D Collider => col;

    // Для персонажа: ронять сквозь решётку (true) или снова держать (false).
    public void SetDropping(Ragdoll2D who, bool on)
    {
        if (!col) return;
        var state = StateFor(who);
        state.dropping = on;
        state.droppedAt = Time.time;
        foreach (var c in who.AllColliders)
            if (c) Physics2D.IgnoreCollision(c, col, on);
        who.SetFloorIgnored(col, on);
    }
}
