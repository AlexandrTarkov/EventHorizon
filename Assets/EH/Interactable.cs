using System.Collections.Generic;
using UnityEngine;

// Всё, с чем можно что-то сделать по [E]: двери, терминалы, записки.
// Предметы, которые берут в руку, сюда НЕ входят — для них Item2D.
//
// Объект сам не ищет игрока: HandInventory раз в кадр спрашивает у всех
// Interactable, кто ближе. «Рядом» — это расстояние от тела до зоны объекта
// (зона — прямоугольник в локальных координатах), а не до его центра: иначе
// до высокой двери пришлось бы дотягиваться по диагонали.
public abstract class Interactable : MonoBehaviour
{
    public static readonly List<Interactable> All = new List<Interactable>();

    [Header("Подсказка «[E] глагол — имя»")]
    public string displayName = "Объект";
    public string verb = "использовать";

    [Header("Зона, из которой можно использовать (локально)")]
    public Vector2 zoneCenter = Vector2.zero;
    public Vector2 zoneSize = Vector2.one;

    SpriteRenderer[] vis;
    Color[] baseColors;
    bool highlighted;

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    protected virtual void Awake()
    {
        vis = GetComponentsInChildren<SpriteRenderer>();
        baseColors = new Color[vis.Length];
        for (int i = 0; i < vis.Length; i++) baseColors[i] = vis[i].color;
    }

    // Картинки из Skins подставляются в Awake своих объектов (порядок не гарантирован),
    // поэтому «исходные» цвета для подсветки запоминаем ещё раз, когда всё готово.
    protected virtual void Start() => RememberColors();

    // Расстояние от точки до зоны (0 — точка внутри).
    public float DistanceTo(Vector2 p)
    {
        var b = new Bounds(transform.TransformPoint(zoneCenter), zoneSize);
        return Mathf.Sqrt(b.SqrDistance(p));
    }

    // Что показать в подсказке. Наследники меняют: «закрыть», «заперто» и т.п.
    public virtual string Prompt(HandInventory who) => "[E] " + verb + " — " + displayName;

    public abstract void Use(HandInventory who);

    // Подсветка, пока этот объект — то, что сработает по [E].
    public void SetHighlight(bool on)
    {
        highlighted = on;
        if (vis == null) return;
        for (int i = 0; i < vis.Length; i++)
            if (vis[i]) vis[i].color = DisplayColor(baseColors[i]);
    }

    Color DisplayColor(Color color)
    {
        if (!highlighted) return color;
        return new Color(color.r * 1.5f, color.g * 1.5f, color.b * 1.5f, color.a);
    }

    // Обновляем только изменённый спрайт, не запоминая подсветку остальных.
    protected void SetBaseColor(SpriteRenderer renderer, Color color)
    {
        if (!renderer) return;
        if (vis != null)
            for (int i = 0; i < vis.Length; i++)
                if (vis[i] == renderer)
                {
                    baseColors[i] = color;
                    renderer.color = DisplayColor(color);
                    return;
                }
        renderer.color = color;
    }

    public void SetVisualRenderers(SpriteRenderer[] renderers)
    {
        SetHighlight(false);
        vis = renderers;
        baseColors = new Color[vis.Length];
        RememberColors();
    }

    // Только первоначальная настройка после загрузки скинов, до взаимодействий.
    protected void RememberColors()
    {
        for (int i = 0; i < vis.Length; i++) if (vis[i]) baseColors[i] = vis[i].color;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.5f);
        Gizmos.DrawWireCube(transform.TransformPoint(zoneCenter), zoneSize);
    }
}
