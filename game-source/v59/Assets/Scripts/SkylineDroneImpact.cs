using UnityEngine;
using UnityEngine.Rendering;

// Game-only impact motion: no physics objects, particle prefab, realtime lights or new sounds.
internal sealed class SkylineDroneImpact
{
    const int Capacity=6, Chips=15, RingPoints=25;
    static readonly Color Spark=new(1f,.88f,.58f), Burst=new(1f,.58f,.24f);
    readonly Effect[] pool=new Effect[Capacity];
    readonly MaterialPropertyBlock tint=new();
    int next;
    public int Hits { get; private set; }
    public int Defeats { get; private set; }

    sealed class Effect
    {
        public Mesh Mesh;
        public MeshRenderer Chips;
        public LineRenderer Ring;
        public readonly Vector3[] Shards=new Vector3[SkylineDroneImpact.Chips*3];
        public readonly Vector3[] Velocity=new Vector3[SkylineDroneImpact.Chips];
        public readonly Vector3[] Axis=new Vector3[SkylineDroneImpact.Chips];
        public readonly Vector3[] RingPoints=new Vector3[SkylineDroneImpact.RingPoints];
        public Vector3 Origin, Right, Up;
        public float Time, Life, Scale;
        public bool Burst;
    }

    public SkylineDroneImpact(Material material)
    {
        var root=new GameObject("Drone impact pool").transform;
        var ids=new int[Chips*3];
        for (int i=0;i<ids.Length;i++) ids[i]=i;
        for (int i=0;i<Capacity;i++)
        {
            var e=pool[i]=new Effect();
            var parts=new GameObject("Scattered drone fragments");
            parts.transform.SetParent(root,false);
            var mesh=e.Mesh=new Mesh {name="Pooled drone sparks"};
            mesh.MarkDynamic();
            mesh.vertices=e.Shards;
            mesh.triangles=ids;
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*42f);
            parts.AddComponent<MeshFilter>().sharedMesh=mesh;
            e.Chips=parts.AddComponent<MeshRenderer>();
            e.Chips.sharedMaterial=material;
            Prepare(e.Chips);
            var ring=new GameObject("Drone shock outline");
            ring.transform.SetParent(root,false);
            e.Ring=ring.AddComponent<LineRenderer>();
            e.Ring.sharedMaterial=material;
            e.Ring.positionCount=RingPoints;
            e.Ring.useWorldSpace=true;
            Prepare(e.Ring);
        }
    }

    static void Prepare(Renderer r)
    {
        r.enabled=false;
        r.shadowCastingMode=ShadowCastingMode.Off;
        r.receiveShadows=false;
    }

    void Paint(Renderer r,Color color)
    {
        tint.SetColor("_Color",color);
        r.SetPropertyBlock(tint);
    }

    public void Show(Vector3 point,Vector3 direction,float size,bool defeat)
    {
        if (defeat) Defeats++;
        else Hits++;
        var e=pool[next];
        next=(next+1)%Capacity;
        e.Origin=point;
        e.Burst=defeat;
        e.Life=defeat ? .62f : .22f;
        e.Time=0f;
        e.Scale=Mathf.Clamp(size,.5f,1.3f);
        direction=direction.sqrMagnitude>.01f ? direction.normalized : Vector3.forward;
        e.Right=Vector3.Cross(direction,Vector3.up).normalized;
        if (e.Right.sqrMagnitude<.01f) e.Right=Vector3.right;
        e.Up=Vector3.Cross(e.Right,direction).normalized;
        e.Chips.transform.position=point;
        Paint(e.Chips,defeat ? Burst : Spark);
        Paint(e.Ring,defeat ? new Color(1f,.84f,.47f) : new Color(1f,.94f,.8f));
        for (int i=0;i<Chips;i++)
        {
            float angle=i*2.399963f+next*.81f;
            Vector3 circle=e.Right*Mathf.Cos(angle)+e.Up*Mathf.Sin(angle);
            float variation=(i%5)*.24f+.66f;
            e.Velocity[i]=circle*(defeat ? 5.2f : 2.45f)*variation*e.Scale
                + direction*((i%4-1.6f)*(defeat ? 2.7f : .72f)) + Vector3.up*(defeat ? 1.65f : .7f);
            e.Axis[i]=(circle+direction*(i%2==0 ? .4f : -.4f)).normalized;
        }
        Draw(e);
    }

    void Draw(Effect e)
    {
        float t=e.Time, progress=t/e.Life;
        float fade=1f-Mathf.SmoothStep(0f,1f,progress);
        float radius=(e.Burst ? .32f+2.7f*t : .09f+1.9f*t)*e.Scale;
        e.Ring.widthMultiplier=(e.Burst ? .064f : .036f)*fade*e.Scale;
        for (int i=0;i<RingPoints;i++)
        {
            float a=i*2f*Mathf.PI/(RingPoints-1f);
            e.RingPoints[i]=e.Origin+(e.Right*Mathf.Cos(a)+e.Up*Mathf.Sin(a))*radius;
        }
        e.Ring.SetPositions(e.RingPoints);
        e.Ring.enabled=progress<.53f;
        Vector3 fall=Vector3.down*(4.7f*t*t);
        for (int i=0;i<Chips;i++)
        {
            Vector3 p=e.Velocity[i]*t+fall;
            Vector3 axis=Vector3.Slerp(e.Axis[i],e.Up,Mathf.Sin(t*(12f+i*.41f))*.5f+.5f);
            Vector3 side=Vector3.Cross(e.Velocity[i],axis).normalized;
            if (side.sqrMagnitude<.01f) side=e.Right;
            float size=(i%4==0 ? .17f : .08f)*(e.Burst ? 1f : .55f)*fade*e.Scale;
            if (!e.Burst && i>=8) size=0;
            e.Shards[i*3]=p+axis*size*(i%4==0 ? 1.05f : 1.85f);
            // Alternate the winding by chip to keep the burst legible from either side.
            e.Shards[i*3+1]=p+side*size*(i%2==0 ? 1f : -1f);
            e.Shards[i*3+2]=p-side*size*(i%2==0 ? 1f : -1f)-axis*size*.62f;
        }
        e.Mesh.SetVertices(e.Shards,0,e.Shards.Length,MeshUpdateFlags.DontRecalculateBounds);
        e.Chips.enabled=true;
    }

    public void Step(float dt)
    {
        foreach (var e in pool)
        {
            if (e.Life<=0f) continue;
            e.Time+=dt;
            if (e.Time>=e.Life)
            {
                e.Life=0f;
                e.Chips.enabled=e.Ring.enabled=false;
            }
            else Draw(e);
        }
    }

    public void Clear()
    {
        Hits=Defeats=0;
        next=0;
        foreach (var e in pool)
        {
            e.Life=0f;
            e.Chips.enabled=e.Ring.enabled=false;
        }
    }
}
