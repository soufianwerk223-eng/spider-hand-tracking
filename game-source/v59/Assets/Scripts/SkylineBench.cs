using UnityEngine;

// A ready-made shooter keeps its own fluid even when it goes back on the bench.
internal sealed class SkylineBench
{
    internal const int Capacity = 24;
    readonly Transform[] cartridges = new Transform[2];
    readonly Vector3[] homes = new Vector3[2];
    // per wrist: prototype, smart, storm
    readonly int[,] charges = { {Capacity, Capacity, Capacity}, {Capacity, Capacity, Capacity} };
    readonly int[] model = new int[2];
    readonly bool[] ready = new bool[2];
    int side = -1, hand = -1;
    float lost;
    bool homed;

    internal bool Carrying => side >= 0;
    internal int Charges(int index) => charges[index,model[index]];
    internal int Charges(int index,bool isSmart) => charges[index,isSmart ? 1 : 0];
    internal Vector3 Home(int index) => homes[index];

    internal SkylineBench(Mesh mesh,Material metal,Material glow)
    {
        Transform root = new GameObject("Web Lab | rooftop workstation").transform;
        Color[] colors = { new(1f,.60f,.20f), new(.34f,.78f,1f) };
        for (int i=0;i<2;i++)
        {
            float dir = i==0 ? -1f : 1f;
            homes[i] = new Vector3(dir*.54f,32.96f,.80f);
            var part = new GameObject("Spare web-fluid cartridge").transform;
            part.SetParent(root,false);
            part.position = homes[i];
            cartridges[i] = part;
            Piece(part,"Fluid body",mesh,glow,Vector3.zero,new Vector3(.055f,.062f,.109f),colors[i]);
            foreach (float z in new[]{-.044f,.044f})
                Piece(part,"Sleeve cap",mesh,metal,new Vector3(0,0,z),new Vector3(.063f,.065f,.032f),Color.white);
            Piece(part,"Sight stripe",mesh,glow,new Vector3(0,.026f,0),new Vector3(.013f,.009f,.048f),colors[i]);
        }
        Refresh();
    }

    static void Piece(Transform parent,string name,Mesh mesh,Material material,Vector3 position,Vector3 scale,Color color)
    {
        var obj = SkylineGame.CreateMarker(name,mesh,material);
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition = position;
        obj.transform.localScale = scale;
        if (color == Color.white) return;
        var block = new MaterialPropertyBlock();
        block.SetColor("_Color",color);
        block.SetColor("_BaseColor",color);
        block.SetColor("_EmissionColor",color*.65f);
        obj.GetComponent<MeshRenderer>().SetPropertyBlock(block);
    }

    internal void Label(string title,Vector3 at,Color color)
    {
        var card = new GameObject(title).AddComponent<TextMesh>();
        card.transform.position = at;
        card.transform.rotation = Quaternion.Euler(78,0,0);
        card.anchor = TextAnchor.MiddleCenter;
        card.alignment = TextAlignment.Center;
        card.fontSize = 48;
        card.characterSize = .007f;
        card.color = color;
    }

    internal void Select(int index,int kind)
    {
        if (side==index) Drop();
        model[index] = kind;
        Refresh();
    }

    void Refresh()
    {
        for (int i=0;i<2;i++)
            cartridges[i].gameObject.SetActive(i==side || Charges(i)<Capacity);
    }

    internal void SetSmartCharges(int index,int value)
    {
        charges[index,1] = Mathf.Clamp(value,0,Capacity);
        Refresh();
    }

    internal bool TryRefill(int index)
    {
        if (Carrying || index<0 || index>1 || Charges(index)>=Capacity) return false;
        charges[index,model[index]] = Capacity;
        Refresh();
        return true;
    }

    internal bool Spend(int index)
    {
        int type = model[index];
        if (charges[index,type]<=0) return false;
        charges[index,type]--;
        Refresh();
        return true;
    }

    bool StartCarry(int index,int who)
    {
        if (Carrying || Charges(index)>=Capacity) return false;
        side = index;
        hand = who;
        lost = 0f;
        homed = false;
        return true;
    }

    internal void Drop()
    {
        if (!Carrying) return;
        cartridges[side].SetPositionAndRotation(homes[side],Quaternion.identity);
        side = hand = -1;
        homed = false;
        Refresh();
    }

    int Finish()
    {
        int loaded = homed ? side : -1;
        if (loaded>=0) charges[side,model[side]] = Capacity;
        Drop();
        return loaded;
    }

    internal int ReadHand(int who,bool tracked,bool grabbed,Vector3 grip,Quaternion rotation,float dt,
        bool free,bool wristAvailable,Vector3 wrist)
    {
        if (Carrying)
        {
            if (hand!=who) return -1;
            if (!tracked)
            {
                homed = false;
                lost += dt;
                if (lost>.22f) Drop();
                return -1;
            }
            lost = 0f;
            homed = wristAvailable && Vector3.Distance(grip,wrist)<(homed ? .141f : .103f);
            if (!grabbed)
            {
                ready[who] = false;
                return Finish();
            }
            cartridges[side].SetPositionAndRotation(homed ? wrist : grip,homed ? Quaternion.identity : rotation);
            return -1;
        }
        if (!free || !tracked) { ready[who] = false; return -1; }
        if (!grabbed) { ready[who] = true; return -1; }
        if (!ready[who]) return -1;
        ready[who] = false;
        int target = 1-who;
        if (Vector3.Distance(homes[target],grip)<.087f) StartCarry(target,who);
        return -1;
    }

    internal static float RayDistance(Ray ray,Vector3 at)
    {
        float depth = Vector3.Dot(at-ray.origin,ray.direction);
        return depth<.08f || depth>1.7f ? 100f : Vector3.Distance(ray.GetPoint(depth),at);
    }

    internal bool Desktop(Ray view,bool press,Vector3 left,Vector3 right,out int completed)
    {
        completed = -1;
        if (Carrying && hand==2)
        {
            homed = true;
            cartridges[side].position = side==0 ? left : right;
            if (press) completed = Finish();
            return true;
        }
        if (!press || Carrying) return false;
        float a = Charges(0)<Capacity ? RayDistance(view,homes[0]) : 100f;
        float b = Charges(1)<Capacity ? RayDistance(view,homes[1]) : 100f;
        return Mathf.Min(a,b)<.079f && StartCarry(a<b ? 0 : 1,2);
    }

    internal string Prompt(bool vr) => vr ? "BRING THE CARTRIDGE TO ITS SHOOTER\nOPEN YOUR HAND TO LOAD" : "E: LOAD FLUID";
}