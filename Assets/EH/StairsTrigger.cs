using UnityEngine;

// Висит на КАПСУЛЕ игрока: следит, у какого марша мы стоим, и сообщает
// контроллеру. Отдельным компонентом — потому что OnTrigger приходит на объект
// с коллайдером, а контроллер живёт на корне.
public class StairsTrigger : MonoBehaviour
{
    HumanoidAnimController anim;

    void Awake() => anim = GetComponentInParent<HumanoidAnimController>();

    void OnTriggerEnter2D(Collider2D other)
    {
        var s = other.GetComponent<Stairs>();
        if (s && anim) anim.SetStairs(s);
    }

    void OnTriggerExit2D(Collider2D other)
    {
        var s = other.GetComponent<Stairs>();
        if (s && anim) anim.ClearStairs(s);
    }
}
