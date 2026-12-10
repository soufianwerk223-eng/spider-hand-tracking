using UnityEngine;
using UnityEngine.Rendering;

// The enemy gunship drones and your web tethers on them
public sealed class SkylineWebDrones
{
    const int City = 1 << 8;
    const float TargetRadius = .68f;
    const float GripRange = 34f;
    const float BoundFor = 24f;
    enum State { Patrol, Bound, Gripped, Slung, Offline }

    sealed class Drone
    {
        public Transform Root;
        public MeshRenderer Eye,Hull;
        public LineRenderer Cage;
        public Vector3 Home, Locked, Velocity;
        public float Timer, Phase;
        public int Index, Generation, Plating;
        public DroneKind Kind;
        public State Mode;
    }

    sealed class Grip
    {
        public LineRenderer Silk;
        public Drone Target;
        public Vector3 Start, Basis, Anchor, Aim;
        public float Pull, Lost, Released;
    }

    static readonly Color Idle = new(.27f,1f,.36f), Alert = new(1f,.16f,.08f), Webbed = new(1f,.72f,.25f),
        Dead = new(.05f,.10f,.07f);
    readonly Drone[] drones = new Drone[4];
    SkylineEnemyModel model;
    readonly SkylineDroneImpact effects;
    readonly Material testMaterial;
    readonly Mesh testSphere;
    readonly Grip[] grips = {new(),new()};
    readonly MaterialPropertyBlock tint = new();
    float clock;
    int hits, thrown;

    const float PelletRange = 72f;
    const float PelletSpeed = 73f;
    const float AcquireCone = .9781f; // About 12 degrees
    const float KeepCone = .9659f; // About 15 degrees
    const float TrackingCone = .9511f; // Limit brief in-flight correction to 18 degrees
    const float AimMemory = .30f;

    sealed class WristAim
    {
        public Drone Target;
        public float LastSeen;
    }
    readonly WristAim[] wristAim = {new(),new()};

    public enum DroneKind { Patrol, Scout, Heavy }
    const int FinalWave = 3;
    readonly Vector3[] baseHomes = {new(5.7f,36.4f,17.1f),new(-8.1f,38.2f,20.8f),
        new(22.5f,42.6f,22f), new(-25f,40f,24f)};
    Vector3 defenseOrigin;
    float nextWave;
    public bool DefenseActive { get; private set; }
    public bool DefenseCleared { get; private set; }
    public int DefenseWave { get; private set; }
    public int DefenseRemaining
    {
        get
        {
            if (!DefenseActive) return 0;
            int remaining=0;
            foreach (var drone in drones) if (drone.Mode!=State.Offline) remaining++;
            return remaining;
        }
    }
    public int DroneCollisions { get; private set; }
    public DroneKind KindAt(int index) => drones[index].Kind;
    public int PlatingAt(int index) => drones[index].Plating;

    public void ClearAim(int hand) => wristAim[hand].Target=null;

    // what the gunfire needs to know
    public int Count => drones.Length;
    public Transform Body(int i) => drones[i].Root;
    public bool CanFight(int i) => drones[i].Mode == State.Patrol;
    public Vector3 Emitter(int i,int k) => drones[i].Root.TransformPoint(model.Emitters[k % model.Emitters.Length]);
    public Vector3 Muzzle(int i,int k) => drones[i].Root.TransformPoint(model.Muzzles[k % model.Muzzles.Length]);
    public void SetAlert(int i,bool on)
    {
        if (CanFight(i)) SetTint(drones[i].Eye,on ? Alert : IdleColor(drones[i]));
    }

    static Color IdleColor(Drone d) => d.Kind==DroneKind.Scout ? new Color(.26f,.79f,1f) :
        d.Kind==DroneKind.Heavy ? (d.Plating==2 ? new Color(1f,.53f,.12f) : Webbed) : Idle;
    static float Radius(Drone d) => d.Kind==DroneKind.Scout ? .54f : d.Kind==DroneKind.Heavy ? .92f : TargetRadius;

    static bool CanTarget(Drone drone,bool boundOnly) =>
        drone != null && (drone.Mode == State.Bound || (!boundOnly && drone.Mode == State.Patrol));

    static bool Unobstructed(Vector3 start,Vector3 position)
    {
        Vector3 offset=position-start;
        float range=offset.magnitude;
        // Test the center line. Do not retain an aim through a wall directly in front of the drone.
        return range>.03f && !Physics.Raycast(start,offset/range,Mathf.Max(0f,range-.04f),
            City,QueryTriggerInteraction.Ignore);
    }

    bool InCone(Drone d,Vector3 start,Vector3 direction,bool boundOnly,float cosine)
    {
        if (!CanTarget(d,boundOnly)) return false;
        Vector3 off=d.Root.position-start;
        float range=off.magnitude;
        return range>.55f && range <= (boundOnly ? GripRange : PelletRange) &&
            Vector3.Dot(direction,off/range)>=cosine && Unobstructed(start,d.Root.position);
    }

    public bool UpdateAim(int hand,Vector3 start,Vector3 aim,bool boundOnly,float dt,out Vector3 target)
    {
        target=default;
        if (aim.sqrMagnitude<.001f || dt>.20f) { ClearAim(hand); return false; }
        aim.Normalize();
        Drone found=RefreshLock(hand,start,aim,boundOnly);
        if (found==null) return false;
        target=found.Root.position;
        return true;
    }

    Drone RefreshLock(int hand,Vector3 start,Vector3 aim,bool boundOnly)
    {
        Drone found=ResolveLock(hand,start,aim,boundOnly);
        // Keep a little stickiness, but switching to a better-aligned enemy wins immediately.
        float best=found==null ? -1f : Score(found,start,aim)+.0125f;
        foreach (var d in drones)
        {
            if (d==found || !InCone(d,start,aim,boundOnly,AcquireCone)) continue;
            float score=Score(d,start,aim);
            if (score<=best) continue;
            found=d;
            best=score;
        }
        var state=wristAim[hand];
        state.Target=found;
        if (found!=null) state.LastSeen=clock;
        return found;
    }

    static float Score(Drone drone,Vector3 start,Vector3 direction)
    {
        Vector3 off=drone.Root.position-start;
        return Vector3.Dot(direction,off.normalized)-off.magnitude*.000012f;
    }

    Drone ResolveLock(int hand,Vector3 start,Vector3 direction,bool boundOnly)
    {
        WristAim locked=wristAim[hand];
        if (clock-locked.LastSeen<=AimMemory && InCone(locked.Target,start,direction,boundOnly,KeepCone))
            return locked.Target;
        ClearAim(hand);
        return null;
    }

    Vector3 Lead(Drone d,Vector3 start)
    {
        Vector3 position=d.Root.position;
        if (d.Mode!=State.Patrol) return position;
        float flight=(position-start).magnitude/PelletSpeed;
        Vector3 lead=position+PatrolPosition(d,clock+flight)-PatrolPosition(d,clock);
        flight=(lead-start).magnitude/PelletSpeed;
        return position+PatrolPosition(d,clock+flight)-PatrolPosition(d,clock);
    }

    public int PreparePellet(int hand,Vector3 start,Vector3 aim,out Vector3 corrected)
    {
        corrected=aim;
        if (aim.sqrMagnitude<.001f) return 0;
        Drone d=RefreshLock(hand,start,aim.normalized,false);
        if (d==null) return 0;
        Vector3 lead=Lead(d,start);
        Vector3 heading=(lead-start).normalized;
        if (Vector3.Dot(aim.normalized,heading)<TrackingCone || !Unobstructed(start,lead)) return 0;
        corrected=heading;
        return (d.Generation<<3)|(d.Index+1);
    }

    public bool TryTrackPellet(int ticket,Vector3 start,Vector3 aim,out Vector3 corrected)
    {
        corrected=aim;
        int index=(ticket & 7)-1;
        if (index<0 || index>=drones.Length || aim.sqrMagnitude<.001f) return false;
        Drone d=drones[index];
        if ((ticket>>3)!=d.Generation || !CanTarget(d,false) ||
            !Unobstructed(start,d.Root.position)) return false;
        Vector3 lead=Lead(d,start);
        Vector3 heading=(lead-start).normalized;
        if (Vector3.Dot(aim.normalized,heading)<TrackingCone || !Unobstructed(start,lead)) return false;
        corrected=Vector3.RotateTowards(aim.normalized,heading,Mathf.Deg2Rad*5f,0f);
        return true;
    }

    public static SkylineWebDrones Create(Material web, Mesh sphere) => new(web,sphere);

    SkylineWebDrones(Material web, Mesh sphere)
    {
        var root = new GameObject("Air patrol").transform;
        model = new SkylineEnemyModel();
        effects = new SkylineDroneImpact(web);
        testMaterial=web;
        testSphere=sphere;

        for (int i=0;i<drones.Length;i++)
        {
            var obj = new GameObject("Patrol "+(i+1)).transform;
            obj.SetParent(root,false);
            var d = drones[i] = new Drone { Root=obj, Home=baseHomes[i], Phase=i*1.73f, Index=i };
            d.Hull=AddMesh(obj,"Gunship hull",model.Body,model.Paint,Color.white);
            d.Eye = AddMesh(obj,"Gunship lights",model.Lights,web,Idle);
            d.Cage = AddLine(obj,"Silk bind",web,new Color(1f,.94f,.82f),40,false,.024f);
            for (int j=0;j<40;j++)
            {
                float a=j/39f*6f*Mathf.PI;
                d.Cage.SetPosition(j,new Vector3(Mathf.Cos(a)*.98f,
                    Mathf.Lerp(-.42f,.30f,j/39f)+Mathf.Sin(a)*.12f,Mathf.Sin(a)*.72f));
            }
        }
        foreach (var hand in grips)
            hand.Silk = AddLine(root,"Drone slingshot silk",web,new Color(1f,.96f,.86f),9,true,.022f);
        Clear();
    }

    MeshRenderer AddMesh(Transform parent,string label,Mesh mesh,Material mat,Color color)
    {
        var obj = new GameObject(label);
        obj.transform.SetParent(parent,false);
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=mat;
        SetTint(renderer,color);
        return renderer;
    }

    LineRenderer AddLine(Transform parent,string label,Material mat,Color color,int points,bool world,float width)
    {
        var obj=new GameObject(label);
        obj.transform.SetParent(parent,false);
        var line=obj.AddComponent<LineRenderer>();
        line.sharedMaterial=mat;
        line.positionCount=points;
        line.useWorldSpace=world;
        line.widthMultiplier=width;
        line.enabled=false;
        SetTint(line,color);
        return line;
    }

    void SetTint(Renderer renderer,Color color)
    {
        tint.SetColor("_Color",color);
        renderer.SetPropertyBlock(tint);
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
    }

    public void Clear()
    {
        clock=0f;
        hits=thrown=DroneCollisions=0;
        effects.Clear();
        DefenseActive=DefenseCleared=false;
        DefenseWave=0;
        nextWave=0f;
        ResetPatrols();
    }

    public bool StartDefense(Vector3 feet)
    {
        if (DefenseActive) return false;
        StopDefense();
        defenseOrigin=feet;
        DefenseActive=true;
        DefenseCleared=false;
        DefenseWave=0;
        StartWave();
        return true;
    }

    public void StopDefense()
    {
        if (!DefenseActive && !DefenseCleared && DefenseWave==0) return;
        DefenseActive=DefenseCleared=false;
        DefenseWave=0;
        nextWave=0f;
        ResetPatrols();
    }

    void ResetPatrols()
    {
        for (int i=0;i<grips.Length;i++)
        {
            grips[i].Target=null;
            grips[i].Silk.enabled=false;
            ClearAim(i);
        }
        for (int i=0;i<drones.Length;i++)
        {
            drones[i].Home=baseHomes[i];
            drones[i].Kind=i==1 ? DroneKind.Scout : i>=2 ? DroneKind.Heavy : DroneKind.Patrol;
            Reset(drones[i]);
        }
    }

    void StartWave()
    {
        DefenseWave++;
        nextWave=0f;
        for (int i=0;i<grips.Length;i++)
        {
            grips[i].Target=null;
            grips[i].Silk.enabled=false;
            ClearAim(i);
        }
        for (int i=0;i<drones.Length;i++)
        {
            Drone d=drones[i];
            if (i>DefenseWave)
            {
                Disable(d);
                continue;
            }

            d.Kind=DefenseWave==1 ? (i==0 ? DroneKind.Patrol : DroneKind.Scout) :
                DefenseWave==2 ? (i==0 ? DroneKind.Patrol : i==1 ? DroneKind.Scout : DroneKind.Heavy) :
                i<2 ? DroneKind.Scout : DroneKind.Heavy;
            // Keep the waves visible over the launch parapet and inside the nearby street.
            float offset=(i==0 ? 5.2f : i==1 ? -5.7f : i==2 ? 10.1f : -10.3f);
            d.Home=defenseOrigin+new Vector3(offset,4.9f+(i%2)*2.5f,16.9f+i*.95f);
            Reset(d);
        }
    }

    void AdvanceDefense(float dt)
    {
        if (!DefenseActive || DefenseRemaining!=0) return;
        if (DefenseWave>=FinalWave)
        {
            DefenseActive=false;
            DefenseCleared=true;
            ResetPatrols();
            return;
        }
        nextWave+=dt;
        if (nextWave>1.55f) StartWave();
    }

    void Reset(Drone drone)
    {
        drone.Mode=State.Patrol;
        drone.Generation++;
        drone.Root.gameObject.SetActive(true);
        drone.Cage.enabled=false;
        drone.Plating=drone.Kind==DroneKind.Heavy ? 2 : 1;
        drone.Root.localScale=drone.Kind==DroneKind.Scout ? new Vector3(.82f,.72f,.81f) :
            drone.Kind==DroneKind.Heavy ? new Vector3(1.34f,1.22f,1.25f) : Vector3.one;
        SetTint(drone.Hull,drone.Kind==DroneKind.Scout ? new Color(.72f,.88f,1f) :
            drone.Kind==DroneKind.Heavy ? new Color(1f,.87f,.68f) : Color.white);
        SetTint(drone.Eye,IdleColor(drone));
        Patrol(drone);
    }

    static Vector3 PatrolPosition(Drone drone,float when)
    {
        float pace=drone.Kind==DroneKind.Scout ? 1.68f : drone.Kind==DroneKind.Heavy ? .49f : .73f;
        float lane=drone.Kind==DroneKind.Scout ? 2.45f : drone.Kind==DroneKind.Heavy ? .90f : 1.32f;
        float t=when*pace+drone.Phase;
        return drone.Home+new Vector3(Mathf.Sin(t)*lane,
            Mathf.Sin(t*1.28f)*.48f,Mathf.Cos(t)*.91f);
    }

    void Patrol(Drone drone)
    {
        float t=clock*(drone.Kind==DroneKind.Scout ? 1.68f : drone.Kind==DroneKind.Heavy ? .49f : .73f)+drone.Phase;
        drone.Root.position=PatrolPosition(drone,clock);
        drone.Root.rotation=Quaternion.Euler(Mathf.Sin(t*1.2f)*9f,
            175f+Mathf.Sin(t*.61f)*33f,Mathf.Cos(t)*12f);
    }

    public void Step(float dt)
    {
        if (dt<=0f) return;
        clock+=dt;
        effects.Step(dt);
        foreach (var d in drones)
        {
            d.Timer-=dt;
            switch (d.Mode)
            {
                case State.Patrol:
                    Patrol(d);
                    break;
                case State.Bound:
                    if (d.Timer<=0f) Reset(d);
                    else
                    {
                        d.Root.position=d.Locked+Vector3.up*(Mathf.Sin(clock*2.7f+d.Phase)*.14f);
                        d.Root.Rotate(0f,20f*dt,12f*dt);
                    }
                    break;
                case State.Slung:
                    MoveSlung(d,dt);
                    break;
                case State.Offline:
                    if (!DefenseActive && d.Timer<=0f) Reset(d);
                    break;
            }
        }
        AdvanceDefense(dt);
    }

    void Disable(Drone d,bool burst=false)
    {
        foreach (var grip in grips)
        {
            if (grip.Target!=d) continue;
            grip.Target=null;
            grip.Silk.enabled=false;
        }
        if (burst) effects.Show(d.Root.position,d.Velocity,Radius(d),true);
        for (int i=0;i<wristAim.Length;i++)
            if (wristAim[i].Target==d) ClearAim(i);
        d.Mode=State.Offline;
        d.Timer=3.2f;
        d.Cage.enabled=false;
        d.Root.gameObject.SetActive(false);
    }

    // Sweep the airborne game object so quick throws cannot pass through another enemy.
    Drone SweepDrone(Drone source,Vector3 start,Vector3 unit,float distance,out float contact)
    {
        contact=distance;
        Drone target=null;
        foreach (var d in drones)
        {
            if (d==source || d.Mode==State.Offline || d.Mode==State.Slung) continue;
            Vector3 off=d.Root.position-start;
            float depth=Vector3.Dot(off,unit);
            if (depth < 0f) continue;
            float r=Radius(d)+Radius(source)*.60f;
            float discriminant=r*r-(off-unit*depth).sqrMagnitude;
            if (discriminant<0f) continue;
            float entrance=Mathf.Max(0f,depth-Mathf.Sqrt(discriminant));
            if (entrance>=contact) continue;
            contact=entrance;
            target=d;
        }
        return target;
    }

    void MoveSlung(Drone d,float dt)
    {
        float speed=d.Velocity.magnitude;
        if (speed<.1f || d.Timer<=0f) { Disable(d,true); return; }
        Vector3 direction=d.Velocity/speed;
        float range=speed*dt;
        bool wall=Physics.SphereCast(d.Root.position,.24f,direction,out var wallHit,range,City,
            QueryTriggerInteraction.Ignore);
        Drone target=SweepDrone(d,d.Root.position,direction,wall ? wallHit.distance : range,out float hit);
        if (target!=null)
        {
            DroneCollisions++;
            d.Root.position+=direction*hit;
            Disable(d,true);
            if (target.Kind==DroneKind.Heavy && target.Plating>1)
            {
                target.Plating--;
                effects.Show(target.Root.position,direction,Radius(target),false);
                SetTint(target.Eye,Webbed);
            }
            else Disable(target,true);
            return;
        }
        if (wall)
        {
            d.Root.position+=direction*wallHit.distance;
            Disable(d,true);
            return;
        }
        d.Root.position+=d.Velocity*dt;
        d.Velocity+=Vector3.down*(4.4f*dt);
        d.Root.Rotate(260f*dt,120f*dt,235f*dt);
    }

    public void SetSlingAim(int hand,Vector3 direction)
    {
        var g=grips[hand];
        if (g.Target!=null && direction.sqrMagnitude>.20f) g.Aim=direction.normalized;
    }

    Drone Find(Vector3 start,Vector3 aim,float distance,bool boundOnly)
    {
        Drone chosen=null;
        float best=distance;
        foreach (var d in drones)
        {
            if (d.Mode!=State.Bound && (boundOnly || d.Mode!=State.Patrol)) continue;
            Vector3 offset=d.Root.position-start;
            float depth=Vector3.Dot(offset,aim);
            float radius=Radius(d);
            if (depth<=0f || depth>best+radius) continue;
            float x=radius*radius-(offset-aim*depth).sqrMagnitude;
            if (x<0f) continue;
            float entrance=Mathf.Max(0f,depth-Mathf.Sqrt(x));
            if (entrance>best) continue;
            chosen=d;
            best=entrance;
        }
        return chosen;
    }

    float UntilWall(Vector3 start,Vector3 unit,float range)
        => Physics.Raycast(start,unit,out var hit,range,City,QueryTriggerInteraction.Ignore) ? hit.distance : range;

    public bool Preview(Vector3 start,Vector3 aim,bool boundOnly,out Vector3 target)
    {
        target=default;
        if (aim.sqrMagnitude<.001f) return false;
        aim.Normalize();
        Drone d=Find(start,aim,UntilWall(start,aim,boundOnly ? GripRange : 72f),boundOnly);
        if (d==null) return false;
        target=d.Root.position;
        return true;
    }

    public bool TryPellet(Vector3 start,Vector3 unitAim,float maxSegment)
    {
        if (unitAim.sqrMagnitude<.001f) return false;
        Drone d=Find(start,unitAim.normalized,maxSegment,false);
        if (d==null || !Unobstructed(start,d.Root.position)) return false;
        hits++;
        if (d.Mode==State.Bound)
        {
            d.Velocity=unitAim.normalized;
            Disable(d,true);
            return true;
        }
        effects.Show(d.Root.position-unitAim.normalized*Radius(d)*.7f,unitAim,Radius(d),false);
        if (d.Mode==State.Patrol && d.Plating>1)
        {
            d.Plating--;
            SetTint(d.Eye,Webbed);
            return true;
        }
        d.Mode=State.Bound;
        d.Timer=BoundFor;
        d.Locked=d.Root.position;
        d.Cage.enabled=true;
        SetTint(d.Eye,Webbed);
        return true;
    }

    // ---- what the Storm shooters do to drones
    public const float ZapRange = 30f;
    const float ChainRange = 11f;

    public bool Contact(Vector3 start,Vector3 unit,float distance,out Vector3 position)
    {
        Drone d=Find(start,unit,distance,false);
        position=d!=null ? d.Root.position : default;
        return d!=null;
    }

    // One layer of webbing: heavies lose a plate first, everything else is wrapped.
    void Wrap(Drone d)
    {
        hits++;
        SetTint(d.Eye,Webbed);
        if (d.Mode==State.Patrol && d.Plating>1) { d.Plating--; return; }
        d.Mode=State.Bound;
        d.Timer=BoundFor;
        d.Locked=d.Root.position;
        d.Cage.enabled=true;
    }

    public int WebBurst(Vector3 centre,float radius)
    {
        int caught=0;
        foreach (var d in drones)
        {
            if (d.Mode!=State.Patrol && d.Mode!=State.Bound) continue;
            Vector3 off=d.Root.position-centre;
            if (off.magnitude>radius+Radius(d)) continue;
            if (off.sqrMagnitude>1f && !Unobstructed(centre,d.Root.position)) continue;
            Wrap(d);
            caught++;
        }
        return caught;
    }

    // Drops the drone on the line, then jumps to up to two more nearby. Armour soaks one jolt.
    public int Zap(int hand,Vector3 start,Vector3 aim,System.Collections.Generic.List<Vector3> path)
    {
        Drone d=ResolveLock(hand,start,aim,false) ?? Find(start,aim,UntilWall(start,aim,ZapRange),false);
        if (d==null || Vector3.Distance(start,d.Root.position)>ZapRange+1f) return 0;
        var struck=new System.Collections.Generic.List<Drone>();
        while (d!=null && struck.Count<3)
        {
            struck.Add(d);
            path.Add(d.Root.position);
            Drone next=null;
            float best=ChainRange;
            foreach (var other in drones)
            {
                if (struck.Contains(other) || (other.Mode!=State.Patrol && other.Mode!=State.Bound)) continue;
                float range=Vector3.Distance(d.Root.position,other.Root.position);
                if (range>=best || !Unobstructed(d.Root.position,other.Root.position)) continue;
                best=range;
                next=other;
            }
            d=next;
        }
        foreach (var hit in struck)
        {
            ClearAim(hand);
            if (hit.Mode==State.Patrol && hit.Plating>1)
            {
                hit.Plating--;
                SetTint(hit.Eye,Webbed);
                continue;
            }
            hit.Mode=State.Slung;
            hit.Velocity=Vector3.down*1.6f;
            hit.Timer=1.1f;
            hit.Cage.enabled=false;
            SetTint(hit.Eye,Dead);
        }
        return struck.Count;
    }

    public bool IsGripped(int hand) => grips[hand].Target!=null;

    public bool TryGrip(int hand,Vector3 emitter,Vector3 aim,Vector3 localWrist)
    {
        var grip=grips[hand];
        if (grip.Target!=null || aim.sqrMagnitude<.001f) return false;
        aim.Normalize();
        Drone d=RefreshLock(hand,emitter,aim,true) ?? Find(emitter,aim,UntilWall(emitter,aim,GripRange),true);
        if (d==null) return false;
        grip.Target=d;
        grip.Start=localWrist;
        grip.Anchor=d.Root.position;
        grip.Basis=(d.Root.position-emitter).normalized;
        grip.Aim=Vector3.zero;
        grip.Pull=grip.Lost=grip.Released=0f;
        d.Mode=State.Gripped;
        DrawGrip(grip,emitter);
        return true;
    }

    public bool UpdateGrip(int hand,Vector3 emitter,Vector3 localWrist,bool reliable,bool held,float dt)
    {
        Grip g=grips[hand];
        Drone drone=g.Target;
        if (drone==null || dt<=0f) return false;
        if (!reliable)
        {
            g.Lost+=dt;
            if (g.Lost>.24f) CancelGrip(hand);
            return false;
        }
        g.Lost=0f;
        if (!held)
        {
            g.Released+=dt;
            if (g.Released<.085f) return false;
            if (g.Pull<.11f) { CancelGrip(hand); return false; }
            Vector3 launch=(drone.Root.position-emitter).normalized;
            if (g.Aim.sqrMagnitude>.5f && Vector3.Dot(g.Aim,launch)>.50f)
                launch=g.Aim;
            drone.Velocity=launch*Mathf.Lerp(13f,29f,Mathf.InverseLerp(.11f,.48f,g.Pull))+Vector3.up*2.1f;
            drone.Mode=State.Slung;
            drone.Timer=2.2f;
            g.Target=null;
            g.Silk.enabled=false;
            thrown++;
            return true;
        }

        g.Released=0f;
        float motion=Vector3.Dot(g.Start-localWrist,g.Basis);
        g.Pull=Mathf.MoveTowards(g.Pull,Mathf.Clamp(motion,0f,.65f),2.7f*dt);
        Vector3 offset=-g.Basis*(g.Pull*1.72f);
        if (offset.sqrMagnitude < .000001f || !Physics.SphereCast(g.Anchor,.26f,offset.normalized,out _,offset.magnitude,City,QueryTriggerInteraction.Ignore))
            drone.Root.position=g.Anchor+offset;
        DrawGrip(g,emitter);
        return false;
    }

    static void DrawGrip(Grip g,Vector3 emitter)
    {
        if (!g.Silk.enabled) g.Silk.enabled=true;
        g.Silk.widthMultiplier=Mathf.Lerp(.022f,.036f,g.Pull/.55f);
        for (int i=0;i<g.Silk.positionCount;i++)
        {
            float t=i/(g.Silk.positionCount-1f);
            g.Silk.SetPosition(i,Vector3.Lerp(emitter,g.Target.Root.position,t)+
                Vector3.down*(Mathf.Sin(t*Mathf.PI)*Mathf.Lerp(.32f,.04f,g.Pull/.48f)));
        }
    }

    public bool PunchTarget(int hand,out Vector3 position)
    {
        var target = grips[hand].Target;
        position = target != null ? target.Root.position : default;
        return target != null && target.Mode == State.Gripped;
    }

    public void RedrawGrip(int hand,Vector3 emitter)
    {
        if (IsGripped(hand)) DrawGrip(grips[hand],emitter);
    }

    public bool Punch(int hand)
    {
        var grip = grips[hand];
        var target = grip.Target;
        if (target == null || target.Mode != State.Gripped) return false;
        effects.Show(target.Root.position,grip.Basis,Radius(target),false);
        target.Mode = State.Slung;
        target.Velocity = grip.Basis*5.2f+Vector3.up*1.35f;
        target.Timer = .85f;
        target.Cage.enabled = false;
        SetTint(target.Eye,Dead);
        grip.Target = null;
        grip.Silk.enabled = false;
        return true;
    }

    public void CancelGrip(int hand)
    {
        var g=grips[hand];
        if (g.Target!=null)
        {
            g.Target.Mode=State.Bound;
            g.Target.Locked=g.Target.Root.position;
            g.Target.Timer=BoundFor;
            g.Target=null;
        }
        g.Silk.enabled=false;
    }

    public bool VerifyDefense(out string detail)
    {
        Clear();
        try
        {
            Drone scout=drones[1], heavy=drones[2];
            if (scout.Kind!=DroneKind.Scout || heavy.Kind!=DroneKind.Heavy ||
                heavy.Root.localScale.x<=scout.Root.localScale.x ||
                heavy.Plating!=2 || (PatrolPosition(scout,1f)-PatrolPosition(scout,0f)).magnitude < 1.5f)
            { detail="scout and heavy did not have distinct size, movement or armor"; return false; }

            heavy.Root.position=new Vector3(4f,38f,18f);
            Vector3 camera=new(4f,38f,14f);
            if (!TryPellet(camera,Vector3.forward,5f) || heavy.Mode!=State.Patrol || heavy.Plating!=1 ||
                !TryPellet(camera,Vector3.forward,5f) || heavy.Mode!=State.Bound)
            { detail="heavy did not absorb its first web pellet"; return false; }
            Vector3 wrist=new(.2f,-.2f,.56f);
            if (!TryGrip(0,camera,Vector3.forward,wrist))
            { detail="second pellet did not leave heavy available for yank"; return false; }
            scout.Root.position=new Vector3(7.5f,38.6f,22f);
            for (int i=0;i<18;i++) UpdateGrip(0,camera,wrist-Vector3.forward*.43f,true,true,.02f);
            SetSlingAim(0,(scout.Root.position-heavy.Root.position).normalized);
            for (int i=0;i<7;i++) UpdateGrip(0,camera,wrist-Vector3.forward*.43f,true,false,.02f);
            // Capture the real launch, then freeze the victim's presentation to test its swept impact.
            scout.Mode=State.Bound;
            scout.Locked=scout.Root.position;
            scout.Timer=2f;
            for (int i=0;i<30 && DroneCollisions==0;i++) Step(.02f);
            if (DroneCollisions!=1 || scout.Mode!=State.Offline || heavy.Mode!=State.Offline)
            { detail="wrist-aimed yank did not collide with the second enemy"; return false; }

            if (!StartDefense(new Vector3(0,32.06f,0)) || DefenseWave!=1 || DefenseRemaining!=2 ||
                StartDefense(Vector3.zero))
            { detail="rooftop challenge did not begin as two enemies or allowed restart mid-wave"; return false; }
            for (int wave=1;wave<=FinalWave;wave++)
            {
                if (DefenseWave!=wave || DefenseRemaining!=wave+1)
                { detail="wrong wave size for wave "+wave; return false; }
                foreach (var d in drones) Disable(d);
                for (int t=0;t<90;t++) Step(.02f);
            }
            if (!DefenseCleared || DefenseActive || DefenseWave!=FinalWave || DefenseRemaining!=0)
            { detail="defense did not finish and restore normal patrol"; return false; }
            detail="scout speed, heavy two-hit armor, aimed drone collision, 2/3/4-wave defense";
            return true;
        }
        finally { Clear(); }
    }

    bool VerifyRapidHits(out string detail)
    {
        Clear();
        Vector3 muzzle=new(.17f,33.75f,.39f);
        var first=drones[0];
        var second=drones[1];
        // Real shots are separate pool entries. All four can launch without waiting for impact.
        var shot=SkylineWebPellets.Create(testMaterial,testSphere);
        shot.DroneHit=TryPellet;
        shot.TrackDrone=TryTrackPellet;
        try
        {
            for (int i=0;i<4;i++)
            {
                var target=i<2 ? first : second;
                Vector3 direct=(target.Root.position-muzzle).normalized;
                Vector3 offset=Quaternion.AngleAxis(i<2 ? 9f : -9f,Vector3.up)*direct;
                int ticket=PreparePellet(0,muzzle,offset,out Vector3 corrected);
                if (ticket==0 || Vector3.Dot(corrected,direct)<.995f || !shot.Fire(muzzle,corrected,ticket))
                { detail="could not fire consecutive forgiving shots without a preview lock"; return false; }
            }
            if (shot.FlyingCount!=4)
            { detail="shots were merged instead of landing independently"; return false; }
            for (int i=0;i<39;i++)
            {
                Step(.02f);
                shot.Step(.02f);
            }
            if (shot.ImpactCount!=4 || effects.Hits!=2 || effects.Defeats!=2 ||
                first.Mode!=State.Offline || second.Mode!=State.Offline)
            { detail=$"rapid sequence: {shot.ImpactCount} contacts, {effects.Hits} binds, {effects.Defeats} defeats"; return false; }

            Clear();
            var heavy=drones[2];
            heavy.Root.position=new Vector3(4f,38f,18f);
            Vector3 near=new(4f,38f,14f);
            if (!TryPellet(near,Vector3.forward,5f) || heavy.Mode!=State.Patrol || heavy.Plating!=1 ||
                !TryPellet(near,Vector3.forward,5f) || heavy.Mode!=State.Bound ||
                !TryPellet(near,Vector3.forward,5f) || heavy.Mode!=State.Offline || effects.Defeats!=1)
            { detail="heavy did not require a separate armor, wrap and defeat shot"; return false; }
            detail="four real rapid pellets, two fast targets, and separate heavy armor/wrap/defeat";
            return true;
        }
        finally { shot.Clear(); Clear(); }
    }

    bool VerifyAimLock(out string detail)
    {
        Vector3 muzzle=new(.17f,33.75f,.39f);
        Drone d=drones[0];
        Vector3 initial=(d.Root.position-muzzle).normalized;
        if (!UpdateAim(0,muzzle,initial,false,.02f,out var selected) || selected!=d.Root.position)
        { detail="roof aim did not lock onto the facing drone"; return false; }

        Vector3 side=Vector3.Cross(initial,Vector3.up).normalized;
        d.Root.position+=side*.94f;
        Vector3 offset=d.Root.position-muzzle;
        if (Find(muzzle,initial,offset.magnitude+.3f,false)!=null)
        { detail="side-step test was still within the original pellet ray"; return false; }
        int ticket=PreparePellet(0,muzzle,initial,out var lead);
        if (ticket==0 || Vector3.Dot(lead,offset.normalized)<=Vector3.Dot(initial,offset.normalized) ||
            !TryTrackPellet(ticket,muzzle+lead*3f,lead,out _))
        { detail="clear-line side-step did not retain and correct the shot"; return false; }

        Vector3 hardMiss=Quaternion.AngleAxis(-34f,Vector3.right)*initial;
        if (PreparePellet(0,muzzle,hardMiss,out var raw)!=0 || raw!=hardMiss ||
            UpdateAim(0,muzzle,hardMiss,false,.02f,out _))
        { detail="a deliberate look-away steered or retained a lock"; return false; }

        Vector3 fresh=(d.Root.position-muzzle).normalized;
        if (!UpdateAim(0,muzzle,fresh,false,.02f,out _))
        { detail="could not relock a visible drone"; return false; }
        var cover=new GameObject("Drone cover smoke");
        cover.layer=8;
        cover.transform.position=muzzle+fresh*6f;
        var obstacle=cover.AddComponent<BoxCollider>();
        obstacle.size=Vector3.one*2f;
        try
        {
            Physics.SyncTransforms();
            bool behindCover=UpdateAim(0,muzzle,fresh,false,.02f,out _) ||
                PreparePellet(0,muzzle,fresh,out _)!=0 || TryTrackPellet(ticket,muzzle,fresh,out _);
            detail=behindCover ? "cover permitted targeting or correction" :
                "side-step, deliberate hard miss, and covered projectile";
            return !behindCover;
        }
        finally
        {
            obstacle.enabled=false;
            Object.Destroy(cover);
            Physics.SyncTransforms();
        }
    }

    public bool Verify(out string detail)
    {
        Clear();
        try
        {
            if (!VerifyAimLock(out detail) || !VerifyRapidHits(out detail)) return false;
            Clear();
            Vector3 muzzle=new(.17f,33.75f,.39f), wrist=new(.2f,-.21f,.54f);
            Drone d=drones[0];
            Vector3 aim=(d.Root.position-muzzle).normalized;
            float distance=Vector3.Distance(muzzle,d.Root.position);
            if (!Preview(muzzle,aim,false,out _) || TryGrip(0,muzzle,aim,wrist))
            { detail="roof patrol not visible or unbound grip accepted"; return false; }
            if (TryPellet(muzzle,aim,distance-2f) || !TryPellet(muzzle,aim,distance+.1f) ||
                hits!=1 || !d.Cage.enabled || !Preview(muzzle,aim,true,out _))
            { detail="pellet ray or silk bind failed"; return false; }
            if (!TryGrip(0,muzzle,aim,wrist) || TryGrip(1,muzzle,aim,wrist))
            { detail="bound target not exclusively gripped"; return false; }
            for (int i=0;i<6;i++) UpdateGrip(0,muzzle,wrist,true,false,.02f);
            if (IsGripped(0) || thrown!=0)
            { detail="open hand without pull did not cancel"; return false; }
            if (!TryGrip(1,muzzle,aim,wrist))
            { detail="other hand could not re-grip"; return false; }
            for (int i=0;i<18;i++) UpdateGrip(1,muzzle,wrist-aim*.43f,true,true,.02f);
            Vector3 held=d.Root.position;
            bool launched=false;
            for (int i=0;i<6;i++) launched|=UpdateGrip(1,muzzle,wrist-aim*.43f,true,false,.02f);
            Step(.03f);
            if (!launched || thrown!=1 || IsGripped(1) ||
                Vector3.Dot(d.Root.position-held,aim)<.25f)
            { detail="charged release did not throw the drone away"; return false; }
            detail="roof patrol, side-step aim, cover, four rapid pellets across two enemies, armor, bind and charged sling";
            return true;
        }
        finally { Clear(); }
    }
}
