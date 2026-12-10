using UnityEngine;

// A fist keeps one attached web. A deliberate open hand spends the pull once.
internal sealed class SkylineSwingGrip
{
    const float OpenTime = .06f;
    const float LostTime = .24f;
    const float DeadZone = .055f;
    const float FullPull = .25f;
    const float MaxStep = .15f;
    const float MaxBoost = 7f;

    Vector3 forward, start, previous;
    float opening, lost, charge, tug;
    bool sampled, caughtOnce, tugUsed, catchKick;
    public bool Active { get; private set; }
    public bool Supporting { get; private set; }

    public enum Result { Hold, Release, Cancel }

    public void Begin(Vector3 towardAnchor)
    {
        Reset();
        forward = Vector3.ProjectOnPlane(towardAnchor,Vector3.up).normalized;
        Active = true;
    }

    public Result Step(Vector3 wrist,bool reliable,bool closed,bool open,bool caught,float dt,out Vector3 boost)
    {
        boost = Vector3.zero;
        Supporting = reliable && closed && caught && dt > 0f && dt <= .085f;
        if (!reliable || dt <= 0f || dt > .085f)
        {
            // Do not turn a tracking gap or reacquisition into a pull.
            opening = charge = tug = 0f;
            sampled = catchKick = false;
            lost += Mathf.Clamp(dt,0f,.05f);
            return lost >= LostTime ? Result.Cancel : Result.Hold;
        }
        lost = 0f;

        if (open && !closed)
        {
            opening += dt;
            if (opening < OpenTime) return Result.Hold;
            if (caught && sampled && charge > 0f)
                boost = (forward + Vector3.up*.12f) * (MaxBoost*charge);
            return Result.Release;
        }
        opening = 0f;
        if (!caught || forward.sqrMagnitude < .5f) return Result.Hold;

        if (closed)
        {
            if (!caughtOnce)
            {
                catchKick = true;
                caughtOnce = true;
            }
            if (!sampled || (wrist-previous).sqrMagnitude > MaxStep*MaxStep)
            {
                sampled = true;
                start = wrist;
                charge = 0f;
            }
            previous = wrist;
            float pull = Vector3.Dot(start-wrist,forward);
            charge = Mathf.InverseLerp(DeadZone,FullPull,pull);
            // The first deliberate stroke adds momentum right away, not at release.
            if (!tugUsed && pull > .105f)
            {
                tugUsed = true;
                tug = 3.8f;
            }
        }
        return Result.Hold;
    }

    public Vector2 TakeAssist()
    {
        Vector2 assist = Supporting ? new Vector2((catchKick ? 2f : 0f)+tug,(catchKick ? 1.65f : 0f)+tug*.16f) :
            Vector2.zero;
        catchKick = false;
        tug = 0f;
        return assist;
    }

    public void Reset()
    {
        Active = Supporting = sampled = caughtOnce = tugUsed = catchKick = false;
        opening = lost = charge = tug = 0f;
        forward = Vector3.zero;
    }
}
