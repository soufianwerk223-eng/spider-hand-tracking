using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

// These gates are visible silk between real walls, with no collider in the player's path.
internal sealed class SkylineBossTrap
{
    const int Walls = 1 << 8;
    const float Avenue = 24.5f;
    const float Range = 61f;
    const float SocketGap = .24f;
    internal const int RequiredStrands = 6;
    static readonly float[] Levels = {7f,9f,11f,13f,15f,17f};
    static readonly int[] Opposite = {3,0,4,1,5,2};
    static readonly Color Empty = new(1f,.56f,.14f);
    static readonly Color ThreadColor = new(.52f,.83f,1f);
    static readonly Color Armed = new(.40f,1f,.76f);
    readonly Transform root = new GameObject("Boss encounter | avenue web traps").transform;
    readonly List<Gate> gates = new();
    readonly Material material;
    readonly Mesh marker;
    readonly MaterialPropertyBlock tint = new();

    sealed class Socket
    {
        public Vector3 point, end, normal;
        public Collider wall, oppositeWall;
        public LineRenderer ring, thread;
        public MeshRenderer core;
        public bool connected;
    }

    sealed class Gate
    {
        public float z, left, right, wrap;
        public bool spent;
        public int count;
        public GameObject view;
        public readonly Socket[] sockets = new Socket[RequiredStrands];
        public bool Ready => count == RequiredStrands && !spent;
    }

    public int BuiltStrands
    {
        get { int total = 0; foreach (var gate in gates) total += gate.count; return total; }
    }

    public int ReadyGates
    {
        get { int total = 0; foreach (var gate in gates) if (gate.Ready) total++; return total; }
    }

    public Vector3 FirstGateCenter => gates.Count == 0 ? new Vector3(Avenue,11,4) : Center(gates[0]);
    public int GateCount => gates.Count;
    public Vector3 GateCenter(int index) => gates.Count==0 ? FirstGateCenter : Center(gates[Mathf.Clamp(index,0,gates.Count-1)]);
    static Vector3 Center(Gate g) => new(Avenue,11f,g.z);

    public SkylineBossTrap(Material webMaterial,Mesh markerMesh)
    {
        material = webMaterial;
        marker = markerMesh;
        Physics.SyncTransforms();
        BuildGate(new[]{4f,1f,-4f});
        BuildGate(new[]{48f,45f,51f,42f});
        if (gates.Count<2) BuildGate(new[]{94f,91f,97f,89f});
    }

    public void SetActive(bool active) => root.gameObject.SetActive(active);

    void BuildGate(float[] candidates)
    {
        foreach (float z in candidates)
        {
            var gate = new Gate { z=z };
            if (!ReadWalls(gate)) continue;
            MakeVisuals(gate);
            gates.Add(gate);
            return;
        }
    }

    static bool ReadWalls(Gate gate)
    {
        RaycastHit[] left = new RaycastHit[Levels.Length], right = new RaycastHit[Levels.Length];
        for (int i=0;i<Levels.Length;i++)
        {
            Vector3 p = new(Avenue,Levels[i],gate.z);
            if (!Physics.Raycast(p,Vector3.left,out left[i],23f,Walls,QueryTriggerInteraction.Ignore) ||
                !Physics.Raycast(p,Vector3.right,out right[i],23f,Walls,QueryTriggerInteraction.Ignore) ||
                left[i].normal.x < .85f || right[i].normal.x > -.85f ||
                left[i].collider.bounds.size.y < 17.5f || right[i].collider.bounds.size.y < 17.5f ||
                left[i].collider == right[i].collider) return false;
            if (i>0 && (left[i].collider != left[0].collider || right[i].collider != right[0].collider ||
                Mathf.Abs(left[i].point.x-left[0].point.x) > .3f || Mathf.Abs(right[i].point.x-right[0].point.x) > .3f)) return false;
        }
        gate.left = left[0].point.x;
        gate.right = right[0].point.x;
        if (gate.right-gate.left < 13f) return false;
        for (int i=0;i<Levels.Length;i++)
        {
            bool west = i%2 == 0;
            RaycastHit a = west ? left[i] : right[i];
            RaycastHit b = west ? right[Opposite[i]] : left[Opposite[i]];
            Vector3 start = a.point+a.normal*SocketGap;
            Vector3 end = b.point+b.normal*SocketGap;
            if (Physics.Linecast(start,end,Walls,QueryTriggerInteraction.Ignore)) return false;
            gate.sockets[i] = new Socket {point=start,end=end,normal=a.normal,wall=a.collider,oppositeWall=b.collider};
        }
        return true;
    }

    void Paint(Renderer view,Color color)
    {
        tint.SetColor("_Color",color);
        tint.SetColor("_BaseColor",color);
        view.SetPropertyBlock(tint);
    }

    LineRenderer MakeLine(Transform parent,string label,int points,float width,bool loop)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.transform.SetParent(parent,false);
        line.sharedMaterial = material;
        line.positionCount = points;
        line.useWorldSpace = true;
        line.loop = loop;
        line.widthMultiplier = width;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    void MakeVisuals(Gate gate)
    {
        gate.view = new GameObject("Cross-avenue web gate " + (gates.Count+1));
        gate.view.transform.SetParent(root,false);
        for (int i=0;i<gate.sockets.Length;i++)
        {
            Socket s = gate.sockets[i];
            s.ring = MakeLine(gate.view.transform,"Shoot web to socket "+(i+1),8,.10f,true);
            for (int k=0;k<8;k++)
            {
                float angle = (k+.5f)*Mathf.PI/4f;
                s.ring.SetPosition(k,s.point+Vector3.forward*(Mathf.Cos(angle)*.58f)+Vector3.up*(Mathf.Sin(angle)*.58f));
            }
            if (marker)
            {
                GameObject core = new("Socket center");
                core.transform.SetParent(gate.view.transform,false);
                core.transform.position = s.point+s.normal*.025f;
                core.transform.localScale = new Vector3(.10f,.27f,.27f);
                core.AddComponent<MeshFilter>().sharedMesh = marker;
                s.core = core.AddComponent<MeshRenderer>();
                s.core.sharedMaterial = material;
                s.core.shadowCastingMode = ShadowCastingMode.Off;
                s.core.receiveShadows = false;
                Paint(s.core,Empty);
            }
            s.thread = MakeLine(gate.view.transform,"Wall-to-wall silk "+(i+1),8,.036f,false);
            for (int k=0;k<8;k++)
            {
                float t = k/7f;
                s.thread.SetPosition(k,Vector3.Lerp(s.point,s.end,t)-Vector3.up*(Mathf.Sin(Mathf.PI*t)*.20f));
            }
            s.thread.enabled = false;
            Paint(s.ring,Empty);
            Paint(s.thread,ThreadColor);
        }
    }

    Socket Find(Vector3 origin,Vector3 aim,out Gate found)
    {
        found = null;
        if (!root.gameObject.activeSelf || aim.sqrMagnitude < .01f) return null;
        aim.Normalize();
        Socket best = null;
        float score = float.PositiveInfinity;
        foreach (var g in gates)
        {
            if (g.spent || g.Ready) continue;
            foreach (var s in g.sockets)
            {
                if (s.connected || Vector3.Dot(origin-s.point,s.normal) < .20f) continue;
                Vector3 to = s.point-origin;
                float length = to.magnitude;
                if (length < .5f || length > Range) continue;
                // Gentle assistance, capped in world space so neighboring sockets remain distinct.
                float forward = Vector3.Dot(aim,to);
                if (forward < length*.978f) continue;
                float miss = (to-aim*forward).magnitude;
                if (miss > Mathf.Min(1.48f,.65f+length*.026f)) continue;
                float candidate = miss + .0035f*length;
                if (candidate >= score) continue;
                if (Physics.Raycast(origin,to/length,out _,length-.055f,Walls,QueryTriggerInteraction.Ignore)) continue;
                score = candidate;
                best = s;
                found = g;
            }
        }
        return best;
    }

    public bool Preview(Vector3 origin,Vector3 aim,out Vector3 socket)
    {
        Socket hit = Find(origin,aim,out _);
        socket = hit == null ? default : hit.point;
        return hit != null;
    }

    public bool TryShot(Vector3 origin,Vector3 aim,out Vector3 socket)
    {
        Socket hit = Find(origin,aim,out Gate gate);
        socket = hit == null ? default : hit.point;
        if (hit == null) return false;
        hit.connected = true;
        gate.count++;
        Redraw(gate);
        return true;
    }

    void Redraw(Gate gate)
    {
        foreach (var s in gate.sockets)
        {
            Color c = gate.Ready ? Armed : s.connected ? ThreadColor : Empty;
            Paint(s.ring,c);
            if (s.core) Paint(s.core,c);
            s.thread.enabled = s.connected;
            s.ring.enabled = !gate.spent;
            // Stretch the center of the six real wall strands around the caught chassis.
            for (int k=0;k<8;k++)
            {
                float t=k/7f, sag=Mathf.Sin(Mathf.PI*t);
                Vector3 p=Vector3.Lerp(s.point,s.end,t)-Vector3.up*(sag*.20f);
                if (gate.spent) p+=Vector3.forward*(gate.wrap*Mathf.Pow(sag,2.4f));
                s.thread.SetPosition(k,p);
            }
            if (s.core) s.core.enabled = !gate.spent;
            s.thread.widthMultiplier = gate.spent ? .105f : gate.Ready ? .064f : .036f;
            Paint(s.thread,gate.spent ? new Color(.75f,.91f,1f) : gate.Ready ? Armed : ThreadColor);
        }
    }

    // Only the boss encounters the gate. Sweep between updates to catch fast crossings.
    public bool TryCatch(Vector3 previousBoss,Vector3 currentBoss,out Vector3 contact)
    {
        contact = default;
        if (!root.gameObject.activeSelf) return false;
        float step = currentBoss.z-previousBoss.z;
        if (Mathf.Abs(step) < .0001f) return false;
        Gate first = null;
        float earliest = float.PositiveInfinity;
        foreach (var g in gates)
        {
            if (!g.Ready) continue;
            float t = (g.z-previousBoss.z)/step;
            if (t < 0f || t > 1f || t >= earliest) continue;
            Vector3 p = Vector3.Lerp(previousBoss,currentBoss,t);
            if (p.x < g.left+.50f || p.x > g.right-.50f || p.y < 6.3f || p.y > 17.7f) continue;
            first = g;
            earliest = t;
            contact = p;
        }
        if (first == null) return false;
        first.spent = true;
        first.wrap = Mathf.Sign(step)*3.1f;
        Redraw(first);
        return true;
    }

    public void Reset()
    {
        foreach (var g in gates)
        {
            g.spent = false;
            g.wrap = 0f;
            g.count = 0;
            foreach (var s in g.sockets) s.connected = false;
            Redraw(g);
        }
    }

    internal bool ArmFirstForSmoke()
    {
        if (gates.Count == 0) return false;
        Gate g = gates[0];
        if (g.spent) return false;
        SetActive(true);
        foreach (var socket in g.sockets)
        {
            if (socket.connected) continue;
            Vector3 from = new(Avenue,socket.point.y,g.z-1.6f);
            if (!TryShot(from,(socket.point-from).normalized,out var at) ||
                Vector3.Distance(at,socket.point) > .03f)
                return false;
        }
        return g.Ready;
    }

    public bool Verify()
    {
        bool active = root.gameObject.activeSelf;
        SetActive(true);
        Reset();
        try
        {
            if (gates.Count < 2) return Fail("expected two gates on the real avenue");
            Gate g = gates[0];
            Vector3 c = Center(g);
            Vector3 front = c-Vector3.forward*3, back = c+Vector3.forward*3;
            if (TryCatch(front,back,out _)) return Fail("empty gate caught the boss");
            for (int i=0;i<g.sockets.Length;i++)
            {
                Socket s = g.sockets[i];
                Vector3 from = new(Avenue,s.point.y,g.z-1.6f);
                Vector3 dir = (s.point-from).normalized;
                if (!Preview(from,dir,out var preview) || Vector3.Distance(preview,s.point)>.03f ||
                    !TryShot(from,dir,out var hit) || Vector3.Distance(hit,s.point)>.03f)
                    return Fail("preview or shot missed actual socket " + i);
                if (s.wall==s.oppositeWall || Mathf.Abs(s.end.x-s.point.x) < 12f ||
                    !s.thread.enabled) return Fail("a completed strand did not span opposite walls");
                if (i<RequiredStrands-1 && TryCatch(front,back,out _))
                    return Fail("partial gate caught the boss");
                if (TryShot(from,dir,out _)) return Fail("a second shot counted the same socket");
            }
            if (BuiltStrands != RequiredStrands || ReadyGates != 1)
                return Fail("gate did not arm after distinct shots");
            if (TryCatch(front+Vector3.up*12,back+Vector3.up*12,out _))
                return Fail("outside-height crossing caught the boss");
            if (!TryCatch(front,back,out var at) || Mathf.Abs(at.z-g.z)>.001f ||
                ReadyGates!=0 || TryCatch(back,front,out _)) return Fail("ready crossing did not consume the gate");
            Debug.Log("SKYLINE_BOSS_TRAP_OK " + gates.Count + " wall-paired gates, distinct shots, partial/height rejection and swept catch");
            return true;
        }
        finally
        {
            Reset();
            SetActive(active);
        }
    }

    static bool Fail(string issue)
    {
        Debug.LogError("SKYLINE_BOSS_TRAP_FAIL " + issue);
        return false;
    }
}
