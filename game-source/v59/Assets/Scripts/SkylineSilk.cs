using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Three thin ribbons make up the silk. The wall splash is a single mesh.
public sealed class SkylineSilk : MonoBehaviour
{
    const int Samples = 49;
    const int Rays = 8;
    const int Rows = 3;
    const float RecoilSeconds = .15f;
    const float SplashLife = .28f;
    readonly LineRenderer[] strands = new LineRenderer[3];
    readonly Vector3[][] points = { new Vector3[Samples], new Vector3[Samples], new Vector3[Samples] };
    static readonly AnimationCurve CoreShape = new(
        new Keyframe(0f,.26f), new Keyframe(.075f,.70f), new Keyframe(.30f,1f),
        new Keyframe(.77f,.80f), new Keyframe(.96f,.55f), new Keyframe(1f,.32f));
    static readonly AnimationCurve FiberShape = new(
        new Keyframe(0f,.12f), new Keyframe(.075f,.79f), new Keyframe(.43f,1f),
        new Keyframe(.89f,.69f), new Keyframe(1f,.12f));
    readonly Vector3[,] knots = new Vector3[Rows,Rays];
    readonly bool[,] onWall = new bool[Rows,Rays];
    readonly List<Vector3> splashVertices = new();
    readonly List<int> splashIndices = new();
    MeshRenderer splashRenderer;
    Mesh splashMesh;
    Vector3 wrist, tip;
    float firedAt, attachedAt = -10f, detachedAt = -10f;
    bool active, recoiling;

    public static SkylineSilk Create(string label,Material material)
    {
        var silk = new GameObject(label).AddComponent<SkylineSilk>();
        silk.Setup(material);
        return silk;
    }

    void Setup(Material material)
    {
        var colors = new[] {
            new Color(1f,.979f,.925f), new Color(.78f,.79f,.76f), new Color(.99f,.993f,.976f)
        };
        var tint = new MaterialPropertyBlock();
        for (int i=0;i<strands.Length;i++)
        {
            var obj = new GameObject("Silk "+i);
            obj.transform.SetParent(transform,false);
            var line = strands[i] = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = material;
            tint.SetColor("_Color",colors[i]);
            line.SetPropertyBlock(tint);
            line.positionCount = Samples;
            line.widthCurve = i==0 ? CoreShape : FiberShape;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
        }

        var wall = new GameObject("Wall silk");
        wall.transform.SetParent(transform,false);
        splashMesh = new Mesh { name = "Wall silk geometry" };
        wall.AddComponent<MeshFilter>().sharedMesh = splashMesh;
        splashRenderer = wall.AddComponent<MeshRenderer>();
        splashRenderer.sharedMaterial = material;
        tint.SetColor("_Color",new Color(1f,.956f,.857f));
        splashRenderer.SetPropertyBlock(tint);
        splashRenderer.shadowCastingMode = ShadowCastingMode.Off;
        splashRenderer.receiveShadows = false;
        splashRenderer.enabled = false;
    }

    public void Begin(Vector3 origin)
    {
        wrist = tip = origin;
        firedAt = Time.time;
        attachedAt = detachedAt = -10f;
        splashRenderer.enabled = false;
        active = true;
        recoiling = false;
        ShowStrands(false);
    }

    public void Draw(Vector3 from,Vector3 to,float sag,float tension)
    {
        wrist = from;
        tip = to;
        DrawSilk(from,to,sag,tension,1f);
    }

    void DrawSilk(Vector3 from,Vector3 to,float sag,float tension,float strength)
    {
        Vector3 chord = to-from;
        float range = chord.magnitude;
        if (range < .10f) { ShowStrands(false); return; }
        ShowStrands(true);
        Vector3 along = chord/range;
        Vector3 across = Vector3.Cross(along,Vector3.up).normalized;
        if (across.sqrMagnitude < .01f) across = Vector3.right;
        Vector3 upright = Vector3.Cross(across,along).normalized;
        float contactAge = Time.time-attachedAt;
        float takeup = 1f-Mathf.Clamp01(contactAge/.30f);
        float turns = Mathf.Clamp(range*.23f+3f,4f,11f);
        float width = Mathf.Clamp(.010f+range*.00050f,.015f,.046f);
        float coil = width*Mathf.Lerp(1.19f,.76f,tension);
        float shotAge = Time.time-firedAt;
        float trailing = attachedAt < 0f ? 1f-Mathf.Clamp01(shotAge/.23f) : 0f;
        strands[0].widthMultiplier = width*strength;
        strands[1].widthMultiplier = width*.36f*strength;
        strands[2].widthMultiplier = width*.29f*strength;

        for (int i=0;i<Samples;i++)
        {
            float t = i/(Samples-1f);
            float taper = i == 0 || i == Samples-1 ? 0f : Mathf.Sin(t*Mathf.PI);
            float phase = t*2f*Mathf.PI*turns + Mathf.Sin(t*19f)*.32f;
            float wave = Mathf.Sin((1f-t)*17f - contactAge*42f)*taper*takeup*.085f;
            float castingWave = Mathf.Sin(t*19f-shotAge*49f)*trailing*.080f*taper;
            Vector3 p = from + chord*t - Vector3.up*(taper*sag) + across*(wave+castingWave);
            float edge = Mathf.Min(1f,taper*4f);
            // The thread swells in uneven bundles; two fine fibers peel away and braid back in.
            float bunch = .74f + .26f*Mathf.Cos(t*37f+.5f)*Mathf.Cos(t*37f+.5f);
            float split = Mathf.Pow(Mathf.Max(0f,Mathf.Sin(t*29f+.3f)),6f);
            Vector3 twist = (across*Mathf.Cos(phase)+upright*Mathf.Sin(phase))*edge*coil;
            points[0][i] = p;
            points[1][i] = p + twist*(bunch+split*.76f);
            points[2][i] = p - twist*(bunch+(1f-split)*.26f);
        }
        for (int i=0;i<strands.Length;i++) strands[i].SetPositions(points[i]);
    }

    public void Catch(RaycastHit hit)
    {
        if (!hit.collider) return;
        attachedAt = Time.time;
        Vector3 normal = hit.normal;
        Vector3 across = Vector3.Cross(normal,Vector3.up).normalized;
        if (across.sqrMagnitude < .01f) across = Vector3.right;
        Vector3 up = Vector3.Cross(across,normal);
        float radius = Mathf.Clamp(Vector3.Distance(wrist,hit.point)*.034f,.44f,1.45f);
        Transform wall = splashRenderer.transform;
        wall.SetPositionAndRotation(hit.point+normal*.037f,Quaternion.LookRotation(normal,up));
        wall.localScale = Vector3.one;
        // Clip the spread at facade corners so it doesn't float off the receiver.
        for (int i=0;i<Rays;i++)
        {
            float angle = i*2f*Mathf.PI/Rays + Mathf.Sin(i*2.7f)*.10f;
            Vector3 ray = across*Mathf.Cos(angle)+up*Mathf.Sin(angle);
            float span = radius*(.75f+.25f*Mathf.Abs(Mathf.Cos(i*2.13f)));
            for (int row=0;row<Rows;row++)
            {
                Vector3 p = hit.point+ray*(span*(.32f+row*.34f));
                onWall[row,i] = hit.collider.Raycast(new Ray(p+normal*.12f,-normal),out var clipped,.24f);
                knots[row,i] = onWall[row,i] ? wall.InverseTransformPoint(clipped.point+normal*.037f) : Vector3.zero;
            }
        }

        splashVertices.Clear();
        splashIndices.Clear();
        for (int i=0;i<Rays;i++)
        {
            for (int row=Rows-1;row>=0;row--)
            {
                if (!onWall[row,i]) continue;
                Stroke(Vector3.zero,knots[row,i],.037f);
                break;
            }
            int next = (i+1)%Rays;
            for (int row=0;row<Rows;row++)
            {
                if (!onWall[row,i] || !onWall[row,next]) continue;
                Vector3 a = knots[row,i], b = knots[row,next];
                Vector3 middle = (a+b)*.44f;
                Stroke(a,middle,.026f);
                Stroke(middle,b,.026f);
            }
        }

        splashMesh.Clear();
        splashMesh.SetVertices(splashVertices);
        splashMesh.SetTriangles(splashIndices,0);
        wall.localScale = Vector3.one*.35f;
        splashRenderer.enabled = splashIndices.Count > 0;
    }

    void Stroke(Vector3 a,Vector3 b,float width)
    {
        Vector3 side = Vector3.Cross(Vector3.forward,b-a).normalized * (width*.5f);
        int n = splashVertices.Count;
        splashVertices.Add(a-side);
        splashVertices.Add(a+side);
        splashVertices.Add(b+side);
        splashVertices.Add(b-side);
        // The procedural material is single-sided. Winding faces away from the building.
        splashIndices.Add(n); splashIndices.Add(n+2); splashIndices.Add(n+1);
        splashIndices.Add(n); splashIndices.Add(n+3); splashIndices.Add(n+2);
    }

    public void Release()
    {
        if (!active) return;
        active = false;
        recoiling = (tip-wrist).sqrMagnitude > .025f;
        detachedAt = Time.time;
        if (!recoiling) ShowStrands(false);
    }

    void LateUpdate()
    {
        if (recoiling)
        {
            float t = (Time.time-detachedAt)/RecoilSeconds;
            if (t >= 1f)
            {
                recoiling = false;
                ShowStrands(false);
            }
            else
            {
                // Both loose ends curl back while the ribbon goes thin.
                float eased = 1f-(1f-t)*(1f-t);
                DrawSilk(Vector3.Lerp(wrist,tip,.36f*eased),
                    Vector3.Lerp(tip,wrist,.51f*eased),.50f+eased*.28f,.1f,1f-t*.92f);
            }
        }

        if (!splashRenderer.enabled) return;
        float grow = Mathf.Clamp01((Time.time-attachedAt)/.095f);
        float shrink = active ? 1f : 1f - Mathf.Clamp01((Time.time-detachedAt)/SplashLife);
        splashRenderer.transform.localScale = Vector3.one * (Mathf.Lerp(.35f,1f,grow)*shrink);
        if (shrink <= 0f) splashRenderer.enabled = false;
    }

    void ShowStrands(bool show)
    {
        foreach (var line in strands)
            if (line.enabled != show) line.enabled = show;
    }

    void OnDestroy()
    {
        if (splashMesh) Destroy(splashMesh);
    }
}
