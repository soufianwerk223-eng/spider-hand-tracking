using UnityEngine;

// Two caught swing strands can store a launch in the air as well as on a roof.
internal sealed class SkylineSwingPair
{
    const float ReadyHold = .58f;
    const float FullHold = 1.18f;
    const float OpenGrace = .18f;
    float hold, gap;

    public bool Ready => hold >= ReadyHold;

    public void Step(bool caughtWithBoth,bool bothReliable,bool bothClosed,float dt)
    {
        if (!caughtWithBoth || !bothReliable || dt <= 0f || dt > .085f)
        {
            Reset();
            return;
        }
        if (bothClosed)
        {
            gap = 0f;
            hold = Mathf.Min(FullHold,hold+dt);
            return;
        }
        gap += dt;
        if (gap > OpenGrace) Reset();
    }

    public bool Take(out float strength)
    {
        strength = Mathf.InverseLerp(ReadyHold,FullHold,hold);
        bool ready = Ready;
        Reset();
        return ready;
    }

    public void Reset() => hold = gap = 0f;

    public static Vector3 Direction(Vector3 a,Vector3 b,Vector3 gaze)
    {
        Vector3 flatA = Vector3.ProjectOnPlane(a,Vector3.up).normalized;
        Vector3 flatB = Vector3.ProjectOnPlane(b,Vector3.up).normalized;
        Vector3 flatGaze = Vector3.ProjectOnPlane(gaze,Vector3.up).normalized;
        Vector3 sum = flatA+flatB;
        if (sum.sqrMagnitude < .32f) sum = flatGaze;
        if (sum.sqrMagnitude < .01f) sum = flatA.sqrMagnitude > .5f ? flatA : Vector3.forward;
        if (Vector3.Dot(sum,flatGaze) > 0f) sum += flatGaze*.28f;
        return sum.normalized;
    }

    public static Vector3 Velocity(Vector3 current,Vector3 direction,float strength)
    {
        float forward = Mathf.Lerp(12f,19f,strength);
        float upward = Mathf.Lerp(8.7f,11.4f,strength);
        Vector3 carry = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(current,Vector3.up),10f)*.16f;
        return Vector3.ClampMagnitude(direction*forward+Vector3.up*upward+carry,25f);
    }
}
