using UnityEngine;

internal static class SkylineFluidPouchChecks
{
    internal static bool Run(SkylineFluidPouch pouch)
    {
        const float dt=.02f;
        Vector3 eye=new(100f,33.65f,100f), port=eye+new Vector3(-.25f,-.21f,.31f);
        int target=-1, fills=0;
        bool canFill=true, available=true, free=true;
        bool Fill(int side)
        {
            if (!canFill) return false;
            target=side;
            fills++;
            return true;
        }

        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_HIP_POUCH_FAIL "+issue);
            return false;
        }

        int Read(int hand,bool fist,Vector3 position,bool tracked=true,bool open=true) =>
            pouch.ReadHand(hand,tracked,fist,!fist&&open,position,Quaternion.identity,dt,free,
                available,port,Quaternion.identity,Fill);

        bool Grab(int who,int slot)
        {
            Read(who,false,pouch.Slot(slot));
            Read(who,true,pouch.Slot(slot));
            return pouch.Carrying;
        }

        void Dock(int who)
        {
            for (int i=0;i<4;i++) Read(who,true,port);
        }

        void ReturnToTable()
        {
            pouch.Drop();
            for (int i=0;i<55;i++) pouch.TickRestock(true,dt);
        }

        ReturnToTable();
        pouch.Place(eye,Vector3.forward,1.65f,dt,true);
        Vector3 slot0=pouch.Slot(0);
        pouch.Place(eye,Vector3.down,1.65f,dt,true);
        if (Vector3.Distance(slot0,pouch.Slot(0))>.001f)
            return Fail("looking straight down turned the hip");

        Read(1,true,slot0);
        if (pouch.Carrying) return Fail("a preclosed fist picked up a vial");
        free=false;
        if (Grab(1,0)) return Fail("overlapping interaction picked up a vial");
        free=true;
        if (!Grab(1,0) || pouch.Stock!=2) return Fail("a fresh right-hand grab didn't hold a spare");
        Dock(1);
        Read(0,false,port);
        if (!pouch.Carrying || pouch.PreviewTarget!=0)
            return Fail("other hand disturbed the carrier or wrong port was selected");
        if (Read(1,false,port)!=0 || fills!=1 || target!=0 || pouch.Stock!=1)
            return Fail("right-hand vial didn't refill exactly the left wrist");

        if (Grab(0,0)) return Fail("an empty slot grabbed its neighbor");
        if (!Grab(0,1)) return Fail("left hand could not reach the remaining spare");
        Dock(0);
        if (Read(0,false,port+Vector3.right*.3f)!=-1 || fills!=1 || pouch.Stock!=1)
            return Fail("opening away from the port spent a spare");
        if (!Grab(0,1)) return Fail("cancelled spare did not return");
        Dock(0);
        if (Read(0,false,port,true,false)!=-1 || !pouch.Carrying || fills!=1)
            return Fail("partial fingers were treated as a release");
        if (Read(0,false,port,false)!=-1 || Read(0,false,port)!=-1 || fills!=1 || pouch.Stock!=1)
            return Fail("tracking loss and open reacquisition refilled a wrist");

        if (!Grab(0,1)) return Fail("reacquisition did not restore the spare");
        available=false;
        Dock(0);
        if (Read(0,false,port)!=-1 || fills!=1 || pouch.Stock!=1)
            return Fail("a missing or unequipped shooter consumed a spare");
        available=true;
        canFill=false;
        if (!Grab(0,1)) return Fail("could not try a refill with a full shooter");
        Dock(0);
        if (Read(0,false,port)!=-1 || fills!=1 || pouch.Stock!=1)
            return Fail("a full shooter consumed a spare");
        canFill=true;

        if (!Grab(0,1)) return Fail("left hand could not load last vial");
        Dock(0);
        if (Read(0,false,port)!=1 || fills!=2 || target!=1 || pouch.Stock!=0)
            return Fail("final vial did not load exactly the right wrist");
        if (Grab(1,0) || pouch.Carrying) return Fail("empty pouch supplied a vial");
        for (int i=0;i<60;i++) pouch.TickRestock(false,dt);
        if (pouch.Stock!=0) return Fail("pouch restocked away from the bench");
        ReturnToTable();
        if (pouch.Stock!=SkylineFluidPouch.Capacity)
            return Fail("rooftop workbench did not replenish both vials");

        pouch.Place(eye,Vector3.forward,1.65f,dt,false);
        Debug.Log("SKYLINE_HIP_POUCH_OK both hands grab, opposite wrist release, off-port cancel, tracking safety, two-spare stock and rooftop restock");
        return true;
    }
}