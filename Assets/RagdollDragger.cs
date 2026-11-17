using UnityEngine;
using UnityEngine.InputSystem;

// Мышью можно схватить любую часть рагдолла и таскать/швырять (через TargetJoint2D).
public class RagdollDragger : MonoBehaviour
{
    TargetJoint2D joint;
    Camera cam;

    void Awake() { cam = Camera.main; }

    void Update()
    {
        var m = Mouse.current;
        if (m == null || cam == null) return;

        Vector2 wp = cam.ScreenToWorldPoint(m.position.ReadValue());

        if (m.leftButton.wasPressedThisFrame)
        {
            var col = Physics2D.OverlapPoint(wp);
            if (col && col.attachedRigidbody)
            {
                var rb = col.attachedRigidbody;
                joint = rb.gameObject.AddComponent<TargetJoint2D>();
                joint.anchor = rb.transform.InverseTransformPoint(wp);
                joint.target = wp;
                joint.frequency = 5f;   // пружинистость захвата
                joint.dampingRatio = 1f;
            }
        }

        if (joint != null) joint.target = wp;

        if (m.leftButton.wasReleasedThisFrame && joint != null)
        {
            Destroy(joint);
            joint = null;
        }
    }
}
