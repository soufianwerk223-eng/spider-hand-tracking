using UnityEngine;

public sealed class SkylineGesture
{
    const float EngageTime = .052f;
    const float ReleaseTime = .19f;
    const float RecoveryTime = .24f;
    const float NeutralTime = .11f;
    const float OpenHandReleaseTime = .08f;
    const float WobbleDecayRate = 1.65f;
    float poseTime, openTime, gapTime;
    bool armed;

    public bool Held { get; private set; }

    public enum Change { None, Fire, Release }

    public Change Update(float dt, bool reliable, bool pose, bool relaxedPose, bool open)
    {
        if (!reliable)
        {
            gapTime += dt;
            poseTime = 0f;
            openTime = 0f;
            if (gapTime >= RecoveryTime)
            {
                armed = false;
                if (Held)
                {
                    Held = false;
                    return Change.Release;
                }
            }
            return Change.None;
        }

        gapTime = 0;
        if (Held)
        {
            if (relaxedPose) openTime = 0;
            else openTime += dt;
            float releaseDelay = open ? OpenHandReleaseTime : ReleaseTime;
            if (openTime < releaseDelay) return Change.None;
            Held = false;
            armed = open;
            poseTime = openTime = 0;
            return Change.Release;
        }

        if (open)
        {
            openTime += dt;
            if (openTime >= NeutralTime) armed = true;
        }
        else openTime = 0;

        // Een korte trilling telt de opgebouwde tijd af
        if (!armed)
        {
            poseTime = 0f;
        }
        else if (pose)
        {
            poseTime += dt;
        }
        else
        {
            poseTime = Mathf.Max(0f, poseTime - dt * WobbleDecayRate);
        }
        if (poseTime < EngageTime) return Change.None;
        Held = true;
        armed = false;
        poseTime = openTime = 0;
        return Change.Fire;
    }

    public void Reset()
    {
        Held = armed = false;
        poseTime = openTime = gapTime = 0;
    }

    // Follow quick deliberate turns without amplifying small tracking motion
    public static Vector3 SmoothAim(Vector3 previous, Vector3 incoming, float dt)
    {
        if (previous.sqrMagnitude < .0001f) return incoming;
        float angle = Vector3.Angle(previous, incoming);
        float rate = Mathf.Lerp(16f, 52f, Mathf.InverseLerp(2f, 25f, angle));
        return Vector3.Slerp(previous, incoming, 1f - Mathf.Exp(-rate * dt)).normalized;
    }
}

