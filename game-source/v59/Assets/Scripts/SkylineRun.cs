using UnityEngine;

// Running needs two closed fists moving back and forth in opposite directions.
internal sealed class SkylineRun
{
    const float MaxSpeed = 5.6f;
    const float TrackingGrace = .18f;
    const float GroundGrace = .09f;
    Vector3 leftBefore, rightBefore;
    float leftFlow, rightFlow, lastStepAge, cadence, stroke, speed;
    float lostTime, airTime, phaseTime;
    int phase;
    bool sampled;
    internal float Speed => speed;

    internal void Reset()
    {
        ClearSample();
        cadence = speed = lostTime = airTime = lastStepAge = 0f;
    }

    void ClearSample()
    {
        sampled = false;
        phase = 0;
        leftFlow = rightFlow = stroke = phaseTime = 0f;
    }

    internal float Step(bool allowed, Vector3 left, Vector3 right, Vector3 forward, float dt,
        bool tracked = true, bool grounded = true)
    {
        if (!allowed || dt <= 0f || dt > .085f)
        {
            Reset();
            return 0f;
        }
        airTime = grounded ? 0f : airTime + dt;
        if (!grounded && (speed <= 0f || airTime > GroundGrace))
        {
            Reset();
            return 0f;
        }

        lastStepAge += dt;
        bool inRange = left.y < .13f && right.y < .13f && left.y > -1.60f && right.y > -1.60f;
        if (!tracked || !inRange)
        {
            // Retain a run through a brief occlusion but never measure across it.
            lostTime += dt;
            ClearSample();
            if (lostTime > TrackingGrace) { Reset(); return 0f; }
            return UpdateSpeed(dt,false);
        }

        lostTime = 0f;
        Vector3 l = (left-leftBefore)/dt, r = (right-rightBefore)/dt;
        leftBefore = left;
        rightBefore = right;
        if (!sampled || l.sqrMagnitude > 64f || r.sqrMagnitude > 64f)
        {
            ClearSample();
            sampled = true;
            return UpdateSpeed(dt,false);
        }

        // Head-relative input keeps room-scale walking and locomotion out of the samples.
        Vector3 axis = forward*.83f + Vector3.up*.56f;
        float smooth = 1f-Mathf.Exp(-22f*dt);
        leftFlow = Mathf.Lerp(leftFlow,Vector3.Dot(l,axis),smooth);
        rightFlow = Mathf.Lerp(rightFlow,Vector3.Dot(r,axis),smooth);
        float relative = leftFlow-rightFlow;
        int next = leftFlow > .065f && rightFlow < -.065f && relative > .22f ? 1 :
                   leftFlow < -.065f && rightFlow > .065f && relative < -.22f ? -1 : 0;
        phaseTime += dt;
        if (phaseTime > .78f) ClearSample();
        if (next != 0)
        {
            if (phase == 0) { StartStroke(next); }
            else if (next != phase)
            {
                if (stroke >= .045f && phaseTime >= .075f)
                {
                    cadence = 1f/phaseTime;
                    lastStepAge = 0f;
                }
                StartStroke(next);
            }
            stroke += Mathf.Abs(relative)*dt;
        }
        return UpdateSpeed(dt,true);
    }

    void StartStroke(int direction)
    {
        phase = direction;
        stroke = phaseTime = 0f;
    }

    float UpdateSpeed(float dt,bool canAccelerate)
    {
        float target = cadence > 0f && lastStepAge < .57f
            ? Mathf.Lerp(2.15f,MaxSpeed,Mathf.InverseLerp(1.7f,4.35f,cadence)) : 0f;
        if (!canAccelerate) target = Mathf.Min(target,speed);
        return speed = Mathf.MoveTowards(speed,target,(target > speed ? 8.5f : 17f)*dt);
    }
}

