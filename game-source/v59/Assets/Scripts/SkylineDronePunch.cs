using UnityEngine;

// A deliberate reach with the free fist starts the pull
internal sealed class SkylineDronePunch
{
    const float Contact = .68f;
    const float Range = 22f;
    const int City = 1 << 8;

    Vector3 previous;
    int sampleHand = -1;
    float reach, speed, elapsed, missing;

    public int Tether { get; private set; } = -1;
    public bool Active => Tether >= 0;
    public bool Gentle { get; set; }
    float ReachRange => Gentle ? 13.5f : Range;
    float TopSpeed => Gentle ? 5.4f : 10f;
    float Ramp => Gentle ? 9f : 24f;
    float Brake => Gentle ? 10f : 21f;

    public static bool VerifyComfort()
    {
        var punch = new SkylineDronePunch();
        float speed = punch.TopSpeed, range = punch.ReachRange, ramp = punch.Ramp;
        punch.Gentle=true;
        return punch.TopSpeed<speed && punch.ReachRange<range && punch.Ramp<ramp &&
            !punch.ReadReach(0,true,Vector3.forward*.4f,Vector3.forward,Vector3.forward,range,.02f);
    }

    public bool ReadReach(int tether, bool fist, Vector3 hand, Vector3 headForward,
        Vector3 direction, float distance, float dt)
    {
        if (!fist || dt <= 0f || dt > .085f || distance > ReachRange ||
            Vector3.Dot(direction,headForward) < .38f)
        {
            ForgetReach();
            return false;
        }

        // Measure the reach relative to the head so swinging is not mistaken for a punch
        if (sampleHand != tether)
        {
            sampleHand = tether;
            previous = hand;
            reach = 0f;
            return false;
        }

        float forward = Vector3.Dot(hand-previous,direction);
        previous = hand;
        reach = forward > .35f*dt ? reach+forward : Mathf.Max(0f,reach-dt*.42f);
        if (reach < .052f || Vector3.Dot(hand,direction) < .28f) return false;
        Tether = tether;
        speed = elapsed = missing = 0f;
        ForgetReach();
        return true;
    }

    public bool ReadHands(bool reliable, bool fist, bool webHeld, float dt)
    {
        if (!Active) return false;
        if (!reliable)
        {
            missing += dt;
            if (missing > .13f) Cancel();
            return false;
        }
        missing = 0f;
        if (!fist || !webHeld) Cancel();
        return Active;
    }

    public bool Step(CharacterController body, Vector3 fist, Vector3 target, float dt)
    {
        if (!Active || missing > 0f || dt <= 0f) return false;
        Vector3 delta = target-fist;
        float distance = delta.magnitude;
        Vector3 direction = delta.normalized;
        elapsed += dt;
        if (elapsed > (Gentle ? 4.1f : 3.2f) || distance > ReachRange+.5f ||
            Physics.Linecast(fist,target,City,QueryTriggerInteraction.Ignore))
        {
            Cancel();
            return false;
        }
        if (distance <= Contact) return true;

        // Ease in and brake before the fist reaches the shell
        float remaining = distance-Contact;
        float goal = Mathf.Min(TopSpeed,Mathf.Sqrt(2f*Brake*remaining));
        speed = Mathf.MoveTowards(speed,goal,Ramp*dt);
        float travel = Mathf.Min(remaining,speed*dt);
        Vector3 before = body.transform.position;
        body.Move(direction*travel);
        float moved = Vector3.Dot(body.transform.position-before,direction);
        if (moved < travel*.55f)
        {
            Cancel();
            return false;
        }

        Vector3 movedFist = fist+body.transform.position-before;
        if (Vector3.Distance(movedFist,target) > Contact+.014f) return false;
        return !Physics.Linecast(movedFist,target,City,QueryTriggerInteraction.Ignore);
    }

    public void ForgetReach()
    {
        sampleHand = -1;
        reach = 0f;
    }

    public void Cancel()
    {
        Tether = -1;
        ForgetReach();
    }
}
