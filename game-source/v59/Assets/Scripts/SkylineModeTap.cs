using UnityEngine;

// A tap is one quick inward crossing, not a held touch or ordinary reach.
internal sealed class SkylineModeTap
{
    const float Contact = .105f;
    const float Rearm = .17f;
    float previous, sinceTap = 1f;
    bool sawPalm, armed;

    public bool Sample(Vector3 fromShooter, Vector3 palmNormal, bool open, float dt)
    {
        if (!open || dt <= 0f || dt > .085f)
        {
            sawPalm = armed = false;
            return false;
        }
        sinceTap += dt;
        float distance = fromShooter.magnitude;
        float approach = previous-distance;
        if (distance > Rearm) armed = true;
        bool crossed = sawPalm && armed && previous > Contact && distance <= Contact;
        sawPalm = true;
        previous = distance;
        if (!crossed) return false;
        armed = false;
        return sinceTap > .22f && approach >= .5f*dt && approach < .20f &&
            distance > .005f && Vector3.Dot(palmNormal,-fromShooter/distance) > .32f && Take();
    }

    bool Take()
    {
        sinceTap = 0f;
        return true;
    }
}

