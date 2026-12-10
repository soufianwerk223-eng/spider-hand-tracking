using UnityEngine;

// A backward wrist stroke adds energy to the current web, not to zip or wall climb.
internal sealed class SkylineSwingPull
{
    const float DeadZone = .065f;
    const float MinSpeed = .30f;
    const float MaxBoost = 4.8f;
    Vector3 forward, previous;
    float stroke, pending, spent, reel;
    bool sampled;
    public float LastBoost { get; private set; }

    public void Begin(Vector3 towardAnchor)
    {
        forward = Vector3.ProjectOnPlane(towardAnchor, Vector3.up).normalized;
        stroke = pending = spent = reel = LastBoost = 0f;
        sampled = false;
    }

    public void Sample(Vector3 wristFromHead, bool tracked, float dt)
    {
        if (forward.sqrMagnitude < .5f) return;
        if (!tracked || dt <= 0f || dt > .085f)
        {
            sampled = false;
            stroke = pending = reel = 0f;
            return;
        }

        Vector3 movement = wristFromHead - previous;
        previous = wristFromHead;
        if (!sampled || movement.sqrMagnitude > .16f * .16f)
        {
            sampled = true;
            stroke = pending = reel = 0f;
            return;
        }

        float backward = -Vector3.Dot(movement, forward);
        if (backward > MinSpeed * dt)
        {
            float before = Mathf.Max(0f, stroke - DeadZone);
            stroke += backward;
            float useful = Mathf.Max(0f, stroke - DeadZone) - before;
            reel = Mathf.Min(6f,reel + useful*22f);
            float gained = useful * 23f;
            pending = Mathf.Min(MaxBoost - spent, pending + gained);
        }
        else
            stroke = Mathf.Max(0f, stroke - .65f * dt);
    }

    public float TakeReel(float dt)
    {
        float metres = Mathf.Min(reel,4.4f*dt);
        reel -= metres;
        return metres;
    }

    public float TakeBoost(float dt)
    {
        float boost = Mathf.Min(pending, 25f * dt);
        pending -= boost;
        spent += boost;
        return LastBoost = boost;
    }
}

