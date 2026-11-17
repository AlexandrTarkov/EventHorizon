using System.Collections.Generic;
using UnityEngine;

// Лестничный марш между ярусами. Прыжка в игре нет — это единственный способ
// сменить палубу.
//
// Марш — НАСТОЯЩАЯ твёрдая плита (ramp), персонаж полностью физичен и идёт по
// ней обычной физикой. Правила для игрока:
//   * Марш ВСЕГДА твёрдый и сам «подхватывает»: упал на него сверху через
//     решётку — стоишь на нём; идёшь по нему — идёшь.
//   * Единственное исключение — нижний этаж, где марш начинается (пол у подножия):
//     там он прозрачен, чтобы можно было пройти мимо/под ним. Чтобы забраться,
//     нужно подойти к подножию СПЕРЕДИ и идти на него с зажатой W — тогда он
//     получает коллизию (если зашёл сзади, надо пройти чуть вперёд с W).
//   * S на марше — слезть: он на время прозрачен, и падаешь на пол ниже.
// Решётки в проёмах перекрытий — отдельно, см. StairHatch.
public class Stairs : MonoBehaviour
{
    public static readonly List<Stairs> All = new List<Stairs>();

    public Vector2 bottom;      // начало марша (мировые координаты, конец поверхности)
    public Vector2 top;         // конец марша
    public float ledge = 0.8f;  // плоские площадки-продолжения у обоих торцов
    public Collider2D ramp;     // твёрдая плита (ставит билдер)

    public sealed class CharacterState
    {
        public bool solid, armed, dropped;
        public float droppedAt;
        public bool bottomClear = true;
    }
    readonly Dictionary<Ragdoll2D, CharacterState> states = new();
    public CharacterState StateFor(Ragdoll2D who)
    {
        if (!states.TryGetValue(who, out var state)) states.Add(who, state = new CharacterState());
        return state;
    }
    public bool IsSolid(Ragdoll2D who) => StateFor(who).solid;
    public void Forget(Ragdoll2D who) => states.Remove(who);

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public float MinX => Mathf.Min(bottom.x, top.x);
    public float MaxX => Mathf.Max(bottom.x, top.x);
    public int Ascend => top.x >= bottom.x ? 1 : -1;

    // Высота поверхности под X (за торцами — высота торца: там площадка).
    public float SurfaceYAt(float x)
    {
        float t = Mathf.InverseLerp(bottom.x, top.x, Mathf.Clamp(x, MinX, MaxX));
        return Mathf.Lerp(bottom.y, top.y, t);
    }

    // Стоим на самом склоне (не на площадке у подножия и не на верхней площадке).
    public bool OnRamp(Vector2 feet)
    {
        if (feet.x < MinX - 0.2f || feet.x > MaxX + 0.2f) return false;
        if (feet.y < bottom.y + 0.3f || feet.y > top.y - 0.45f) return false;
        return Mathf.Abs(feet.y - SurfaceYAt(feet.x)) < 0.4f;
    }

    // Ноги на уровне пола, с которого марш начинается.
    public bool AtBottomLevel(Vector2 feet) => feet.y < bottom.y + 0.3f;

    // Рядом с подножием (спереди): от -behind до +0.6 в сторону подъёма.
    public bool NearFoot(Vector2 feet, float behind)
    {
        float b = (feet.x - bottom.x) * Ascend;
        return b >= -behind && b <= 0.6f;
    }

    // ---- лицевая сторона ----
    // Войти по W можно только С ЛИЦА. Для подножия помним, с какой стороны
    // пришли: пока побывали «за» ним (под маршем), вход заблокирован, пока не
    // выйдем наружу и не пройдём чуть вперёд — иначе тело стояло бы под
    // маршем, когда он обретёт коллизию («пятка за лестницей»).
    const float SideBand = 0.35f;     // зона нечувствительности вокруг торца

    public void TrackSides(Ragdoll2D who, Vector2 feet)
    {
        var state = StateFor(who);
        float b = (feet.x - bottom.x) * Ascend;
        if (b < -SideBand) state.bottomClear = true;
        else if (b > SideBand) state.bottomClear = false;
    }

    // Можно ли «вооружить» марш по W: нижний этаж, спереди от подножия, ноги у пола.
    public bool CanMount(Ragdoll2D who, Vector2 feet, float margin)
    {
        if (!AtBottomLevel(feet) || !StateFor(who).bottomClear) return false;
        float b = (feet.x - bottom.x) * Ascend;
        return b >= -margin && b <= 0.05f && Mathf.Abs(feet.y - bottom.y) < 0.6f;
    }

    // Твёрдый ли марш для этого персонажа. Меняет коллизию ВСЕХ его
    // коллайдеров (капсула + каждый лимб) с плитой марша, а заодно говорит лучу
    // пола, что игнорировать: Physics2D.IgnoreCollision на лучи не действует, и
    // без этого «пол» под игроком был бы прозрачной плитой, которую он не чувствует.
    public void SetSolid(Ragdoll2D who, bool solid)
    {
        StateFor(who).solid = solid;
        foreach (var c in who.AllColliders)
            if (c && ramp) Physics2D.IgnoreCollision(c, ramp, !solid);
        if (ramp) who.SetFloorIgnored(ramp, !solid);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.95f, 0.8f, 0.3f, 0.85f);
        Gizmos.DrawLine(bottom, top);
    }
}
