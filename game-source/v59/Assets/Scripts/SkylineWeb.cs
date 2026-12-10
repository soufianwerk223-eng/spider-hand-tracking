using UnityEngine;

public sealed class SkylineWeb
{
    const int Walls = 1 << 8;
    readonly SkylineSilk silk;
    RaycastHit surface;
    Vector3 end, faceNormal, takeoffDirection, smoothSteering;
    float firedAt, length, minLength, swingTime, preferredSide;
    bool alive, hit, contactDrawn;
    // Street and park are built around Y=0. Rooftop collision is not bypassed.
    internal const float StreetClearance = 3.65f;
    internal bool HasAnchor => alive && hit;
    internal float RopeLength => length;
    internal const float SwingGravity = 5.6f;
    const float ReelLimit = 4.2f;

    internal static float KeepAboveStreet(float feetHeight, float downSpeed, float dt)
    {
        if (dt <= 0f) return downSpeed;
        float room = Mathf.Max(0f,feetHeight-StreetClearance);
        // Brake fast falls earlier and ease back upward near the bottom of the arc.
        float brakingLimit = -Mathf.Sqrt(2f*25f*room);
        float stepLimit = -room/dt;
        float lift = 4.0f*Mathf.SmoothStep(0f,1f,1f-room/3.2f);
        float cushion = Mathf.Lerp(brakingLimit,lift,Mathf.Clamp01(1f-room/3.2f));
        return Mathf.Max(downSpeed,Mathf.Max(stepLimit,cushion));
    }


    public bool Taut { get; private set; }
    public float Tension { get; private set; }
    public Vector3 PullDirection(Vector3 from) => hit ? end-from : Vector3.zero;

    public SkylineWeb(string name, Material material)
    {
        silk = SkylineSilk.Create(name,material);
    }

    public bool Fire(Vector3 start,Vector3 aim,Vector3 body)
    {
        hit = TryShotAnchor(start,aim,body,out var wall);
        surface = wall;
        end = hit ? wall.point : start + aim*28f;
        faceNormal = hit && !SkylineSwingRings.IsAnchor(wall.collider) ? Vector3.ProjectOnPlane(wall.normal,Vector3.up).normalized : Vector3.zero;
        firedAt = Time.time;
        length = 0f;
        swingTime = 0f;
        alive = true;
        Taut = false;
        Tension = 0f;
        contactDrawn = false; silk.Begin(start);
        return hit;
    }

    public static bool FindAnchor(Vector3 start,Vector3 aim,float minHeight,out Vector3 anchor)
    {
        bool hit = TryAnchor(start,aim,minHeight,out var surface);
        anchor = hit ? surface.point : default;
        return hit;
    }

    // Keep the aim preview and the actual shot on the same anchor rules.
    internal static bool TryShotAnchor(Vector3 start,Vector3 aim,Vector3 body,out RaycastHit chosen,bool allowRing=true)
    {
        if (allowRing && SkylineSwingRings.TryAnchor(start,aim,body.y+3f,out chosen)) return true;
        if (TryAnchor(start,aim,body.y + 3f,out chosen)) return true;
        // A small upward correction helps a near miss, not a shot into the street.
        if (aim.sqrMagnitude > .5f && aim.y > -.14f && aim.y < .60f &&
            TryAnchor(start,(aim.normalized+Vector3.up*.14f).normalized,body.y+3f,out chosen))
            return true;
        return SkylineCityRoute.TryAssist(start,aim,body.y+3f,out chosen);
    }

    static bool TryAnchor(Vector3 start,Vector3 aim,float minHeight,out RaycastHit chosen)
    {
        var ray = new Ray(start,aim);
        if (Physics.Raycast(ray,out chosen,95f,Walls,QueryTriggerInteraction.Ignore) &&
            chosen.distance > 2f && chosen.point.y > minHeight) return true;
        return Physics.SphereCast(ray,1.65f,out chosen,95f,Walls,QueryTriggerInteraction.Ignore) &&
            chosen.distance > 3f && chosen.point.y > minHeight;
    }

    internal void AdvanceForTest(float seconds) => firedAt -= seconds;

    public void Release()
    {
        alive = hit = Taut = false;
        Tension = 0f;
        length = 0f;
        silk.Release();
    }

    public void Draw(Vector3 start, bool render = true)
    {
        if (!alive) return;
        float age = Time.time-firedAt;
        if (!hit && age > .24f)
        {
            Release();
            return;
        }
        float travel = Mathf.Clamp(Vector3.Distance(start,end)/155f,.05f,.22f);
        float fraction = Mathf.Clamp01(age/travel);
        bool caught = hit && fraction >= .99f;
        Taut = caught;
        if (!render) return;
        if (caught && !contactDrawn) { contactDrawn = true; silk.Catch(surface); }
        Vector3 tip = Vector3.Lerp(start,end,fraction);
        float slack = length > 0f ? Mathf.Max(0,length-Vector3.Distance(start,end)) : 0f;
        float sag = Taut ? Mathf.Clamp(slack*.22f,.035f,.46f)*(1f-Tension*.82f) : .45f;
        silk.Draw(start,tip,sag,Tension);
    }

    public Vector3 BeginSwing(Vector3 body,Vector3 current,Vector3 gaze,float defaultSide,bool grounded)
    {
        length = Mathf.Max(2.5f,Vector3.Distance(body,end)+.10f);
        minLength = Mathf.Max(2.5f,length*.82f);
        swingTime = 0f;
        takeoffDirection = smoothSteering = Vector3.zero;
        preferredSide = defaultSide;
        Vector3 toward = Flat(end-body);
        Vector3 side = SideFor(faceNormal,toward);
        Vector3 flatGaze = Flat(gaze);
        float aimSide = Vector3.Dot(flatGaze,side);
        float drift = Vector3.Dot(current,side);
        if (Mathf.Abs(aimSide)>.15f) preferredSide = Mathf.Sign(aimSide);
        else if (Mathf.Abs(drift)>1.4f) preferredSide = Mathf.Sign(drift);

        // A kick off the roof clears the parapet. An airborne transfer keeps its momentum.
        if (grounded)
        {
            Vector3 depart = (toward+side*preferredSide*.28f).normalized;
            takeoffDirection = depart;
            current = depart*Mathf.Max(2.7f,Vector3.Dot(current,depart)) +
                      side*Vector3.Dot(current,side)*.20f + Vector3.up*Mathf.Max(current.y,8.7f);
        }
        return current;
    }

    internal Vector3 Swing(Vector3 feet,Vector3 center,Vector3 velocity,Vector3 gaze,float dt,
        SkylineSwingPull pull = null,bool constrain = true,bool reelKey = false)
    {
        swingTime += dt;
        Vector3 radial = center-end;
        float distance = radial.magnitude;
        if (distance < .01f || dt <= 0f) return velocity;

        velocity = Reel(radial/distance,distance,velocity,dt,pull,reelKey);

        Vector3 flatGaze = Flat(gaze);
        Vector3 side = SideFor(faceNormal,Flat(end-center));
        float aimSide = Vector3.Dot(flatGaze,side);
        if (Mathf.Abs(aimSide)>.33f) preferredSide = Mathf.Sign(aimSide);
        Vector3 steering = flatGaze;
        if (faceNormal.sqrMagnitude>.5f && Vector3.Dot(flatGaze,faceNormal)<-.54f)
            steering = (flatGaze*.45f+side*preferredSide*.82f).normalized;

        if (takeoffDirection.sqrMagnitude>.5f && swingTime<.95f)
        {
            // Clear furniture first, then build speed before the roof edge.
            if (swingTime>.115f && swingTime<.66f) velocity += takeoffDirection*(20f*dt);
            steering = Vector3.Slerp(takeoffDirection,steering,Mathf.InverseLerp(.50f,.95f,swingTime));
        }

        smoothSteering = smoothSteering.sqrMagnitude < .01f ? steering :
            Vector3.Slerp(smoothSteering,steering,1f-Mathf.Exp(-8f*dt));
        steering = smoothSteering;
        Vector3 alongArc = Vector3.ProjectOnPlane(steering,radial/distance);
        velocity = Glide(velocity,alongArc,dt);
        if (pull != null && (takeoffDirection.sqrMagnitude < .5f || swingTime > .12f))
        {
            // Feed the pull into the arc, then apply the same rope and wall checks.
            Vector3 propel = alongArc + steering * .42f;
            velocity += propel.normalized * pull.TakeBoost(dt);
        }
        if (swingTime < 1.5f)
            velocity += Vector3.up * (2.7f*(1f-swingTime/1.5f)*dt);

        // Visual load only: how close the rope is to full length and how quickly it is being stretched.
        float extension = Mathf.Clamp01((distance-length+.70f)/.72f);
        float outward = Mathf.Max(0f,Vector3.Dot(velocity,radial/distance));
        float load = extension*Mathf.Lerp(.40f,1f,Mathf.Clamp01(outward/8f));
        Tension = Mathf.MoveTowards(Tension,load,(load>Tension ? 10f : 6f)*dt);
        if (constrain) velocity = Constrain(center,end,length,velocity,dt);
        return SteerClear(feet,velocity,steering,preferredSide,dt);
    }

    // The second wrist adds its line and pull, not a second takeoff or steering impulse.
    internal Vector3 FollowSecondRope(Vector3 center,Vector3 velocity,Vector3 steer,float dt,SkylineSwingPull pull,bool reelKey = false)
    {
        swingTime += dt;
        Vector3 radial = center-end;
        float distance = radial.magnitude;
        if (distance < .01f || dt <= 0f) return velocity;
        velocity = Reel(radial/distance,distance,velocity,dt,pull,reelKey);

        Vector3 alongArc = Vector3.ProjectOnPlane(Flat(steer),radial/distance);
        if (pull != null)
            velocity += alongArc.normalized*(.55f*pull.TakeBoost(dt));
        float extension = Mathf.Clamp01((distance-length+.70f)/.72f);
        float outward = Mathf.Max(0f,Vector3.Dot(velocity,radial/distance));
        float load = extension*Mathf.Lerp(.40f,1f,Mathf.Clamp01(outward/8f));
        Tension = Mathf.MoveTowards(Tension,load,(load>Tension ? 10f : 6f)*dt);
        return velocity;
    }

    internal static Vector3 Glide(Vector3 velocity,Vector3 tangent,float dt)
    {
        // Keep a slow swing moving without dragging a fast arc up to the speed cap.
        float along = Vector3.Dot(velocity,tangent.normalized);
        float assist = Mathf.Clamp01((9f-along)/9f);
        return velocity + tangent*((5.4f+5.0f*assist)*dt);
    }

    Vector3 Reel(Vector3 outward,float distance,Vector3 velocity,float dt,SkylineSwingPull pull,bool key)
    {
        float requested = pull?.TakeReel(dt) ?? 0f;
        if (key) requested = Mathf.Max(requested,4.4f*dt);
        if (requested <= 0f)
        {
            // Recover only the early slack unless the player deliberately reels.
            if (swingTime < 1.65f && distance < length-.46f)
                length = Mathf.MoveTowards(length,Mathf.Min(length,Mathf.Max(minLength,distance+.32f)),3f*dt);
            return velocity;
        }

        // Keep the correction small if a collider prevents following the reel.
        // Slack can disappear quickly, but the body can only be pulled in at the reel rate.
        minLength = Mathf.Min(minLength,ReelLimit);
        float floor = Mathf.Max(ReelLimit,distance-2.8f*dt);
        length = Mathf.MoveTowards(length,floor,requested);
        if (distance > ReelLimit+.15f && distance >= length-.08f)
        {
            float inward = -Vector3.Dot(velocity,outward);
            velocity -= outward*Mathf.Clamp(2.8f-inward,0f,9f*dt);
        }
        return velocity;
    }

    internal Vector3 ConstrainTogether(SkylineWeb other,Vector3 center,Vector3 velocity,float dt) =>
        ConstrainPair(center,velocity,dt,end,length,other.end,other.length);

    internal static Vector3 ConstrainPair(Vector3 center,Vector3 velocity,float dt,
        Vector3 left,float leftLength,Vector3 right,float rightLength)
    {
        if (dt <= 0f) return velocity;
        // Project both from the same proposal so wrist order cannot bias the arc.
        for (int i=0;i<5;i++)
        {
            Vector3 a = Constrain(center,left,leftLength,velocity,dt)-velocity;
            Vector3 b = Constrain(center,right,rightLength,velocity,dt)-velocity;
            bool first = a.sqrMagnitude > .00000001f, second = b.sqrMagnitude > .00000001f;
            if (!first && !second) break;
            velocity += first && second ? (a+b)*.5f : a+b;
        }
        return velocity;
    }

    // Constrain the next position to the tether sphere, preserving the tangential component.
    public static Vector3 Constrain(Vector3 center,Vector3 anchor,float rest,Vector3 velocity,float dt)
    {
        if (dt<=0f) return velocity;
        Vector3 motion = center+velocity*dt-anchor;
        float r = motion.magnitude;
        if (r <= rest || r < .0001f) return velocity;
        Vector3 correction = motion * ((r-rest)/r);
        return velocity - correction/dt;
    }

    public static Vector3 SteerClear(Vector3 feet,Vector3 velocity,Vector3 desired,float sideSign,float dt)
    {
        Vector3 flat = Vector3.ProjectOnPlane(velocity,Vector3.up);
        float speed = flat.magnitude;
        if (speed < 1.1f) return velocity;
        float ahead = Mathf.Clamp(speed*1.22f+1.55f,3.2f,26f);
        if (!Physics.CapsuleCast(feet+Vector3.up*.39f,feet+Vector3.up*1.35f,.34f,
            flat/speed,out var wall,ahead,Walls,QueryTriggerInteraction.Ignore) ||
            Mathf.Abs(wall.normal.y)>.26f || wall.collider.bounds.size.y<2.8f) return velocity;

        Vector3 normal = Flat(wall.normal);
        float incoming = -Vector3.Dot(flat,normal);
        float clearance = wall.distance*Mathf.Clamp01(incoming/speed);
        float room = Mathf.Max(0f,clearance-1.6f);
        float allowed = room/1.12f;
        if (incoming <= allowed) return velocity;

        Vector3 parallel = Vector3.Cross(Vector3.up,normal).normalized;
        float lateral = Vector3.Dot(flat,parallel);
        float intent = Vector3.Dot(desired,parallel);
        float sign = Mathf.Abs(intent)>.17f ? Mathf.Sign(intent) :
                     Mathf.Abs(lateral)>1.1f ? Mathf.Sign(lateral) : sideSign;
        float trimmed = Mathf.Min(incoming-allowed,(clearance<2.7f ? 65f : 24f)*dt);
        velocity += normal*trimmed;
        float roomForSlide = Mathf.Max(0f,12f-Mathf.Abs(lateral));
        if (Mathf.Abs(lateral)<1.1f || Mathf.Sign(lateral)==sign)
            velocity += parallel*sign*Mathf.Min(roomForSlide,trimmed*.91f);
        return velocity;
    }

    static Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v,Vector3.up).normalized;

    static Vector3 SideFor(Vector3 wallNormal,Vector3 toAnchor)
    {
        Vector3 across = Vector3.Cross(Vector3.up,wallNormal.sqrMagnitude>.5f ? wallNormal : -toAnchor);
        return across.sqrMagnitude>.01f ? across.normalized : Vector3.right;
    }
}





