using System;
using System.Collections.Generic;
using UnityEngine;

// Всё, что запускает сценарий по [E]: разговор с персонажем, табличка с репликой,
// сдача предмета. Какой узел играть, выбирается по условиям — первый подходящий:
//
//   Entries: cond="щиток_починен"            node="eng.after"
//            cond="взял_задание_инженер"     node="eng.reminder"
//            cond=""                          node="eng.task"       (пусто = всегда)
//
// Сдача предмета: Require Item = «Аптечка» — если предмет есть у игрока, играется
// Give Node, предмет отбирается (Consume), и ставится Give Flag.
public class ScriptTalk : Interactable
{
    [Serializable]
    public class Entry { public string cond; public string node; }

    [Header("Какой узел играть")]
    public List<Entry> entries = new List<Entry>();

    [Header("Сдача предмета (необязательно)")]
    public string requireItem = "";
    public string giveNode = "";
    public string giveFlag = "";
    public bool consume = true;

    [Header("«!» над головой, пока условие верно (необязательно), например !взял_задание_инженер")]
    public string markerWhile = "";
    public float markerHeight = 3.1f;

    Transform mark;

    void Reset()
    {
        displayName = "Персонаж";
        verb = "поговорить";
        zoneSize = new Vector2(1.6f, 3f);
    }

    protected override void Awake()
    {
        base.Awake();
        if (string.IsNullOrEmpty(markerWhile)) return;

        // Маркер «есть что сказать»: жёлтый ромбик, покачивается. Картинка — Skins/ui_questmark.
        var go = new GameObject("QuestMark");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, markerHeight, 0f);
        go.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        go.transform.localScale = new Vector3(0.22f, 0.22f, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Skins.Unit();
        sr.color = new Color(1f, 0.85f, 0.25f);
        sr.sortingOrder = 8;
        var host = GetComponentInChildren<SpriteRenderer>();
        if (host && host != sr) sr.sharedMaterial = host.sharedMaterial;
        var sk = go.AddComponent<SkinSprite>();
        sk.key = "Skins/ui_questmark";
        sk.fitSize = new Vector2(0.3f, 0.3f);
        mark = go.transform;
        mark.gameObject.SetActive(false);
    }

    void Update()
    {
        if (mark == null) return;
        bool show = !Story.InputLocked && GameState.Eval(markerWhile);
        if (mark.gameObject.activeSelf != show) mark.gameObject.SetActive(show);
        if (show)
        {
            var p = mark.localPosition;
            p.y = markerHeight + Mathf.Sin(Time.time * 3f) * 0.07f;
            mark.localPosition = p;
        }
    }

    public override string Prompt(HandInventory who)
        => "[E] " + (CanGive(who) ? "отдать: " + requireItem : verb) + " — " + displayName;

    bool CanGive(HandInventory who)
        => !string.IsNullOrEmpty(requireItem) && !string.IsNullOrEmpty(giveNode)
           && who.Has(requireItem) && (string.IsNullOrEmpty(giveFlag) || GameState.Get(giveFlag) == 0);

    public override void Use(HandInventory who)
    {
        // Персонаж поворачивается к собеседнику.
        var actor = GetComponent<Actor>();
        if (actor && Story.Body) actor.TurnTo(Story.Body.position.x > transform.position.x ? 1 : -1);

        if (CanGive(who))
        {
            if (consume) who.Consume(requireItem);
            if (!string.IsNullOrEmpty(giveFlag)) GameState.Set(giveFlag, 1);
            DialogueRunner.Play(giveNode);
            return;
        }

        foreach (var e in entries)
        {
            if (!GameState.Eval(e.cond)) continue;
            DialogueRunner.Play(e.node);
            return;
        }
    }
}
