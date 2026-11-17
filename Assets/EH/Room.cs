using UnityEngine;

// Комната станции. Пока это блокаут: пол, потолок, стены и пустая середина,
// по которой ходит персонаж. Когда придут настоящие размеры и текстуры,
// меняются только цифры в StationLayout и спрайты — логика та же.
public class Room : MonoBehaviour
{
    [Tooltip("Имя для интерфейса и диалогов")]
    public string roomName = "Отсек";

    [Tooltip("Внутренние размеры в юнитах: ширина × высота пустого пространства")]
    public Vector2 innerSize = new Vector2(12f, 4f);

    [Tooltip("Пол этой комнаты в мировых координатах")]
    public float floorY;

    // Мировой прямоугольник внутреннего пространства — по нему считаются
    // переходы, спавн предметов и границы камеры.
    public Rect Inner => new Rect(
        transform.position.x - innerSize.x * 0.5f,
        floorY,
        innerSize.x,
        innerSize.y);

    public bool Contains(Vector2 worldPos) => Inner.Contains(worldPos);

    void OnDrawGizmosSelected()
    {
        var r = Inner;
        Gizmos.color = new Color(0.4f, 0.9f, 0.8f, 0.5f);
        Gizmos.DrawWireCube(new Vector3(r.center.x, r.center.y, 0f), new Vector3(r.width, r.height, 0f));
    }
}
