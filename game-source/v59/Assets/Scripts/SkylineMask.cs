using UnityEngine;

// The mask is a cloth prop. The first-person camera never looks through its outside mesh.
// In the hands it is simulated fabric; once on, the visor shows what you would see from inside.
public sealed class SkylineMask
{
    const int OutsideOnlyLayer = 9;
    const float PullOnTime = .30f;
    readonly Transform tableMask, carriedMask, wornMask;
    readonly Transform rest;
    readonly Vector3 restHome;
    bool stowed;        // still inside the shut suitcase
    float sunk;         // how far below its place it is while it rises out
    readonly Transform head;
    readonly AudioSource foley;
    readonly AudioClip maskOn, maskOff;
    readonly SkylineClothData data;
    readonly SkylineCloth cloth;
    readonly SkylineMaskVisor visor;
    internal int MaskOnCues { get; private set; }
    internal int MaskOffCues { get; private set; }
    readonly Vector3 tableRoot, standTop, neckCentre;
    readonly Quaternion tableRotation = Quaternion.Euler(0,180f,0);
    readonly bool[] ready = new bool[2];
    struct HandSample
    {
        public bool Tracked, Closed, Busy;
        public Vector3 Position;
    }
    readonly HandSample[] hands = new HandSample[2];
    readonly bool[] grips = new bool[2];
    readonly float[] gone = new float[2];
    readonly float[] handSide = new float[2];
    float soloTime, fitTime, drape, dropTime, floorTime, pulling;
    Vector3 rigWas;
    bool fitArmed, removeArmed;
    Vector3 removeOrigin;
    public bool Dropping { get; private set; }
    public int SupportCount => (grips[0] ? 1 : 0) + (grips[1] ? 1 : 0);
    public float Drape => drape;
    float lastYaw;
    public int Carrier { get; private set; } = -1;
    public bool Worn { get; private set; }
    public Vector3 FittingPoint => tableRoot;
    internal Vector3 TableGrip(int i) => tableMask.TransformPoint(SideGrip(i == 0 ? 1f : -1f));
    internal Vector3 HeldGrip(int i) => cloth.GripPosition(i,carriedMask.rotation);
    internal SkylineCloth Cloth => cloth;
    internal SkylineMaskVisor Visor => visor;
    static Vector3 SideGrip(float side) => new Vector3(side*.061f,-.041f,.029f);
    public Transform Exterior => wornMask;
    public Transform Preview => tableMask;
    public Transform Carry => carriedMask;

    public SkylineMask(TextAsset model, GameObject stand, Material fabric, Material frame, Material lenses, Material baseMaterial, Camera camera)
    {
        head = camera.transform;
        foley = head.gameObject.AddComponent<AudioSource>();
        foley.playOnAwake = false;
        foley.spatialBlend = 0f;
        foley.dopplerLevel = 0f;
        foley.volume = .64f;
        maskOn = Resources.Load<AudioClip>("SkylineMaskOn");
        maskOff = Resources.Load<AudioClip>("SkylineMaskOff");
        camera.cullingMask &= ~(1 << OutsideOnlyLayer);
        var baseTop = new Vector3(0,32.933f,.90f);     // middle nest of the suitcase
        var pedestal = Object.Instantiate(stand).transform;
        pedestal.name = "Mask rest";
        var plate = pedestal.GetComponentsInChildren<Renderer>();
        foreach (var r in plate) r.sharedMaterial = baseMaterial;
        Bounds plateBounds = BoundsOf(pedestal);
        pedestal.position += baseTop - new Vector3(plateBounds.center.x,plateBounds.min.y,plateBounds.center.z);
        standTop = baseTop + Vector3.up * (plateBounds.size.y - .005f);
        rest = pedestal;
        restHome = pedestal.position;

        data = new SkylineClothData(model.bytes);
        tableMask = data.Build("Cloth mask | table",fabric,frame,lenses,data.RestCloth,data.RestFrames,data.RestLenses).transform;
        neckCentre = BottomCentre(tableMask);
        tableRoot = standTop - tableRotation * neckCentre;
        SetTablePose(tableRotation);

        // The held mask is a pose that follows the hands, plus the simulated fabric that hangs from it.
        carriedMask = new GameObject("Cloth mask | held").transform;
        cloth = new SkylineCloth(data,fabric,frame,lenses);
        cloth.SetGrip(0,SideGrip(1f));
        cloth.SetGrip(1,SideGrip(-1f));
        cloth.Reset(tableMask.position,tableRotation);
        var near = new MaterialPropertyBlock();
        near.SetFloat("_NearHide",.11f);
        cloth.Visual.Find("MaskFabric").GetComponent<Renderer>().SetPropertyBlock(near);

        wornMask = data.Build("Cloth mask | worn exterior",fabric,frame,lenses,data.RestCloth,data.RestFrames,data.RestLenses).transform;
        wornMask.SetParent(head,false);
        wornMask.localRotation = Quaternion.identity;
        wornMask.localPosition = Vector3.zero;
        foreach (var t in wornMask.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = OutsideOnlyLayer;
        visor = new SkylineMaskVisor(head);
        Show();
    }

    static Vector3 BottomCentre(Transform root)
    {
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.name != "MaskFabric") continue;
            var vertices = filter.sharedMesh.vertices;
            Matrix4x4 toBase = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            float lowest = float.PositiveInfinity;
            foreach (var v in vertices) lowest = Mathf.Min(lowest,toBase.MultiplyPoint3x4(v).y);
            var min = new Vector3(float.PositiveInfinity,lowest,float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity,lowest,float.NegativeInfinity);
            foreach (var v in vertices)
            {
                Vector3 p = toBase.MultiplyPoint3x4(v);
                if (p.y > lowest + .008f) continue;
                min.x = Mathf.Min(min.x,p.x); min.z = Mathf.Min(min.z,p.z);
                max.x = Mathf.Max(max.x,p.x); max.z = Mathf.Max(max.z,p.z);
            }
            return (min+max)*.5f;
        }
        throw new System.Exception("Can't find the cloth mask cuff");
    }

    void SetTablePose(Quaternion rotation)
    {
        tableMask.SetPositionAndRotation(standTop + Vector3.down*sunk - rotation * neckCentre,rotation);
    }

    static Bounds BoundsOf(Transform root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        Bounds all = renderers[0].bounds;
        foreach (var r in renderers) all.Encapsulate(r.bounds);
        return all;
    }

    public void ReadHand(int index, bool tracked, bool closed, bool busy, Vector3 hand)
    {
        hands[index] = new HandSample { Tracked = tracked, Closed = closed, Busy = busy,
            Position = tracked ? hand : hands[index].Position };
    }

    Vector3 DisplayGrip(int i)
    {
        if (Carrier >= 0) return HeldGrip(i);
        if (!Worn) return TableGrip(i);
        return head.TransformPoint(SideGrip(i == 0 ? -1f : 1f) + Vector3.forward*.07f);
    }

    public void ResolveHands(float dt)
    {
        if (Dropping) return;
        int previous = SupportCount;
        int priorCarrier = Carrier;
        for (int i=0;i<2;i++)
        {
            var h = hands[i];
            if (grips[i])
            {
                gone[i] = h.Tracked ? 0f : gone[i]+dt;
                if ((h.Tracked && !h.Closed) || gone[i] > .16f)
                {
                    grips[i] = false;
                    ready[i] = false;
                }
                continue;
            }

            // Require an open hand close to the proper side before accepting its grip.
            float reach = Carrier >= 0 ? .215f : Worn ? .157f : .163f;
            bool near = !h.Busy && h.Tracked && Vector3.Distance(h.Position,DisplayGrip(i)) < reach;
            if (!h.Closed) { ready[i] = near; continue; }
            if (!near || !ready[i]) { ready[i] = false; continue; }
            grips[i] = true;
            gone[i] = 0f;
            ready[i] = false;
        }
        int count = SupportCount;
        if (Worn)
        {
            // Closing a hand near the face is not enough. Take both sides and pull outward.
            if (count != 2) { removeArmed=false; return; }
            if (!hands[0].Tracked || !hands[1].Tracked) return;
            Vector3 at = FaceOffset();
            if (!removeArmed)
            {
                if (at.z < .176f && at.y < .105f) { removeOrigin=at; removeArmed=true; }
                return;
            }
            if (at.z-removeOrigin.z < .09f && at.y-removeOrigin.y < .12f) return;
            removeArmed=false;
            Carrier = grips[0] ? 0 : 1;
            BeginCarry(true);
            return;
        }
        if (count == 0)
        {
            if (previous > 0) BeginDrop();
            return;
        }

        Carrier = grips[0] ? 0 : 1;
        if (previous == 0) BeginCarry(false);
        if (previous != count || priorCarrier != Carrier)
        {
            soloTime=0f;
            fitTime=0f;
            fitArmed=false;
        }
        if (count == 1) soloTime += dt;
        else
        {
            Vector3 at = FaceOffset();
            bool bothSeen = hands[0].Tracked && hands[1].Tracked;
            // Learn the start of the pull only with both hands tracked.
            if (bothSeen && (at.z > .30f || at.y < -.26f)) fitArmed = true;
            bool brieflyOccluded = fitTime >= .045f && (hands[0].Tracked || hands[1].Tracked) &&
                gone[0] <= .12f && gone[1] <= .12f;
            fitTime = fitArmed && FitDistance(at) && (bothSeen || brieflyOccluded) ? fitTime+dt : 0f;
            if (fitTime >= .13f)
            {
                SetWorn(true);
                Clear();
                // the fabric keeps going: it stretches open and travels the last stretch to the face
                pulling = PullOnTime;
                Show();
                return;
            }
        }

        Vector3 p = hands[Carrier].Position;
        Vector3 look = Vector3.ProjectOnPlane(head.position - p,Vector3.up);
        if (look.sqrMagnitude < .0001f) look = -head.forward;
        if (count == 2)
        {
            Vector3 axis = Vector3.ProjectOnPlane((hands[1].Position-hands[0].Position)*handSide[1],Vector3.up);
            if (axis.sqrMagnitude > .002f)
            {
                Vector3 normal = Vector3.Cross(axis.normalized,Vector3.up);
                if (Vector3.Dot(normal,look) > .12f) look = normal;
            }
        }
        Quaternion pose = Quaternion.LookRotation(look);
        if (count == 1)
            pose *= Quaternion.AngleAxis(handSide[Carrier]*Mathf.Lerp(4f,29f,soloTime/1.05f),Vector3.forward);
        carriedMask.rotation = Quaternion.Slerp(carriedMask.rotation,pose,1f-Mathf.Exp(-16f*dt));

        Vector3 before = carriedMask.position;
        Vector3 target = count == 2
            ? (hands[0].Position + hands[1].Position)*.5f - carriedMask.rotation*SideGrip(0)
            : p - carriedMask.rotation*SideGrip(handSide[Carrier]) - Vector3.up*(.088f*Mathf.Pow(Mathf.Clamp01(soloTime/1.05f),2));
        if (hands[Carrier].Tracked)
            carriedMask.position = Vector3.Lerp(before,target,1f-Mathf.Exp(-35f*dt));
        if (count == 1 && soloTime >= 1.05f) BeginDrop();
    }

    void BeginCarry(bool fromFace)
    {
        var from=fromFace ? wornMask : tableMask;
        carriedMask.SetPositionAndRotation(from.position,from.rotation);
        handSide[0]=fromFace ? -1f : 1f;
        handSide[1]=-handSide[0];
        cloth.SetGrip(0,SideGrip(handSide[0]));
        cloth.SetGrip(1,SideGrip(handSide[1]));
        cloth.Reset(from.position,from.rotation);
        rigWas=RigPosition;
        soloTime=fitTime=pulling=0f;
        fitArmed=false;
        SetWorn(false);
        Show();
    }

    Vector3 FaceOffset()
    {
        // Looking down to grab the mask does not tilt the fitting zone.
        Vector3 forward = Vector3.ProjectOnPlane(head.forward,Vector3.up).normalized;
        if (forward.sqrMagnitude < .01f) forward = Vector3.Cross(head.right,Vector3.up).normalized;
        Vector3 delta = (hands[0].Position+hands[1].Position)*.5f-head.position;
        return new Vector3(Vector3.Dot(delta,Vector3.Cross(Vector3.up,forward)),delta.y,Vector3.Dot(delta,forward));
    }

    bool FitDistance(Vector3 at)
    {
        float spacing = Vector3.Distance(hands[0].Position,hands[1].Position);
        return at.z > -.05f && at.z < .205f && at.y > -.195f && at.y < .13f &&
               Mathf.Abs(at.x) < .17f && spacing > .08f && spacing < .43f;
    }

    void Clear()
    {
        Carrier = -1;
        grips[0] = grips[1] = false;
        ready[0] = ready[1] = false;
        gone[0] = gone[1] = 0f;
        fitTime = soloTime = 0f;
        fitArmed = removeArmed = false;
        Dropping = false;
        Show();
    }

    void BeginDrop()
    {
        Carrier = -1;
        grips[0] = grips[1] = false;
        ready[0] = ready[1] = false;
        dropTime = floorTime = pulling = 0f;
        Dropping = true;
        SetWorn(false);
        Show();
    }

    void SetWorn(bool wearing)
    {
        if (Worn == wearing) return;
        Worn = wearing;
        visor.Wear(wearing);
        var clip = wearing ? maskOn : maskOff;
        if (!clip) return;
        foley.PlayOneShot(clip);
        if (wearing) MaskOnCues++;
        else MaskOffCues++;
    }

    public void Toggle()
    {
        if (Carrier >= 0 || Dropping) return;
        Clear();
        pulling=0f;
        SetWorn(!Worn);
        Show();
    }
    public void CancelCarry()
    {
        pulling = 0f;
        Clear();
    }

    void Show()
    {
        bool loose = Carrier >= 0 || Dropping;
        carriedMask.gameObject.SetActive(loose);
        cloth.Visual.gameObject.SetActive(loose || pulling > 0f);
        wornMask.gameObject.SetActive(Worn);
        tableMask.gameObject.SetActive(!stowed && Carrier < 0 && !Dropping);
        SetTablePose(tableRotation);
        lastYaw = 0;
    }

    // The suitcase decides when the mask on its stand can be seen, and how far it has risen.
    internal void Present(bool visible, float below)
    {
        stowed = !visible;
        sunk = below;
        rest.gameObject.SetActive(visible);
        rest.position = restHome + Vector3.down*below;
        tableMask.gameObject.SetActive(visible && Carrier < 0 && !Dropping);
        SetTablePose(tableRotation);
    }

    Vector3 RigPosition => head.parent ? head.parent.position : Vector3.zero;

    public void Step(float dt)
    {
        if (Worn)
        {
            // The bust on the stand is a fitting preview, not a second camera.
            float yaw = Mathf.DeltaAngle(0f,head.localEulerAngles.y);
            lastYaw = Mathf.Lerp(lastYaw,Mathf.Clamp(yaw,-30f,30f),1f-Mathf.Exp(-11f*dt));
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f,head.localEulerAngles.x),-20f,20f);
            SetTablePose(tableRotation * Quaternion.Euler(pitch*.24f,-lastYaw,0));
        }
        drape = Mathf.Lerp(drape,Dropping ? 1f : SupportCount == 1 ? .84f : 0f,1f-Mathf.Exp(-11f*dt));
        if (Carrier >= 0 || Dropping || pulling > 0f) Simulate(dt);
        visor.Step(dt);
    }

    void Simulate(float dt)
    {
        // Walking or swinging carries the fabric with you; only your hands should fling it.
        Vector3 rig = RigPosition;
        if (!Dropping) cloth.Shift(rig-rigWas);
        rigWas = rig;

        float memory = 0f, floor = -1000f, flare = 0f;
        cloth.Pins[0].Active = cloth.Pins[1].Active = false;
        cloth.ClearPokes();
        if (pulling > 0f)
        {
            pulling -= dt;
            float along = 1f - Mathf.Clamp01(pulling/PullOnTime);
            float ease = 1f-Mathf.Exp(-18f*dt);
            carriedMask.SetPositionAndRotation(Vector3.Lerp(carriedMask.position,head.position,ease),
                                               Quaternion.Slerp(carriedMask.rotation,head.rotation,ease));
            memory = 5f;
            flare = .34f*Mathf.Sin(along*Mathf.PI*.9f);
        }
        else if (Dropping)
        {
            if (Physics.Raycast(cloth.Centre + Vector3.up*.12f,Vector3.down,out var hit,6f,1<<8,
                QueryTriggerInteraction.Ignore) && hit.normal.y > .55f)
                floor = hit.point.y;
        }
        else
        {
            for (int i=0;i<2;i++)
            {
                cloth.Pins[i].Active = grips[i];
                cloth.Pins[i].Anchor = hands[i].Position;
                if (!grips[i] && hands[i].Tracked) cloth.Poke(hands[i].Position);
            }
            if (SupportCount == 2)
            {
                // Pulling the hands apart stretches the fabric, up to what spandex would give.
                Vector3 middle = (hands[0].Position+hands[1].Position)*.5f;
                Vector3 half = hands[1].Position-middle;
                float length = half.magnitude;
                half = length > .001f ? half*(Mathf.Clamp(length,.044f,.096f)/length)
                                      : carriedMask.rotation*SideGrip(handSide[1])*.9f;
                cloth.Pins[0].Anchor = middle-half;
                cloth.Pins[1].Anchor = middle+half;
                memory = 1f;
            }
            else memory = Mathf.Lerp(.7f,.04f,soloTime/.4f);
        }

        cloth.Simulate(dt,carriedMask.position,carriedMask.rotation,memory,floor,flare);
        if (Dropping)
        {
            carriedMask.position = cloth.Centre - carriedMask.rotation*data.CageCentre;
            dropTime += dt;
            if (floorTime > 0f) floorTime += dt;
            else if (cloth.Lowest < floor+.012f) floorTime = dt;
            if (floorTime > 2.3f || dropTime > 3.5f) { Clear(); return; }
        }
        cloth.Present(carriedMask.rotation,head.position);
        if (pulling <= 0f && Carrier < 0 && !Dropping) Show();
    }
}
