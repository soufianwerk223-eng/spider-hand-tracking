using System;
using UnityEngine;

// A worn spare is only used up when the player opens a tracked hand at a valid port.
internal sealed class SkylineFluidPouch
{
    internal const int Capacity = 2;
    const float GrabRadius = .090f;
    const float DockRadius = .097f;
    const float UnseatRadius = .133f;
    const float DockTime = .050f;
    readonly Transform root;
    readonly Transform[] vials = new Transform[Capacity];
    readonly bool[] ready = new bool[2];
    readonly bool[] occupied = { true,true };
    readonly Renderer[] stockLights = new Renderer[Capacity];
    readonly MaterialPropertyBlock glow = new();
    readonly Quaternion upright = Quaternion.Euler(90f,0f,0f);
    int hand = -1, vial = -1;
    float lost, dockTime, halfOpenTime, restockTime;
    bool interrupted, positioned;

    internal int Stock { get; private set; } = Capacity;
    internal bool Carrying => hand >= 0;
    internal int PreviewTarget => Carrying && dockTime >= DockTime ? 1-hand : -1;
    internal string Prompt => PreviewTarget >= 0 ? "OPEN YOUR HAND TO LOAD" :
        Carrying ? "BRING THE VIAL TO THE OTHER WRIST" :
        Stock==0 ? "POUCH EMPTY\nRETURN TO THE ROOFTOP WORKBENCH" : "GRAB A SPARE FROM YOUR RIGHT HIP";

    internal SkylineFluidPouch(Mesh markerMesh, Material metal, Material indicator, GameObject fullVialTemplate = null)
    {
        root = new GameObject("Web fluid | right hip pouch").transform;
        Mesh caseMesh = CaseMesh();
        Part(root,"Woven waist loop",caseMesh,metal,new Vector3(0,-.013f,-.020f),
            new Vector3(.149f,.077f,.033f),new Color(.061f,.082f,.11f));
        Part(root,"Soft pouch",caseMesh,metal,new Vector3(0,-.033f,.021f),
            new Vector3(.166f,.108f,.070f),new Color(.108f,.126f,.161f));
        Part(root,"Reinforced front",caseMesh,metal,new Vector3(0,-.033f,.055f),
            new Vector3(.145f,.078f,.012f),new Color(.153f,.172f,.201f));
        Part(root,"Red upper seam",caseMesh,metal,new Vector3(0,.011f,.057f),
            new Vector3(.144f,.007f,.013f),new Color(.46f,.10f,.076f));
        for (int i=0;i<Capacity;i++)
        {
            float x = i==0 ? -.040f : .040f;
            Part(root,"Spare vial sleeve",caseMesh,metal,new Vector3(x,.025f,.022f),
                new Vector3(.058f,.034f,.064f),new Color(.054f,.062f,.077f));
            stockLights[i] = Part(root,"Spare indicator",markerMesh,indicator,new Vector3(x,-.004f,.064f),
                new Vector3(.010f,.007f,.008f),Color.white);
            if (fullVialTemplate)
                vials[i] = UnityEngine.Object.Instantiate(fullVialTemplate,root,false).transform;
            else
            {
                vials[i] = new GameObject("Spare vial").transform;
                vials[i].SetParent(root,false);
                Part(vials[i],"Blue fluid",markerMesh,indicator,Vector3.zero,
                    new Vector3(.030f,.030f,.074f),new Color(.18f,.54f,.91f));
                Part(vials[i],"Socket cap",markerMesh,metal,new Vector3(0,0,.032f),
                    new Vector3(.036f,.039f,.016f),new Color(.27f,.32f,.39f));
                Part(vials[i],"Gripping cap",markerMesh,metal,new Vector3(0,0,-.034f),
                    new Vector3(.038f,.040f,.018f),new Color(.31f,.36f,.42f));
            }
            vials[i].name = "Hip Spare Vial " + (i+1);
            SeatVial(i);
        }
        Refresh();
        root.gameObject.SetActive(false);
    }

    static Renderer Part(Transform parent,string name,Mesh mesh,Material mat,Vector3 local,Vector3 scale,Color color)
    {
        GameObject piece = SkylineGame.CreateMarker(name,mesh,mat);
        piece.transform.SetParent(parent,false);
        piece.transform.localPosition = local;
        piece.transform.localScale = scale;
        var renderer = piece.GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();
        block.SetColor("_Color",color);
        renderer.SetPropertyBlock(block);
        return renderer;
    }

    // A clipped outline keeps the pouch silhouette from looking like a cube.
    static Mesh CaseMesh()
    {
        Vector2[] outline =
        {
            new(-.36f,-.50f),new(.36f,-.50f),new(.50f,-.34f),new(.50f,.34f),
            new(.36f,.50f),new(-.36f,.50f),new(-.50f,.34f),new(-.50f,-.34f)
        };
        var points = new Vector3[16];
        var tris = new int[84];
        for (int i=0;i<8;i++)
        {
            points[i] = new Vector3(outline[i].x,outline[i].y,-.5f);
            points[i+8] = new Vector3(outline[i].x,outline[i].y,.5f);
        }
        int t = 0;
        for (int i=1;i<7;i++)
        {
            tris[t++]=0; tris[t++]=i+1; tris[t++]=i;
            tris[t++]=8; tris[t++]=i+8; tris[t++]=i+9;
        }
        for (int i=0;i<8;i++)
        {
            int next = (i+1)%8;
            tris[t++]=i; tris[t++]=next; tris[t++]=next+8;
            tris[t++]=i; tris[t++]=next+8; tris[t++]=i+8;
        }
        var result = new Mesh {name="Hip pouch shell"};
        result.vertices = points;
        result.triangles = tris;
        result.RecalculateNormals();
        return result;
    }

    static Vector3 SlotLocal(int i) => new(i==0 ? -.040f : .040f,.056f,.023f);
    internal Vector3 Slot(int i) => root.TransformPoint(SlotLocal(i)+Vector3.up*.028f);

    void SeatVial(int i)
    {
        vials[i].localPosition = SlotLocal(i);
        vials[i].localRotation = upright;
        vials[i].localScale = Vector3.one;
    }

    internal void Place(Vector3 eye,Vector3 eyeForward,float eyeHeight,float dt,bool visible)
    {
        root.gameObject.SetActive(visible);
        if (!visible) { positioned = false; return; }
        Vector3 flat = Vector3.ProjectOnPlane(eyeForward,Vector3.up);
        Quaternion aim = flat.sqrMagnitude>.04f ? Quaternion.LookRotation(flat) :
            positioned ? root.rotation : Quaternion.identity;
        float follow = 1f-Mathf.Exp(-10f*Mathf.Max(dt,0f));
        Quaternion yaw = positioned ? Quaternion.Slerp(root.rotation,aim,follow) : aim;
        float belowEye = Mathf.Clamp(eyeHeight*.40f,.48f,.70f);
        Vector3 waist = eye + yaw*new Vector3(.235f,-belowEye,.145f);
        // Keep the holster attached to the body through swings and rooftop resets.
        root.SetPositionAndRotation(waist,yaw);
        positioned = true;
    }

    internal bool TickRestock(bool nearBench,float dt)
    {
        if (!nearBench || Carrying || Stock==Capacity || dt<=0f)
        {
            restockTime = 0f;
            return false;
        }
        restockTime += Mathf.Min(dt,.05f);
        if (restockTime < .90f) return false;
        Stock = Capacity;
        for (int i=0;i<Capacity;i++) occupied[i] = true;
        restockTime = 0f;
        Refresh();
        return true;
    }

    void Refresh()
    {
        for (int i=0;i<Capacity;i++)
        {
            vials[i].gameObject.SetActive(occupied[i] || i==vial);
            Color color = occupied[i] && i!=vial ? new Color(.18f,.73f,1f) : new Color(.11f,.17f,.24f);
            glow.SetColor("_Color",color);
            stockLights[i].SetPropertyBlock(glow);
        }
    }

    internal void Drop()
    {
        if (Carrying)
        {
            SeatVial(vial);
            hand = vial = -1;
        }
        ready[0] = ready[1] = false;
        lost = dockTime = halfOpenTime = restockTime = 0f;
        interrupted = false;
        Refresh();
    }

    internal int ReadHand(int who,bool tracked,bool grabbed,bool open,Vector3 grip,Quaternion rotation,float dt,
        bool free,bool targetAvailable,Vector3 targetPort,Quaternion targetRotation,Func<int,bool> refill)
    {
        if (who<0 || who>1 || dt<=0f) return -1;
        dt = Mathf.Min(dt,.05f);
        if (!Carrying)
        {
            if (!free || !tracked) { ready[who] = false; return -1; }
            if (!grabbed)
            {
                if (open) ready[who] = true;
                return -1;
            }
            if (!ready[who]) return -1;
            ready[who] = false;
            int first = -1;
            float best = GrabRadius*GrabRadius;
            for (int i=0;i<Capacity;i++)
            {
                float distance = (Slot(i)-grip).sqrMagnitude;
                if (distance>=best) continue;
                best = distance;
                first = i;
            }
            if (first < 0 || !occupied[first]) return -1;
            hand = who;
            vial = first;
            lost = dockTime = halfOpenTime = restockTime = 0f;
            interrupted = false;
            Refresh();
        }
        if (who!=hand) return -1;
        if (!tracked)
        {
            lost += dt;
            interrupted = true;
            dockTime = 0f;
            if (lost>.22f) Drop();
            return -1;
        }
        lost = 0f;

        float radius = dockTime>=DockTime ? UnseatRadius : DockRadius;
        bool atPort = targetAvailable && (grip-targetPort).sqrMagnitude < radius*radius;
        if (grabbed)
        {
            interrupted = false;
            halfOpenTime = 0f;
            dockTime = atPort ? dockTime+dt : 0f;
            bool seated = dockTime>=DockTime;
            Vector3 offset = targetRotation*new Vector3(0,.013f,.038f);
            vials[vial].SetPositionAndRotation(seated ? targetPort+offset : grip,seated ? targetRotation : rotation);
            return -1;
        }

        if (!open && !interrupted)
        {
            halfOpenTime += dt;
            if (!atPort) dockTime = 0f;
            if (halfOpenTime<.28f) return -1;
        }
        int side = 1-hand;
        bool success = open && !interrupted && atPort && dockTime>=DockTime && refill!=null && refill(side);
        if (success)
        {
            occupied[vial] = false;
            Stock--;
        }
        Drop();
        return success ? side : -1;
    }
}