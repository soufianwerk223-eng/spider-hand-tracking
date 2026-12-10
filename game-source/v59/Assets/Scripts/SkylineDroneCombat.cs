using UnityEngine;
using UnityEngine.Rendering;

// The drones fight back: one at a time turns on you, paints you with its green lasers,
// freezes its aim for a moment and fires a burst. Move before the burst and it misses.
public sealed class SkylineDroneCombat
{
    public const int FullHealth = 6;
    const int City = 1 << 8;
    const float Range = 32f;
    const float AimTime = 1.35f;       // lasers on you before anything is fired
    const float LockTime = .38f;       // the last part of it, where the aim no longer follows
    const int Burst = 5;
    const float ShotGap = .11f;
    const float Rest = 2.4f;
    const float BoltSpeed = 26f;
    const float HitRadius = .38f;

    sealed class Bolt
    {
        public LineRenderer Line;
        public Vector3 Position, Direction;
        public float Life, Speed, Width;
    }

    readonly SkylineWebDrones drones;
    readonly Bolt[] bolts = new Bolt[12];
    readonly LineRenderer[] lasers = new LineRenderer[3];
    readonly float[] facing;
    readonly Renderer flash;
    readonly MaterialPropertyBlock tint = new();
    // warning and gunfire come from the drone, so you can hear where it is; the hit is on you
    readonly AudioSource warning, gun, impact;
    readonly AudioClip lockClip, shotClip, hitClip;
    int attacker = -1, shots;
    float timer, rest = 3f, quiet, red;
    Vector3 aim;

    // set to something that can stop a shot between two points, such as a web shield
    public System.Func<Vector3,Vector3,bool> Shield;
    public int Health { get; private set; } = FullHealth;
    public int Fired { get; private set; }
    public int Hits { get; private set; }
    public int LockCues { get; private set; }
    public int ShotCues { get; private set; }
    public int HitCues { get; private set; }
    public bool Aiming => attacker >= 0 && shots == 0;
    public bool Locked => Aiming && timer >= Windup-LockTime;

    SkylineWebDrones.DroneKind Kind => attacker<0 ? SkylineWebDrones.DroneKind.Patrol : drones.KindAt(attacker);
    float Windup => Kind==SkylineWebDrones.DroneKind.Scout ? 1.04f :
        Kind==SkylineWebDrones.DroneKind.Heavy ? 1.80f : AimTime;
    int BurstSize => Kind==SkylineWebDrones.DroneKind.Scout ? 3 :
        Kind==SkylineWebDrones.DroneKind.Heavy ? 7 : Burst;
    float Cadence => Kind==SkylineWebDrones.DroneKind.Scout ? .085f :
        Kind==SkylineWebDrones.DroneKind.Heavy ? .15f : ShotGap;
    float RestAfterAttack => drones.DefenseActive ? 1.35f :
        Kind==SkylineWebDrones.DroneKind.Scout ? 1.78f :
        Kind==SkylineWebDrones.DroneKind.Heavy ? 2.75f : Rest;

    static float AttackRange(SkylineWebDrones.DroneKind kind)
        => kind==SkylineWebDrones.DroneKind.Scout ? 30f :
           kind==SkylineWebDrones.DroneKind.Heavy ? 38f : Range;

    public SkylineDroneCombat(SkylineWebDrones targets, Material line, Transform head)
    {
        drones = targets;
        facing = new float[drones.Count];
        var root = new GameObject("Drone gunfire").transform;
        for (int i=0;i<lasers.Length;i++) lasers[i] = Line(root,"Targeting laser",line,new Color(.25f,1f,.35f),.007f);
        for (int i=0;i<bolts.Length;i++)
            bolts[i] = new Bolt { Line = Line(root,"Drone bolt",line,new Color(.62f,1f,.55f),.045f) };
        flash = Flash(head);
        lockClip = Sound("SkylineDroneLock");
        shotClip = Sound("SkylineDroneShot");
        hitClip = Sound("SkylineDroneHit");
        warning = Source(root,"Lock warning",1f);
        gun = Source(root,"Gun",1f);
        impact = Source(head,"Hit sound",0f);
        Clear();
    }

    static AudioClip Sound(string name)
    {
        var clip = Resources.Load<AudioClip>(name);
        if (!clip) throw new System.Exception("Missing drone sound: " + name);
        return clip;
    }

    static AudioSource Source(Transform parent, string name, float spatial)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent,false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatial;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 60f;      // still clear from the far end of the attack range
        return source;
    }

    LineRenderer Line(Transform parent, string name, Material material, Color color, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent,false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.widthMultiplier = width;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        tint.SetColor("_Color",color);
        line.SetPropertyBlock(tint);
        line.enabled = false;
        return line;
    }

    static Renderer Flash(Transform head)
    {
        var shader = Resources.Load<Shader>("SkylineEnemy/SkylineHitFlash");
        if (!shader) throw new System.Exception("The hit flash shader is missing");
        const int around = 32, rings = 8;
        var verts = new Vector3[(around+1)*(rings+1)];
        var tris = new int[around*rings*6];
        for (int j=0;j<=rings;j++)
        for (int i=0;i<=around;i++)
        {
            float away = Mathf.Lerp(26f,112f,j/(float)rings)*Mathf.Deg2Rad;
            float roll = i/(float)around*Mathf.PI*2f;
            verts[j*(around+1)+i] = new Vector3(Mathf.Sin(away)*Mathf.Cos(roll),Mathf.Sin(away)*Mathf.Sin(roll),
                                                Mathf.Cos(away))*.55f;
        }
        int t = 0;
        for (int j=0;j<rings;j++)
        for (int i=0;i<around;i++)
        {
            int a = j*(around+1)+i, b = a+around+1;
            tris[t++] = a; tris[t++] = b; tris[t++] = a+1;
            tris[t++] = a+1; tris[t++] = b; tris[t++] = b+1;
        }
        var go = new GameObject("Hit flash");
        go.transform.SetParent(head,false);
        go.AddComponent<MeshFilter>().sharedMesh = new Mesh { name = "Hit flash", vertices = verts, triangles = tris };
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = new Material(shader);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = false;
        return r;
    }

    public void Clear()
    {
        StopAttack();
        foreach (var b in bolts) { b.Life = 0f; b.Line.enabled = false; }
        Health = FullHealth;
        rest = 3f;
        quiet = red = 0f;
        flash.enabled = false;
    }

    void StopAttack()
    {
        if (attacker >= 0) drones.SetAlert(attacker,false);
        warning.Stop();
        attacker = -1;
        shots = 0;
        timer = 0f;
        foreach (var l in lasers) l.enabled = false;
    }

    static bool Clear(Vector3 from, Vector3 to)
    {
        Vector3 d = to-from;
        float length = d.magnitude;
        return length > .1f && !Physics.Raycast(from,d/length,length-.1f,City,QueryTriggerInteraction.Ignore);
    }

    // Returns true when the last hit has landed and the player should be knocked back.
    public bool Step(float dt, Vector3 head, bool allowed)
    {
        if (dt <= 0f) return false;
        Vector3 chest = head + Vector3.down*.28f;
        quiet += dt;
        if (Health < FullHealth && quiet > 5f) { Health++; quiet = 3f; }

        if (!allowed) StopAttack();
        else if (attacker < 0)
        {
            rest -= dt;
            if (rest <= 0f) Choose(chest);
        }
        else Attack(dt,chest);

        // turn the attacker toward you, over its patrol swaying
        for (int i=0;i<facing.Length;i++)
        {
            facing[i] = Mathf.MoveTowards(facing[i],i == attacker ? 1f : 0f,dt*2.2f);
            if (facing[i] <= 0f || !drones.CanFight(i)) continue;
            Transform body = drones.Body(i);
            Vector3 look = chest-body.position;
            if (look.sqrMagnitude > .01f)
                body.rotation = Quaternion.Slerp(body.rotation,Quaternion.LookRotation(look),Mathf.SmoothStep(0f,1f,facing[i]));
        }

        bool down = MoveBolts(dt,head,chest);
        red = Mathf.MoveTowards(red,0f,dt*1.5f);
        float low = Health <= 2 ? .22f : 0f;
        flash.enabled = Mathf.Max(red,low) > .01f;
        if (flash.enabled)
        {
            tint.SetFloat("_Strength",Mathf.Max(red,low));
            flash.SetPropertyBlock(tint);
        }
        return down;
    }

    void Choose(Vector3 chest)
    {
        float best = 40f;
        for (int i=0;i<drones.Count;i++)
        {
            if (!drones.CanFight(i)) continue;
            Vector3 at = drones.Body(i).position;
            float d = Vector3.Distance(at,chest);
            if (d >= best || d>AttackRange(drones.KindAt(i)) || !Clear(at,chest)) continue;
            best = d;
            attacker = i;
        }
        if (attacker < 0) { rest = .5f; return; }
        timer = 0f;
        shots = 0;
        aim = chest;
        drones.SetAlert(attacker,true);
        Color warningColor=Kind==SkylineWebDrones.DroneKind.Scout ? new Color(.32f,.87f,1f) :
            Kind==SkylineWebDrones.DroneKind.Heavy ? new Color(1f,.53f,.16f) : new Color(.25f,1f,.35f);
        tint.SetColor("_Color",warningColor);
        foreach (var l in lasers) l.SetPropertyBlock(tint);
        warning.transform.position = drones.Body(attacker).position;
        warning.clip = lockClip;
        warning.Play();
        LockCues++;
    }

    void Attack(float dt, Vector3 chest)
    {
        if (!drones.CanFight(attacker)) { rest = RestAfterAttack; StopAttack(); return; }
        timer += dt;
        Transform body = drones.Body(attacker);
        warning.transform.position = body.position;
        if (shots == 0 && timer < Windup-LockTime)
        {
            if (!Clear(body.position,chest) || Vector3.Distance(body.position,chest) > AttackRange(Kind)+6f)
            { rest = 1f; StopAttack(); return; }
            aim = Vector3.Lerp(aim,chest,1f-Mathf.Exp(-9f*dt));
        }
        bool show = shots == 0 && (timer < Windup-LockTime || Mathf.Repeat(timer,.09f) < .055f);
        for (int i=0;i<lasers.Length;i++)
        {
            lasers[i].enabled = show;
            if (!show) continue;
            // aimed at the body, never into the eyes
            Vector3 spread = body.right*((i == 1 ? -1f : i == 2 ? 1f : 0f)*.11f) + Vector3.down*(i == 0 ? .12f : .02f);
            lasers[i].SetPosition(0,drones.Emitter(attacker,i));
            lasers[i].SetPosition(1,aim+spread);
        }
        while (shots < BurstSize && timer >= Windup + shots*Cadence)
        {
            Fire(drones.Muzzle(attacker,shots),aim + Scatter(shots));
            shots++;
            foreach (var l in lasers) l.enabled = false;
        }
        if (shots >= BurstSize) { rest = RestAfterAttack; StopAttack(); }
    }

    static Vector3 Scatter(int shot)
    {
        float a = shot*2.4f;
        return shot == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a),Mathf.Sin(a),Mathf.Sin(a*1.7f))*.17f;
    }

    void Fire(Vector3 from, Vector3 at)
    {
        foreach (var b in bolts)
        {
            if (b.Life > 0f) continue;
            b.Position = from;
            b.Direction = (at-from).normalized;
            b.Life = 2.4f;
            b.Speed = Kind==SkylineWebDrones.DroneKind.Scout ? 32f :
                Kind==SkylineWebDrones.DroneKind.Heavy ? 22f : BoltSpeed;
            b.Width = Kind==SkylineWebDrones.DroneKind.Heavy ? .070f : .042f;
            b.Line.widthMultiplier=b.Width;
            tint.SetColor("_Color",Kind==SkylineWebDrones.DroneKind.Scout ? new Color(.63f,.89f,1f) :
                Kind==SkylineWebDrones.DroneKind.Heavy ? new Color(1f,.64f,.29f) : new Color(.62f,1f,.55f));
            b.Line.SetPropertyBlock(tint);
            Fired++;
            gun.transform.position = from;
            gun.PlayOneShot(shotClip,.8f);
            ShotCues++;
            return;
        }
    }

    bool MoveBolts(float dt, Vector3 head, Vector3 chest)
    {
        bool down = false;
        foreach (var b in bolts)
        {
            if (b.Life <= 0f) continue;
            float step = b.Speed*dt;
            b.Life -= dt;
            Vector3 next = b.Position + b.Direction*step;
            bool wall = Physics.Raycast(b.Position,b.Direction,step,City,QueryTriggerInteraction.Ignore);
            bool caught = !wall && Shield != null && Shield(b.Position,next);
            if (!wall && !caught && (Near(b.Position,next,chest) || Near(b.Position,next,head)))
            {
                b.Life = 0f;
                Hits++;
                Health--;
                quiet = 0f;
                red = .85f;
                impact.PlayOneShot(hitClip,.85f);
                HitCues++;
                if (Health <= 0) down = true;
            }
            if (wall || caught) b.Life = 0f;
            b.Position = next;
            b.Line.enabled = b.Life > 0f;
            if (!b.Line.enabled) continue;
            b.Line.SetPosition(0,next - b.Direction*.75f);
            b.Line.SetPosition(1,next);
        }
        return down;
    }

    static bool Near(Vector3 from, Vector3 to, Vector3 point)
    {
        Vector3 d = to-from;
        float t = d.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point-from,d)/d.sqrMagnitude) : 0f;
        return (from+d*t-point).sqrMagnitude < HitRadius*HitRadius;
    }

    // Runs the whole attack against a stand-in player on the rooftop.
    public bool Verify(out string detail)
    {
        Vector3 head = new(.17f,33.75f,.39f);
        try
        {
            drones.Clear();
            Clear();
            int fired = Fired, hits = Hits, locks = LockCues, shotCues = ShotCues, hitCues = HitCues;
            for (int i=0;i<300;i++) Step(.02f,head,false);
            if (Fired != fired || attacker >= 0 || LockCues != locks)
            { detail = "drones attacked while not allowed to"; return false; }

            bool warned = false;
            for (int i=0;i<400 && Hits == hits;i++)
            {
                Step(.02f,head,true);
                if (Aiming && lasers[0].enabled && Fired == fired) warned = true;
            }
            if (!warned) { detail = "no laser warning before the shots"; return false; }
            if (Fired == fired || Hits == hits || Health >= FullHealth) { detail = "a player standing still was never hit"; return false; }
            if (LockCues != locks+1 || ShotCues-shotCues != Fired-fired || HitCues-hitCues != Hits-hits)
            { detail = "wrong sounds: one warning per attack, one per shot, one per hit"; return false; }

            Clear();
            fired = Fired; hits = Hits;
            for (int i=0;i<400 && !Locked;i++) Step(.02f,head,true);
            if (!Locked) { detail = "aim never locked"; return false; }
            Vector3 dodged = head + Vector3.right*2.2f;
            for (int i=0;i<110;i++) Step(.02f,dodged,true);
            if (Fired < fired+Burst || Hits != hits) { detail = "stepping aside after the lock did not dodge the burst"; return false; }

            Clear();
            for (int i=0;i<400 && !Aiming;i++) Step(.02f,head,true);
            int one = attacker;
            Vector3 muzzle = head;
            if (one < 0 || !drones.TryPellet(muzzle,(drones.Body(one).position-muzzle).normalized,80f))
            { detail = "could not web the attacking drone"; return false; }
            Step(.02f,head,true);
            if (attacker == one || drones.CanFight(one)) { detail = "a webbed drone kept attacking"; return false; }

            Clear();
            bool knocked = false;
            drones.Clear();
            for (int i=0;i<3000 && !knocked;i++) knocked = Step(.02f,head,true);
            if (!knocked) { detail = "taking every hit never knocked the player back"; return false; }
            detail = "holds fire when told, laser warning, hits, dodge, webbing stops it, knock-back, sound cues";
            return true;
        }
        finally
        {
            drones.Clear();
            Clear();
        }
    }
}
