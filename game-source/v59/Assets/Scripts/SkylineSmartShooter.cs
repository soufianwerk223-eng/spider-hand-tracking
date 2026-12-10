using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// The Blender file supplies the prop and all 24 fill shapes. Unity only chooses
// which state to display from the wrist's actual number of shots.
internal sealed class SkylineSmartShooter
{
    const int Capacity = 24;
    const int GlassSlot = 9;
    static readonly Color32[] palette =
    {
        new(45,50,59,255), new(30,36,45,255), new(151,34,32,255),
        new(25,33,45,255), new(49,62,81,255), new(75,90,104,255),
        new(16,21,30,255), new(37,43,54,255), new(57,60,67,255),
        new(139,192,223,255), new(37,114,200,255), new(61,151,234,255),
        new(133,198,251,255), new(21,27,34,255)
    };
    static readonly int shine = Shader.PropertyToID("_Indicator");
    static readonly Color green = new(.04f,1f,.19f,1f);
    static readonly Color amber = new(1f,.43f,.04f,1f);
    static readonly Color red = new(1f,.065f,.045f,1f);
    static Material surface, glass;
    readonly MeshRenderer[] dots = new MeshRenderer[4];
    readonly Mesh[] fillShapes = new Mesh[Capacity + 1];
    readonly MaterialPropertyBlock dotColor = new();
    readonly MeshFilter fill;

    public readonly GameObject Model;
    public readonly Transform Emitter, Refill, Vial;
    public Vector3 StrapCentre => Vector3.zero;
    internal int DisplayedCharges { get; private set; } = -1;
    internal int VisibleDots { get; private set; }
    internal float VisibleFillHeight => fill.sharedMesh ? fill.sharedMesh.bounds.size.y : 0f;

    public static SkylineSmartShooter Create(int side, Transform parent = null)
    {
        string hand = side == 0 ? "Left" : "Right";
        TextAsset data = Resources.Load<TextAsset>("Vesper/Smart" + hand);
        if (!data) throw new InvalidOperationException("Missing baked Vesper Smart " + hand + " prop.");
        using var buffer = new MemoryStream(data.bytes, false);
        using var reader = new BinaryReader(buffer);
        if (reader.ReadUInt32() != 0x32534556) throw new InvalidDataException("Invalid Smart prop format.");
        return new SkylineSmartShooter(hand, parent, reader);
    }

    SkylineSmartShooter(string side, Transform parent, BinaryReader reader)
    {
        if (!surface) surface = new Material(FindShader("Skyline/Vesper Surface"));
        if (!glass) glass = new Material(FindShader("Skyline/Vesper Glass"));

        Model = new GameObject("Smart " + side);
        Model.transform.SetParent(parent, false);
        Emitter = Child(Model.transform, "WebOrigin", ReadVector(reader));
        Vial = Child(Model.transform, "Removable Vial", ReadVector(reader));
        Refill = Child(Model.transform, "Refill Latch", new Vector3(.0064f,.0384f,-.0234f));

        var shell = ReadMeshes(reader, side + " smart shell");
        Attach(Model.transform, "Shell and Strap", shell.solid, surface);
        var vial = ReadMeshes(reader, side + " smart vial");
        Attach(Vial, "Cap and Ferrule", vial.solid, surface);
        Attach(Vial, "Clear Vial", vial.clear, glass);
        for (int i=0; i<dots.Length; i++)
        {
            var dot = ReadMeshes(reader, side + " dot " + (i+1));
            dots[i] = Attach(Model.transform, "Charge Dot " + (i+1), dot.solid, surface).GetComponent<MeshRenderer>();
        }

        fill = Attach(Vial, "Web Fluid", null, surface);
        for (int shots=1; shots<=Capacity; shots++)
            fillShapes[shots] = ReadMeshes(reader, side + " fill " + shots).solid;
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Unexpected trailing Smart mesh data.");

        SetCharges(Capacity);
    }

    public void SetCharges(int shots)
    {
        int count = Mathf.Clamp(shots,0,Capacity);
        if (count == DisplayedCharges) return;
        DisplayedCharges = count;
        fill.sharedMesh = fillShapes[count];
        fill.gameObject.SetActive(count > 0);
        VisibleDots = Mathf.Max(1,(count+5)/6);
        Color color = count >= 13 ? green : count >= 7 ? amber : red;
        for (int i=0; i<dots.Length; i++)
        {
            dotColor.SetColor(shine, i < VisibleDots ? color : Color.clear);
            dots[i].SetPropertyBlock(dotColor);
        }
    }

    static Shader FindShader(string name)
    {
        Shader result = Shader.Find(name);
        if (!result) throw new InvalidOperationException("Missing Smart prop shader: " + name);
        return result;
    }

    static Transform Child(Transform parent, string name, Vector3 local)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = local;
        return t;
    }

    static MeshFilter Attach(Transform parent, string name, Mesh mesh, Material material)
    {
        GameObject part = Child(parent, name, Vector3.zero).gameObject;
        var filter = part.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return filter;
    }

    static Vector3 ReadVector(BinaryReader reader) =>
        new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());

    static (Mesh solid, Mesh clear) ReadMeshes(BinaryReader reader, string name)
    {
        var solid = new Geometry();
        var clear = new Geometry();
        int groups = reader.ReadInt32();
        for (int group=0; group<groups; group++)
        {
            int slot = reader.ReadInt32();
            int vertices = reader.ReadInt32(), indices = reader.ReadInt32();
            var mesh = slot == GlassSlot ? clear : solid;
            int first = mesh.points.Count;
            for (int i=0; i<vertices; i++)
            {
                mesh.points.Add(ReadVector(reader));
                mesh.normals.Add(ReadVector(reader));
                mesh.colors.Add(palette[slot]);
            }
            for (int i=0; i<indices; i++)
                mesh.triangles.Add(first+reader.ReadInt32());
        }
        return (solid.Build(name),clear.Build(name + " glass"));
    }

    sealed class Geometry
    {
        public readonly List<Vector3> points = new(), normals = new();
        public readonly List<Color32> colors = new();
        public readonly List<int> triangles = new();

        public Mesh Build(string name)
        {
            if (points.Count == 0) return null;
            var mesh = new Mesh { name = name };
            if (points.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}