using UnityEngine;
using UnityEngine.Rendering;

// What you see from inside: the fabric is dragged down over your eyes, the eye holes open,
// and a thin frame stays at the edge of your view while the mask is on.
public sealed class SkylineMaskVisor
{
    const float Radius = .6f;
    readonly Renderer full, rim;
    readonly MaterialPropertyBlock block = new();
    float cover, open;
    bool wearing, reduced;
    public bool FullObstruction => full.enabled;

    public void SetReduced(bool soft)
    {
        reduced=soft;
        if (soft && wearing) open=1f;
        Apply();
    }
    public float Cover => cover;
    public float Open => open;

    public SkylineMaskVisor(Transform head)
    {
        var shader = Resources.Load<Shader>("SkylineMaskVisor");
        if (!shader) throw new System.Exception("The mask visor shader is missing");
        var material = new Material(shader);
        full = Dome(head,"Mask visor | pulling on",material,0f);
        rim = Dome(head,"Mask visor | frame",material,31f);
        Apply();
    }

    static Renderer Dome(Transform head, string name, Material material, float hole)
    {
        const int around = 48, out_ = 20;
        var verts = new Vector3[(around+1)*(out_+1)];
        var tris = new int[around*out_*6];
        for (int j=0;j<=out_;j++)
        for (int i=0;i<=around;i++)
        {
            float away = Mathf.Lerp(hole,115f,j/(float)out_)*Mathf.Deg2Rad;
            float roll = i/(float)around*Mathf.PI*2f;
            verts[j*(around+1)+i] = new Vector3(Mathf.Sin(away)*Mathf.Cos(roll),Mathf.Sin(away)*Mathf.Sin(roll),
                                                Mathf.Cos(away))*Radius;
        }
        int t = 0;
        for (int j=0;j<out_;j++)
        for (int i=0;i<around;i++)
        {
            int a = j*(around+1)+i, b = a+around+1;
            tris[t++] = a; tris[t++] = b; tris[t++] = a+1;
            tris[t++] = a+1; tris[t++] = b; tris[t++] = b+1;
        }
        var mesh = new Mesh { name = name, vertices = verts, triangles = tris };
        mesh.bounds = new Bounds(Vector3.zero,Vector3.one*Radius*2f);
        var go = new GameObject(name);
        go.transform.SetParent(head,false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    public void Wear(bool on)
    {
        if (on && !wearing) { cover = 0f; open = reduced ? 1f : 0f; }
        wearing = on;
        Apply();
    }

    public void Step(float dt)
    {
        if (reduced)
        {
            cover = Mathf.MoveTowards(cover,wearing ? 1f : 0f,dt/.14f);
            open=1f;
        }
        else if (wearing)
        {
            // pulled down, a short moment in the dark, then the eye holes line up
            if (cover < 1f) cover = Mathf.Min(1f,cover + dt/.34f);
            else if (open < 1f) open = Mathf.Min(1f,open + dt/(open < .02f ? 1.1f : .72f));
        }
        else cover = Mathf.Max(0f,cover - dt/.28f);
        Apply();
    }

    void Apply()
    {
        bool visible = cover > .001f;
        bool settled = wearing && cover >= 1f && open >= 1f;
        full.enabled = visible && !settled && !reduced;
        rim.enabled = visible && (settled || reduced);
        if (!visible) return;
        block.SetFloat("_Strength",reduced ? Mathf.SmoothStep(0f,1f,cover)*.55f : 1f);
        block.SetFloat("_Cover",Mathf.SmoothStep(0f,1f,cover));
        block.SetFloat("_Open",Mathf.SmoothStep(0f,1f,open));
        full.SetPropertyBlock(block);
        rim.SetPropertyBlock(block);
    }
}
