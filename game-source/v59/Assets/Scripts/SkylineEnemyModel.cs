using System.IO;
using UnityEngine;

// The gunship drone: one painted body mesh, one mesh of green lights, and where its lasers and guns are.
public sealed class SkylineEnemyModel
{
    public readonly Mesh Body, Lights;
    public readonly Material Paint;
    public readonly Vector3[] Emitters, Muzzles;

    public SkylineEnemyModel()
    {
        var data = Resources.Load<TextAsset>("SkylineEnemy/DroneMesh");
        var shader = Resources.Load<Shader>("SkylineEnemy/SkylineEnemyDrone");
        var atlas = Resources.Load<Texture2D>("SkylineEnemy/DroneAtlas");
        if (!data || !shader || !atlas) throw new System.Exception("The enemy drone files are missing");
        Paint = new Material(shader) { mainTexture = atlas };
        using var r = new BinaryReader(new MemoryStream(data.bytes));
        if (new string(r.ReadChars(4)) != "DRN1") throw new System.Exception("Not a drone mesh");
        Body = ReadMesh(r,"Gunship hull");
        Lights = ReadMesh(r,"Gunship lights");
        int emitters = r.ReadInt32(), muzzles = r.ReadInt32();
        Emitters = new Vector3[emitters];
        Muzzles = new Vector3[muzzles];
        for (int i=0;i<emitters;i++) Emitters[i] = Point(r);
        for (int i=0;i<muzzles;i++) Muzzles[i] = Point(r);
    }

    static Vector3 Point(BinaryReader r) => new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

    internal static Mesh ReadMesh(BinaryReader r, string name)
    {
        int count = r.ReadInt32(), indices = r.ReadInt32();
        var verts = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var tris = new int[indices];
        for (int i=0;i<count;i++) verts[i] = Point(r);
        for (int i=0;i<count;i++) normals[i] = Point(r);
        for (int i=0;i<count;i++) uv[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
        for (int i=0;i<indices;i++) tris[i] = r.ReadInt32();
        var mesh = new Mesh { name = name, vertices = verts, normals = normals, uv = uv, triangles = tris };
        mesh.RecalculateBounds();
        return mesh;
    }
}
