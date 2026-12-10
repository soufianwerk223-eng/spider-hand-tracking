using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// The cloth mask: a light render grid carried by a coarse cage of simulated points.
// The eye pieces stay rigid and ride on the points underneath them.
public sealed class SkylineClothData
{
    public int CageCols, CageRows, CageCount;
    public Vector3[] CageRest;
    public float[] Memory;
    public byte[] CageEye;
    public int Cols, Rows;
    public Vector3[] Rest;
    public Vector2[] Uv, CageCoord;
    public float[] EyeWeight;
    public byte[] EyeSide;
    public int[] Triangles;
    public Part Frames, Lenses;
    public Vector3 CageCentre;
    public Mesh RestCloth, RestFrames, RestLenses;

    public sealed class Part
    {
        public Vector3[] Rest, Normal;
        public Vector2[] Uv;
        public byte[] Side;
        public int[] Triangles;
    }

    public SkylineClothData(byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes));
        if (new string(r.ReadChars(4)) != "CLM1") throw new System.Exception("Not a cloth mask file");
        CageCols = r.ReadInt32(); CageRows = r.ReadInt32(); CageCount = r.ReadInt32();
        CageRest = Vectors(r,CageCount);
        Memory = Floats(r,CageCount);
        CageEye = r.ReadBytes(CageCount);
        Cols = r.ReadInt32(); Rows = r.ReadInt32();
        int count = r.ReadInt32(), indices = r.ReadInt32();
        Rest = Vectors(r,count);
        Uv = Pairs(r,count);
        CageCoord = Pairs(r,count);
        EyeWeight = Floats(r,count);
        EyeSide = r.ReadBytes(count);
        Triangles = Ints(r,indices);
        Frames = ReadPart(r);
        Lenses = ReadPart(r);
        foreach (var p in CageRest) CageCentre += p / CageCount;

        var normals = new Vector3[count];
        var tangents = new Vector4[count];
        Shade(Rest,normals,tangents);
        RestCloth = new Mesh { name = "Cloth mask" };
        RestCloth.vertices = Rest;
        RestCloth.normals = normals;
        RestCloth.tangents = tangents;
        RestCloth.uv = Uv;
        RestCloth.triangles = Triangles;
        RestCloth.RecalculateBounds();
        RestFrames = PartMesh(Frames,"Eye frames");
        RestLenses = PartMesh(Lenses,"Eye lenses");
    }

    static Part ReadPart(BinaryReader r)
    {
        int count = r.ReadInt32(), indices = r.ReadInt32();
        return new Part { Rest = Vectors(r,count), Normal = Vectors(r,count), Uv = Pairs(r,count),
                          Side = r.ReadBytes(count), Triangles = Ints(r,indices) };
    }

    static float[] Floats(BinaryReader r, int n)
    {
        var a = new float[n];
        for (int i=0;i<n;i++) a[i] = r.ReadSingle();
        return a;
    }
    static int[] Ints(BinaryReader r, int n)
    {
        var a = new int[n];
        for (int i=0;i<n;i++) a[i] = r.ReadInt32();
        return a;
    }
    static Vector2[] Pairs(BinaryReader r, int n)
    {
        var a = new Vector2[n];
        for (int i=0;i<n;i++) a[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
        return a;
    }
    static Vector3[] Vectors(BinaryReader r, int n)
    {
        var a = new Vector3[n];
        for (int i=0;i<n;i++) a[i] = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        return a;
    }

    static Mesh PartMesh(Part part, string name)
    {
        var m = new Mesh { name = name };
        m.vertices = part.Rest;
        m.normals = part.Normal;
        m.uv = part.Uv;
        m.triangles = part.Triangles;
        m.RecalculateBounds();
        return m;
    }

    // Normals and tangents straight from the grid, so the seam down the back never shows.
    // Written out in plain floats: this runs for every vertex of the held mask each frame.
    public void Shade(Vector3[] p, Vector3[] normals, Vector4[] tangents)
    {
        int wrap = Cols - 1;
        if (Sign == 0f)
        {
            // Settle once, on the rest shape, which way the grid faces.
            Vector3 outward = p[(Rows/2)*Cols+Cols/2] - p[(Rows/2)*Cols];
            Vector3 a = p[(Rows/2)*Cols+Cols/2+1] - p[(Rows/2)*Cols+Cols/2-1];
            Vector3 b = p[(Rows/2+1)*Cols+Cols/2] - p[(Rows/2-1)*Cols+Cols/2];
            Sign = Vector3.Dot(Vector3.Cross(b,a),outward) >= 0f ? 1f : -1f;
        }
        float crownX = 0f, crownY = 0f, crownZ = 0f;
        for (int row=0;row<Rows-1;row++)
        {
            int start = row*Cols;
            int above = (row+1)*Cols, below = Mathf.Max(row-1,0)*Cols;
            for (int col=0;col<Cols;col++)
            {
                int c = col == wrap ? 0 : col;
                int next = start + (c+1 == wrap ? 0 : c+1), prior = start + (c == 0 ? wrap-1 : c-1);
                float ax = p[next].x-p[prior].x, ay = p[next].y-p[prior].y, az = p[next].z-p[prior].z;
                int hi = above+col, lo = below+col;
                float ux = p[hi].x-p[lo].x, uy = p[hi].y-p[lo].y, uz = p[hi].z-p[lo].z;
                float nx = uy*az-uz*ay, ny = uz*ax-ux*az, nz = ux*ay-uy*ax;
                float len = (float)System.Math.Sqrt(nx*nx+ny*ny+nz*nz);
                float k = len > 1e-12f ? Sign/len : 0f;
                nx *= k; ny *= k; nz *= k;
                float along = ax*nx+ay*ny+az*nz;
                float tx = ax-nx*along, ty = ay-ny*along, tz = az-nz*along;
                len = (float)System.Math.Sqrt(tx*tx+ty*ty+tz*tz);
                k = len > 1e-12f ? 1f/len : 0f;
                tx *= k; ty *= k; tz *= k;
                float side = (ny*tz-nz*ty)*ux + (nz*tx-nx*tz)*uy + (nx*ty-ny*tx)*uz;
                int i = start+col;
                normals[i].x = nx; normals[i].y = ny; normals[i].z = nz;
                tangents[i].x = tx; tangents[i].y = ty; tangents[i].z = tz;
                tangents[i].w = side >= 0f ? 1f : -1f;
                if (row == Rows-2 && col < wrap) { crownX += nx; crownY += ny; crownZ += nz; }
            }
        }
        Vector3 crown = new Vector3(crownX,crownY,crownZ).normalized;
        for (int col=0;col<Cols;col++)
        {
            int i = (Rows-1)*Cols+col;
            normals[i] = crown;
            tangents[i] = tangents[i-Cols];
        }
    }
    float Sign;

    public GameObject Build(string label, Material cloth, Material frame, Material lenses,
        Mesh clothMesh, Mesh frameMesh, Mesh lensMesh)
    {
        var parent = new GameObject(label);
        Piece("MaskFabric",clothMesh,cloth);
        Piece("LensFrames",frameMesh,frame);
        Piece("Lenses",lensMesh,lenses);
        return parent;

        void Piece(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}

public sealed class SkylineCloth
{
    const float StepRate = 144f;       // two steps a frame at 72 Hz
    const int Iterations = 3;
    const int PinPoints = 7;

    readonly SkylineClothData data;
    readonly Vector3[] p, last, local;
    readonly int[] linkA, linkB;
    readonly float[] linkLength, linkStiffness;
    readonly int links;

    public struct Pin
    {
        public bool Active;
        public Vector3 Anchor;
    }
    public readonly Pin[] Pins = new Pin[2];
    readonly int[][] pinPoints = new int[2][];
    readonly float[][] reach = new float[2][];
    readonly Vector3[] pinGrip = new Vector3[2];
    readonly Vector3[] pokes = new Vector3[2];
    int pokeCount;

    readonly Quaternion[] eyeTurn = { Quaternion.identity, Quaternion.identity };
    readonly Vector3[] eyeRestCentre = new Vector3[2];
    readonly int[][] eyePoints = new int[2][];

    // render side: the cage is smoothed across first, then down, instead of 16 points per vertex
    readonly int[] colIndex, rowIndex;
    readonly float[] colWeight, rowWeight;
    readonly Vector3[] ring, strip;
    const int Pad = 3;                 // extra cage rows below, above and over the crown
    readonly Vector3[] residual, verts, normals;
    readonly Vector4[] tangents;
    readonly Vector3[] frameVerts, frameNormals, lensVerts, lensNormals;
    readonly Mesh clothMesh, frameMesh, lensMesh;
    public readonly Transform Visual;
    readonly Renderer frameRenderer, lensRenderer;

    public float Lowest { get; private set; }
    public Vector3 Centre { get; private set; }
    public int PointCount => p.Length;

    public SkylineCloth(SkylineClothData source, Material cloth, Material frame, Material lenses)
    {
        data = source;
        int n = data.CageCount;
        p = new Vector3[n];
        last = new Vector3[n];
        local = new Vector3[n];

        int cols = data.CageCols, rows = data.CageRows, apex = n-1;
        var a = new System.Collections.Generic.List<int>();
        var b = new System.Collections.Generic.List<int>();
        var stiff = new System.Collections.Generic.List<float>();
        void Link(int i, int j, float k) { if (i == j) return; a.Add(i); b.Add(j); stiff.Add(k); }
        int At(int row, int col) => row >= rows ? apex : row*cols + ((col%cols)+cols)%cols;
        for (int row=0;row<rows;row++)
        for (int col=0;col<cols;col++)
        {
            Link(At(row,col),At(row,col+1),.62f);
            Link(At(row,col),At(row+1,col),.62f);
            if (row < rows-1)
            {
                Link(At(row,col),At(row+1,col+1),.24f);
                Link(At(row,col),At(row+1,col-1),.24f);
            }
            Link(At(row,col),At(row,col+2),.075f);
            if (row < rows-1) Link(At(row,col),At(row+2,col),.09f);
        }
        linkA = a.ToArray(); linkB = b.ToArray(); linkStiffness = stiff.ToArray();
        links = linkA.Length;
        linkLength = new float[links];
        for (int i=0;i<links;i++) linkLength[i] = Vector3.Distance(data.CageRest[linkA[i]],data.CageRest[linkB[i]]);

        for (int eye=0;eye<2;eye++)
        {
            var list = new System.Collections.Generic.List<int>();
            for (int i=0;i<n;i++) if (data.CageEye[i] == eye) list.Add(i);
            eyePoints[eye] = list.ToArray();
            foreach (var i in list) eyeRestCentre[eye] += data.CageRest[i] / list.Count;
        }

        // Smooth (Catmull-Rom) weights from the cage to the render grid.
        int count = data.Rest.Length;
        int wide = data.Cols, high = data.Rows;
        ring = new Vector3[(rows+Pad)*cols];
        strip = new Vector3[(rows+Pad)*wide];
        colIndex = new int[wide*4];
        colWeight = new float[wide*4];
        rowIndex = new int[high*4];
        rowWeight = new float[high*4];
        var w = new float[4];
        for (int c=0;c<wide;c++)
        {
            float at = data.CageCoord[c].x;
            int col = Mathf.FloorToInt(at);
            Spline(at-col,w);
            for (int i=0;i<4;i++)
            {
                colIndex[c*4+i] = ((col+i-1)%cols+cols)%cols;
                colWeight[c*4+i] = w[i];
            }
        }
        for (int r=0;r<high;r++)
        {
            float at = data.CageCoord[r*wide].y;
            int row = Mathf.Min(Mathf.FloorToInt(at),rows-1);
            Spline(at-row,w);
            for (int j=0;j<4;j++)
            {
                rowIndex[r*4+j] = row+j;       // ring row 0 is the one under the hem
                rowWeight[r*4+j] = w[j];
            }
        }
        residual = new Vector3[count];
        Smooth(data.CageRest,residual);
        for (int v=0;v<count;v++) residual[v] = data.Rest[v] - residual[v];

        verts = (Vector3[])data.Rest.Clone();
        normals = new Vector3[count];
        tangents = new Vector4[count];
        data.Shade(verts,normals,tangents);
        clothMesh = Object.Instantiate(data.RestCloth);
        frameMesh = Object.Instantiate(data.RestFrames);
        lensMesh = Object.Instantiate(data.RestLenses);
        clothMesh.MarkDynamic(); frameMesh.MarkDynamic(); lensMesh.MarkDynamic();
        frameVerts = new Vector3[data.Frames.Rest.Length];
        frameNormals = new Vector3[data.Frames.Rest.Length];
        lensVerts = new Vector3[data.Lenses.Rest.Length];
        lensNormals = new Vector3[data.Lenses.Rest.Length];
        Visual = data.Build("Cloth mask | simulated",cloth,frame,lenses,clothMesh,frameMesh,lensMesh).transform;
        frameRenderer = Visual.Find("LensFrames").GetComponent<Renderer>();
        lensRenderer = Visual.Find("Lenses").GetComponent<Renderer>();
    }

    void Smooth(Vector3[] cage, Vector3[] into)
    {
        int cols = data.CageCols, rows = data.CageRows, wide = data.Cols, apex = cage.Length-1;
        for (int c=0;c<cols;c++)
        {
            ring[c] = cage[c];                                   // under the hem
            ring[(rows+1)*cols+c] = cage[apex];
            ring[(rows+2)*cols+c] = cage[(rows-1)*cols+(c+cols/2)%cols];   // over the crown and down the far side
        }
        System.Array.Copy(cage,0,ring,cols,rows*cols);
        for (int r=0;r<rows+Pad;r++)
        {
            int from = r*cols, to = r*wide;
            for (int c=0;c<wide;c++)
            {
                int s = c*4;
                Vector3 a = ring[from+colIndex[s]], b = ring[from+colIndex[s+1]];
                Vector3 d = ring[from+colIndex[s+2]], e = ring[from+colIndex[s+3]];
                float wa = colWeight[s], wb = colWeight[s+1], wd = colWeight[s+2], we = colWeight[s+3];
                strip[to+c].x = a.x*wa+b.x*wb+d.x*wd+e.x*we;
                strip[to+c].y = a.y*wa+b.y*wb+d.y*wd+e.y*we;
                strip[to+c].z = a.z*wa+b.z*wb+d.z*wd+e.z*we;
            }
        }
        for (int r=0;r<data.Rows;r++)
        {
            int s = r*4, to = r*wide;
            int a = rowIndex[s]*wide, b = rowIndex[s+1]*wide, d = rowIndex[s+2]*wide, e = rowIndex[s+3]*wide;
            float wa = rowWeight[s], wb = rowWeight[s+1], wd = rowWeight[s+2], we = rowWeight[s+3];
            for (int c=0;c<wide;c++)
            {
                Vector3 pa = strip[a+c], pb = strip[b+c], pd = strip[d+c], pe = strip[e+c];
                into[to+c].x = pa.x*wa+pb.x*wb+pd.x*wd+pe.x*we;
                into[to+c].y = pa.y*wa+pb.y*wb+pd.y*wd+pe.y*we;
                into[to+c].z = pa.z*wa+pb.z*wb+pd.z*wd+pe.z*we;
            }
        }
    }

    static void Spline(float t, float[] w)
    {
        float t2 = t*t, t3 = t2*t;
        w[0] = .5f*(-t3+2f*t2-t);
        w[1] = .5f*(3f*t3-5f*t2+2f);
        w[2] = .5f*(-3f*t3+4f*t2+t);
        w[3] = .5f*(t3-t2);
    }

    public void Reset(Vector3 position, Quaternion rotation)
    {
        for (int i=0;i<p.Length;i++) p[i] = last[i] = position + rotation*data.CageRest[i];
        eyeTurn[0] = eyeTurn[1] = rotation;
        Pins[0].Active = Pins[1].Active = false;
        pokeCount = 0;
        Measure();
    }

    // Take hold of the fabric around a point given in mask space.
    public void SetGrip(int hand, Vector3 grip)
    {
        pinGrip[hand] = grip;
        var order = new int[p.Length];
        var distance = new float[p.Length];
        for (int i=0;i<p.Length;i++) { order[i] = i; distance[i] = (data.CageRest[i]-grip).sqrMagnitude; }
        System.Array.Sort(distance,order);
        pinPoints[hand] = new int[PinPoints];
        System.Array.Copy(order,pinPoints[hand],PinPoints);
        reach[hand] = new float[p.Length];
        for (int i=0;i<p.Length;i++) reach[hand][i] = Vector3.Distance(data.CageRest[i],grip)*1.22f + .012f;
    }

    // Where the held patch (or the patch a hand could take) is right now.
    public Vector3 GripPosition(int hand, Quaternion rotation)
    {
        Vector3 sum = Vector3.zero;
        foreach (var i in pinPoints[hand]) sum += p[i] - rotation*(data.CageRest[i]-pinGrip[hand]);
        return sum / PinPoints;
    }

    public void ClearPokes() => pokeCount = 0;
    public void Poke(Vector3 hand) { if (pokeCount < pokes.Length) pokes[pokeCount++] = hand; }

    public void Shift(Vector3 by)
    {
        for (int i=0;i<p.Length;i++) { p[i] += by; last[i] += by; }
    }

    // memory: how much of the head shape the fabric keeps. flare widens the neck opening.
    public void Simulate(float dt, Vector3 position, Quaternion rotation, float memory, float floor, float flare = 0f)
    {
        if (dt <= 0f) return;
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt*StepRate - .01f),1,10);
        float h = dt/steps;
        float keep = Mathf.Pow(.035f,h);
        Vector3 fall = Vector3.down*(9.81f*h*h);
        float rate = h*StepRate;
        for (int s=0;s<steps;s++)
        {
            for (int i=0;i<p.Length;i++)
            {
                Vector3 now = p[i];
                p[i] += Vector3.ClampMagnitude((now-last[i])*keep,.045f) + fall;
                last[i] = now;
                if (memory > 0f)
                {
                    Vector3 rest = data.CageRest[i];
                    if (flare > 0f && rest.y < -.06f)
                    {
                        float open = 1f + flare*Mathf.Clamp01((-.06f-rest.y)*9f);
                        rest.x *= open;
                        rest.z = data.CageCentre.z + (rest.z-data.CageCentre.z)*open;
                    }
                    p[i] = Vector3.Lerp(p[i],position+rotation*rest,Mathf.Min(1f,data.Memory[i]*memory*rate));
                }
            }
            for (int it=0;it<Iterations;it++)
            {
                for (int i=0;i<links;i++)
                {
                    int a = linkA[i], b = linkB[i];
                    float dx = p[b].x-p[a].x, dy = p[b].y-p[a].y, dz = p[b].z-p[a].z;
                    float length = (float)System.Math.Sqrt(dx*dx+dy*dy+dz*dz);
                    if (length < 1e-6f) continue;
                    float k = (length-linkLength[i])/length*.5f*linkStiffness[i];
                    dx *= k; dy *= k; dz *= k;
                    p[a].x += dx; p[a].y += dy; p[a].z += dz;
                    p[b].x -= dx; p[b].y -= dy; p[b].z -= dz;
                }
                HoldPins(rotation);
            }
            StiffenEyes();
            HoldPins(rotation);
            LimitStretch();
            for (int i=0;i<p.Length;i++)
            {
                for (int k=0;k<pokeCount;k++)
                {
                    Vector3 away = p[i]-pokes[k];
                    float d2 = away.sqrMagnitude;
                    if (d2 < .042f*.042f && d2 > 1e-8f) p[i] = pokes[k] + away*(.042f/Mathf.Sqrt(d2));
                }
                // lying down, the face rests on top of the back instead of flickering through it
                float rest_ = floor + .004f + .020f*Mathf.Clamp01((data.CageRest[i].z+.17f)*5f);
                if (p[i].y < rest_)
                {
                    p[i].y = rest_;
                    last[i] = Vector3.Lerp(last[i],p[i],.7f);
                }
            }
        }
        Measure();
        if (!float.IsFinite(Centre.x+Centre.y+Centre.z) || (Pinned && (Centre-position).sqrMagnitude > 1f))
            Reset(position,rotation);
    }

    bool Pinned => Pins[0].Active || Pins[1].Active;

    void HoldPins(Quaternion rotation)
    {
        for (int hand=0;hand<2;hand++)
        {
            if (!Pins[hand].Active) continue;
            var points = pinPoints[hand];
            for (int k=0;k<points.Length;k++)
            {
                int i = points[k];
                Vector3 target = Pins[hand].Anchor + rotation*(data.CageRest[i]-pinGrip[hand]);
                p[i] = k < 4 ? target : Vector3.Lerp(p[i],target,.45f);
            }
        }
    }

    // Spandex gives, but only so far from the hand that has it.
    void LimitStretch()
    {
        for (int hand=0;hand<2;hand++)
        {
            if (!Pins[hand].Active) continue;
            Vector3 anchor = Pins[hand].Anchor;
            bool both = Pins[1-hand].Active;
            float[] mine = reach[hand], other = reach[1-hand];
            for (int i=0;i<p.Length;i++)
            {
                if (both && mine[i] > other[i]) continue;
                float dx = p[i].x-anchor.x, dy = p[i].y-anchor.y, dz = p[i].z-anchor.z;
                float d2 = dx*dx+dy*dy+dz*dz, r = mine[i];
                if (d2 <= r*r) continue;
                float k = r/(float)System.Math.Sqrt(d2);
                p[i].x = anchor.x+dx*k; p[i].y = anchor.y+dy*k; p[i].z = anchor.z+dz*k;
            }
        }
    }

    // The lenses are hard plastic: the points under each one keep their shape together.
    void StiffenEyes()
    {
        for (int eye=0;eye<2;eye++)
        {
            var points = eyePoints[eye];
            if (points.Length < 3) continue;
            Vector3 centre = Vector3.zero;
            foreach (var i in points) centre += p[i];
            centre /= points.Length;
            eyeTurn[eye] = Rotation(points,p,centre,eyeRestCentre[eye],eyeTurn[eye]);
            foreach (var i in points)
                p[i] = Vector3.Lerp(p[i],centre+eyeTurn[eye]*(data.CageRest[i]-eyeRestCentre[eye]),.85f);
        }
    }

    // Best-fit rotation of a cluster (Mueller et al. 2016), warm started from the last one.
    Quaternion Rotation(int[] points, Vector3[] now, Vector3 centre, Vector3 restCentre, Quaternion q)
    {
        Vector3 ax = Vector3.zero, ay = Vector3.zero, az = Vector3.zero;
        foreach (var i in points)
        {
            Vector3 a = now[i]-centre, r = data.CageRest[i]-restCentre;
            ax += a*r.x; ay += a*r.y; az += a*r.z;
        }
        for (int it=0;it<4;it++)
        {
            Vector3 x = q*Vector3.right, y = q*Vector3.up, z = q*Vector3.forward;
            float scale = Mathf.Abs(Vector3.Dot(x,ax)+Vector3.Dot(y,ay)+Vector3.Dot(z,az)) + 1e-12f;
            Vector3 turn = (Vector3.Cross(x,ax)+Vector3.Cross(y,ay)+Vector3.Cross(z,az))/scale;
            float angle = turn.magnitude;
            if (angle < 1e-5f) break;
            q = Quaternion.AngleAxis(angle*Mathf.Rad2Deg,turn/angle)*q;
            q.Normalize();
        }
        return q;
    }

    void Measure()
    {
        Vector3 sum = Vector3.zero;
        float low = float.PositiveInfinity;
        foreach (var v in p) { sum += v; if (v.y < low) low = v.y; }
        Centre = sum/p.Length;
        Lowest = low;
    }

    public float Width(Vector3 axis)
    {
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        foreach (var v in p) { float x = Vector3.Dot(v,axis); min = Mathf.Min(min,x); max = Mathf.Max(max,x); }
        return max-min;
    }

    // Build the meshes around the current points. Eye pieces vanish when right against the eyes.
    public void Present(Quaternion rotation, Vector3 eye)
    {
        Visual.SetPositionAndRotation(Centre - rotation*data.CageCentre,rotation);
        Quaternion back = Quaternion.Inverse(rotation);
        Vector3 origin = Visual.position;
        for (int i=0;i<p.Length;i++) local[i] = back*(p[i]-origin);

        Vector3 c0 = Vector3.zero, c1 = Vector3.zero;
        foreach (var i in eyePoints[0]) c0 += local[i];
        foreach (var i in eyePoints[1]) c1 += local[i];
        c0 /= Mathf.Max(1,eyePoints[0].Length);
        c1 /= Mathf.Max(1,eyePoints[1].Length);
        Quaternion q0 = back*eyeTurn[0], q1 = back*eyeTurn[1];

        Smooth(local,verts);
        for (int v=0;v<verts.Length;v++)
        {
            verts[v].x += residual[v].x; verts[v].y += residual[v].y; verts[v].z += residual[v].z;
            float stiff = data.EyeWeight[v];
            if (stiff > 0f)
            {
                int side = data.EyeSide[v] == 1 ? 1 : 0;
                Vector3 rigid = (side == 0 ? c0 : c1) + (side == 0 ? q0 : q1)*(data.Rest[v]-eyeRestCentre[side]);
                verts[v] = Vector3.LerpUnclamped(verts[v],rigid,stiff);
            }
        }
        data.Shade(verts,normals,tangents);
        clothMesh.vertices = verts;
        clothMesh.normals = normals;
        clothMesh.tangents = tangents;
        clothMesh.bounds = new Bounds(data.CageCentre,Vector3.one*.8f);

        Ride(data.Frames,frameVerts,frameNormals,frameMesh);
        Ride(data.Lenses,lensVerts,lensNormals,lensMesh);
        bool clear = (Visual.TransformPoint((c0+c1)*.5f)-eye).sqrMagnitude > .11f*.11f;
        frameRenderer.enabled = lensRenderer.enabled = clear;

        void Ride(SkylineClothData.Part part, Vector3[] outVerts, Vector3[] outNormals, Mesh mesh)
        {
            for (int v=0;v<outVerts.Length;v++)
            {
                bool right = part.Side[v] == 1;
                outVerts[v] = (right ? c1 : c0) + (right ? q1 : q0)*(part.Rest[v]-eyeRestCentre[right ? 1 : 0]);
                outNormals[v] = (right ? q1 : q0)*part.Normal[v];
            }
            mesh.vertices = outVerts;
            mesh.normals = outNormals;
            mesh.bounds = new Bounds(data.CageCentre,Vector3.one*.8f);
        }
    }
}
