using UnityEngine;

// Контактный подъём по маршу. Спуск и ровный пол ведёт обычный контроллер.
public sealed class StairSupportGait
{
    public enum StepPhase { Settle, Swing, Contact, Transfer, Blocked }
    public bool Active { get; private set; }
    public StepPhase Phase { get; private set; }
    public int SupportLeg { get; private set; }
    public int CompletedSteps { get; private set; }
    public int ContactWaits { get; private set; }
    public Stairs CurrentStairs => stairs;

    readonly Ragdoll2D rag;
    readonly Rigidbody2D body;
    readonly HumanoidAnimController controller;
    float Tempo => Mathf.Clamp(controller.stairTempo * controller.stairAscentSpeedMultiplier, 1f, 4f);
    readonly Vector2[] plants = new Vector2[2];
    readonly Vector2[] targets = new Vector2[2];
    readonly Vector2[] previousTargets = new Vector2[2];
    readonly Vector2[] velocities = new Vector2[2];
    readonly ContactPoint2D[] contacts = new ContactPoint2D[8];
    readonly TargetJoint2D[] soleJoints = new TargetJoint2D[2];
    Stairs stairs;
    Vector2 lastBody, heldBody, transferStart, transferEnd, swingStart, swingBodyStart, swingBodyEnd, smoothedTargetVelocity;
    float timer, duration, contactTime, supportLostTime, direction, footHeight;
    int swingLeg;

    public StairSupportGait(Ragdoll2D ragdoll, Rigidbody2D capsule)
    {
        rag = ragdoll;
        body = capsule;
        controller = ragdoll.GetComponent<HumanoidAnimController>();
    }

    void EnsureSoles()
    {
        for (int i = 0; i < 2; i++)
        {
            if (soleJoints[i]) continue;
            soleJoints[i] = rag.foot[i] ? rag.foot[i].GetComponent<TargetJoint2D>() : null;
            if (rag.foot[i] && !soleJoints[i]) soleJoints[i] = rag.foot[i].gameObject.AddComponent<TargetJoint2D>();
            if (soleJoints[i])
            {
                soleJoints[i].enabled = false;
                soleJoints[i].autoConfigureTarget = false;
                soleJoints[i].anchor = Vector2.zero;
                soleJoints[i].frequency = 20f;
                soleJoints[i].dampingRatio = 1f;
            }
        }
    }

    public bool Tick(Stairs candidate, bool grounded, float speed, float dt,
                     float capsuleBottom, float soleHeight, float gravity)
    {
        EnsureSoles();
        Vector2 feet = body.position - Vector2.up * capsuleBottom;
        bool eligible = candidate && candidate.IsSolid(rag) && !candidate.StateFor(rag).dropped && grounded
            && feet.x >= candidate.MinX - 0.25f && feet.x <= candidate.MaxX + 0.25f
            && Mathf.Abs(feet.y - candidate.SurfaceYAt(feet.x)) < (Active && rag.FeetSupported ? 1.2f : 0.6f);
        if (eligible && speed * candidate.Ascend < -0.05f) eligible = false;
        if (eligible && Mathf.Abs(speed) > 0.05f)
        {
            float along = (feet.x - candidate.bottom.x) * candidate.Ascend;
            float length = Mathf.Abs(candidate.top.x - candidate.bottom.x);
            if (speed * candidate.Ascend > 0f && along >= length - 0.1f
                || speed * candidate.Ascend < 0f && along <= 0.1f) eligible = false;
        }
        rag.SetStairClearance(eligible);
        if (!eligible)
        {
            Release();
            return false;
        }

        rag.SetPhysicalMode(true);
        footHeight = soleHeight;
        float wanted = Mathf.Abs(speed) > 0.05f ? Mathf.Sign(speed) : direction;
        if (!Active || stairs != candidate || (body.position - lastBody).sqrMagnitude > 1f
            || (Mathf.Abs(speed) > 0.05f && wanted != direction))
            Enter(candidate, wanted == 0f ? rag.dir : wanted);
        Vector2 previousBodyTarget = heldBody;
        lastBody = body.position;
        body.gravityScale = gravity;
        timer += dt;

        switch (Phase)
        {
            case StepPhase.Settle:
                if (!HasContact(0) && !HasContact(1) && Mathf.Abs(speed) > 0.05f)
                {
                    float nextX = body.position.x + direction * 0.10f;
                    float dy = stairs.SurfaceYAt(nextX) - stairs.SurfaceYAt(body.position.x);
                    heldBody = body.position + new Vector2(direction * 0.10f, dy);
                }
                for (int i = 0; i < 2; i++)
                {
                    if (HasContact(i)) continue;
                    float x = Mathf.Clamp(targets[i].x, body.position.x - 0.18f, body.position.x + 0.18f);
                    targets[i] = new Vector2(x, SurfaceFootY(x));
                    plants[i] = targets[i];
                }
                if (!HasContact(SupportLeg) && HasContact(1 - SupportLeg)) SupportLeg = 1 - SupportLeg;
                if (Mathf.Abs(speed) > 0.05f && (HasContact(0) || HasContact(1)))
                    BeginStep(speed);
                break;
            case StepPhase.Swing:
                float u = Mathf.Clamp01(timer / duration);
                heldBody = Vector2.Lerp(swingBodyStart, swingBodyEnd, EaseStep(u));
                targets[swingLeg] = Vector2.Lerp(swingStart, plants[swingLeg], EaseStep(u))
                    + Vector2.up * (Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2f) * 0.20f);
                if (u >= 1f)
                {
                    Phase = StepPhase.Contact;
                    timer = contactTime = 0f;
                    ContactWaits++;
                }
                break;
            case StepPhase.Contact:
                targets[swingLeg] = plants[swingLeg];
                bool landed = HasContact(swingLeg)
                    && Vector2.Distance(rag.foot[swingLeg].position, plants[swingLeg]) < 0.28f
                    && rag.foot[swingLeg].linearVelocity.sqrMagnitude < 2.25f;
                contactTime = landed ? contactTime + dt : 0f;
                if (contactTime >= 0.04f)
                {
                    SupportLeg = swingLeg;
                    transferStart = body.position;
                    float x = plants[swingLeg].x - direction * 0.08f;
                    transferEnd = new Vector2(x, SupportHeight(x));
                    Phase = StepPhase.Transfer;
                    duration = Mathf.Clamp(Vector2.Distance(transferStart, transferEnd)
                        / Mathf.Max(0.8f, Mathf.Abs(speed)), 0.18f, 0.35f) / Tempo;
                    duration = Mathf.Max(duration, 0.12f);
                    timer = 0f;
                }
                else if (timer > 1.0f)
                {
                    Phase = StepPhase.Blocked;
                    heldBody = body.position;
                }
                break;
            case StepPhase.Transfer:
                if (!HasContact(SupportLeg))
                {
                    supportLostTime += dt;
                    timer -= dt;
                    if (supportLostTime > 0.12f)
                    {
                        heldBody = body.position;
                        Phase = StepPhase.Contact;
                        timer = contactTime = 0f;
                    }
                    break;
                }
                supportLostTime = 0f;
                float t = Mathf.Clamp01(timer / duration);
                heldBody = Vector2.Lerp(transferStart, transferEnd, EaseStep(t));
                ReleaseTrailingFoot(1 - SupportLeg);
                if (t >= 1f && Vector2.Distance(body.position, transferEnd) < 0.26f)
                {
                    CompletedSteps++;
                    Phase = StepPhase.Settle;
                    heldBody = body.position;
                    timer = 0f;
                }
                else if (timer > duration + 0.8f)
                {
                    Phase = StepPhase.Blocked;
                    heldBody = body.position;
                }
                break;
            case StepPhase.Blocked:
                if (timer > 0.15f || Mathf.Abs(speed) < 0.05f)
                {
                    Enter(stairs, direction);
                }
                break;
        }

        // Положение и скорость тела не присваиваются: ограниченный PD-привод силой.
        Vector2 pelvisTarget = heldBody + rag.PelvisOffset;
        bool movingTarget = Phase == StepPhase.Transfer || Phase == StepPhase.Swing;
        Vector2 targetVelocity = movingTarget
            ? Vector2.ClampMagnitude((heldBody - previousBodyTarget) / dt, 5f) : Vector2.zero;
        smoothedTargetVelocity = Vector2.Lerp(smoothedTargetVelocity, targetVelocity,
            1f - Mathf.Exp(-dt / 0.02f));
        Vector2 acceleration = (pelvisTarget - rag.waist.position) * 180f
            + (smoothedTargetVelocity - rag.waist.linearVelocity) * 26f;
        float balanceError = Mathf.Clamp(plants[SupportLeg].x - rag.CenterOfMass.x, -0.12f, 0.12f);
        acceleration.x += balanceError * 8f;
        acceleration = Vector2.ClampMagnitude(acceleration, 35f);
        Vector2 balanceForce = rag.TotalMass * acceleration;
        float weight = Physics2D.gravity.magnitude * rag.GravityMass;
        balanceForce.y = Mathf.Clamp(balanceForce.y + weight, -weight, weight * 3f);
        rag.waist.AddForce(balanceForce, ForceMode2D.Force);
        for (int i = 0; i < 2; i++)
        {
            bool pinned = rag.GetComponent<HumanoidAnimController>().physicalFootFriction && HasContact(i) && (i == SupportLeg || Phase == StepPhase.Settle || Phase == StepPhase.Contact);
            if (soleJoints[i])
            {
                soleJoints[i].target = plants[i];
                soleJoints[i].maxForce = rag.GravityMass * Physics2D.gravity.magnitude * 3f;
                soleJoints[i].enabled = pinned;
            }
            velocities[i] = Vector2.ClampMagnitude((targets[i] - previousTargets[i]) / dt, 5f);
            previousTargets[i] = targets[i];
        }
        return true;
    }

    public void Release()
    {
        for (int i = 0; i < 2; i++) if (soleJoints[i]) soleJoints[i].enabled = false;
        Active = false;
        stairs = null;
        smoothedTargetVelocity = Vector2.zero;
    }

    void Enter(Stairs candidate, float wantedDirection)
    {
        stairs = candidate;
        Active = true;
        direction = wantedDirection;
        Phase = StepPhase.Settle;
        heldBody = lastBody = body.position;
        smoothedTargetVelocity = Vector2.zero;
        timer = contactTime = supportLostTime = 0f;
        SupportLeg = HasContact(0) ? 0 : 1;
        for (int i = 0; i < 2; i++)
        {
            plants[i] = targets[i] = previousTargets[i] = rag.foot[i].position;
            velocities[i] = Vector2.zero;
        }
    }

    static float EaseStep(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    void BeginStep(float speed)
    {
        swingLeg = 1 - SupportLeg;
        swingStart = rag.foot[swingLeg].position;
        float length = Mathf.Clamp(Mathf.Abs(speed) * 0.21f, 0.24f, 0.42f);
        float x = Mathf.Clamp(body.position.x + direction * length, stairs.MinX - 0.3f, stairs.MaxX + 0.3f);
        // Точка стопы остаётся в координатах поверхности, пока на ней держится вес.
        plants[swingLeg] = new Vector2(x, SurfaceFootY(x));
        duration = Mathf.Clamp(Vector2.Distance(swingStart, plants[swingLeg])
            / Mathf.Max(1.8f, Mathf.Abs(speed) * 1.5f), 0.20f, 0.34f) / Tempo;
        swingBodyStart = heldBody = body.position;
        float leadX = direction * Mathf.Min(0.07f, length * 0.25f);
        Vector2 lead = new Vector2(leadX, stairs.SurfaceYAt(body.position.x + leadX)
            - stairs.SurfaceYAt(body.position.x));
        Vector2 hip = rag.HipJointPos(SupportLeg);
        Vector2 ankle = plants[SupportLeg] + AnkleOffset(SupportLeg);
        float reach = (rag.thighLength + rag.legLength) * 0.98f;
        for (int i = 0; i < 6 && Vector2.Distance(hip + lead, ankle) > reach; i++) lead *= 0.5f;
        swingBodyEnd = swingBodyStart + lead;
        Phase = StepPhase.Swing;
        timer = 0f;
    }

    void ReleaseTrailingFoot(int i)
    {
        Vector2 hip = rag.HipJointPos(i);
        hip += heldBody + rag.PelvisOffset - rag.waist.position;
        float reach = (rag.thighLength + rag.legLength) * 0.90f;
        Vector2 ankle = plants[i] + AnkleOffset(i);
        if (Vector2.Distance(hip, ankle) <= reach) return;
        targets[i] = hip + Vector2.ClampMagnitude(ankle - hip, reach) - AnkleOffset(i);
        targets[i].y = Mathf.Max(targets[i].y, stairs.SurfaceYAt(targets[i].x) + footHeight + 0.08f);
    }

    float SurfaceFootY(float x)
    {
        float slope = Mathf.Abs((stairs.top.y - stairs.bottom.y)
            / Mathf.Max(0.01f, Mathf.Abs(stairs.top.x - stairs.bottom.x)));
        return stairs.SurfaceYAt(x) + footHeight * Mathf.Sqrt(1f + slope * slope) + 0.005f;
    }

    float SoleAngle => Mathf.Atan((stairs.top.y - stairs.bottom.y) / (stairs.top.x - stairs.bottom.x)) * Mathf.Rad2Deg;

    Vector2 AnkleOffset(int i)
    {
        var joint = rag.foot[i].GetComponent<HingeJoint2D>();
        Vector2 a = joint ? joint.anchor : Vector2.up * footHeight;
        float r = SoleAngle * Mathf.Deg2Rad;
        return new Vector2(a.x * Mathf.Cos(r) - a.y * Mathf.Sin(r), a.x * Mathf.Sin(r) + a.y * Mathf.Cos(r));
    }

    float SupportHeight(float x)
    {
        Vector2 ankle = plants[SupportLeg] + AnkleOffset(SupportLeg);
        Vector2 hipOffset = rag.HipJointOffset(SupportLeg);
        float reach = (rag.thighLength + rag.legLength) * 0.92f;
        float dx = Mathf.Clamp(x + rag.PelvisOffset.x + hipOffset.x - ankle.x, -reach * 0.8f, reach * 0.8f);
        return ankle.y + Mathf.Sqrt(reach * reach - dx * dx) - hipOffset.y - rag.PelvisOffset.y;
    }

    bool HasContact(int i)
    {
        int count = rag.foot[i].GetContacts(contacts);
        for (int c = 0; c < count; c++)
            if (contacts[c].collider && !contacts[c].collider.isTrigger && contacts[c].normal.y > 0.45f)
                return true;
        if (stairs && stairs.IsSolid(rag) && !stairs.StateFor(rag).dropped)
        {
            var box = rag.foot[i].GetComponent<BoxCollider2D>();
            Vector2 p = rag.foot[i].position;
            float slope = p.x > stairs.MinX && p.x < stairs.MaxX
                ? (stairs.top.y - stairs.bottom.y) / (stairs.top.x - stairs.bottom.x) : 0f;
            Vector2 normal = new Vector2(-slope, 1f).normalized;
            float a = rag.foot[i].rotation * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 up = new Vector2(-right.y, right.x);
            float extent = box ? Mathf.Abs(Vector2.Dot(normal, right)) * box.size.x * 0.5f
                + Mathf.Abs(Vector2.Dot(normal, up)) * box.size.y * 0.5f : footHeight;
            float gap = Vector2.Dot(p - new Vector2(p.x, stairs.SurfaceYAt(p.x)), normal) - extent;
            if (gap >= -0.025f && gap <= 0.025f && rag.foot[i].linearVelocity.sqrMagnitude < 4f) return true;
        }
        return false;
    }

    public override string ToString() => $"active={Active} {Phase} timer={timer:F2} lost={supportLostTime:F2} goal={heldBody} end={transferEnd} pelvis={rag.waist.position} error={heldBody+rag.PelvisOffset-rag.waist.position} support={SupportLeg} contacts={HasContact(0)}/{HasContact(1)}";

    public void DriveLeg(int i, float torque, float strength, float responsiveness)
    {
        Vector2 hip = rag.HipJointPos(i);
        Vector2 ankle = targets[i] + AnkleOffset(i);
        var joint = rag.foot[i].GetComponent<HingeJoint2D>();
        if (joint) joint.limits = new JointAngleLimits2D { min = -80f, max = 80f };
        rag.TwoBoneIK(rag.thigh[i], rag.leg[i], hip, ankle,
            rag.thighLength, rag.legLength, true, torque * (i == SupportLeg ? 1.4f : 0.18f));
        Vector2 actualHip = rag.HipJointPos(i);
        Vector2 reachableAnkle = actualHip + Vector2.ClampMagnitude(ankle - actualHip,
            (rag.thighLength + rag.legLength) * 0.99f);
        if (i != SupportLeg || !HasContact(i))
            rag.MoveLimb(rag.foot[i], reachableAnkle - AnkleOffset(i), strength, responsiveness, velocities[i]);
        rag.SmoothRotate(rag.foot[i], SoleAngle, torque * 0.3f);
    }
}

