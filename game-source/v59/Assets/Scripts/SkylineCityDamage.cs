using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Damage is visual so a hit never removes web anchors or opens an invisible fall-through wall.
internal sealed class SkylineCityDamage : MonoBehaviour
{
    const int Walls = 1 << 8;
    const int ScarLimit = 8;
    const int DebrisLimit = 22;
    static SkylineCityDamage active;

    sealed class Scar
    {
        public Transform view;
        public float scale;
    }

    sealed class Fragment
    {
        public Transform view;
        public Vector3 speed, spin;
        public float life;
        public int bounces;
    }

    readonly Scar[] scars = new Scar[ScarLimit];
    readonly Fragment[] fragments = new Fragment[DebrisLimit];
    Transform city;
    Mesh scarMesh;
    Material[] skin;
    int scarIndex, fragmentIndex;
    float nextHit;

    internal static void Create(Mesh cube, Mesh quad)
    {
        if (active) return;
        var sceneCity = GameObject.Find("Manhattan | city blocks");
        if (!sceneCity) return;
        var holder = new GameObject("City | persistent impact scars");
        holder.transform.SetParent(sceneCity.transform, false);
        active = holder.AddComponent<SkylineCityDamage>();
        active.city = sceneCity.transform;
        active.Prepare(cube,quad);
        Physics.SyncTransforms();
    }

    void Prepare(Mesh cube, Mesh quad)
    {
        Shader shader = Shader.Find("Unlit/Color");
        if (!shader) return;
        skin = new[] {
            Make(shader,"Cavity",new Color(.015f,.020f,.026f)),
            Make(shader,"Fractured masonry",new Color(.35f,.31f,.29f)),
            Make(shader,"Broken concrete",new Color(.60f,.53f,.45f)),
            Make(shader,"Dark glass and steel",new Color(.088f,.148f,.179f))
        };
        scarMesh = Carve();
        for (int i = 0; i < scars.Length; i++)
        {
            var obj = new GameObject("Facade fracture " + i);
            obj.transform.SetParent(transform, false);
            obj.AddComponent<MeshFilter>().sharedMesh = scarMesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = skin;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            obj.SetActive(false);
            scars[i] = new Scar {view = obj.transform};
        }
        for (int i = 0; i < fragments.Length; i++)
        {
            // The Quest linker can remove primitive colliders. Debris only needs a mesh.
            // Movement and bounces use explicit city rays rather than object colliders.
            var obj = SkylineGame.CreateMarker("Falling masonry / glass " + i,
                i % 3 == 0 ? cube : quad,skin[i % 3 == 2 ? 3 : 2]);
            obj.transform.SetParent(transform, false);
            obj.SetActive(false);
            fragments[i] = new Fragment {view = obj.transform};
        }
    }

    // Local +Z points into the street. The hole tapers inward, with torn slabs over its edge.
    static Mesh Carve()
    {
        var points = new List<Vector3>();
        var paper = new List<int>[] {new(),new(),new(),new()};
        void Tri(int mat,Vector3 a,Vector3 b,Vector3 c)
        {
            int n=points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            paper[mat].AddRange(new[]{n,n+1,n+2,n+2,n+1,n});
        }
        void Quad(int mat,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            Tri(mat,a,b,c); Tri(mat,a,c,d);
        }
        float[] bumps = {1f,.91f,1.14f,.93f,1.06f,.81f,1.13f,.87f,1.03f,.82f,1.14f,.93f};
        var outer = new Vector3[bumps.Length];
        var inner = new Vector3[bumps.Length];
        for (int i=0;i<bumps.Length;i++)
        {
            float angle = 2f*Mathf.PI*i/bumps.Length;
            Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)*.78f,0f);
            outer[i] = radial * bumps[i] + Vector3.forward*(i%3*.045f);
            inner[i] = radial * bumps[i]*.80f - Vector3.forward*.07f;
        }
        Vector3 pocket = new Vector3(-.09f,.055f,-.08f);
        for (int i=0;i<bumps.Length;i++)
        {
            int j = (i+1)%bumps.Length;
            Tri(0,pocket,inner[i],inner[j]);
            Quad(i%3==0 ? 2 : 1,inner[i],outer[i],outer[j],inner[j]);
            if (i%2 == 0)
            {
                Vector3 tip = outer[i] * (1.33f+i%3*.18f) + Vector3.forward*.015f;
                Tri(3,outer[i],Vector3.Lerp(outer[i],outer[j],.12f),tip);
                Tri(3,tip,Vector3.Lerp(tip,outer[i],.5f),tip*.88f+new Vector3(.13f,-.12f,.012f));
            }
            if (i%3 == 1)
                Tri(2, outer[i]+Vector3.forward*.04f,outer[j],Vector3.Lerp(inner[i],inner[j],.40f)+Vector3.forward*.24f);
        }
        // Exposed beam and scattered triangular glass catch the light independently of the cavity.
        Quad(3,new(-.60f,.19f,.04f),new(.70f,.12f,.08f),new(.75f,.15f,.08f),new(-.56f,.22f,.04f));
        Tri(2,new(-.50f,-.56f,.09f),new(-.38f,-.42f,.16f),new(-.20f,-.54f,.05f));
        Tri(3,new(.51f,.40f,.025f),new(.53f,.53f,.053f),new(.64f,.38f,.04f));
        var mesh = new Mesh {name = "Fractured facade with stepped cavity"};
        mesh.SetVertices(points);
        mesh.subMeshCount=paper.Length;
        for(int i=0;i<paper.Length;i++) mesh.SetTriangles(paper[i],i);
        mesh.UploadMeshData(true);
        return mesh;
    }

    static Material Make(Shader shader,string title,Color color) => new Material(shader) {name=title,color=color};

    bool Wall(RaycastHit hit)
    {
        if (!(hit.collider is BoxCollider box) || hit.transform != city || Mathf.Abs(hit.normal.y) > .20f)
            return false;
        Bounds bounds=box.bounds;
        return bounds.size.y>=14f && bounds.size.x>=12f && bounds.size.z>=12f &&
               hit.point.y>=bounds.min.y+3f && hit.point.y<=bounds.max.y-2f;
    }

    internal static bool ImpactToward(Vector3 from,Vector3 direction,float reach=18f,float strength=1f)
    {
        if (!active || active.scarMesh==null || direction.sqrMagnitude<.01f ||
            !Physics.Raycast(from,direction.normalized,out var hit,Mathf.Clamp(reach,1f,38f),Walls,QueryTriggerInteraction.Ignore) ||
            !active.Wall(hit)) return false;
        return active.Mark(hit,strength);
    }

    // Robot ground or hand hit near the avenue: resolve onto a genuine city surface.
    internal static bool Impact(Vector3 worldPoint,float strength=1f)
    {
        if (!active || active.scarMesh==null) return false;
        var origin=new Vector3(worldPoint.x,Mathf.Max(6f,worldPoint.y),worldPoint.z);
        bool has=false;
        RaycastHit chosen=default;
        for(int i=0;i<8;i++)
        {
            float angle = i*Mathf.PI*.25f;
            Vector3 direction = new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
            if (!Physics.Raycast(origin,direction,out var hit,14f,Walls,QueryTriggerInteraction.Ignore) ||
                !active.Wall(hit) || (has && hit.distance>=chosen.distance)) continue;
            has=true;
            chosen=hit;
        }
        return has && active.Mark(chosen,strength);
    }

    bool Mark(RaycastHit hit,float strength,bool verify=false)
    {
        float now=Time.time;
        if (!verify && now<nextHit) return false;
        nextHit=now+.65f;
        float radius = Mathf.Lerp(1.05f,2.1f,Mathf.Clamp01(strength));
        Vector3 face=hit.point+hit.normal*.30f;
        Quaternion orientation=Quaternion.LookRotation(hit.normal,Vector3.up);
        foreach (Scar old in scars)
            if (old.view.gameObject.activeSelf && (old.view.position-face).sqrMagnitude<2.8f &&
                Vector3.Dot(old.view.forward,hit.normal)>.99f)
            {
                // A repeat impact enlarges the same break instead of z-fighting its previous mesh.
                old.scale=Mathf.Min(2.35f,Mathf.Max(old.scale,radius)+.16f);
                old.view.localScale=Vector3.one*old.scale;
                Burst(face,hit.normal);
                return true;
            }
        Scar scar=scars[scarIndex++%scars.Length];
        scar.view.SetPositionAndRotation(face,orientation);
        scar.scale=radius;
        scar.view.localScale=Vector3.one*radius;
        scar.view.gameObject.SetActive(true);
        Burst(face,hit.normal);
        return true;
    }

    void Burst(Vector3 at,Vector3 normal)
    {
        Vector3 side=Vector3.Cross(Vector3.up,normal);
        for(int i=0;i<7;i++)
        {
            Fragment chip=fragments[fragmentIndex++%fragments.Length];
            float spread=Random.Range(-1f,1f);
            chip.view.SetPositionAndRotation(at+normal*.42f+side*(spread*.66f),Random.rotation);
            float s=Random.Range(.11f,.30f);
            chip.view.localScale=new Vector3(s,s*Random.Range(.65f,1.6f),s*.8f);
            chip.speed=normal*Random.Range(2f,4.4f)+side*(spread*2.9f)+Vector3.up*Random.Range(-1f,2.7f);
            chip.spin=Random.insideUnitSphere*390f;
            chip.life=Random.Range(2.25f,3.8f);
            chip.bounces=0;
            chip.view.gameObject.SetActive(true);
        }
    }

    void Update()
    {
        float dt=Mathf.Min(.04f,Time.deltaTime);
        if (dt<=0f || scarMesh==null) return;
        foreach (Fragment chip in fragments)
        {
            if (chip == null || !chip.view || !chip.view.gameObject.activeSelf) continue;
            chip.life-=dt;
            if (chip.life<=0f || chip.view.position.y<-.6f)
            {
                chip.view.gameObject.SetActive(false);
                continue;
            }
            chip.speed+=Vector3.down*(14f*dt);
            Vector3 start=chip.view.position, delta=chip.speed*dt;
            if (Physics.Raycast(start,delta.normalized,out var hit,delta.magnitude+.06f,Walls,QueryTriggerInteraction.Ignore))
            {
                chip.view.position=hit.point+hit.normal*.071f;
                chip.speed=Vector3.Reflect(chip.speed,hit.normal)*.42f;
                if (++chip.bounces>=3) chip.life=Mathf.Min(chip.life,.23f);
            }
            else chip.view.position=start+delta;
            chip.view.Rotate(chip.spin*dt);
        }
    }

    internal static void Reset()
    {
        if (!active || active.scarMesh==null) return;
        foreach (Scar scar in active.scars) scar.view.gameObject.SetActive(false);
        foreach (Fragment debris in active.fragments) debris.view.gameObject.SetActive(false);
        active.scarIndex=active.fragmentIndex=0;
        active.nextHit=0f;
    }

    internal static bool Verify()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_CITY_DAMAGE_FAIL "+issue);
            return false;
        }
        if (!active || active.scarMesh==null) return Fail("missing damage pool");
        Vector3 probe=new Vector3(24.5f,19f,47f);
        Physics.SyncTransforms();
        if (!Physics.Raycast(probe,Vector3.left,out var hit,18f,Walls,QueryTriggerInteraction.Ignore) ||
            !active.Wall(hit)) return Fail("east avenue facade not in reach");
        try
        {
            Reset();
            if (!active.Mark(hit,.85f,true) || !active.scars[0].view.gameObject.activeSelf ||
                !active.fragments[0].view.gameObject.activeSelf) return Fail("no fracture or debris");
            if (active.Mark(hit,1f)) return Fail("repeat impact was not rate limited");
            if (!Physics.Raycast(probe,Vector3.left,out var after,18f,Walls,QueryTriggerInteraction.Ignore) ||
                after.collider!=hit.collider || Mathf.Abs(after.distance-hit.distance)>.001f)
                return Fail("collision changed after an impact");
            for(int i=1;i<=ScarLimit+2;i++) active.Mark(hit,.8f,true);
            if (active.scarIndex!=1 || active.fragmentIndex!=(ScarLimit+3)*7)
                return Fail("overlapping impacts were not combined or debris was not pooled");
        }
        finally { Reset(); }
        Debug.Log("SKYLINE_CITY_DAMAGE_OK facade, persistent geometry, pooled debris, unchanged anchors");
        return true;
    }

    void OnDestroy()
    {
        if (active==this) active=null;
        if (scarMesh) Destroy(scarMesh);
        if (skin!=null) foreach(Material material in skin) if (material) Destroy(material);
    }
}
