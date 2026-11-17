using UnityEngine;

// Зона-триггер: когда игрок входит, запускается узел сценария (один раз).
// Нужен BoxCollider2D с Is Trigger (билдер ставит сам). Условие Require — пока
// оно не выполнено, зона молчит и ждёт.
[RequireComponent(typeof(BoxCollider2D))]
public class ScriptArea : MonoBehaviour
{
    public string node;
    public string require = "";
    public bool once = true;

    bool fired;
    public bool Fired { get => fired; set => fired = value; }

    void Reset() => GetComponent<BoxCollider2D>().isTrigger = true;

    void OnTriggerStay2D(Collider2D other)
    {
        if (fired && once) return;
        if (!other.attachedRigidbody || !other.attachedRigidbody.GetComponentInParent<HandInventory>()) return;
        if (DialogueRunner.Busy || Story.CutsceneLock || GameMenu.IsOpen) return;
        if (!GameState.Eval(require)) return;

        fired = true;
        DialogueRunner.Play(node);
    }
}
