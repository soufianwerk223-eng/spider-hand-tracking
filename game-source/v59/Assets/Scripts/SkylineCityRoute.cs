using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Mark real swing surfaces around the avenues without adding physics objects.
internal static class SkylineCityRoute
{
    const int Walls = 1 << 8;
    const float Range = 73f;
    const float CatchAngle = 9f;
    const float WallGap = .24f;

    struct Stop
    {
        public BoxCollider wall;
        public Vector3 point, normal;
        public int lane, side, row;
    }

    sealed class SignMesh
    {
        readonly List<Vector3> vertices = new();
        readonly List<int> triangles = new();

        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int n=vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
        }

        public void TwoSidedQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            Quad(a,b,c,d);
            Quad(d,c,b,a);
        }

        public void Rect(Vector3 center,Vector3 right,Vector3 up,float width,float height)
        {
            Vector3 x=right*(width*.5f),y=up*(height*.5f);
            Quad(center-x-y,center+x-y,center+x+y,center-x+y);
        }

        public void Show(Transform parent,string title,Color color,Shader shader)
        {
            if (vertices.Count==0 || !shader) return;
            var mesh=new Mesh {name=title};
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles,0);
            mesh.UploadMeshData(true);
            var view=new GameObject(title);
            view.transform.SetParent(parent,false);
            view.AddComponent<MeshFilter>().sharedMesh=mesh;
            var display=view.AddComponent<MeshRenderer>();
            display.sharedMaterial=new Material(shader) {name=title,color=color};
            display.shadowCastingMode=ShadowCastingMode.Off;
            display.receiveShadows=false;
        }
    }

    static readonly List<Stop> stops = new();
    static GameObject city;
    internal static int Count => city ? stops.Count : 0;

    static BoxCollider FindBlock(BoxCollider[] walls,float x,float z)
    {
        BoxCollider best=null;
        float score=12f;
        foreach (var wall in walls)
        {
            Bounds b=wall.bounds;
            if (b.size.y<16f || b.size.x<17f || b.size.z<17f) continue;
            float offset=Vector2.Distance(new Vector2(b.center.x,b.center.z),new Vector2(x,z));
            if (offset>=score) continue;
            score=offset;
            best=wall;
        }
        return best;
    }

    static void AddStop(BoxCollider wall, Vector3 normal, float across, int lane, int side, int row, float lowerFromRoof=5f)
    {
        if (!wall) return;
        Bounds bounds=wall.bounds;
        if (bounds.max.y<26f) return;
        Vector3 p=bounds.center;
        p.y=bounds.max.y-lowerFromRoof;
        if (normal.x!=0f)
        {
            p.x+=normal.x*bounds.extents.x;
            p.z+=across*bounds.extents.z;
        }
        else
        {
            p.z+=normal.z*bounds.extents.z;
            p.x+=across*bounds.extents.x;
        }
        stops.Add(new Stop {wall=wall,point=p,normal=normal,lane=lane,side=side,row=row});
    }

    internal static void Build(GameObject root)
    {
        if (root==city) return;
        city=root;
        stops.Clear();
        Physics.SyncTransforms();
        BoxCollider[] walls=root.GetComponents<BoxCollider>();

        // The parallel north south avenues run immediately east and west of the launch roof.
        for(int lane=0;lane<2;lane++)
        {
            int column=lane-1;
            for(int row=-1;row<=4;row++)
            {
                AddStop(FindBlock(walls,column*49f,row*47f),Vector3.right,-.15f,lane,-1,row);
                AddStop(FindBlock(walls,(column+1)*49f,row*47f),Vector3.left,.15f,lane,1,row);
            }
        }

        // Two cross streets connect the avenues without depending on park trees or signs.
        for(int lane=2;lane<4;lane++)
        {
            int row=lane-2;
            for(int column=-3;column<=3;column++)
            {
                AddStop(FindBlock(walls,column*49f,row*47f),Vector3.forward,-.17f,lane,-1,column,6.6f);
                AddStop(FindBlock(walls,column*49f,(row+1)*47f),Vector3.back,.17f,lane,1,column,6.6f);
            }
        }

        // The paired targets at the spawn face are lower and cue which side to swing around.
        BoxCollider facing=FindBlock(walls,0f,47f);
        AddStop(facing,Vector3.back,-.75f,4,-1,0,18f);
        AddStop(facing,Vector3.back,.75f,4,1,0,18f);

        var dark=new SignMesh();
        var amber=new SignMesh();
        var teal=new SignMesh();
        foreach (Stop stop in stops)
        {
            Vector3 point=stop.point+stop.normal*WallGap;
            Vector3 right=Vector3.Cross(Vector3.up,stop.normal);
            Vector3 up=Vector3.up;
            bool launch=stop.lane==4;
            float x=launch ? 1.22f : .89f;
            float y=launch ? .96f : .72f;
            dark.Rect(point,right,up,x*2.07f,y*2.11f);
            point+=stop.normal*.025f;
            var shape=stop.side<0 ? amber : teal;
            for (int h=-1;h<=1;h+=2)
            for (int v=-1;v<=1;v+=2)
            {
                shape.Rect(point+right*(h*(x-.25f))+up*(v*y),right,up,.50f,.115f);
                shape.Rect(point+right*(h*x)+up*(v*(y-.18f)),right,up,.115f,.37f);
            }
            if (launch)
            {
                Vector3 outward=-stop.side*right;
                Vector3 tip=point+outward*.57f, elbow=point+outward*.10f;
                shape.TwoSidedQuad(tip,elbow+up*.44f,elbow+up*.21f,tip-outward*.22f);
                shape.TwoSidedQuad(tip-outward*.22f,elbow-up*.21f,elbow-up*.44f,tip);
                shape.Rect(point-outward*.25f,right,up,.64f,.115f);
            }
            else shape.Rect(point,right,up,.37f,.14f);
        }

        // Roof edge stripes lead to left and right targets without blocking either jump lane.
        for(int side=-1;side<=1;side+=2)
        {
            var shape=side<0 ? amber : teal;
            for(int n=0;n<3;n++)
            {
                float z=10.4f+n*.57f, x=side*(.81f+n*.34f);
                Vector3 p=new(x,32.031f,z);
                shape.Quad(p+new Vector3(-.25f,0,-.17f),p+new Vector3(-.25f,0,-.07f),
                    p+new Vector3(.00f,0,.22f),p+new Vector3(.00f,0,.07f));
                shape.Quad(p+new Vector3(.00f,0,.07f),p+new Vector3(.00f,0,.22f),
                    p+new Vector3(.25f,0,-.07f),p+new Vector3(.25f,0,-.17f));
            }
        }
        var shader=Shader.Find("Unlit/Color");
        dark.Show(root.transform,"Swing route panels",new Color(.060f,.094f,.13f),shader);
        amber.Show(root.transform,"Swing route west markers",new Color(1f,.66f,.19f),shader);
        teal.Show(root.transform,"Swing route east markers",new Color(.22f,.83f,.88f),shader);
    }

    static bool SurfaceFrom(Vector3 start, Stop candidate, out RaycastHit chosen)
    {
        Vector3 delta=candidate.point-start;
        chosen=default;
        if (Vector3.Dot(delta,candidate.normal)>=-.35f) return false;
        return Physics.Raycast(start,delta.normalized,out chosen,delta.magnitude+.20f,Walls,QueryTriggerInteraction.Ignore) &&
            chosen.collider==candidate.wall && (chosen.point-candidate.point).sqrMagnitude<.36f;
    }

    internal static bool TryAssist(Vector3 start,Vector3 aim,float minHeight,out RaycastHit chosen)
    {
        chosen=default;
        if (Count==0 || aim.sqrMagnitude<.5f || aim.normalized.y<-.12f) return false;
        aim.Normalize();
        float best=Mathf.Cos(CatchAngle*Mathf.Deg2Rad);
        bool found=false;
        foreach (Stop stop in stops)
        {
            if (!stop.wall || stop.point.y<=minHeight) continue;
            Vector3 delta=stop.point-start;
            float l=delta.magnitude;
            if (l<5f || l>Range) continue;
            float similarity=Vector3.Dot(delta/l,aim);
            if (similarity<=best || !SurfaceFrom(start,stop,out var surface)) continue;
            best=similarity;
            chosen=surface;
            found=true;
        }
        return found;
    }

    static bool CheckLeg(int row,int side,Vector3 feet,out RaycastHit hit)
    {
        hit=default;
        Vector3 start=feet+Vector3.up*1.30f;
        foreach (Stop stop in stops)
        {
            if (stop.lane!=1 || stop.side!=side || stop.row!=row) continue;
            Vector3 aim=(stop.point-start).normalized;
            if (!SurfaceFrom(start,stop,out _) || !SkylineWeb.TryShotAnchor(start,aim,feet,out hit)) continue;
            if (hit.collider==stop.wall && (hit.point-stop.point).sqrMagnitude<.36f) return true;
        }
        return false;
    }

    internal static bool Verify()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_CITY_ROUTES_FAIL "+issue);
            return false;
        }
        if (Count<30) return Fail("missing route markers");
        var launch=new Vector3(0f,32f,0f);
        int startTargets=0;
        foreach (Stop stop in stops)
        {
            if (stop.lane!=4) continue;
            if (!SurfaceFrom(launch+Vector3.up*1.5f,stop,out _))
                return Fail("launch marker is not reachable");
            startTargets++;
        }
        if (startTargets!=2) return Fail("expected two launch targets");
        var a=new Vector3(24.5f,31f,-17f);
        var b=new Vector3(24.5f,28f,27f);
        if (!CheckLeg(0,1,a,out var first) || !CheckLeg(1,-1,b,out var second) || first.collider==second.collider)
            return Fail("could not attach to alternating walls along the east avenue");
        if (Physics.CapsuleCast(a+Vector3.up*.39f,a+Vector3.up*1.35f,.34f,
                (b-a).normalized,out var blocker,Vector3.Distance(a,b),Walls,QueryTriggerInteraction.Ignore))
            return Fail("body lane blocked by "+blocker.collider.name);
        var testOrigin=a+Vector3.up*1.30f;
        var nearAim=Quaternion.AngleAxis(4f,Vector3.up)*(first.point-testOrigin).normalized;
        if (!TryAssist(testOrigin,nearAim,a.y+3f,out var spotted) || spotted.collider!=first.collider)
            return Fail("near-miss assist did not return visible geometry");
        if (TryAssist(a,Vector3.down,a.y+3f,out _))
            return Fail("assist incorrectly redirected a shot pointed at the street");
        Debug.Log("SKYLINE_CITY_ROUTES_OK "+Count+" marked surfaces, two visible launch targets, left-right attach and clear capsule lane");
        return true;
    }
}

