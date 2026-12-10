using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// The third pair of shooters. The three-chamber drum turns when the mode changes and the lights take
// the mode's colour. Built by storm_shooter/make_storm.py; the origin is the middle of the wrist band.
internal sealed class SkylineStormShooter
{
    public readonly GameObject Model;
    public readonly Transform Emitter, Drum;
    public Vector3 StrapCentre => Vector3.zero;
    readonly Renderer glow, drumGlow;
    readonly MaterialPropertyBlock tint = new();
    float angle, goal;

    static Material paint;
    internal float DrumAngle => goal;

    public static SkylineStormShooter Create(string side, Material light)
    {
        var data = Resources.Load<TextAsset>("SkylineStorm/StormMesh");
        var atlas = Resources.Load<Texture2D>("SkylineStorm/StormAtlas");
        var shader = Resources.Load<Shader>("SkylineEnemy/SkylineEnemyDrone");
        if (!data || !atlas || !shader) throw new System.Exception("The Storm shooter files are missing");
        if (!paint) paint = new Material(shader) { mainTexture = atlas };
        return new SkylineStormShooter(side,data,light);
    }

    SkylineStormShooter(string side, TextAsset data, Material light)
    {
        using var r = new BinaryReader(new MemoryStream(data.bytes));
        if (new string(r.ReadChars(4)) != "STM1") throw new System.Exception("Not a Storm shooter mesh");
        Vector3 emitter = new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        Vector3 drum = new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        Model = new GameObject("Storm " + side);
        Emitter = Child(Model.transform,"WebOrigin",emitter);
        Drum = Child(Model.transform,"Drum",drum);
        Part(Model.transform,"Housing",SkylineEnemyModel.ReadMesh(r,"Storm housing"),paint);
        Part(Drum,"Chambers",SkylineEnemyModel.ReadMesh(r,"Storm drum"),paint);
        drumGlow = Part(Drum,"Charges",SkylineEnemyModel.ReadMesh(r,"Storm charges"),light);
        glow = Part(Model.transform,"Lights",SkylineEnemyModel.ReadMesh(r,"Storm lights"),light);
        SetColor(new Color(.25f,.76f,1f));
    }

    static Transform Child(Transform parent, string name, Vector3 at)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent,false);
        t.localPosition = at;
        return t;
    }

    static Renderer Part(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = Child(parent,name,Vector3.zero).gameObject;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    public void SetColor(Color color)
    {
        tint.SetColor("_Color",color);
        tint.SetColor("_BaseColor",color);
        tint.SetColor("_EmissionColor",color);
        glow.SetPropertyBlock(tint);
        drumGlow.SetPropertyBlock(tint);
    }

    // one chamber on to the next
    public void Turn() => goal += 120f;

    public void Step(float dt)
    {
        if (angle >= goal) return;
        angle = Mathf.MoveTowards(angle,goal,540f*dt);
        Drum.localRotation = Quaternion.Euler(0f,0f,angle);
    }
}
