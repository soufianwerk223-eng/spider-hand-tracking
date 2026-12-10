using UnityEngine;
using UnityEngine.Rendering;

// Preview only: these lines never create colliders or change where a web attaches.
public sealed class SkylineWebAim
{
    const int DashCount = 8;
    const int RingPoints = 24;
    readonly LineRenderer[] dashes = new LineRenderer[DashCount];
    readonly LineRenderer ring;
    float fade = 1f;
    int ringStyle;
    readonly MaterialPropertyBlock ringTint = new();
    public Vector3 Target { get; private set; }
    public bool Visible => ring.enabled;

    public SkylineWebAim(string name, Material webMaterial)
    {
        Transform root = new GameObject(name).transform;
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_Color", new Color(.32f,.75f,.91f));
        for (int i=0;i<DashCount;i++)
            dashes[i] = MakeLine(root,"Dash "+i,webMaterial,tint,2,false);
        tint.SetColor("_Color",new Color(.38f,.92f,1f));
        ring = MakeLine(root,"Anchor outline",webMaterial,tint,RingPoints,true);
    }

    static LineRenderer MakeLine(Transform root,string label,Material material,
        MaterialPropertyBlock tint,int points,bool loop)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.transform.SetParent(root,false);
        line.sharedMaterial = material;
        line.SetPropertyBlock(tint);
        line.useWorldSpace = true;
        line.positionCount = points;
        line.loop = loop;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    public bool Show(Vector3 origin,Vector3 aim,Vector3 body,bool allowRing=true)
    {
        if (aim.sqrMagnitude < .0001f || !SkylineWeb.TryShotAnchor(origin,aim,body,out var wall,allowRing))
        {
            Hide();
            return false;
        }

        fade = 1f;
        Target = wall.point;
        float range = Vector3.Distance(origin,Target);
        float start = Mathf.Clamp(.20f/range,.01f,.10f);
        float step = (.96f-start)/DashCount;
        for (int i=0;i<DashCount;i++)
        {
            float t = start+i*step;
            LineRenderer dash = dashes[i];
            dash.widthMultiplier = Mathf.Clamp(range*.00062f,.010f,.042f);
            dash.SetPosition(0,PointOnGuide(origin,Target,t));
            dash.SetPosition(1,PointOnGuide(origin,Target,t+step*.48f));
            dash.enabled = true;
        }

        DrawRing(wall,range,0);
        return true;
    }

    public void ShowPellet(Vector3 origin, RaycastHit hit)
    {
        fade = 1f;
        Target = hit.point;
        foreach (var dash in dashes) dash.enabled = false;
        DrawRing(hit,Vector3.Distance(origin,Target),1);
    }

    public void ShowGround(Vector3 origin,RaycastHit hit,float charge,bool ready)
    {
        fade = 1f;
        Target = hit.point;
        foreach (var dash in dashes) dash.enabled = false;
        DrawRing(hit,Vector3.Distance(origin,Target),ready ? 3 : 2);
        ring.widthMultiplier *= Mathf.Lerp(1f,2f,charge);
    }

    public void ShowDrone(Vector3 origin,Vector3 drone,bool bound)
    {
        fade = 1f;
        Target = drone;
        foreach (var dash in dashes) dash.enabled = false;
        DrawRing((origin-drone).normalized,Vector3.Distance(origin,drone),bound ? 4 : 5);
    }

    void DrawRing(RaycastHit wall,float range,int style) => DrawRing(wall.normal,range,style);

    void DrawRing(Vector3 normal,float range,int style)
    {
        bool pellet = style == 1;
        if (ringStyle != style)
        {
            ringStyle = style;
            Color color = style switch
            {
                1 => new Color(1f,.53f,.12f),
                2 => new Color(.72f,.42f,1f),
                3 => new Color(1f,.92f,.44f),
                4 => new Color(.32f,1f,.58f),
                5 => new Color(1f,.56f,.20f),
                _ => new Color(.38f,.92f,1f)
            };
            ringTint.SetColor("_Color",color);
            ring.SetPropertyBlock(ringTint);
        }
        // Lift the outline slightly off the wall so it doesn't flicker into the surface.
        Vector3 right = Vector3.Cross(normal,Vector3.up).normalized;
        if (right.sqrMagnitude < .5f) right = Vector3.right;
        Vector3 up = Vector3.Cross(right,normal).normalized;
        Vector3 center = Target + normal*.07f;
        float radius = pellet ? Mathf.Clamp(range*.007f,.085f,.47f) : Mathf.Clamp(range*.014f,.20f,1.05f);
        if (style>=4) radius = Mathf.Clamp(range*.015f,.44f,.98f);
        ring.widthMultiplier = Mathf.Clamp(range*.0011f,.024f,.095f);
        for (int i=0;i<RingPoints;i++)
        {
            float angle = i * 2f*Mathf.PI/RingPoints;
            ring.SetPosition(i,center + (right*Mathf.Cos(angle)+up*Mathf.Sin(angle))*radius);
        }
        ring.enabled = true;
    }

    static Vector3 PointOnGuide(Vector3 origin,Vector3 end,float t)
        => Vector3.Lerp(origin,end,t) + Vector3.down*(Mathf.Sin(t*Mathf.PI)*.35f);

    public void Fade(float dt)
    {
        if (!ring.enabled) return;
        float next = Mathf.MoveTowards(fade,0f,dt/.10f);
        if (next <= .001f) { Hide(); return; }
        float scale = next/fade;
        ring.widthMultiplier *= scale;
        foreach (var dash in dashes) dash.widthMultiplier *= scale;
        fade = next;
    }

    public void Hide()
    {
        if (!ring.enabled) return;
        ring.enabled = false;
        Target = default;
        foreach (var dash in dashes) dash.enabled = false;
    }
}
