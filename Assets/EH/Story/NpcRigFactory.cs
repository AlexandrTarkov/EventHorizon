using UnityEngine;
using UnityEngine.SceneManagement;

// Runtime-сборка NPC из той же геометрии костей, что у игрока.
public sealed class NpcRigFactory
{
    readonly Actor owner;
    public NpcRigFactory(Actor actor) { owner = actor; }

    public GameObject Build(Vector2 floor)
    {
        int layer = LayerMask.NameToLayer("EH_Limb");
        int playerLayer = LayerMask.NameToLayer("EH_Player");
        if (layer <= 0 || playerLayer <= 0) throw new System.InvalidOperationException("NPC physics requires EH_Limb and EH_Player layers");
        var root = new GameObject("Physics_" + owner.actorName);
        root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
        var colGo = new GameObject("Collider");
        colGo.layer = playerLayer;   // свой слой — чтобы предметы игнорили игрока, а не всех на Default
        colGo.transform.SetParent(root.transform, false);
        colGo.transform.position = new Vector2(floor.x, floor.y + 1.2f);
        var crb = colGo.AddComponent<Rigidbody2D>();
        crb.gravityScale = 2.5f;
        crb.freezeRotation = true;
        crb.mass = 20f;                            // много тяжелее лимбов
        crb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        crb.interpolation = RigidbodyInterpolation2D.Interpolate;   // за ней едет камера
        var cap = colGo.AddComponent<CapsuleCollider2D>();
        cap.direction = CapsuleDirection2D.Vertical;
        cap.size = new Vector2(0.5f, 2.4f);

        // --- скелет ---
        var limbs = new GameObject("Limbs");
        limbs.transform.SetParent(root.transform, false);
        var LT = limbs.transform;

        var torso = Limb(LT, "Torso", new Vector2(floor.x, floor.y + 1.92f), new Vector2(0.50f, 0.80f), 3f, new Color(0.52f, 0.56f, 0.62f), 3, layer);
        var waist = Limb(LT, "Waist", new Vector2(floor.x, floor.y + 1.37f), new Vector2(0.42f, 0.30f), 2.5f, new Color(0.48f, 0.52f, 0.58f), 3, layer);
        var head = Limb(LT, "Head", new Vector2(floor.x, floor.y + 2.545f), new Vector2(0.45f, 0.45f), 1f, new Color(0.78f, 0.68f, 0.52f), 4, layer);

        Join(torso, waist, new Vector2(0f, -0.40f), -25f, 25f);
        Join(head, torso, new Vector2(0f, -0.225f), -30f, 30f);

        for (int i = 0; i < 2; i++)
        {
            string s = i == 0 ? "_L" : "_R";
            float x = floor.x + (i == 0 ? -1f : 1f) * 0.10f;
            int order = i == 0 ? 1 : 5;
            float shade = i == 0 ? 0.88f : 1f;   // дальняя сторона темнее

            var thigh = Limb(LT, "Thigh" + s, new Vector2(x, floor.y + 0.945f), new Vector2(0.18f, 0.55f), 1.2f, new Color(0.40f, 0.43f, 0.49f) * shade, order, layer);
            var leg = Limb(LT, "Leg" + s, new Vector2(x, floor.y + 0.395f), new Vector2(0.15f, 0.55f), 0.9f, new Color(0.36f, 0.39f, 0.45f) * shade, order, layer);
            var foot = Limb(LT, "Foot" + s, new Vector2(x, floor.y + 0.06f), new Vector2(0.30f, 0.12f), 0.4f, new Color(0.30f, 0.33f, 0.38f) * shade, order, layer);

            // Вперёд нужен запас под БЕГ: там размах ноги ~42°, и при пределе 35
            // бедро упиралось бы в шарнир. Шагу (27°) это ничего не меняет.
            Join(thigh, waist, new Vector2(0f, 0.275f), -75f, 55f);
            Join(leg, thigh, new Vector2(0f, 0.275f), -105f, 0f);   // колено гнётся только назад
            Join(foot, leg, new Vector2(0f, 0.06f), -35f, 35f);

            // Вид сбоку: оба плеча по центру верхней части торса; дальнее за телом.
            float ax = floor.x + 0f;
            var arm = Limb(LT, "Arm" + s, new Vector2(ax, floor.y + 1.97f), new Vector2(0.15f, 0.50f), 0.6f, new Color(0.46f, 0.50f, 0.56f) * shade, order, layer);
            var forearm = Limb(LT, "Forearm" + s, new Vector2(ax, floor.y + 1.495f), new Vector2(0.13f, 0.45f), 0.5f, new Color(0.42f, 0.46f, 0.52f) * shade, order, layer);
            var hand = Limb(LT, "Hand" + s, new Vector2(ax, floor.y + 1.19f), new Vector2(0.16f, 0.16f), 0.2f, new Color(0.74f, 0.64f, 0.50f) * shade, order, layer);

            Join(arm, torso, new Vector2(0f, 0.25f), -120f, 120f);
            Join(forearm, arm, new Vector2(0f, 0.225f), 0f, 130f);  // локоть гнётся только вперёд
            Join(hand, forearm, new Vector2(0f, 0.08f), -40f, 40f);
        }

        root.AddComponent<Ragdoll2D>();
        var anim = root.AddComponent<HumanoidAnimController>();
        anim.controlledExternally = true;
        anim.faceMouse = false;
        anim.externalInput = Vector2.zero;
        anim.forcedFacing = owner.Facing;
        anim.walkSpeed = owner.walkSpeed;
        root.SetActive(true);
        return root;
    }

    Rigidbody2D Limb(Transform parent, string name, Vector2 pos, Vector2 size, float mass, Color fallback, int order, int layer)
    {
        string part = name.Split('_')[0];
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.AddComponent<BoxCollider2D>().size = size;
        var rb = go.AddComponent<Rigidbody2D>();
        rb.mass = mass;
        rb.gravityScale = 1f;
        rb.linearDamping = 0.5f;
        rb.angularDamping = 3f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        var visual = new GameObject("Vis");
        visual.transform.SetParent(go.transform, false);
        visual.transform.localScale = new Vector3(size.x, size.y, 1f);
        var sr = visual.AddComponent<SpriteRenderer>();
        sr.sprite = Skins.Unit();
        sr.sharedMaterial = owner.material;
        sr.sortingOrder = order;
        sr.color = part == "Head" || part == "Hand" ? owner.skin : owner.suit * (part == "Torso" ? 1f : 0.75f);
        var skin = visual.AddComponent<SkinSprite>();
        skin.key = "Characters/" + owner.actorName + "/" + part;
        skin.fallbackKey = "Characters/Default/" + part;
        skin.fitSize = size;
        skin.flipWithFacing = true;
        skin.externalVariants = true;
        skin.speakerName = owner.actorName;
        skin.tint = name.EndsWith("_L") ? new Color(0.78f, 0.78f, 0.82f) : Color.white;
        return rb;
    }

    static void Join(Rigidbody2D child, Rigidbody2D parent, Vector2 anchor, float lo, float hi)
    {
        var joint = child.gameObject.AddComponent<HingeJoint2D>();
        joint.connectedBody = parent;
        joint.autoConfigureConnectedAnchor = true;
        joint.anchor = anchor;
        joint.useLimits = true;
        joint.limits = new JointAngleLimits2D { min = -hi, max = -lo };
    }
}
