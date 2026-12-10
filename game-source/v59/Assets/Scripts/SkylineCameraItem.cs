using UnityEngine;

// The same camera prop moves between the hand, the bag, and the world.
internal sealed class SkylineCameraItem
{
    readonly SkylinePocketCamera camera;
    readonly Transform store;
    readonly bool[] ready = new bool[2];
    float lost, fallSpeed;
    bool falling;
    int hand = -1;
    internal int Hand => hand;
    internal bool Holding => hand>=0;
    internal bool Stored => camera.Root.parent==store;
    internal SkylinePocketCamera Lens => camera;

    internal SkylineCameraItem(SkylinePocketCamera camera,Transform store)
    {
        this.camera = camera;
        this.store = store;
        PutAway(new Vector3(-.040f,-.062f,.022f),Quaternion.identity);
    }

    static bool InStorage(Vector3 p) => Mathf.Abs(p.x)<.115f && p.y>-.125f && p.y<.15f && Mathf.Abs(p.z)<.11f;
    static Vector3 Inside(Vector3 p) => new(Mathf.Clamp(p.x,-.063f,.063f),
        Mathf.Clamp(p.y,-.087f,.087f),Mathf.Clamp(p.z,-.042f,.042f));

    void PutAway(Vector3 local,Quaternion turn)
    {
        camera.Root.SetParent(store,false);
        camera.Root.SetLocalPositionAndRotation(Inside(local),turn);
        camera.SetHeld(false);
        hand = -1;
        falling = false;
    }

    void PickUp(int who)
    {
        camera.Root.SetParent(null,true);
        hand = who;
        falling = false;
        lost = 0f;
        camera.SetHeld(true);
    }

    void LetGo(bool bagOpen,bool trackingRelease)
    {
        var local = store.InverseTransformPoint(camera.Root.position);
        if (trackingRelease && bagOpen && InStorage(local))
            PutAway(local,Quaternion.Inverse(store.rotation)*camera.Root.rotation);
        else
        {
            camera.SetHeld(false);
            hand = -1;
            fallSpeed = -.2f;
            falling = true;
        }
    }

    internal bool ReadHand(int who,bool tracked,bool fist,bool open,Vector3 position,Quaternion rotation,float dt,bool free,bool bagOpen)
    {
        if (hand==who)
        {
            if (!tracked)
            {
                lost += dt;
                if (lost>.30f) LetGo(bagOpen,false);
                return true;
            }
            lost = 0f;
            camera.Root.SetPositionAndRotation(position+rotation*new Vector3(0f,.031f,.033f),rotation);
            if (open) { LetGo(bagOpen,true); ready[who] = false; }
            return true;
        }
        if (!tracked || !free || hand>=0 || (Stored && !bagOpen))
        {
            ready[who] = false;
            return false;
        }
        bool near = (position-camera.Root.position).sqrMagnitude<.103f*.103f;
        if (open) ready[who] = near;
        if (!fist) return false;
        bool take = near && ready[who];
        ready[who] = false;
        if (!take) return false;
        PickUp(who);
        camera.Root.SetPositionAndRotation(position+rotation*new Vector3(0f,.031f,.033f),rotation);
        return true;
    }

    internal void Step(float dt)
    {
        if (!falling || dt<=0f) return;
        var point = camera.Root.position;
        fallSpeed -= 9.81f*dt;
        if (Physics.SphereCast(point,.035f,Vector3.down,out var hit,-fallSpeed*dt,1<<8,QueryTriggerInteraction.Ignore))
        {
            camera.Root.position = point+Vector3.down*Mathf.Max(0f,hit.distance-.003f);
            camera.Root.rotation = Quaternion.Euler(0f,camera.Root.eulerAngles.y,0f);
            falling = false;
        }
        else camera.Root.position += Vector3.up*(fallSpeed*dt);
        if (camera.Root.position.y < -8f) ResetIntoBag();
    }

    internal void ResetIntoBag()
    {
        if (!Stored) PutAway(new Vector3(-.040f,-.062f,.022f),Quaternion.identity);
        ready[0] = ready[1] = false;
    }

    internal void DesktopToggle(Transform view,bool bagOpen)
    {
        if (Holding) ResetIntoBag();
        else if (bagOpen)
        {
            PickUp(1);
            DesktopPose(view);
        }
    }

    internal void DesktopPose(Transform view)
    {
        if (Holding) camera.Root.SetPositionAndRotation(view.TransformPoint(new Vector3(.20f,-.22f,.49f)),view.rotation);
    }

    internal bool Verify()
    {
        bool Fail(string why) { Debug.LogError("SKYLINE_CAMERA_ITEM_FAIL "+why); return false; }
        var originalPosition = camera.Root.localPosition;
        var originalTurn = camera.Root.localRotation;
        Vector3 p = camera.Root.position;
        if (ReadHand(0,true,false,true,p,Quaternion.identity,.025f,true,false) ||
            ReadHand(0,true,true,false,p,Quaternion.identity,.025f,true,false)) return Fail("grabbed through closed bag");
        ReadHand(0,true,false,true,p,Quaternion.identity,.025f,true,true);
        if (!ReadHand(0,true,true,false,p,Quaternion.identity,.025f,true,true) || Stored || !Holding)
            return Fail("could not take camera out");
        Vector3 chosen = new(.054f,-.026f,.023f);
        ReadHand(0,true,false,true,store.TransformPoint(chosen)-new Vector3(0,.031f,.033f),
            Quaternion.identity,.025f,true,true);
        bool works = Stored && !Holding && (camera.Root.localPosition-chosen).sqrMagnitude<.0001f;
        PutAway(originalPosition,originalTurn);
        if (!works) return Fail("camera did not preserve the position chosen inside the bag");
        Debug.Log("SKYLINE_CAMERA_ITEM_OK take out, free placement and closed bag protection");
        return true;
    }
}