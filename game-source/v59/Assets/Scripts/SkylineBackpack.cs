using UnityEngine;

// The backpack can be worn, held by its handle, or left open at a fixed world position.
internal sealed class SkylineBackpack
{
    const float HandleReach = .108f;
    const float TrackingGrace = .27f;
    static readonly Vector3 HandleLocal = new(0f,.197f,-.076f);
    readonly Transform bag;
    readonly bool[] ready = new bool[2];
    Quaternion bodyYaw = Quaternion.identity, parkedRotation;
    Vector3 eyePosition, parkedPosition;
    float eyeHeight=1.65f, lost, partialRelease;
    bool trackingInterrupted, wasParked, positioned, visible;
    int carrier = -1;

    internal Transform Storage => bag;
    internal bool Open { get; private set; }
    internal bool InUse => carrier>=0;
    internal int Carrier => carrier;
    internal Vector3 Handle => bag.TransformPoint(HandleLocal);

    internal SkylineBackpack(Mesh markerMesh,Material metal,Material indicator)
    {
        bag = new GameObject("Web Pack | open inventory").transform;
        var shell = Piece("Soft red outer shell",Shell(),metal,Vector3.zero,Vector3.one,
            new Color(.32f,.068f,.085f));
        shell.sharedMaterials = new[]{metal,metal};
        Tint(shell,new Color(.32f,.068f,.085f),0);
        Tint(shell,new Color(.048f,.061f,.081f),1);

        Mesh fittings = Box();
        var charcoal = new Color(.082f,.095f,.119f);
        var binding = new Color(.142f,.118f,.145f);
        var stitch = new Color(.57f,.228f,.226f);
        Piece("Padded back panel",fittings,metal,new Vector3(0,-.013f,.110f),
            new Vector3(.255f,.230f,.030f),charcoal);
        Piece("Outside pocket",fittings,metal,new Vector3(0,-.054f,-.108f),
            new Vector3(.218f,.112f,.035f),new Color(.225f,.059f,.073f));
        Piece("Pocket binding",fittings,metal,new Vector3(0,-.012f,-.124f),
            new Vector3(.208f,.022f,.017f),charcoal);
        Piece("Pocket zipper pull",fittings,metal,new Vector3(.073f,-.023f,-.138f),
            new Vector3(.019f,.026f,.009f),new Color(.42f,.29f,.285f));
        Piece("Soft bottom panel",fittings,metal,new Vector3(0,-.155f,0),
            new Vector3(.252f,.018f,.161f),charcoal);
        Piece("Front lip binding",fittings,metal,new Vector3(0,.122f,-.100f),
            new Vector3(.252f,.021f,.017f),binding);
        Piece("Back lip binding",fittings,metal,new Vector3(0,.140f,.104f),
            new Vector3(.240f,.018f,.017f),binding);
        for (int side=-1;side<=1;side+=2)
        {
            Piece("Side seam",fittings,metal,new Vector3(side*.146f,.128f,0),
                new Vector3(.019f,.021f,.175f),binding);
            Piece("Shoulder webbing",fittings,metal,new Vector3(side*.112f,-.012f,.129f),
                new Vector3(.034f,.208f,.020f),charcoal);
            Piece("Handle reinforcement",fittings,metal,new Vector3(side*.072f,.127f,-.075f),
                new Vector3(.026f,.028f,.023f),charcoal);
            for (int i=0;i<6;i++)
            {
                float x=side*(.018f+i*.014f);
                Piece("Red stitching",fittings,metal,new Vector3(x,-.004f,-.134f),
                    new Vector3(.009f,.0018f,.002f),stitch);
            }
        }
        Piece("Soft grab handle",HandleMesh(),metal,Vector3.zero,Vector3.one,new Color(.198f,.166f,.184f));
        if (markerMesh && indicator)
            Piece("Handle locator",markerMesh,indicator,new Vector3(0,.192f,-.085f),
                new Vector3(.016f,.007f,.005f),new Color(.30f,.65f,.82f));
        bag.gameObject.SetActive(false);
    }

    Renderer Piece(string label,Mesh mesh,Material mat,Vector3 at,Vector3 scale,Color color)
    {
        Transform part=SkylineGame.CreateMarker(label,mesh,mat).transform;
        part.SetParent(bag,false);
        part.localPosition=at;
        part.localScale=scale;
        var rend=part.GetComponent<Renderer>();
        Tint(rend,color);
        return rend;
    }

    static void Tint(Renderer renderer,Color color,int material=-1)
    {
        var block=new MaterialPropertyBlock();
        block.SetColor("_Color",color);
        if (material<0) renderer.SetPropertyBlock(block);
        else renderer.SetPropertyBlock(block,material);
    }

    static Mesh Shell()
    {
        const int count=8;
        var vertices=new Vector3[32];
        void Ring(int row,float w,float y,float depth,float bevel)
        {
            Vector3[] p =
            {
                new(-w,y,depth-bevel),new(-w+bevel,y,depth),new(w-bevel,y,depth),new(w,y,depth-bevel),
                new(w,y,-depth+bevel),new(w-bevel,y,-depth),new(-w+bevel,y,-depth),new(-w,y,-depth+bevel)
            };
            for (int i=0;i<count;i++) vertices[row*count+i]=p[i];
        }
        Ring(0,.134f,-.153f,.090f,.031f);
        Ring(1,.156f,.138f,.109f,.032f);
        Ring(2,.134f,.136f,.089f,.031f);
        Ring(3,.106f,-.116f,.065f,.025f);
        int[] outer=new int[66], inner=new int[114];
        int outAt=0, inAt=0;
        void Strip(int low,int high,int[] tris,ref int at)
        {
            for (int n=0;n<count;n++)
            {
                int next=(n+1)%count;
                tris[at++]=low+n; tris[at++]=low+next; tris[at++]=high+next;
                tris[at++]=low+n; tris[at++]=high+next; tris[at++]=high+n;
            }
        }
        Strip(0,8,outer,ref outAt);
        Strip(8,16,inner,ref inAt);
        Strip(16,24,inner,ref inAt);
        for (int i=1;i<7;i++)
        {
            outer[outAt++]=0; outer[outAt++]=i+1; outer[outAt++]=i;
            inner[inAt++]=24; inner[inAt++]=24+i; inner[inAt++]=25+i;
        }
        // The two wall layers meet at the rim, but the center stays open.
        var mesh=new Mesh {name="Hollow pack shell",vertices=vertices,subMeshCount=2};
        mesh.SetTriangles(outer,0);
        mesh.SetTriangles(inner,1);
        mesh.RecalculateNormals();
        return mesh;
    }

    static Mesh Box()
    {
        var verts=new System.Collections.Generic.List<Vector3>(24);
        var tris=new System.Collections.Generic.List<int>(36);
        void Face(Vector3 n,Vector3 right,Vector3 up)
        {
            int k=verts.Count;
            verts.Add((n-right-up)*.5f); verts.Add((n+right-up)*.5f);
            verts.Add((n+right+up)*.5f); verts.Add((n-right+up)*.5f);
            tris.Add(k); tris.Add(k+1); tris.Add(k+2);
            tris.Add(k); tris.Add(k+2); tris.Add(k+3);
        }
        Face(Vector3.forward,Vector3.right,Vector3.up);
        Face(Vector3.back,Vector3.left,Vector3.up);
        Face(Vector3.right,Vector3.back,Vector3.up);
        Face(Vector3.left,Vector3.forward,Vector3.up);
        Face(Vector3.up,Vector3.right,Vector3.back);
        Face(Vector3.down,Vector3.right,Vector3.forward);
        var mesh=new Mesh {name="Pack trim"};
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris,0);
        mesh.RecalculateNormals();
        return mesh;
    }

    static Mesh HandleMesh()
    {
        const int steps=14, sides=8;
        var verts=new Vector3[(steps+1)*sides];
        var tris=new int[steps*sides*6];
        int k=0;
        for (int i=0;i<=steps;i++)
        {
            float angle=Mathf.PI*i/steps;
            Vector3 center=new(-Mathf.Cos(angle)*.075f,.125f+Mathf.Sin(angle)*.072f,-.076f);
            Vector3 normal=new Vector3(-Mathf.Cos(angle),Mathf.Sin(angle),0f).normalized;
            for (int j=0;j<sides;j++)
            {
                float theta=2f*Mathf.PI*j/sides;
                int a=i*sides+j;
                verts[a]=center+normal*(Mathf.Cos(theta)*.008f)+Vector3.forward*(Mathf.Sin(theta)*.012f);
                if (i>=steps) continue;
                int b=i*sides+(j+1)%sides;
                tris[k++]=a; tris[k++]=b; tris[k++]=a+sides;
                tris[k++]=b; tris[k++]=b+sides; tris[k++]=a+sides;
            }
        }
        var mesh=new Mesh {name="Curved pack grip",vertices=verts,triangles=tris};
        mesh.RecalculateNormals();
        return mesh;
    }

    internal void Place(Vector3 eye,Vector3 look,float height,float dt,bool show)
    {
        visible=show;
        eyePosition=eye;
        eyeHeight=height;
        Vector3 flat=Vector3.ProjectOnPlane(look,Vector3.up);
        if (flat.sqrMagnitude>.04f)
        {
            Quaternion aim=Quaternion.LookRotation(flat);
            bodyYaw=positioned ? Quaternion.Slerp(bodyYaw,aim,1f-Mathf.Exp(-11f*Mathf.Max(dt,0f))) : aim;
            positioned=true;
        }
        // A far-away suspended bag returns to the shoulder with its inventory intact.
        if (Open && !InUse && (bag.position-eye).sqrMagnitude>9f) Close();
        bag.gameObject.SetActive(show&&Open);
    }

    bool NearShoulder(int hand,Vector3 grip,bool stowing)
    {
        Vector3 local=Quaternion.Inverse(bodyYaw)*(grip-eyePosition);
        float side=hand==0 ? -1f : 1f;
        float below=Mathf.Clamp(eyeHeight*.145f,.19f,.28f);
        Vector3 center=new(side*.245f,-below,-.025f);
        Vector3 offset=local-center;
        float x=offset.x/.143f, y=offset.y/.166f, z=offset.z/.224f;
        return local.x*side>.097f && x*x+y*y+z*z<(stowing ? 1.27f : 1f);
    }

    internal bool CanStore(Vector3 worldPoint,float margin=.02f)
    {
        if (!Open) return false;
        Vector3 p=Storage.InverseTransformPoint(worldPoint);
        float error=Mathf.Clamp(margin,0f,.06f);
        return Mathf.Abs(p.x)<=.115f+error && Mathf.Abs(p.z)<=.072f+error &&
            p.y>=-.115f-error && p.y<=.161f+error;
    }

    void FollowHandle(Vector3 point,float dt,bool immediate)
    {
        Quaternion yaw=immediate ? bodyYaw : Quaternion.Slerp(bag.rotation,bodyYaw,1f-Mathf.Exp(-8f*dt));
        Vector3 at=point-yaw*HandleLocal;
        bag.SetPositionAndRotation(at,yaw);
    }

    void EndCarry(bool stow)
    {
        carrier=-1;
        ready[0]=ready[1]=false;
        lost=partialRelease=0f;
        trackingInterrupted=false;
        if (stow) Open=false;
        bag.gameObject.SetActive(visible&&Open);
    }

    void RestoreAfterDrop()
    {
        if (wasParked) bag.SetPositionAndRotation(parkedPosition,parkedRotation);
        EndCarry(!wasParked);
    }

    internal bool ReadHand(int who,bool tracked,bool fist,bool open,Vector3 grip,Quaternion rotation,float dt,bool free)
    {
        if (!visible || who<0 || who>1 || dt<=0f) return false;
        dt=Mathf.Min(dt,.05f);
        if (InUse)
        {
            if (who!=carrier) return false;
            if (!tracked)
            {
                lost+=dt;
                trackingInterrupted=true;
                if (lost>=TrackingGrace) RestoreAfterDrop();
                return true;
            }
            lost=0f;
            if (fist)
            {
                trackingInterrupted=false;
                partialRelease=0f;
                FollowHandle(grip,dt,false);
                return true;
            }
            if (trackingInterrupted)
            {
                RestoreAfterDrop();
                return true;
            }
            if (!open)
            {
                partialRelease+=dt;
                if (partialRelease>.31f) RestoreAfterDrop();
                return true;
            }
            FollowHandle(grip,dt,false);
            EndCarry(NearShoulder(who,grip,true));
            return true;
        }

        if (!tracked || !free) { ready[who]=false; return false; }
        if (!fist) { if (open) ready[who]=true; return false; }
        if (!ready[who]) return false;
        ready[who]=false;
        bool canGrab=Open ? (grip-Handle).sqrMagnitude<HandleReach*HandleReach : NearShoulder(who,grip,false);
        if (!canGrab) return false;
        wasParked=Open;
        parkedPosition=bag.position;
        parkedRotation=bag.rotation;
        carrier=who;
        Open=true;
        FollowHandle(grip,dt,!wasParked);
        bag.gameObject.SetActive(true);
        return true;
    }

    internal void Close() => EndCarry(true);

    internal void ToggleDesktop()
    {
        if (Open) { Close(); return; }
        bag.SetPositionAndRotation(eyePosition+bodyYaw*new Vector3(0,-.48f,.65f),bodyYaw);
        Open=true;
        bag.gameObject.SetActive(visible);
    }

    internal bool Verify()
    {
        Close();
        const float dt=.02f;
        Vector3 eye=new(101f,34f,103f);
        Vector3 Near(int hand) => eye+new Vector3(hand==0?-.245f:.245f,-.28f,0f);
        Vector3 front=eye+new Vector3(.13f,-.36f,.51f);
        bool Read(int hand,bool fist,Vector3 p,bool seen=true,bool free=true) =>
            ReadHand(hand,seen,fist,!fist,p,Quaternion.identity,dt,free);
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_BACKPACK_FAIL "+issue);
            Close();
            return false;
        }

        Place(eye,Vector3.forward,1.65f,1f,true);
        if (Read(0,true,Near(0)) || Open) return Fail("an already closed hand pulled the bag");
        Read(0,false,Near(0),true,false);
        if (Read(0,true,Near(0),true,false)) return Fail("a blocked hand pulled the bag");
        for (int side=0;side<2;side++)
        {
            Read(side,false,Near(side));
            if (!Read(side,true,Near(side)) || Carrier!=side || !Open)
                return Fail("a clear grab didn't acquire this shoulder");
            Read(side,true,front);
            for (int i=0;i<8;i++) Read(side,false,front,false);
            if (!InUse || !Open) return Fail("brief dropout ended the carry");
            Read(side,true,front);
            if (!CanStore(Storage.position) || CanStore(Storage.position+Vector3.right*.29f))
                return Fail("the cavity bounds didn't match the open bag");
            if (Read(1-side,false,front) || !InUse)
                return Fail("the non-carrier interfered with the handle");
            Read(side,false,front);
            if (InUse || !Open) return Fail("opening in front didn't park the bag");
            Vector3 parked=Storage.position;
            Place(eye+Vector3.forward*.1f,Vector3.forward,1.65f,dt,true);
            if (Vector3.Distance(parked,Storage.position)>.0001f)
                return Fail("the parked bag followed the headset");
            Place(eye,Vector3.forward,1.65f,dt,true);

            Read(side,true,Handle);
            if (InUse) return Fail("regrabbing required no second neutral");
            Read(side,false,Handle);
            Read(side,true,Handle);
            if (!InUse) return Fail("couldn't regrab the parked bag");
            Read(side,true,front+Vector3.up*.12f);
            for (int i=0;i<15;i++) Read(side,false,front,false);
            if (InUse || !Open || Vector3.Distance(Storage.position,parked)>.0001f)
                return Fail("long tracking loss didn't return a world bag to its safe position");
            Read(side,false,Handle);
            Read(side,true,Handle);
            Read(side,true,Near(side));
            Read(side,false,Near(side));
            if (InUse || Open || CanStore(Storage.position))
                return Fail("opening near the same shoulder didn't stow storage");
        }
        Read(0,false,Near(0));
        Read(0,true,Near(0));
        Read(0,false,Near(0),false);
        Read(0,false,front);
        if (Open || InUse) return Fail("tracking reacquisition without a fist parked a worn bag");
        ToggleDesktop();
        if (!Open || InUse) return Fail("desktop toggle did not suspend the backpack");
        ToggleDesktop();
        if (Open) return Fail("desktop toggle didn't close the pack");

        ToggleDesktop();
        Place(eye+Vector3.back*3.1f,Vector3.forward,1.65f,dt,true);
        if (Open) return Fail("a distant world bag didn't return to the shoulder");
        Place(eye,Vector3.forward,1.65f,dt,false);
        Debug.Log("SKYLINE_BACKPACK_OK both shoulders, neutral grab, tracked carry, fixed world release, cavity bounds, loss recovery, stow and desktop toggle");
        return true;
    }
}