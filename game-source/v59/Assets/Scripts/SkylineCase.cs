using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// The suitcase on the rooftop table. It starts shut: take hold of the front of the lid and lift.
// The latches flip, the lid swings up and the mask rises out of the middle.
public sealed class SkylineCase
{
    // middle of its underside, on the table top
    public static readonly Vector3 Place = new(0f,32.92f,.905f);
    static readonly Vector3 Hinge = new(0f,.058f,.28f);
    static readonly Vector3 LatchPivot = new(0f,.024f,-.289f);
    static readonly Vector3 Lip = new(0f,.012f,-.55f);     // front edge of the shut lid, from the hinge
    const float FullOpen = 118f;
    const float TakeOver = 55f;      // lifted this far, it swings the rest of the way by itself
    const float KeepOpen = 30f;      // let go below this and it drops shut again
    const float Reach = .14f;
    const float MaskDepth = .31f;

    enum State { Shut, Held, Opening, Falling, Open }

    readonly Transform lid, latches;
    readonly AudioSource sound;
    readonly AudioClip unlatch, swing, slam;
    readonly bool[] armed = new bool[2];
    State state = State.Shut;
    float angle, latch, rise, speed, grabOffset, lost;

    public int Holder { get; private set; } = -1;
    public int LatchCues { get; private set; }
    public int LidCues { get; private set; }
    public float Angle => angle;
    public bool Ready => state == State.Open && rise >= 1f;      // gear can be taken
    public bool ContentsVisible => angle > 22f;                  // the lid has cleared the shooters
    public bool MaskVisible => rise > 0f;
    public float MaskSunk => MaskDepth*(1f-Mathf.SmoothStep(0f,1f,rise));
    public Vector3 FrontEdge => Place + Hinge + Quaternion.Euler(angle,0f,0f)*Lip;

    SkylineCase()
    {
        var data = Resources.Load<TextAsset>("SkylineCase/CaseMesh");
        var atlas = Resources.Load<Texture2D>("SkylineCase/CaseAtlas");
        var shader = Resources.Load<Shader>("SkylineEnemy/SkylineEnemyDrone");
        unlatch = Resources.Load<AudioClip>("SkylineCaseLatch");
        swing = Resources.Load<AudioClip>("SkylineCaseOpen");
        slam = Resources.Load<AudioClip>("SkylineCaseShut");
        if (!data || !atlas || !shader || !unlatch || !swing || !slam) throw new System.Exception("The suitcase files are missing");
        var paint = new Material(shader) { mainTexture = atlas };

        var root = new GameObject("Gear suitcase").transform;
        root.position = Place;
        using (var reader = new BinaryReader(new MemoryStream(data.bytes)))
        {
            if (new string(reader.ReadChars(4)) != "CAS2") throw new System.Exception("Not a suitcase mesh");
            Part(root,"Case base",Vector3.zero,SkylineEnemyModel.ReadMesh(reader,"Case base"),paint);
            lid = Part(root,"Case lid",Hinge,SkylineEnemyModel.ReadMesh(reader,"Case lid"),paint);
            latches = Part(root,"Case latches",LatchPivot,SkylineEnemyModel.ReadMesh(reader,"Case latches"),paint);
        }
        // so a dropped mask lands on the foam instead of sinking through to the table
        root.gameObject.layer = 8;
        var floor = root.gameObject.AddComponent<BoxCollider>();
        floor.center = new Vector3(0f,.022f,0f);
        floor.size = new Vector3(.86f,.044f,.56f);

        sound = latches.gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.spatialBlend = .7f;
        sound.dopplerLevel = 0f;
        sound.minDistance = .6f;
        sound.maxDistance = 6f;
        Apply();
    }

    public static SkylineCase Create() => new();

    static Transform Part(Transform root, string name, Vector3 at, Mesh mesh, Material paint)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root,false);
        go.transform.localPosition = at;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = paint;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go.transform;
    }

    // how steeply the hand sits above the hinge, in the same degrees as the lid
    static float HandAngle(Vector3 hand)
    {
        Vector3 d = hand - (Place+Hinge);
        return Mathf.Atan2(d.y,-d.z)*Mathf.Rad2Deg;
    }

    bool AtEdge(Vector3 hand)
    {
        Vector3 d = hand - FrontEdge;
        return Mathf.Abs(d.x) < .44f && d.y*d.y + d.z*d.z < Reach*Reach;
    }

    // closed is a fist or a pinch. It has to start as an open hand, so passing by does nothing.
    public void ReadHand(int index, bool tracked, bool closed, Vector3 hand, float dt)
    {
        if (Holder == index)
        {
            if (!tracked)
            {
                lost += dt;
                if (lost > .25f) LetGo();
                return;
            }
            lost = 0f;
            if (!closed) { LetGo(); return; }
            angle = Mathf.Clamp(HandAngle(hand)-grabOffset,0f,FullOpen);
            if (angle >= TakeOver) { Holder = -1; Open(); }
            Apply();
            return;
        }
        if (!tracked) { armed[index] = false; return; }
        if (!closed) { armed[index] = true; return; }
        bool take = armed[index] && Holder < 0 && (state == State.Shut || state == State.Falling) && AtEdge(hand);
        armed[index] = false;
        if (!take) return;
        if (state == State.Shut) Click(unlatch,.8f);
        Holder = index;
        state = State.Held;
        grabOffset = HandAngle(hand)-angle;
        lost = speed = 0f;
    }

    void LetGo()
    {
        Holder = -1;
        if (angle >= KeepOpen) Open();
        else state = State.Falling;
    }

    public void Open()
    {
        if (state == State.Open || state == State.Opening) return;
        if (state == State.Shut) Click(unlatch,.8f);
        Holder = -1;
        state = State.Opening;
        speed = 0f;
        sound.PlayOneShot(swing,.8f);
        LidCues++;
    }

    public void OpenNow() => Pose(FullOpen,1f);

    public void Shut() => Pose(0f,0f);

    // jump straight to a lid angle, for tests and pictures
    internal void Pose(float lidAngle, float maskRise)
    {
        Holder = -1;
        armed[0] = armed[1] = false;
        angle = lidAngle;
        rise = maskRise;
        speed = lost = 0f;
        state = lidAngle <= 0f ? State.Shut : lidAngle >= FullOpen ? State.Open : State.Opening;
        latch = lidAngle > 0f ? 1f : 0f;
        Apply();
    }

    public void Step(float dt)
    {
        if (dt <= 0f) return;
        if (state == State.Opening)
        {
            // a soft push that settles against the stay, like a gas strut
            speed = Mathf.MoveTowards(speed,Mathf.Min(150f,(FullOpen-angle)*5f+12f),600f*dt);
            angle = Mathf.Min(FullOpen,angle+speed*dt);
            if (angle >= FullOpen) state = State.Open;
        }
        else if (state == State.Falling)
        {
            speed += 500f*dt;
            angle = Mathf.Max(0f,angle-speed*dt);
            if (angle <= 0f) { state = State.Shut; Click(slam,.9f); }
        }
        latch = Mathf.MoveTowards(latch,state == State.Shut ? 0f : 1f,dt*8f);
        if ((state == State.Open || state == State.Opening) && angle > 60f) rise = Mathf.Min(1f,rise+dt/.8f);
        Apply();
    }

    void Click(AudioClip clip, float volume)
    {
        sound.PlayOneShot(clip,volume);
        LatchCues++;
    }

    void Apply()
    {
        lid.localRotation = Quaternion.Euler(angle,0f,0f);
        latches.localRotation = Quaternion.Euler(-110f*latch,0f,0f);
    }
}
