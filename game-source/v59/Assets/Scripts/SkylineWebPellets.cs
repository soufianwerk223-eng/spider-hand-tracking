using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Small virtual silk pellets. These never attach the player or affect movement.
public sealed class SkylineWebPellets
{
    const int City = 1 << 8;
    const int Capacity = 12;
    const int Arms = 8;
    const float Speed = 73f;
    const float Range = 72f;
    const float HoldTime = 3.8f;
    const float FadeTime = .22f;
    static readonly Color Silk = new(1f,.96f,.86f);
    static readonly Color TrailTint = new(.89f,.91f,.86f);

    sealed class Pellet
    {
        public Transform Body, Print;
        public Mesh PrintMesh;
        public LineRenderer Trail;
        public Vector3 Position, Aim;
        public float Travel, MarkAge;
        public int Order, TargetTicket;
        public bool Flying;
    }

    readonly Pellet[] slots = new Pellet[Capacity];
    readonly Vector3[] baseKnots = new Vector3[Arms], endKnots = new Vector3[Arms];
    readonly bool[] hasBase = new bool[Arms], hasEnd = new bool[Arms];
    readonly List<Vector3> vertices = new(128);
    readonly List<int> indices = new(192);
    int order;
    internal System.Func<Vector3,Vector3,float,bool> DroneHit;
    internal delegate bool DroneTracking(int ticket,Vector3 position,Vector3 aim,out Vector3 corrected);
    internal DroneTracking TrackDrone;
    public int ImpactCount { get; private set; }
    public int FlyingCount { get; private set; }

    public static SkylineWebPellets Create(Material silk,Mesh sphere)
        => new(silk,sphere);

    SkylineWebPellets(Material material,Mesh sphere)
    {
        var root = new GameObject("Silk pellet pool").transform;
        var block = new MaterialPropertyBlock();
        for (int i=0;i<slots.Length;i++)
        {
            var pellet = slots[i] = new Pellet();
            pellet.Body = MakeMesh(root,"Pellet "+i,sphere,material,Silk,block);
            var trail = new GameObject("Pellet trail "+i);
            trail.transform.SetParent(root,false);
            var line = pellet.Trail = trail.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 3;
            line.startWidth = .005f;
            line.endWidth = .039f;
            line.sharedMaterial = material;
            Tint(line,TrailTint,block);
            line.enabled = false;
            pellet.PrintMesh = new Mesh { name = "Pellet silk print "+i };
            pellet.PrintMesh.MarkDynamic();
            pellet.Print = MakeMesh(root,"Pellet silk print "+i,pellet.PrintMesh,material,Silk,block);
        }
    }

    static Transform MakeMesh(Transform parent,string label,Mesh mesh,Material material,Color color,MaterialPropertyBlock block)
    {
        var obj = new GameObject(label);
        obj.transform.SetParent(parent,false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        Tint(renderer,color,block);
        obj.SetActive(false);
        return obj.transform;
    }

    static void Tint(Renderer renderer,Color color,MaterialPropertyBlock block)
    {
        block.SetColor("_Color",color);
        renderer.SetPropertyBlock(block);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    public static bool Preview(Vector3 start,Vector3 aim,out RaycastHit hit)
    {
        hit = default;
        return aim.sqrMagnitude > .0001f &&
            Physics.Raycast(start,aim.normalized,out hit,Range,City,QueryTriggerInteraction.Ignore);
    }

    public bool Fire(Vector3 start,Vector3 aim,int ticket=0)
    {
        if (aim.sqrMagnitude <= .0001f) return false;
        Pellet slot = null;
        foreach (var candidate in slots)
        {
            if (!candidate.Flying && !candidate.Print.gameObject.activeSelf)
            {
                slot = candidate;
                break;
            }
            // Keep airborne shots, reusing the oldest mark if the pool is full.
            if (!candidate.Flying && (slot == null || candidate.Order < slot.Order)) slot = candidate;
        }
        if (slot == null) return false;
        slot.Flying = true;
        slot.Order = ++order;
        slot.Travel = 0f;
        slot.TargetTicket = ticket;
        slot.MarkAge = 0f;
        slot.Position = start;
        slot.Aim = aim.normalized;
        slot.Print.gameObject.SetActive(false);
        slot.Body.SetPositionAndRotation(start,Quaternion.LookRotation(slot.Aim));
        slot.Body.localScale = new Vector3(.085f,.085f,.23f);
        slot.Body.gameObject.SetActive(true);
        FlyingCount++;
        return true;
    }

    public void Step(float dt)
    {
        if (dt <= 0f) return;
        foreach (var pellet in slots)
        {
            if (pellet.Flying)
            {
                if (pellet.TargetTicket!=0 && pellet.Travel<26f && TrackDrone!=null &&
                    TrackDrone(pellet.TargetTicket,pellet.Position,pellet.Aim,out var corrected))
                {
                    pellet.Aim=corrected;
                    pellet.Body.rotation=Quaternion.LookRotation(corrected);
                }
                float move = Mathf.Min(dt*Speed,Range-pellet.Travel);
                bool wall = Physics.Raycast(pellet.Position,pellet.Aim,out var hit,move,City,QueryTriggerInteraction.Ignore);
                if (DroneHit?.Invoke(pellet.Position,pellet.Aim,wall ? hit.distance : move) == true)
                {
                    StopFlight(pellet);
                    ImpactCount++;
                    continue;
                }
                if (wall)
                {
                    StopFlight(pellet);
                    AddPrint(pellet,hit);
                    ImpactCount++;
                    continue;
                }

                pellet.Travel += move;
                if (pellet.Travel >= Range)
                {
                    StopFlight(pellet);
                    continue;
                }

                pellet.Position += pellet.Aim*move;
                pellet.Body.position = pellet.Position;
                float width = .085f+Mathf.Min(.075f,pellet.Travel*.0016f);
                pellet.Body.localScale = new Vector3(width,width,width*2.7f);
                float tail = Mathf.Min(pellet.Travel,1.8f);
                pellet.Trail.SetPosition(0,pellet.Position-pellet.Aim*tail);
                pellet.Trail.SetPosition(1,pellet.Position-pellet.Aim*tail*.48f);
                pellet.Trail.SetPosition(2,pellet.Position);
                pellet.Trail.enabled = tail > .05f;
            }
            else if (pellet.Print.gameObject.activeSelf)
            {
                pellet.MarkAge += dt;
                if (pellet.MarkAge >= HoldTime+FadeTime) pellet.Print.gameObject.SetActive(false);
                else
                {
                    float expand = Mathf.SmoothStep(.50f,1f,Mathf.Clamp01(pellet.MarkAge/.09f));
                    float fade = 1f-Mathf.Clamp01((pellet.MarkAge-HoldTime)/FadeTime);
                    pellet.Print.localScale = Vector3.one*(expand*fade);
                }
            }
        }
    }

    void StopFlight(Pellet pellet)
    {
        pellet.Flying = false;
        pellet.Trail.enabled = false;
        pellet.Body.gameObject.SetActive(false);
        FlyingCount--;
    }

    void AddPrint(Pellet pellet,RaycastHit hit)
    {
        Vector3 normal = hit.normal;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
        if (up.sqrMagnitude < .01f) up = Vector3.forward;
        pellet.Print.SetPositionAndRotation(hit.point+normal*.026f,Quaternion.LookRotation(normal,up));
        pellet.Print.localScale = Vector3.one;
        pellet.MarkAge = 0f;
        float radius = Mathf.Clamp(.32f+pellet.Travel*.006f,.32f,.62f);

        // A broad center and short fibers, clipped at edges of the surface.
        for (int i=0;i<Arms;i++)
        {
            float angle = i*2f*Mathf.PI/Arms + pellet.Order*.31f + Mathf.Sin(i*2.5f)*.16f;
            var direction = new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f);
            float length = radius*(.63f+.37f*Mathf.Abs(Mathf.Cos(i*2.35f)));
            hasBase[i] = Clip(pellet.Print,hit,direction*length*.42f,out baseKnots[i]);
            hasEnd[i] = Clip(pellet.Print,hit,direction*length,out endKnots[i]);
        }

        vertices.Clear();
        indices.Clear();
        for (int i=0;i<Arms;i++)
        {
            if (!hasBase[i]) continue;
            int next = (i+1)%Arms;
            Stroke(Vector3.zero,baseKnots[i],.047f,.025f);
            if (hasEnd[i]) Stroke(baseKnots[i],endKnots[i],.025f,.010f);
            if (hasBase[next])
            {
                Stroke(baseKnots[i],baseKnots[next],.017f,.017f);
                Face(Vector3.zero,baseKnots[i]*.42f,baseKnots[next]*.42f);
            }
            if (hasEnd[i] && hasEnd[next])
                Stroke(Vector3.Lerp(baseKnots[i],endKnots[i],.53f),
                    Vector3.Lerp(baseKnots[next],endKnots[next],.53f),.014f,.014f);
        }

        if (vertices.Count == 0) Stroke(Vector3.left*.035f,Vector3.right*.035f,.055f,.055f);
        pellet.PrintMesh.Clear();
        pellet.PrintMesh.SetVertices(vertices);
        pellet.PrintMesh.SetTriangles(indices,0);
        pellet.Print.localScale = Vector3.one*.5f;
        pellet.Print.gameObject.SetActive(true);
    }

    static bool Clip(Transform print,RaycastHit hit,Vector3 local,out Vector3 clipped)
    {
        Vector3 expected = hit.point+print.TransformDirection(local);
        clipped = default;
        if (!hit.collider.Raycast(new Ray(expected+hit.normal*.09f,-hit.normal),out var check,.18f))
            return false;
        clipped = print.InverseTransformPoint(check.point+hit.normal*.026f);
        return true;
    }

    void Stroke(Vector3 from,Vector3 to,float startWidth,float endWidth)
    {
        var side = Vector3.Cross(Vector3.forward,to-from).normalized*.5f;
        int n = vertices.Count;
        vertices.Add(from-side*startWidth);
        vertices.Add(from+side*startWidth);
        vertices.Add(to+side*endWidth);
        vertices.Add(to-side*endWidth);
        indices.Add(n); indices.Add(n+2); indices.Add(n+1);
        indices.Add(n); indices.Add(n+3); indices.Add(n+2);
    }

    void Face(Vector3 a,Vector3 b,Vector3 c)
    {
        int n = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        indices.Add(n); indices.Add(n+1); indices.Add(n+2);
    }

    public void Clear()
    {
        foreach (var pellet in slots)
        {
            if (pellet.Flying) StopFlight(pellet);
            pellet.Print.gameObject.SetActive(false);
        }
        ImpactCount = 0;
        order = 0;
    }
}
