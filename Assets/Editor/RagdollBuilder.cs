#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

// Два билда персонажа:
//  - "Build Character Placeholder" — физический персонаж для игры (иерархия костей + CharacterBody).
//  - "Build Ragdoll (experiment)"  — полный тряпичный рагдолл (кости на HingeJoint2D), для экспериментов.
public static class RagdollBuilder
{
    static Sprite _square;
    static Material _mat;
    static readonly List<Collider2D> _parts = new List<Collider2D>();

    static void ClearOld()
    {
        foreach (var n in new[] { "Character", "Ground", "Ragdoll", "ActiveRagdoll" })
        {
            var old = GameObject.Find(n);
            if (old) Object.DestroyImmediate(old);
        }
    }

    static void MakeGround()
    {
        var ground = new GameObject("Ground");
        ground.transform.position = new Vector2(0, -2.85f);
        AddVis(ground.transform, Vector2.zero, new Vector2(20f, 0.4f), new Color(0.18f, 0.18f, 0.20f), 0);
        ground.AddComponent<BoxCollider2D>().size = new Vector2(20f, 0.4f);
    }

    // ---------- Физический персонаж ----------
    [MenuItem("Event Horizon/Build Character Placeholder")]
    static void Build()
    {
        ClearOld();
        MakeGround();

        var root = new GameObject("Character");
        root.transform.position = new Vector2(0, -1.0f);
        var rb = root.AddComponent<Rigidbody2D>();
        rb.gravityScale = 2f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var cap = root.AddComponent<CapsuleCollider2D>();
        cap.direction = CapsuleDirection2D.Vertical;
        cap.size = new Vector2(0.5f, 2.6f);
        cap.offset = new Vector2(0f, -0.35f);

        var rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform, false);

        var torso = Bone("Torso", rig, new Vector2(0, 0f), new Vector2(0.5f, 1.0f), new Vector2(0, 0f), new Color(0.52f, 0.56f, 0.62f), 2);
        Bone("Head", torso, new Vector2(0, 0.48f), new Vector2(0.45f, 0.45f), new Vector2(0, 0.22f), new Color(0.78f, 0.68f, 0.52f), 3);
        var uArm = Bone("UpperArm", torso, new Vector2(0.16f, 0.4f), new Vector2(0.15f, 0.5f), new Vector2(0, -0.25f), new Color(0.46f, 0.5f, 0.56f), 4);
        Bone("Forearm", uArm, new Vector2(0, -0.44f), new Vector2(0.13f, 0.45f), new Vector2(0, -0.225f), new Color(0.42f, 0.46f, 0.52f), 4);
        Leg(torso, "L", -0.08f, 1);
        Leg(torso, "R", 0.08f, 5);

        root.AddComponent<CharacterBody>();
        Selection.activeGameObject = root;
        Debug.Log("Event Horizon: физический персонаж собран. Play + A/D (стрелки).");
    }

    static void Leg(Transform torso, string s, float x, int order)
    {
        var thigh = Bone("Thigh_" + s, torso, new Vector2(x, -0.46f), new Vector2(0.18f, 0.55f), new Vector2(0, -0.275f), new Color(0.4f, 0.43f, 0.49f), order);
        var shin = Bone("Shin_" + s, thigh, new Vector2(0, -0.50f), new Vector2(0.15f, 0.55f), new Vector2(0, -0.275f), new Color(0.36f, 0.39f, 0.45f), order);
        Bone("Foot_" + s, shin, new Vector2(0, -0.50f), new Vector2(0.3f, 0.12f), new Vector2(0.08f, -0.06f), new Color(0.3f, 0.33f, 0.38f), order);
    }

    static Transform Bone(string name, Transform parent, Vector2 localPos, Vector2 visSize, Vector2 visOffset, Color c, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        AddVis(go.transform, visOffset, visSize, c, order);
        return go.transform;
    }

    // ---------- Полный рагдолл ----------
    [MenuItem("Event Horizon/Build Ragdoll (experiment)")]
    static void BuildRagdoll()
    {
        _parts.Clear();
        ClearOld();
        MakeGround();

        Vector2 s = new Vector2(0, 0.8f); // спавн повыше → упадёт и сложится
        var root = new GameObject("Ragdoll").transform;

        var torso = Limb("Torso", root, s, new Vector2(0.5f, 1.0f), new Color(0.52f, 0.56f, 0.62f), 3);
        var head = Limb("Head", root, s + new Vector2(0, 0.9f), new Vector2(0.45f, 0.45f), new Color(0.78f, 0.68f, 0.52f), 4);
        Join(head, torso, new Vector2(0, -0.225f), -22, 22);

        Arm(root, torso, s, "L", -1f, 1);
        Arm(root, torso, s, "R", 1f, 6);
        LegR(root, torso, s, "L", -1f, 2);
        LegR(root, torso, s, "R", 1f, 5);

        root.gameObject.AddComponent<RagdollDragger>();

        // Части не сталкиваются между собой (иначе рагдолл «взрывается»).
        for (int i = 0; i < _parts.Count; i++)
            for (int j = i + 1; j < _parts.Count; j++)
                if (_parts[i] && _parts[j]) Physics2D.IgnoreCollision(_parts[i], _parts[j]);

        Selection.activeGameObject = root.gameObject;
        Debug.Log("Event Horizon: РАГДОЛЛ (эксперимент). Play → сложится на пол. ЛКМ — хватать и швырять части.");
    }

    // ---------- Активный рагдолл (эксперимент, «в духе Barotrauma») ----------
    [MenuItem("Event Horizon/Build Active Ragdoll (experiment)")]
    static void BuildActive()
    {
        _parts.Clear();
        ClearOld();
        MakeGround();
        var groundCol = GameObject.Find("Ground").GetComponent<Collider2D>();

        // Капсула-«тело»: не падает, держит персонажа стоя, двигается.
        Vector2 s = new Vector2(0, -0.75f);
        var root = new GameObject("ActiveRagdoll");
        root.transform.position = s;
        var rrb = root.AddComponent<Rigidbody2D>();
        rrb.gravityScale = 2f;
        rrb.freezeRotation = true;
        rrb.mass = 8f; // тяжелее лимбов — чтобы они не таскали тело за собой
        rrb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var cap = root.AddComponent<CapsuleCollider2D>();
        cap.direction = CapsuleDirection2D.Vertical;
        cap.size = new Vector2(0.5f, 2.6f);
        cap.offset = new Vector2(0f, -0.6f);
        var rootT = root.transform;

        var torso = Limb("Torso", rootT, s, new Vector2(0.5f, 1.0f), new Color(0.52f, 0.56f, 0.62f), 3);
        Join(torso, rrb, Vector2.zero, -25, 25); // торс подвешен к капсуле, сервится прямо
        var head = Limb("Head", rootT, s + new Vector2(0, 0.9f), new Vector2(0.45f, 0.45f), new Color(0.78f, 0.68f, 0.52f), 4);
        Join(head, torso, new Vector2(0, -0.225f), -30, 30);

        Arm(rootT, torso, s, "L", -1f, 1);
        Arm(rootT, torso, s, "R", 1f, 6);
        LegR(rootT, torso, s, "L", -1f, 2);
        LegR(rootT, torso, s, "R", 1f, 5);

        root.AddComponent<BaroAnimController>();

        // Кости не сталкиваются друг с другом и с капсулой; и не цепляются за пол
        // (по земле «ходит» капсула, ноги — косметика, чтобы не опрокидывало).
        for (int i = 0; i < _parts.Count; i++)
        {
            if (!_parts[i]) continue;
            // Стопы и голени ДОЛЖНЫ касаться пола — иначе ноги не несут вес
            // и персонаж просто висит на капсуле. Остальное сквозь пол.
            string n = _parts[i].gameObject.name;
            bool bearsWeight = n.StartsWith("Foot_") || n.StartsWith("Shin_");
            if (groundCol && !bearsWeight) Physics2D.IgnoreCollision(_parts[i], groundCol);

            for (int j = i + 1; j < _parts.Count; j++)
                if (_parts[j]) Physics2D.IgnoreCollision(_parts[i], _parts[j]);
            Physics2D.IgnoreCollision(_parts[i], cap);
        }

        Selection.activeGameObject = root;
        Debug.Log("Event Horizon: персонаж по схеме Barotrauma. Play + A/D — лимбы тянутся силами к целевым точкам, стопы по IK шаг-цикла.");
    }

    static void Arm(Transform root, Rigidbody2D torso, Vector2 s, string side, float dir, int order)
    {
        var u = Limb("UpperArm_" + side, root, s + new Vector2(0.22f * dir, 0.15f), new Vector2(0.15f, 0.5f), new Color(0.46f, 0.5f, 0.56f), order);
        JoinM(u, torso, new Vector2(0, 0.25f), -110, 110, dir);
        var f = Limb("Forearm_" + side, root, s + new Vector2(0.22f * dir, -0.35f), new Vector2(0.13f, 0.45f), new Color(0.42f, 0.46f, 0.52f), order);
        JoinM(f, u, new Vector2(0, 0.225f), -20, 120, dir);
    }

    static void LegR(Transform root, Rigidbody2D torso, Vector2 s, string side, float dir, int order)
    {
        var th = Limb("Thigh_" + side, root, s + new Vector2(0.1f * dir, -0.95f), new Vector2(0.18f, 0.55f), new Color(0.4f, 0.43f, 0.49f), order);
        JoinM(th, torso, new Vector2(0, 0.275f), -80, 30, dir);
        var sh = Limb("Shin_" + side, root, s + new Vector2(0.1f * dir, -1.5f), new Vector2(0.15f, 0.55f), new Color(0.36f, 0.39f, 0.45f), order);
        JoinM(sh, th, new Vector2(0, 0.275f), -95, 0, dir);
        var ft = Limb("Foot_" + side, root, s + new Vector2(0.1f * dir, -1.83f), new Vector2(0.3f, 0.12f), new Color(0.3f, 0.33f, 0.38f), order);
        JoinM(ft, sh, new Vector2(0, 0.24f), -30, 40, dir);
    }

    static Rigidbody2D Limb(string name, Transform root, Vector2 pos, Vector2 size, Color c, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, true);
        go.transform.position = pos;
        var col = go.AddComponent<BoxCollider2D>();
        col.size = size;
        var rb = go.AddComponent<Rigidbody2D>();
        AddVis(go.transform, Vector2.zero, size, c, order);
        _parts.Add(col);
        return rb;
    }

    // Вид СБОКУ: левая и правая конечности НЕ зеркалятся — оба колена гнутся
    // назад, оба локтя вперёд. Зеркалирование пределов заставляло одно колено
    // гнуться в другую сторону, ноги подламывались и толкали тело вбок.
    static void JoinM(Rigidbody2D child, Rigidbody2D parent, Vector2 anchor, float lo, float hi, float dir)
    {
        Join(child, parent, anchor, lo, hi);
    }

    static void Join(Rigidbody2D child, Rigidbody2D parent, Vector2 anchor, float lo, float hi)
    {
        var h = child.gameObject.AddComponent<HingeJoint2D>();
        h.connectedBody = parent;
        h.autoConfigureConnectedAnchor = true;
        h.anchor = anchor;
        h.useLimits = true;
        h.limits = new JointAngleLimits2D { min = lo, max = hi };
    }

    // ---------- Общие помощники ----------
    static void AddVis(Transform parent, Vector2 localPos, Vector2 size, Color c, int order)
    {
        var go = new GameObject("Vis");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = new Vector3(size.x, size.y, 1);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Square();
        sr.sharedMaterial = Mat();
        sr.color = c;
        sr.sortingOrder = order;
    }

    static Material Mat()
    {
        if (_mat) return _mat;
        const string path = "Assets/PlaceholderUnlit.mat";
        _mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (_mat) return _mat;
        var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _mat = new Material(sh);
        AssetDatabase.CreateAsset(_mat, path);
        AssetDatabase.SaveAssets();
        return _mat;
    }

    static Sprite Square()
    {
        if (_square) return _square;
        const string path = "Assets/PlaceholderSquare.png";
        if (!System.IO.File.Exists(path))
        {
            var tex = new Texture2D(8, 8);
            var px = new Color[64];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px); tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (imp != null && (imp.textureType != TextureImporterType.Sprite || imp.spritePixelsPerUnit != 8))
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 8;
            imp.filterMode = FilterMode.Point;
            imp.SaveAndReimport();
        }
        _square = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return _square;
    }
}
#endif
