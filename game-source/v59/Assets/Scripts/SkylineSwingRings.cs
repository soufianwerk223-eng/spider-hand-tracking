using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Optional gates in the open avenues. They never alter steering, tracking or the camera.
internal static class SkylineSwingRings
{
    const int Walls = 1 << 8;
    const float Radius = 2.45f;
    const float MaxSpeed = 23f;
    const float Bonus = 3.2f;
    const float Cooldown = 1.8f;
    const int AnchorLayer = 2;  // Ignore Raycast in every normal movement query.
    const float Lead = 7f;
    const float Lift = 7.7f;
    const float AnchorRadius = .50f;
    const float AimRange = 35f;
    const float AimSimilarity = .99452f; // Six degrees to a visible matching diamond.

    sealed class Gate
    {
        public Vector3 center, normal;
        public float nextPass;
        public readonly SphereCollider[] hooks = new SphereCollider[2];
    }

    static readonly List<Gate> gates = new();
    static GameObject holder;

    static bool Clear(Vector3 center, Vector3 normal)
    {
        var half = normal.z != 0f ? new Vector3(3.1f, 3.1f, 5f) : new Vector3(5f, 3.1f, 3.1f);
        return !Physics.CheckBox(center, half, Quaternion.identity, Walls, QueryTriggerInteraction.Ignore);
    }

    internal static void Build()
    {
        if (holder) return;
        gates.Clear();
        Physics.SyncTransforms();
        holder = new GameObject("Optional swing boost gates");
        Add(new Vector3(24.5f, 29f, 9f), Vector3.forward);
        Add(new Vector3(24.5f, 27f, 47f), Vector3.forward);
        Add(new Vector3(24.5f, 29f, 83f), Vector3.forward);
        Add(new Vector3(-24.5f, 29f, 12f), Vector3.forward);
        Add(new Vector3(-24.5f, 27f, 49f), Vector3.forward);
        Add(new Vector3(-24.5f, 29f, 84f), Vector3.forward);
        Add(new Vector3(1f, 27f, 23.5f), Vector3.right);
        Add(new Vector3(49f, 27f, 23.5f), Vector3.right);
        Physics.SyncTransforms();
        Draw();
    }

    static void Add(Vector3 center, Vector3 normal)
    {
        if (!Clear(center,normal)) return;
        var gate=new Gate {center=center,normal=normal};
        // Both approaches target the far diamond, above and beyond the aperture.
        for(int i=0;i<2;i++)
        {
            Vector3 at=center+normal*(i==0 ? -Lead : Lead)+Vector3.up*Lift;
            var obj=new GameObject("Ring rope socket "+(gates.Count+1)+(i==0 ? " rear" : " ahead"));
            obj.layer=AnchorLayer;
            obj.transform.SetParent(holder.transform,false);
            obj.transform.position=at;
            var hook=obj.AddComponent<SphereCollider>();
            hook.radius=AnchorRadius;
            hook.isTrigger=true;
            gate.hooks[i]=hook;
        }
        gates.Add(gate);
    }

    static void Draw()
    {
        if (gates.Count == 0) return;
        var shader = Shader.Find("Unlit/Color");
        if (!shader) return;
        const int slices = 40;
        var vertices = new List<Vector3>();
        var main = new List<int>();
        var clips = new List<int>();
        foreach (Gate gate in gates)
        {
            Vector3 right = Vector3.Cross(Vector3.up, gate.normal);
            Vector3 At(float angle) => right * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
            for (int i = 0; i < slices; i++)
            {
                float a = i * (2f * Mathf.PI / slices);
                float b = (i + 1) * (2f * Mathf.PI / slices);
                Vector3 u = At(a), v = At(b);
                var indices = (i % 10 == 0 || i % 10 == 1) ? clips : main;
                float width = indices == clips ? .24f : .105f;
                int n = vertices.Count;
                vertices.Add(gate.center + u * Radius);
                vertices.Add(gate.center + u * (Radius + width));
                vertices.Add(gate.center + v * (Radius + width));
                vertices.Add(gate.center + v * Radius);
                indices.AddRange(new[] { n,n+1,n+2,n,n+2,n+3,n+2,n+1,n,n+3,n+2,n });
            }
        }
        // Two amber diamonds in the same outdoor batch.
        void Double(int a,int b,int c)
        {
            clips.Add(a); clips.Add(b); clips.Add(c);
            clips.Add(c); clips.Add(b); clips.Add(a);
        }
        foreach(Gate gate in gates)
        {
            foreach(SphereCollider hook in gate.hooks)
            {
                Vector3 p=hook.transform.position;
                int n=vertices.Count;
                vertices.Add(p+Vector3.up*.90f);
                vertices.Add(p-Vector3.up*.90f);
                vertices.Add(p+Vector3.right*.64f);
                vertices.Add(p+Vector3.forward*.64f);
                vertices.Add(p-Vector3.right*.64f);
                vertices.Add(p-Vector3.forward*.64f);
                for(int side=0;side<4;side++)
                {
                    int a=n+2+side, b=n+2+(side+1)%4;
                    Double(n,a,b); Double(n+1,b,a);
                }
            }
        }
        var mesh = new Mesh {name = "Batched swing gate rings"};
        mesh.SetVertices(vertices);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(main, 0);
        mesh.SetTriangles(clips, 1);
        mesh.UploadMeshData(true);
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;
        var display = holder.AddComponent<MeshRenderer>();
        display.sharedMaterials = new[] {
            new Material(shader) {name = "Gate teal", color = new Color(.22f,.83f,.88f)},
            new Material(shader) {name = "Gate amber", color = new Color(1f,.72f,.28f)}
        };
        display.shadowCastingMode = ShadowCastingMode.Off;
        display.receiveShadows = false;
    }

    internal static bool IsAnchor(Collider collider)
    {
        if (!collider || collider.gameObject.layer!=AnchorLayer || !holder) return false;
        return collider.transform.parent==holder.transform;
    }

    internal static bool TryAnchor(Vector3 start,Vector3 aim,float minHeight,out RaycastHit chosen)
    {
        chosen=default;
        if (!holder || aim.sqrMagnitude<.01f) return false;
        aim.Normalize();
        float best=2f;
        foreach(Gate gate in gates)
        {
            float side=Vector3.Dot(start-gate.center,gate.normal);
            float heading=Vector3.Dot(aim,gate.normal);
            if (Mathf.Abs(side)<1f || Mathf.Abs(side)>AimRange || Mathf.Abs(heading)<.25f || side*heading>=0f)
                continue;
            SphereCollider hook=gate.hooks[side<0f ? 1 : 0];
            Vector3 delta=hook.transform.position-start;
            float range=delta.magnitude;
            if (range<4f || range>AimRange+Lead || hook.transform.position.y<=minHeight+.5f)
                continue;
            Vector3 across=delta/range;
            float look=Vector3.Dot(aim,across);
            float apertureDistance=-side/heading;
            Vector3 atHoop=start+aim*apertureDistance;
            float centerMiss=(atHoop-gate.center).sqrMagnitude;
            bool aperture=centerMiss<Radius*Radius*.88f;
            if (!aperture && look<AimSimilarity) continue;
            float score=aperture ? Mathf.Sqrt(centerMiss)*.14f+apertureDistance*.012f : (1f-look)*28f+range*.012f;
            if (score>=best || (aperture && Physics.Raycast(start,aim,apertureDistance,Walls,QueryTriggerInteraction.Ignore)))
                continue;
            if (Physics.Raycast(start,across,range,Walls,QueryTriggerInteraction.Ignore)) continue;
            if (!Physics.Raycast(start,across,out var hit,range,1<<AnchorLayer,QueryTriggerInteraction.Collide) ||
                hit.collider!=hook || hit.point.y<=minHeight) continue;
            best=score;
            chosen=hit;
        }
        return chosen.collider!=null;
    }

    static bool Crosses(Gate gate, Vector3 from, Vector3 to, Vector3 velocity)
    {
        if (velocity.sqrMagnitude < 64f || Mathf.Abs(Vector3.Dot(velocity.normalized, gate.normal)) < .55f)
            return false;
        Vector3 movement = to - from;
        if (movement.sqrMagnitude < .0001f || movement.sqrMagnitude > 9f ||
            Vector3.Dot(movement, velocity) <= 0f) return false;

        float start = Vector3.Dot(from - gate.center, gate.normal);
        float end = Vector3.Dot(to - gate.center, gate.normal);
        // Crossing either way is valid. Strictness on the starting side prevents a double fire at zero.
        if (!(start < 0f && end >= 0f || start > 0f && end <= 0f)) return false;
        Vector3 crossed = from + movement * (start / (start - end));
        return (crossed - gate.center).sqrMagnitude <= Radius * Radius;
    }

    internal static Vector3 Pass(Vector3 from, Vector3 to, Vector3 velocity, bool clearSwing, float now)
        => Pass(from,to,velocity,clearSwing,now,out _);

    internal static Vector3 Pass(Vector3 from,Vector3 to,Vector3 velocity,bool clearSwing,float now,out int ringId)
    {
        ringId=-1;
        if (!holder || !clearSwing) return velocity;
        for(int i=0;i<gates.Count;i++)
        {
            Gate gate=gates[i];
            if (now < gate.nextPass || !Crosses(gate, from, to, velocity)) continue;
            ringId=i;
            gate.nextPass=now+Cooldown;
            // Credit a clean passage at the cap without modifying its existing velocity.
            if (velocity.sqrMagnitude>=MaxSpeed*MaxSpeed) return velocity;
            return velocity.normalized * Mathf.Min(MaxSpeed, velocity.magnitude+Bonus);
        }
        return velocity;
    }

    internal static bool Verify()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_SWING_RINGS_FAIL " + issue);
            return false;
        }
        if (!holder || gates.Count < 4) return Fail("too few clear gates");
        foreach (Gate item in gates)
            if (!Clear(item.center, item.normal)) return Fail("a ring overlaps a building");

        foreach(Gate item in gates)
        {
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 travel=item.normal*-side;
                Vector3 origin=item.center+item.normal*(side*8f);
                SphereCollider expected=item.hooks[side<0 ? 1 : 0];
                if (!expected.isTrigger || !SkylineWeb.TryShotAnchor(origin,travel,origin-Vector3.up*1.3f,out var selected) ||
                    selected.collider!=expected)
                    return Fail("centerline could not web the opposite-side socket");
                if (!TryAnchor(origin,(expected.transform.position-origin).normalized,origin.y+2f,out var aimed) ||
                    aimed.collider!=expected)
                    return Fail("visible socket itself could not be webbed");
                if (TryAnchor(origin,-travel,origin.y+2f,out var reverseAim) && reverseAim.collider==expected)
                    return Fail("ring redirected a shot looking away");
                Vector3 start=item.center-travel*.35f, end=item.center+travel*.35f;
                if (!Crosses(item,start,end,travel*12f)) return Fail("a hoop was not bidirectional");
            }
        }
        Gate gate = gates[0];
        var cover=new GameObject("Temporary ring aim smoke cover");
        cover.layer=8;
        var box=cover.AddComponent<BoxCollider>();
        box.size=new Vector3(3f,4f,3f);
        Vector3 viewer=gate.center-gate.normal*8f;
        Vector3 socket=gate.hooks[1].transform.position;
        cover.transform.position=Vector3.Lerp(viewer,socket,.4f);
        Physics.SyncTransforms();
        bool blocked=TryAnchor(viewer,(socket-viewer).normalized,viewer.y+2f,out var covered) &&
                     covered.collider==gate.hooks[1];
        cover.SetActive(false);
        Object.Destroy(cover);
        Physics.SyncTransforms();
        if (blocked) return Fail("ring could be grabbed through cover");
        Vector3 a = gate.center - gate.normal * .3f, b = gate.center + gate.normal * .3f;
        Vector3 speed = gate.normal * 14f;
        Vector3 offset = Vector3.up * (Radius + .1f);
        float saved = gate.nextPass;
        try
        {
            gate.nextPass = 0f;
            if (Pass(a,b,speed,false,1f) != speed || Pass(a+offset,b+offset,speed,true,1f) != speed ||
                Pass(a,b,gate.normal*3f,true,1f) != gate.normal*3f ||
                Pass(a,gate.center+gate.normal*5f,speed,true,1f) != speed ||
                Pass(a,b,speed, true,1f).magnitude < 17f)
                return Fail("speed, crossing or movement guards failed");
            if (Pass(b,a,-speed,true,1.1f) != -speed) return Fail("cooldown did not cover reverse pass");
            Vector3 reverse = Pass(b,a,-gate.normal*22f,true,4f);
            if (Mathf.Abs(reverse.magnitude - MaxSpeed) > .01f || Vector3.Dot(reverse, -gate.normal) < 22.9f)
                return Fail("reverse pass, direction or speed cap failed");
            Vector3 capped=gate.normal*MaxSpeed;
            if (Pass(a,b,capped,true,6f,out int ringId)!=capped || ringId!=0)
                return Fail("a valid passage at the speed cap did not report its ring");
        }
        finally { gate.nextPass = saved; }
        Debug.Log("SKYLINE_SWING_RINGS_OK " + gates.Count + " clear rings, both approach anchors, cover, crossing, cooldown and speed cap");
        return true;
    }
}
