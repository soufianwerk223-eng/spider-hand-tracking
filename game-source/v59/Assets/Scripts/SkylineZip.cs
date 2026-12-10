using UnityEngine;
using UnityEngine.Rendering;

// A separate, slower rooftop pull. The regular swing remains unchanged.
public sealed class SkylineZip
{
    const int CityGeometry = 1 << 8;
    const float Radius = .285f;
    const float MaxDistance = 70f;

    public struct Route
    {
        public Vector3 Lift, Approach, Landing;
        public bool UseLift, UseApproach;
    }

    public sealed class PinchTrigger
    {
        bool armed;
        float hold;
        public bool Update(bool reliable,bool pinch,bool allowed,float dt)
        {
            if (!reliable || !allowed) { hold=0; armed=false; return false; }
            if (!pinch) { hold=0; armed=true; return false; }
            if (!armed) return false;
            hold += dt;
            return hold >= .15f;
        }
        public void Consume() { hold=0; armed=false; }
    }

    readonly LineRenderer strand, target;
    Route route;
    int leg;
    float speed;
    public bool Active { get; private set; }

    public SkylineZip(Material material)
    {
        strand = MakeLine("Zip strand",material,2,.014f,false);
        target = MakeLine("Zip landing marker",material,17,.037f,false);
    }

    static LineRenderer MakeLine(string name,Material material,int points,float width,bool loop)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.positionCount = points;
        line.widthMultiplier = width;
        line.loop = loop;
        line.numCapVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.enabled = false;
        return line;
    }

    public void ShowTarget(bool visible,Route found)
    {
        target.enabled = visible;
        if (!visible) return;
        Vector3 p = found.Landing + Vector3.down*.68f;
        for (int i=0;i<target.positionCount;i++)
        {
            float a = i * 2f*Mathf.PI/(target.positionCount-1);
            target.SetPosition(i,p + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.56f);
        }
    }

    public void Begin(Route selected)
    {
        route = selected;
        leg = selected.UseLift ? 0 : selected.UseApproach ? 1 : 2;
        speed = 0;
        Active = true;
        strand.enabled = true;
    }

    public void End()
    {
        Active = false;
        strand.enabled = false;
    }

    public void Step(CharacterController body,Vector3 shooter,float dt)
    {
        if (!Active || dt <= 0f) return;
        Vector3 feet = body.transform.position;
        Vector3 next = leg==0 ? route.Lift : leg==1 ? route.Approach : route.Landing;
        float distance = Vector3.Distance(feet,next);
        float cap = leg==2 ? Mathf.Clamp(distance*3.2f,2.4f,17f) : 17f;
        speed = Mathf.MoveTowards(speed,cap,(cap<speed ? 48f : 24f)*dt);
        Vector3 wanted = Vector3.MoveTowards(feet,next,speed*dt)-feet;
        CollisionFlags collision = body.Move(wanted);
        if ((collision & (CollisionFlags.Sides | CollisionFlags.Above)) != 0 &&
            Vector3.Distance(body.transform.position,feet+wanted) > .05f)
        {
            End();
            return;
        }
        strand.SetPosition(0,shooter+(body.transform.position-feet));
        strand.SetPosition(1,route.Landing+Vector3.down*.67f);
        if (Vector3.Distance(body.transform.position,next) > .09f) return;
        if (leg==2) End();
        else leg = leg==0 && route.UseApproach ? 1 : 2;
    }

    public static bool TryPlan(Vector3 eye,Vector3 look,Vector3 feet,out Route found)
    {
        found = default;
        if (look.y < -.30f || !Physics.Raycast(eye,look,out var hit,MaxDistance,CityGeometry,
                QueryTriggerInteraction.Ignore) || hit.distance < 3.8f) return false;

        if (hit.normal.y > .70f)
        {
            if (hit.point.y < feet.y-.75f) return false;
            return TryRoute(feet,hit.point,Vector3.zero,false,out found);
        }

        // If you aim at a wall, pick the roof behind that wall instead of pulling into it.
        Vector3 normal = Vector3.ProjectOnPlane(hit.normal,Vector3.up).normalized;
        if (normal.sqrMagnitude < .9f) return false;
        float roofHeight = hit.collider.bounds.max.y;
        if (roofHeight < feet.y-.75f || roofHeight > feet.y+36f || roofHeight-hit.point.y > 29f) return false;
        Vector3 side = Vector3.Cross(Vector3.up,normal);
        for (int i=0;i<5;i++)
        {
            float shift = i==0 ? 0f : ((i%2==0 ? -1f : 1f) * ((i+1)/2) * .85f);
            Vector3 point = hit.point + side*shift;
            Vector3 probe = point - normal*1.04f;
            probe.y = roofHeight+.65f;
            if (!Physics.Raycast(probe,Vector3.down,out var roof,1.45f,CityGeometry,QueryTriggerInteraction.Ignore) ||
                roof.normal.y < .8f || roof.point.y < roofHeight-.45f) continue;
            Vector3 approach = point + normal*1.20f;
            approach.y = roof.point.y+.78f;
            if (TryRoute(feet,roof.point,approach,true,out found)) return true;
        }
        return false;
    }

    static bool TryRoute(Vector3 feet,Vector3 roof,Vector3 approach,bool hasApproach,out Route found)
    {
        found = default;
        Vector3 landing = roof+Vector3.up*.78f;
        if (Vector3.Distance(feet,landing)>MaxDistance || !Free(landing)) return false;
        if (hasApproach && (!Free(approach) || !Clear(approach,landing))) return false;
        Vector3 first = hasApproach ? approach : landing;
        Vector3 lift = feet+Vector3.up*1.95f;
        bool needsLift = !Clear(feet,first);
        if (needsLift && (!Clear(feet,lift) || !Clear(lift,first))) return false;
        found = new Route { Lift=lift, Approach=approach, Landing=landing, UseLift=needsLift,
                            UseApproach=hasApproach };
        return true;
    }

    static bool Free(Vector3 feet)
    {
        return !Physics.CheckCapsule(feet+Vector3.up*.39f,feet+Vector3.up*1.35f,Radius,
            CityGeometry,QueryTriggerInteraction.Ignore);
    }

    static bool Clear(Vector3 from,Vector3 to)
    {
        Vector3 path = to-from;
        return path.sqrMagnitude < .00001f || !Physics.CapsuleCast(from+Vector3.up*.39f,
            from+Vector3.up*1.35f,Radius,path.normalized,path.magnitude,CityGeometry,
            QueryTriggerInteraction.Ignore);
    }
}

