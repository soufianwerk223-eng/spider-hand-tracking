using System.Collections.Generic;
using UnityEngine;

// The release and dropped vials live entirely in the game.
internal sealed class SkylineVialRelease
{
    const int City = 1 << 8;
    const float Contact = .035f;
    const float ReadyAt = .083f;
    const float GrabRadius = .125f;
    const float Radius = .022f;
    const int LooseLimit = 12;
    sealed class Loose
    {
        internal Transform model;
        internal Vector3 speed;
        internal int wrist, charges, holder = -1;
        internal bool atRest;
        internal float age, lost, dock;
    }

    readonly List<Loose> loose = new();
    readonly bool[] pressReady = new bool[2], grabReady = new bool[2];
    readonly bool[] removed = new bool[2];
    readonly float[] pressTravel = new float[2];
    internal bool Holding => HeldBy(0)!=null || HeldBy(1)!=null;
    internal bool Removed(int wrist) => removed[wrist];
    internal void Seat(int wrist) => removed[wrist] = false;

    internal bool Press(int wrist,bool valid,Vector3 finger,Vector3 latch,float dt)
    {
        if (!valid || removed[wrist] || dt<=0f || dt>.085f)
        {
            pressReady[wrist] = false;
            pressTravel[wrist] = 0f;
            return false;
        }
        float distance = Vector3.Distance(finger,latch);
        if (distance>=ReadyAt) { pressReady[wrist] = true; pressTravel[wrist] = 0f; }
        if (!pressReady[wrist]) return false;
        if (distance>Contact) { pressTravel[wrist] = 0f; return false; }
        pressTravel[wrist] += dt;
        if (pressTravel[wrist]<.025f) return false;
        pressReady[wrist] = false;
        pressTravel[wrist] = 0f;
        return true;
    }

    internal bool Pop(int wrist,int charges,Transform vial,Vector3 outward,Vector3 inherited)
    {
        if (removed[wrist] || !vial) return false;
        if (loose.Count>=LooseLimit)
        {
            int old = loose.FindIndex(x => x.holder<0 && x.atRest);
            if (old<0) return false;
            Object.Destroy(loose[old].model.gameObject);
            loose.RemoveAt(old);
        }
        var copy = Object.Instantiate(vial.gameObject).transform;
        copy.name = "Loose web-fluid vial";
        copy.SetPositionAndRotation(vial.position+outward*.035f,vial.rotation);
        copy.localScale = vial.lossyScale;
        copy.gameObject.SetActive(true);
        var speed = outward.normalized*.66f + Vector3.up*.27f;
        loose.Add(new Loose { model=copy,speed=speed+Vector3.ClampMagnitude(inherited,12f),wrist=wrist,charges=charges });
        removed[wrist] = true;
        vial.gameObject.SetActive(false);
        return true;
    }

    Loose HeldBy(int hand)
    {
        foreach (var item in loose) if (item.holder==hand) return item;
        return null;
    }

    Loose Nearest(Vector3 point)
    {
        Loose best = null;
        float limit = GrabRadius*GrabRadius;
        foreach (var item in loose)
        {
            if (item.holder>=0 || item.age<.09f || !item.model.gameObject.activeInHierarchy) continue;
            float distance = (item.model.position-point).sqrMagnitude;
            if (distance<limit) { limit=distance; best=item; }
        }
        return best;
    }

    internal bool ReadHand(int hand,bool tracked,bool fist,bool open,Vector3 point,Quaternion turn,
        float dt,bool free,bool portReady,Vector3 port,System.Action<int,int> install,Transform bag=null)
    {
        var item = HeldBy(hand);
        if (item==null)
        {
            if (!tracked || !free) { grabReady[hand] = false; return false; }
            var nearby = Nearest(point);
            if (open) grabReady[hand] = nearby!=null;
            if (!fist) return false;
            bool grab = grabReady[hand] && nearby!=null;
            grabReady[hand] = false;
            if (!grab) return false;
            item = nearby;
            item.model.SetParent(null,true);
            item.holder = hand;
            item.speed = Vector3.zero;
            item.atRest = false;
            item.lost = item.dock = 0f;
        }

        if (!tracked)
        {
            item.dock = 0f;
            item.lost += dt;
            if (item.lost>.20f) Drop(item);
            return true;
        }
        item.lost = 0f;
        bool atPort = portReady && item.wrist==1-hand && Vector3.Distance(point,port)<.108f;
        if (atPort && fist) item.dock += dt;
        if (!atPort) item.dock = 0f;
        if (open)
        {
            if (atPort && item.dock>=.040f)
            {
                Seat(item.wrist);
                install(item.wrist,item.charges);
                Object.Destroy(item.model.gameObject);
                loose.Remove(item);
            }
            else if (!TryStore(item,point,turn,bag)) Drop(item);
            return true;
        }
        item.model.SetPositionAndRotation(item.dock>=.040f ? port : point,turn);
        return true;
    }

    static bool TryStore(Loose item,Vector3 point,Quaternion turn,Transform bag)
    {
        if (!bag || !bag.gameObject.activeInHierarchy) return false;
        Vector3 p = bag.InverseTransformPoint(point);
        if (Mathf.Abs(p.x)>.118f || p.y<-.126f || p.y>.151f || Mathf.Abs(p.z)>.10f) return false;
        p = new Vector3(Mathf.Clamp(p.x,-.093f,.093f),Mathf.Clamp(p.y,-.086f,.082f),Mathf.Clamp(p.z,-.047f,.047f));
        item.model.SetParent(bag,false);
        item.model.SetLocalPositionAndRotation(p,Quaternion.Inverse(bag.rotation)*turn);
        item.holder = -1;
        item.atRest = true;
        item.speed = Vector3.zero;
        return true;
    }

    static void Drop(Loose item)
    {
        item.holder = -1;
        item.speed = Vector3.down*.24f;
        item.lost = item.dock = 0f;
    }

    internal void DropHeld()
    {
        foreach (var item in loose) if (item.holder>=0) Drop(item);
        grabReady[0] = grabReady[1] = false;
    }

    internal void Step(float dt)
    {
        dt = Mathf.Clamp(dt,0f,.04f);
        if (dt<=0f) return;
        for (int i=loose.Count-1;i>=0;i--)
        {
            var item = loose[i];
            if (item.holder>=0) continue;
            item.age += dt;
            if (item.atRest) continue;
            item.speed += Vector3.down*(9.81f*dt);
            Vector3 from = item.model.position, delta = item.speed*dt;
            item.model.Rotate(new Vector3(80f,130f,95f)*dt,Space.World);
            if (Physics.SphereCast(from,Radius,delta.normalized,out var hit,delta.magnitude,City,QueryTriggerInteraction.Ignore))
            {
                item.model.position = from+delta.normalized*Mathf.Max(0f,hit.distance-.003f);
                if (hit.normal.y>.65f)
                {
                    if (-item.speed.y>1.3f) item.speed = Vector3.Reflect(item.speed,hit.normal)*.28f;
                    else
                    {
                        item.speed = Vector3.zero;
                        item.atRest = true;
                        // The long axis rests parallel to the floor.
                        item.model.rotation = Quaternion.Euler(0f,item.model.eulerAngles.y,0f);
                    }
                }
                else item.speed = Vector3.Reflect(item.speed,hit.normal)*.27f;
            }
            else item.model.position = from+delta;
            if (item.model.position.y < -8f) { Object.Destroy(item.model.gameObject); loose.RemoveAt(i); }
        }
    }

    internal bool Verify(Transform vial,Transform bag=null)
    {
        bool Fail(string issue) { Debug.LogError("SKYLINE_VIAL_RELEASE_FAIL "+issue); return false; }
        if (!vial) return Fail("no Smart vial");
        Vector3 pad = new(0f,33.2f,3.8f);
        Vector3 before = vial.position;
        vial.position = pad;
        try
        {
            if (Press(0,true,pad,pad,.03f) || Press(0,true,pad+Vector3.forward*.14f,pad,.03f) ||
                Press(0,false,pad,pad,.03f)) return Fail("contact without a deliberate press");
            Press(0,true,pad+Vector3.forward*.14f,pad,.03f);
            if (!Press(0,true,pad,pad,.03f) || !Pop(0,7,vial,Vector3.right,Vector3.zero) ||
                Pop(0,7,vial,Vector3.right,Vector3.zero) || vial.gameObject.activeSelf || !Removed(0))
                return Fail("eject once and show empty socket");
            var item = loose[0];
            float firstHeight = item.model.position.y;
            for (int i=0;i<130;i++) Step(.02f);
            if (!item.atRest || item.model.position.y>=firstHeight-.4f || item.model.position.y<32f)
                return Fail("vial did not settle on the roof");
            int installed = -1;
            var point = item.model.position;
            void Load(int wrist,int count) { if (wrist==0) installed=count; }
            if (ReadHand(1,true,true,false,point,Quaternion.identity,.025f,true,true,pad,Load))
                return Fail("closed hand grabbed without opening");
            ReadHand(1,true,false,true,point,Quaternion.identity,.025f,true,true,pad,Load);
            if (!ReadHand(1,true,true,false,point,Quaternion.identity,.025f,true,true,pad,Load) || !Holding)
                return Fail("vial was not grabbable after landing");
            if (bag)
            {
                Vector3 chosen = new(.071f,.031f,-.020f);
                Vector3 pocket = bag.TransformPoint(chosen);
                ReadHand(1,true,false,true,pocket,Quaternion.identity,.025f,true,false,pad,Load,bag);
                if (Holding || item.model.parent!=bag || (item.model.localPosition-chosen).sqrMagnitude>.0001f)
                    return Fail("the backpack did not retain the vial placement");
                ReadHand(1,true,false,true,item.model.position,Quaternion.identity,.025f,true,false,pad,Load,bag);
                ReadHand(1,true,true,false,item.model.position,Quaternion.identity,.025f,true,false,pad,Load,bag);
                if (!Holding || item.model.parent==bag) return Fail("could not recover vial from backpack");
            }
            ReadHand(1,true,true,false,pad,Quaternion.identity,.025f,true,true,pad,Load);
            ReadHand(1,true,true,false,pad,Quaternion.identity,.025f,true,true,pad,Load);
            ReadHand(1,true,false,true,pad,Quaternion.identity,.025f,true,true,pad,Load);
            if (Holding || Removed(0) || installed!=7 || loose.Count!=0)
                return Fail("reseating changed the remaining fluid");
            Debug.Log("SKYLINE_VIAL_RELEASE_OK deliberate press, pop once, roof landing, tracked grab, reseat preserves charge");
            return true;
        }
        finally
        {
            foreach (var item in loose) Object.Destroy(item.model.gameObject);
            loose.Clear();
            Seat(0);
            vial.position = before;
            vial.gameObject.SetActive(true);
        }
    }
}