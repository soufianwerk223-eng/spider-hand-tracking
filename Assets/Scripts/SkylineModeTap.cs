using UnityEngine;

// A tap is one quick inward crossing, not a held touch or ordinary reach.
internal sealed class SkylineModeTap
{
    const float Contact = .105f;
    const float Rearm = .17f;
    const float TapCooldown = .22f;
    const float MinApproachSpeed = .5f;
    const float MaxApproachStep = .20f;
    const float MinDirectionDistance = .005f;
    const float MinPalmAlignment = .32f;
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
        float approach = previous - distance;
        if (distance > Rearm) armed = true;
        bool crossed = sawPalm && armed && previous > Contact && distance <= Contact;
        sawPalm = true;
        previous = distance;
        if (!crossed) return false;
        armed = false;
        if (!(sinceTap > TapCooldown && distance > MinDirectionDistance)) return false;
        if (!(approach >= MinApproachSpeed * dt && approach < MaxApproachStep)) return false;

        // De handpalm moet naar de pols wijzen
        Vector3 towardShooter = -fromShooter / distance;
        bool palmFacesShooter = Vector3.Dot(palmNormal, towardShooter) > MinPalmAlignment;
        if (!palmFacesShooter) return false;

        sinceTap = 0f;
        return true;
    }
}

#if UNITY_EDITOR
public static class SkylineModeTapChecks
{
    public static void Run()
    {
        foreach (int hz in new[] {45,72,90,120})
        {
            float dt = 1f/hz;

            void Check(bool success, string label)
            {
                if (!success) throw new System.Exception($"Wrist tap at {hz} Hz: {label}");
            }

            var tap = new SkylineModeTap();
            int toggles = 0;
            void Move(float start, float end, float seconds, bool faceShooter = true)
            {
                int frames = Mathf.CeilToInt(seconds/dt);
                Vector3 normal = faceShooter ? Vector3.back : Vector3.forward;
                for (int i=1;i<=frames;i++)
                    if (tap.Sample(Vector3.forward*Mathf.Lerp(start,end,(float)i/frames),normal,true,dt))
                        toggles++;
            }

            Move(.20f,.20f,.10f);
            Move(.20f,.08f,.15f);
            Move(.08f,.08f,.35f);
            Check(toggles==1,"quick tap fires once even when held");
            Move(.08f,.20f,.29f);
            Move(.20f,.08f,.15f);
            Check(toggles==2,"retreat rearms the next tap");

            tap = new SkylineModeTap();
            toggles = 0;
            Move(.20f,.20f,.10f);
            Move(.20f,.08f,.40f);
            Move(.08f,.20f,.12f);
            Check(toggles==0,"slow inward and quick outward movements never fire");
            Move(.20f,.08f,.15f,false);
            Check(toggles==0,"palm facing away never fires");
            Move(.08f,.20f,.29f);
            tap.Sample(Vector3.forward*.14f,Vector3.back,false,dt);
            Move(.09f,.08f,.25f);
            Check(toggles==0,"reacquiring inside the contact zone never fires");
        }
        Debug.Log("SKYLINE_MODE_TAP_OK quick tap, hold, rearm, slow reach, palm direction and tracking loss at four sample rates");
    }
}
#endif