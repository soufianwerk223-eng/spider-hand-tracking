using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// What the Storm shooters do besides swinging.
//   Web bomb:   a ball of webbing that bursts and wraps every drone near it.
//   Shock web:  a live line that drops a drone and jumps to two more.
//   Web shield: a web disc ahead of your wrist that catches gunfire. Let go after a catch and it
//               goes back at them as a web bomb.
internal sealed class SkylineStormWeb
{
    const int City = 1 << 8;
    public const float BombSpeed = 30f;
    public const float BombRange = 45f;
    public const float BurstRadius = 5.5f;
    public const float ShieldRadius = .48f;    // what it stops
    const float ShieldLook = .36f;             // what you see: smaller, so it does not wall off your view
    public const float ShieldReach = .27f;
    const float BombRest = .7f, ShockRest = 1.4f;

    static readonly Color Violet = new(.82f,.55f,1f), Spark = new(1f,.93f,.35f), Silk = new(.88f,.95f,1f);

    sealed class Ball
    {
        public Transform Body;
        public LineRenderer Trail;
        public Vector3 Position, Direction;
        public float Left;
    }

    sealed class Burst
    {
        public Transform Root;
        public LineRenderer[] Lines;
        public float Age = 99f;
    }

    sealed class Arc
    {
        public LineRenderer Line;
        public readonly List<Vector3> Path = new();
        public float Left, Jitter;
    }

    sealed class Shield
    {
        public Transform Root;
        public LineRenderer[] Lines;
        public bool Up;
        public int Caught;
        public float Age, Flash;
    }

    readonly SkylineWebDrones drones;
    readonly Ball[] balls = new Ball[4];
    readonly Burst[] bursts = new Burst[3];
    readonly Arc[] arcs = { new(), new() };
    readonly Shield[] shields = { new(), new() };
    readonly float[] bombRest = new float[2], shockRest = new float[2];
    readonly MaterialPropertyBlock tint = new();
    readonly AudioSource burstSound, shieldSound;
    readonly AudioClip burstClip, zapClip, raiseClip, blockClip;

    public int Bursts { get; private set; }
    public int Webbed { get; private set; }
    public int Zapped { get; private set; }
    public int Blocked { get; private set; }
    public int Flung { get; private set; }

    public bool ShieldUp(int hand) => shields[hand].Up;
    public bool BombReady(int hand) => bombRest[hand] <= 0f;
    public bool ShockReady(int hand) => shockRest[hand] <= 0f;
    public bool BallsFlying
    {
        get { foreach (var b in balls) if (b.Left > 0f) return true; return false; }
    }

    public SkylineStormWeb(SkylineWebDrones targets, Material silk, Mesh sphere)
    {
        drones = targets;
        var root = new GameObject("Storm webbing").transform;
        for (int i=0;i<balls.Length;i++)
        {
            var body = SkylineGame.CreateMarker("Web bomb",sphere,silk).transform;
            body.SetParent(root,false);
            body.localScale = Vector3.one*.14f;
            Tint(body.GetComponent<Renderer>(),Violet);
            body.gameObject.SetActive(false);
            balls[i] = new Ball { Body = body, Trail = Line(root,"Web bomb trail",silk,Violet,.035f,2,true) };
        }
        for (int i=0;i<bursts.Length;i++)
        {
            var burst = new Burst { Root = new GameObject("Web burst").transform, Lines = new LineRenderer[17] };
            burst.Root.SetParent(root,false);
            // fourteen strands flung out in all directions, and three hoops tying them together
            for (int k=0;k<14;k++)
            {
                float y = 1f-(k+.5f)/7f, around = k*2.39996f, flat = Mathf.Sqrt(1f-y*y);
                var line = burst.Lines[k] = Line(burst.Root,"Strand",silk,Silk,.085f,3,false);
                Vector3 dir = new(Mathf.Cos(around)*flat,y,Mathf.Sin(around)*flat);
                line.SetPosition(0,Vector3.zero);
                line.SetPosition(1,dir*.55f+Vector3.down*.06f);
                line.SetPosition(2,dir);
            }
            for (int k=0;k<3;k++)
            {
                var line = burst.Lines[14+k] = Line(burst.Root,"Hoop",silk,Violet,.055f,25,false);
                var turn = k==0 ? Quaternion.identity : k==1 ? Quaternion.Euler(90,0,0) : Quaternion.Euler(0,0,90);
                for (int p=0;p<25;p++)
                {
                    float a = p/24f*Mathf.PI*2f;
                    line.SetPosition(p,turn*new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*(p%2==0 ? .72f : .62f));
                }
            }
            bursts[i] = burst;
        }
        for (int i=0;i<2;i++)
        {
            arcs[i].Line = Line(root,"Shock line",silk,Spark,.04f,40,true);
            // thin where it leaves your wrist, fat enough to read out at the drones
            arcs[i].Line.widthCurve = new AnimationCurve(new Keyframe(0f,.2f),new Keyframe(.5f,1f),new Keyframe(1f,1.5f));
            arcs[i].Line.widthMultiplier = .04f;
            shields[i].Root = new GameObject(i==0 ? "Left web shield" : "Right web shield").transform;
            shields[i].Root.SetParent(root,false);
            shields[i].Lines = new LineRenderer[13];
            for (int k=0;k<10;k++)
            {
                float a = k/10f*Mathf.PI*2f;
                var spoke = shields[i].Lines[k] = Line(shields[i].Root,"Spoke",silk,Silk,.0045f,2,false);
                spoke.SetPosition(0,Vector3.zero);
                spoke.SetPosition(1,new Vector3(Mathf.Cos(a),Mathf.Sin(a),0f)*ShieldLook);
            }
            for (int k=0;k<3;k++)
            {
                var hoop = shields[i].Lines[10+k] = Line(shields[i].Root,"Hoop",silk,Silk,k==2 ? .0075f : .0035f,21,false);
                float radius = ShieldLook*(k==0 ? .34f : k==1 ? .66f : 1f);
                for (int p=0;p<21;p++)
                {
                    float a = p/20f*Mathf.PI*2f, sag = p%2==0 ? 1f : .91f;
                    hoop.SetPosition(p,new Vector3(Mathf.Cos(a),Mathf.Sin(a),0f)*(radius*sag));
                }
            }
        }
        burstSound = Source(root,"Burst sound");
        shieldSound = Source(root,"Shield sound");
        // existing clips stand in until the Storm shooters have sounds of their own
        burstClip = Resources.Load<AudioClip>("SkylineSilkCatch");
        zapClip = Resources.Load<AudioClip>("SkylineDroneShot");
        raiseClip = Resources.Load<AudioClip>("SkylineSilkTension");
        blockClip = Resources.Load<AudioClip>("SkylineSilkCatch");
        Clear();
    }

    static AudioSource Source(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent,false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = .8f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 3f;
        source.maxDistance = 55f;
        return source;
    }

    void Tint(Renderer renderer, Color color)
    {
        tint.SetColor("_Color",color);
        tint.SetColor("_BaseColor",color);
        tint.SetColor("_EmissionColor",color*.8f);
        renderer.SetPropertyBlock(tint);
    }

    LineRenderer Line(Transform parent, string name, Material material, Color color, float width, int points, bool world)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent,false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.positionCount = points;
        line.useWorldSpace = world;
        line.widthMultiplier = width;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        Tint(line,color);
        return line;
    }

    public void Clear()
    {
        foreach (var b in balls) { b.Left = 0f; b.Body.gameObject.SetActive(false); b.Trail.enabled = false; }
        foreach (var b in bursts) { b.Age = 99f; b.Root.gameObject.SetActive(false); }
        foreach (var a in arcs) { a.Left = 0f; a.Line.enabled = false; }
        for (int i=0;i<2;i++) { Drop(i); bombRest[i] = shockRest[i] = 0f; }
    }

    public bool Bomb(int hand, Vector3 from, Vector3 aim)
    {
        if (!BombReady(hand) || !Launch(from,aim)) return false;
        bombRest[hand] = BombRest;
        return true;
    }

    bool Launch(Vector3 from, Vector3 aim)
    {
        if (aim.sqrMagnitude < .001f) return false;
        foreach (var b in balls)
        {
            if (b.Left > 0f) continue;
            b.Position = from;
            b.Direction = aim.normalized;
            b.Left = BombRange;
            b.Body.position = from;
            b.Body.gameObject.SetActive(true);
            return true;
        }
        return false;
    }

    public void Detonate(Vector3 at)
    {
        Burst pick = bursts[0];
        foreach (var b in bursts) if (b.Age > pick.Age) pick = b;
        pick.Age = 0f;
        pick.Root.position = at;
        pick.Root.rotation = Quaternion.Euler(Bursts*37f,Bursts*71f,0f);
        pick.Root.localScale = Vector3.one*.1f;
        pick.Root.gameObject.SetActive(true);
        Bursts++;
        Webbed += drones.WebBurst(at,BurstRadius);
        burstSound.transform.position = at;
        burstSound.pitch = .72f;
        if (burstClip) burstSound.PlayOneShot(burstClip,1f);
    }

    // Returns how many drones it caught.
    public int Shock(int hand, Vector3 from, Vector3 aim)
    {
        if (!ShockReady(hand) || aim.sqrMagnitude < .001f) return 0;
        shockRest[hand] = ShockRest;
        Arc arc = arcs[hand];
        arc.Path.Clear();
        arc.Path.Add(from);
        int caught = drones.Zap(hand,from,aim.normalized,arc.Path);
        if (caught == 0)
        {
            float reach = Physics.Raycast(from,aim.normalized,out var hit,SkylineWebDrones.ZapRange,City,
                QueryTriggerInteraction.Ignore) ? hit.distance : SkylineWebDrones.ZapRange;
            arc.Path.Add(from+aim.normalized*reach);
        }
        Zapped += caught;
        arc.Left = .45f;
        arc.Jitter = 0f;
        Draw(arc);
        arc.Line.enabled = true;
        burstSound.transform.position = arc.Path[arc.Path.Count-1];
        burstSound.pitch = 1.55f;
        if (zapClip) burstSound.PlayOneShot(zapClip,.9f);
        return caught;
    }

    void Draw(Arc arc)
    {
        int points = arc.Line.positionCount, legs = arc.Path.Count-1;
        for (int i=0;i<points;i++)
        {
            float along = i/(points-1f)*legs;
            int leg = Mathf.Min(legs-1,(int)along);
            float t = along-leg;
            Vector3 p = Vector3.Lerp(arc.Path[leg],arc.Path[leg+1],t);
            // jagged between the ends, pinned to the wrist and to each drone
            float loose = Mathf.Sin(t*Mathf.PI)*Mathf.Min(.35f,Vector3.Distance(arc.Path[leg],arc.Path[leg+1])*.05f);
            arc.Line.SetPosition(i,p+Random.insideUnitSphere*loose);
        }
    }

    public void Raise(int hand, Vector3 from, Vector3 aim)
    {
        Shield s = shields[hand];
        s.Up = true;
        s.Caught = 0;
        s.Age = s.Flash = 0f;
        s.Root.gameObject.SetActive(true);
        Pose(hand,from,aim);
        shieldSound.transform.position = s.Root.position;
        shieldSound.pitch = 1.3f;
        if (raiseClip) shieldSound.PlayOneShot(raiseClip,.8f);
    }

    public void Pose(int hand, Vector3 from, Vector3 aim)
    {
        Shield s = shields[hand];
        if (!s.Up || aim.sqrMagnitude < .001f) return;
        aim.Normalize();
        s.Root.SetPositionAndRotation(from+aim*ShieldReach,Quaternion.LookRotation(aim));
    }

    public void Drop(int hand)
    {
        Shield s = shields[hand];
        s.Up = false;
        s.Caught = 0;
        s.Root.gameObject.SetActive(false);
    }

    // A deliberate release. If the shield caught anything, it flies back out as a web bomb.
    public bool Fling(int hand, Vector3 from, Vector3 aim)
    {
        Shield s = shields[hand];
        if (!s.Up) return false;
        bool loaded = s.Caught > 0 && Launch(s.Root.position,aim);
        Drop(hand);
        if (loaded) Flung++;
        return loaded;
    }

    // Does a shot travelling from one point to the next run into a shield?
    public bool Blocks(Vector3 from, Vector3 to)
    {
        foreach (var s in shields)
        {
            if (!s.Up) continue;
            Vector3 normal = s.Root.forward, centre = s.Root.position;
            float a = Vector3.Dot(from-centre,normal), b = Vector3.Dot(to-centre,normal);
            if (a < 0f || b > 0f || a-b < .0001f) continue;     // only from the front
            Vector3 hit = Vector3.Lerp(from,to,a/(a-b));
            if ((hit-centre).sqrMagnitude > ShieldRadius*ShieldRadius) continue;
            s.Caught++;
            s.Flash = .22f;
            Blocked++;
            shieldSound.transform.position = hit;
            shieldSound.pitch = 1.8f;
            if (blockClip) shieldSound.PlayOneShot(blockClip,.9f);
            return true;
        }
        return false;
    }

    public void Step(float dt)
    {
        if (dt <= 0f) return;
        for (int i=0;i<2;i++)
        {
            bombRest[i] -= dt;
            shockRest[i] -= dt;
            Shield s = shields[i];
            if (s.Up)
            {
                s.Age += dt;
                s.Flash = Mathf.Max(0f,s.Flash-dt);
                s.Root.localScale = Vector3.one*Mathf.Min(1f,.25f+s.Age*6f)*(1f+s.Flash*.35f);
                Color color = s.Flash > 0f ? Color.Lerp(Silk,Violet,s.Flash*5f) : s.Caught > 0 ? Color.Lerp(Silk,Violet,.35f) : Silk;
                foreach (var l in s.Lines) Tint(l,color);
            }
            Arc arc = arcs[i];
            if (arc.Left <= 0f) continue;
            arc.Left -= dt;
            arc.Jitter -= dt;
            if (arc.Left <= 0f) arc.Line.enabled = false;
            else if (arc.Jitter <= 0f) { arc.Jitter = .035f; Draw(arc); }
        }
        foreach (var b in balls)
        {
            if (b.Left <= 0f) continue;
            float step = Mathf.Min(BombSpeed*dt,b.Left);
            bool wall = Physics.Raycast(b.Position,b.Direction,out var hit,step,City,QueryTriggerInteraction.Ignore);
            bool drone = drones.Contact(b.Position,b.Direction,wall ? hit.distance : step,out var at);
            b.Left -= step;
            if (drone || wall || b.Left <= 0f)
            {
                Vector3 where = drone ? at : wall ? hit.point-b.Direction*.25f : b.Position+b.Direction*step;
                b.Left = 0f;
                b.Body.gameObject.SetActive(false);
                b.Trail.enabled = false;
                Detonate(where);
                continue;
            }
            b.Position += b.Direction*step;
            b.Body.position = b.Position;
            b.Trail.enabled = true;
            b.Trail.SetPosition(0,b.Position-b.Direction*Mathf.Min(1.4f,BombRange-b.Left));
            b.Trail.SetPosition(1,b.Position);
        }
        foreach (var b in bursts)
        {
            if (b.Age > 1.2f) continue;
            b.Age += dt;
            if (b.Age > 1.2f) { b.Root.gameObject.SetActive(false); b.Age = 99f; continue; }
            float open = 1f-Mathf.Pow(1f-Mathf.Clamp01(b.Age/.28f),3f);
            b.Root.localScale = Vector3.one*Mathf.Lerp(.1f,BurstRadius*.62f,open);
            float thin = 1f-Mathf.InverseLerp(.55f,1.2f,b.Age);
            for (int i=0;i<b.Lines.Length;i++) b.Lines[i].widthMultiplier = (i<14 ? .085f : .055f)*thin;
        }
    }
}
