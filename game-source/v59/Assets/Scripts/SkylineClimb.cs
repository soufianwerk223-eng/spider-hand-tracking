using UnityEngine;


public sealed class SkylineClimb
{
    const int City = 1 << 8;
    const float LossGrace = .19f;
    const float PalmReach = .135f;
    const float ReleaseReach = .255f;
    const float Radius = .285f;

    sealed class Hold
    {
        public bool Active;
        public float Gap;
        public Vector3 LastPalm, Pull;
        public RaycastHit Wall;
        public Transform Marker;
    }

    readonly Hold[] holds = { new(), new() };
    bool desktop;
    RaycastHit desktopWall;
    Vector3 desktopPull, lift, land, back;
    int mantleLeg;
    public bool Active => mantleLeg != 0 || desktop || holds[0].Active || holds[1].Active;

    public SkylineClimb(Mesh mesh, Material material)
    {
        for (int i=0;i<holds.Length;i++)
        {
            var dot = SkylineGame.CreateMarker(i == 0 ? "Wall grip L" : "Wall grip R", mesh, material);
            dot.transform.localScale = Vector3.one*.030f;
            dot.SetActive(false);
            holds[i].Marker = dot.transform;
        }
    }

    public static bool FindWall(Vector3 eye,Vector3 hand,float reach,out RaycastHit hit)
    {
        hit = default;
        Vector3 path = hand-eye;
        if (path.sqrMagnitude < .018f || path.sqrMagnitude > 1.55f*1.55f) return false;
        float range = path.magnitude + reach;
        return Physics.Raycast(eye,path.normalized,out hit,range,City,QueryTriggerInteraction.Ignore) &&
               Mathf.Abs(hit.normal.y) < .24f && hit.collider.bounds.size.y > 2.8f &&
               Vector3.Distance(hit.point,hand) <= reach;
    }

    internal static bool FindPalmWall(Vector3 eye,Vector3 palm,Vector3 palmNormal,out RaycastHit hit)
    {
        hit = default;
        if ((palm-eye).sqrMagnitude > 1.48f*1.48f || palmNormal.sqrMagnitude < .5f) return false;
        Vector3 normal = palmNormal.normalized;
        // Start behind the palm so contact still works if tracked fingers cross the surface.
        if (Physics.Raycast(palm-normal*.16f,normal,out hit,.16f+PalmReach,City,QueryTriggerInteraction.Ignore) &&
            Mathf.Abs(hit.normal.y) < .24f && hit.collider.bounds.size.y > 2.8f &&
            Vector3.Dot(normal,-hit.normal) > .57f) return true;
        return FindWall(eye,palm,PalmReach,out hit) && Vector3.Dot(normal,-hit.normal) > .57f;
    }

    public bool UpdatePalm(int index,Vector3 eye,Vector3 palm,Vector3 localPalm,Vector3 normal,
        bool reliable,bool open,bool allowed,float dt)
    {
        Hold h = holds[index];
        h.Pull = Vector3.zero;
        if (!allowed)
        {
            Drop(h);
            return false;
        }
        if (!reliable)
        {
            h.Gap += dt;
            if (h.Gap > LossGrace) Drop(h);
            return false;
        }
        if (!open)
        {
            Drop(h);
            return false;
        }
        if (h.Active)
        {
            float away = Vector3.Dot(palm-h.Wall.point,h.Wall.normal);
            if (Mathf.Abs(away) > ReleaseReach || Vector3.Dot(normal,-h.Wall.normal) < .35f)
            {
                Drop(h);
                return false;
            }
            // Read only real hand movement, not the movement of the player rig.
            if (h.Gap <= 0f)
            {
                Vector3 change = h.LastPalm-localPalm;
                if (change.sqrMagnitude > .000003f)
                {
                    h.Pull = Vector3.ProjectOnPlane(Vector3.ClampMagnitude(change,.14f),h.Wall.normal);
                    h.LastPalm = localPalm;
                }
            }
            else h.LastPalm = localPalm;
            h.Gap = 0;
            return false;
        }
        h.Gap = 0;
        if (mantleLeg!=0 || !FindPalmWall(eye,palm,normal,out h.Wall)) return false;
        h.Active = true;
        h.LastPalm = localPalm;
        h.Marker.position = h.Wall.point+h.Wall.normal*.017f;
        h.Marker.gameObject.SetActive(true);
        return true;
    }
    static void Drop(Hold h)
    {
        h.Active = false;
        h.Gap = 0;
        h.Pull = Vector3.zero;
        h.Marker.gameObject.SetActive(false);
    }

    public bool TryGetPalmAnchor(int index, out Vector3 point, out Vector3 normal)
    {
        Hold hand = holds[index];
        point = hand.Wall.point;
        normal = hand.Wall.normal;
        return hand.Active;
    }

    public void Reset()
    {
        desktop = false;
        mantleLeg = 0;
        foreach (var h in holds)
        {
            Drop(h);
        }
    }

    public bool UpdateDesktop(bool press,bool held,Vector3 eye,Vector3 forward,float side,float up)
    {
        desktopPull = Vector3.zero;
        if (!held) { desktop=false; return false; }
        bool fresh = false;
        if (!desktop && press && mantleLeg==0)
        {
            Vector3 level = Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
            desktop = FindWall(eye,eye+level*.70f,.56f,out desktopWall);
            fresh = desktop;
        }
        if (desktop)
        {
            Vector3 right = Vector3.Cross(desktopWall.normal,Vector3.up).normalized;
            desktopPull = Vector3.ClampMagnitude(right*side+Vector3.up*up,1f)*2.5f;
        }
        return fresh;
    }

    public void Step(CharacterController body,float dt)
    {
        if (dt <= 0f || !Active) return;
        if (mantleLeg != 0)
        {
            Vector3 before = body.transform.position;
            Vector3 target = mantleLeg==1 ? back : mantleLeg==2 ? lift : land;
            Vector3 step = Vector3.MoveTowards(before,target,2.65f*dt)-before;
            CollisionFlags flags = body.Move(step);
            if ((flags & (CollisionFlags.Sides | CollisionFlags.Above)) != 0 &&
                Vector3.Distance(body.transform.position,before+step) > .035f) Reset();
            else if (Vector3.Distance(body.transform.position,target) < .05f)
            {
                if (mantleLeg<3) mantleLeg++;
                else Reset();
            }
            return;
        }

        Vector3 pull = desktop ? desktopPull*dt : Vector3.zero;
        RaycastHit wall = desktopWall;
        int n = 0;
        foreach (var h in holds)
        {
            if (!h.Active) continue;
            pull += h.Pull;
            if (n==0 || h.Wall.point.y>wall.point.y) wall=h.Wall;
            n++;
        }
        if (n>1) pull /= n;
        pull = Vector3.ClampMagnitude(pull,3.8f*dt);
        if (pull.y > .003f && TryLip(body.transform.position,wall,out back,out lift,out land))
        {
            mantleLeg = Vector3.Distance(body.transform.position,back) > .05f ? 1 : 2;
            return;
        }
        body.Move(pull);
        if (desktop && !Physics.Raycast(body.transform.position + Vector3.up*.35f,-desktopWall.normal,
            1.4f,City,QueryTriggerInteraction.Ignore)) desktop = false;
    }

    public static bool TryLip(Vector3 feet,RaycastHit wall,out Vector3 outside,out Vector3 up,out Vector3 over)
    {
        outside = up = over = Vector3.zero;
        if (wall.collider == null) return false;
        float top = wall.collider.bounds.max.y;
        if (top-feet.y > 1.12f || feet.y-top > .36f) return false;
        float distance = Vector3.Dot(feet-wall.point,wall.normal);
        if (distance < .18f || distance > 1.40f) return false;
        Vector3 probe = feet-wall.normal*(distance+.93f);
        probe.y = top+1.12f;
        if (!Physics.Raycast(probe,Vector3.down,out var roof,1.55f,City,QueryTriggerInteraction.Ignore) ||
            roof.normal.y < .8f || roof.point.y-feet.y > 1.26f || roof.point.y < top-.30f) return false;
        over = roof.point+Vector3.up*.39f;
        outside = feet;
        up = new Vector3(feet.x,over.y,feet.z);
        if (Clear(feet,up) && Clear(up,over)) return true;

        // Some rooftops have a cornice. Move clear of it before lifting over the edge.
        outside = feet + wall.normal*Mathf.Max(.20f,.75f-distance);
        up = new Vector3(outside.x,over.y,outside.z);
        return Clear(feet,outside) && Clear(outside,up) && Clear(up,over);
    }

    static bool Clear(Vector3 from,Vector3 to)
    {
        Vector3 move = to-from;
        return move.sqrMagnitude < .001f ||
            !Physics.CapsuleCast(from+Vector3.up*.39f,from+Vector3.up*1.35f,Radius,move.normalized,
                move.magnitude,City,QueryTriggerInteraction.Ignore);
    }
}


