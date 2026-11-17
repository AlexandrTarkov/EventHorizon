using System;
using System.Collections;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public sealed class NpcPhysics : MonoBehaviour
{
    public GameObject Rig { get; private set; }
    public Ragdoll2D Ragdoll { get; private set; }
    public HumanoidAnimController Controller { get; private set; }
    public Rigidbody2D Body => Ragdoll ? Ragdoll.body : null;
    public bool Ready => Ragdoll && Controller;
    Actor owner;
    Vector2 input, seatFloor;
    float inputUntil, look, gesture;
    TargetJoint2D seat;
    bool seated;

    public void Initialize(Actor actor)
    {
        owner = actor;
        seatFloor = actor.transform.position;
        Rig = new NpcRigFactory(actor).Build(seatFloor);
        Ragdoll = Rig.GetComponent<Ragdoll2D>();
        Controller = Rig.GetComponent<HumanoidAnimController>();
        seat = Body.gameObject.AddComponent<TargetJoint2D>();
        seat.autoConfigureTarget = false;
        seat.anchor = Vector2.zero;
        seat.frequency = 20f;
        seat.dampingRatio = 1f;
        seat.enabled = false;
    }

    public void Teleport(Vector2 floor)
    {
        StopMoving();
        seatFloor = floor;
        if (Ready) Ragdoll.Teleport(floor + Vector2.up * 1.21f);
        if (seat) seat.target = floor + Vector2.up * 1.2f;
    }

    public void StopMoving() { input = Vector2.zero; inputUntil = 0f; if (Controller) Controller.externalInput = Vector2.zero; }
    public void SetExpression(float headLook, float handGesture) { look = headLook; gesture = handGesture; }
    public void Drive(Vector2 value) { input = value; inputUntil = Time.time + 0.5f; }

    void FixedUpdate()
    {
        if (!Ready || !owner) return;
        bool wantSeat = owner.Sitting || owner.Crouching;
        if (seated != wantSeat)
        {
            seated = wantSeat;
            seatFloor = Body.position - Vector2.up * 1.2f;
            Controller.enabled = !seated;
            seat.enabled = seated;
        }
        if (seated) { if (owner.Crouching) PoseCrouchedWork(); else PoseSeated(); return; }
        if (inputUntil > 0f && Time.time > inputUntil) owner.CancelWalking();
        if (Time.time > inputUntil) input = Vector2.zero;
        Controller.walkSpeed = owner.walkSpeed;
        Controller.forcedFacing = owner.Facing;
        Controller.externalInput = input;
        Controller.headAngle = look;
        Controller.rightHandTarget = gesture > 0.05f
            ? Ragdoll.waist.position + new Vector2(Ragdoll.Facing * 0.45f, 0.1f + gesture * 0.3f) : null;
        if (Mathf.Abs(input.x) > 0.05f)
            foreach (var door in Door.AllDoors)
                if (door && !door.IsOpen && door.DistanceTo(Body.position) < 1.1f
                    && (!door.blocker || (door.blocker.bounds.center.x - Body.position.x) * Mathf.Sign(input.x) > -0.1f))
                    door.TryOpenForNpc();
    }

    void PoseSeated()
    {
        seat.target = seatFloor + Vector2.up * 1.2f;
        seat.maxForce = Ragdoll.GravityMass * Physics2D.gravity.magnitude * 4f;
        Ragdoll.SetPhysicalMode(false);
        Ragdoll.FaceDirection(owner.Facing);
        Ragdoll.UpdateFacing(Time.fixedDeltaTime);
        float f = Ragdoll.Facing;
        Ragdoll.MoveLimb(Ragdoll.waist, seatFloor + Vector2.up * 0.82f, 18f, 0.6f);
        Ragdoll.MoveLimb(Ragdoll.torso, seatFloor + new Vector2(f * 0.06f, 1.37f), 18f, 0.6f);
        Ragdoll.MoveLimb(Ragdoll.head, seatFloor + new Vector2(f * 0.08f, 2f), 16f, 0.6f);
        Ragdoll.SmoothRotate(Ragdoll.waist, 0f, 25f);
        Ragdoll.SmoothRotate(Ragdoll.torso, -f * 4f, 25f);
        Ragdoll.SmoothRotate(Ragdoll.head, look * f, 25f);
        for (int i = 0; i < 2; i++)
        {
            Ragdoll.thigh[i].GetComponent<HingeJoint2D>().limits = new JointAngleLimits2D { min = -110f, max = 110f };
            Ragdoll.SmoothRotate(Ragdoll.thigh[i], f * (i == 0 ? 88f : 92f), 50f);
            Ragdoll.SmoothRotate(Ragdoll.leg[i], 0f, 40f);
            Vector2 hip = Ragdoll.HipJointPos(i);
            Ragdoll.MoveLimb(Ragdoll.foot[i], hip + new Vector2(f * 0.55f, -0.61f), 20f, 0.5f);
            Ragdoll.SmoothRotate(Ragdoll.foot[i], 0f, 20f);
            float reach = owner.SitWork ? 0.55f : 0.36f;
            float y = owner.SitWork ? 1.16f : 0.88f;
            Vector2 hand = seatFloor + new Vector2(f * reach, y + (i == 1 ? gesture * 0.22f : 0f));
            if (owner.SitWork) hand += new Vector2(Mathf.Sin(Time.time * 5f + i) * 0.02f, Mathf.Sin(Time.time * 6f + i) * 0.02f);
            Ragdoll.TwoBoneIK(Ragdoll.arm[i], Ragdoll.forearm[i], Ragdoll.ShoulderPos(i), hand + Vector2.up * 0.08f, 0.5f, 0.45f, false, 18f);
            Ragdoll.MoveLimb(Ragdoll.hand[i], hand, 15f, 0.6f);
            Ragdoll.SmoothRotate(Ragdoll.hand[i], f * 20f, 10f);
        }
    }

    void PoseCrouchedWork()
    {
        seat.target = seatFloor + Vector2.up * 1.2f;
        seat.maxForce = Ragdoll.GravityMass * Physics2D.gravity.magnitude * 4f;
        Ragdoll.SetPhysicalMode(false);
        Ragdoll.FaceDirection(owner.Facing);
        Ragdoll.UpdateFacing(Time.fixedDeltaTime);
        float f = Ragdoll.Facing;
        Ragdoll.MoveLimb(Ragdoll.waist, seatFloor + new Vector2(-f * 0.12f, 0.67f), 22f, 0.6f);
        Ragdoll.MoveLimb(Ragdoll.torso, seatFloor + new Vector2(f * 0.04f, 1.20f), 22f, 0.6f);
        Ragdoll.MoveLimb(Ragdoll.head, seatFloor + new Vector2(f * 0.20f, 1.82f), 20f, 0.6f);
        Ragdoll.SmoothRotate(Ragdoll.waist, -f * 8f, 35f);
        Ragdoll.SmoothRotate(Ragdoll.torso, -f * 16f, 35f);
        Ragdoll.SmoothRotate(Ragdoll.head, -f * 8f, 25f);
        for (int i = 0; i < 2; i++)
        {
            Ragdoll.thigh[i].GetComponent<HingeJoint2D>().limits = new JointAngleLimits2D { min = -150f, max = 150f };
            Ragdoll.leg[i].GetComponent<HingeJoint2D>().limits = new JointAngleLimits2D { min = -165f, max = 165f };
            Ragdoll.foot[i].GetComponent<HingeJoint2D>().limits = new JointAngleLimits2D { min = -100f, max = 100f };
            Vector2 foot = seatFloor + new Vector2(f * (i == 0 ? -0.28f : 0.30f), i == 0 ? 0.12f : 0.06f);
            var ankle = Ragdoll.foot[i].GetComponent<HingeJoint2D>();
            float footAngle = i == 0 ? -f * 18f : 0f;
            Vector2 ankleTarget = foot + (Vector2)(Quaternion.Euler(0f, 0f, footAngle) * ankle.anchor);
            Ragdoll.TwoBoneIK(Ragdoll.thigh[i], Ragdoll.leg[i], Ragdoll.HipJointPos(i), ankleTarget, 0.55f, 0.61f, true, 55f);
            Ragdoll.MoveLimb(Ragdoll.foot[i], foot, 28f, 0.6f);
            Ragdoll.SmoothRotate(Ragdoll.foot[i], footAngle, 25f);
            Vector2 panel = owner.WorkPanel ? (Vector2)owner.WorkPanel.position : seatFloor + new Vector2(f * 0.85f, 1.25f);
            Vector2 hand = panel + new Vector2(i == 0 ? -f * 0.08f : f * 0.03f, i == 0 ? 0.12f : -0.10f);
            hand += new Vector2(Mathf.Sin(Time.time * 4f + i) * 0.015f, Mathf.Sin(Time.time * 5f + i) * 0.02f);
            Ragdoll.TwoBoneIK(Ragdoll.arm[i], Ragdoll.forearm[i], Ragdoll.ShoulderPos(i), hand + Vector2.up * 0.08f, 0.5f, 0.45f, false, 30f);
            Ragdoll.MoveLimb(Ragdoll.hand[i], hand, 25f, 0.6f);
            Ragdoll.SmoothRotate(Ragdoll.hand[i], f * 80f, 20f);
        }
    }

    public IEnumerator WalkX(float x, Func<bool> current)
    {
        float timeout = 25f;
        while (current() && Mathf.Abs(Body.position.x - x) > 0.06f && timeout > 0f)
        {
            float dx = x - Body.position.x;
            owner.Face(dx > 0f ? 1 : -1);
            Drive(new Vector2(Mathf.Clamp(dx / 0.2f, -1f, 1f), 0f));
            timeout -= Time.deltaTime;
            yield return null;
        }
        if (current() && timeout <= 0f) Debug.LogWarning("NPC route blocked: " + owner.actorName);
    }

    public IEnumerator WalkFloor(Vector2 destination, Func<bool> current)
    {
        for (int hop = 0; hop < 4 && current() && Mathf.Abs(Body.position.y - 1.2f - destination.y) > 0.5f; hop++)
        {
            float floor = Body.position.y - 1.2f;
            bool up = destination.y > floor;
            Stairs best = null; float cost = float.PositiveInfinity;
            foreach (var stairs in Stairs.All)
            {
                Vector2 entry = up ? stairs.bottom : stairs.top;
                Vector2 exit = up ? stairs.top : stairs.bottom;
                if (Mathf.Abs(entry.y - floor) > 0.5f || Mathf.Abs(destination.y - exit.y) >= Mathf.Abs(destination.y - floor)) continue;
                float score = Mathf.Abs(Body.position.x - entry.x) + Mathf.Abs(destination.x - exit.x);
                if (score < cost) { best = stairs; cost = score; }
            }
            if (!best) { Debug.LogWarning("NPC has no stairs route: " + owner.actorName); yield break; }
            float entryX = up ? best.bottom.x - best.Ascend * 0.55f : best.top.x + best.Ascend * 0.12f;
            yield return WalkX(entryX, current);
            float timeout = 25f; float started = Time.time;
            int direction = best.Ascend * (up ? 1 : -1);
            float exitX = (up ? best.top.x : best.bottom.x) + direction * 0.45f;
            while (current() && (exitX - Body.position.x) * direction > 0f && timeout > 0f)
            {
                owner.Face(direction);
                Drive(new Vector2(direction, up ? 1f : Time.time - started < 0.12f ? -1f : 0f));
                timeout -= Time.deltaTime;
                yield return null;
            }
            if (timeout <= 0f) { Debug.LogWarning("NPC stair route blocked: " + owner.actorName); yield break; }
        }
        if (current() && Mathf.Abs(Body.position.y - 1.2f - destination.y) < 0.5f) yield return WalkX(destination.x, current);
    }

    void LateUpdate()
    {
        if (Ready) transform.position = Body.position - Vector2.up * 1.2f;
    }
    void OnDisable() { StopMoving(); if (owner) owner.CancelWalking(); if (Rig) Rig.SetActive(false); }
    void OnEnable() { if (Rig) Rig.SetActive(true); }
    void OnDestroy() { if (Rig) Destroy(Rig); }
}
