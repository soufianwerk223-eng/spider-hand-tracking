using UnityEngine;
using UnityEngine.InputSystem;

// A guided checklist, not a gate. None of the movement or equipment needs this tutorial.
internal sealed class SkylineFirstMission
{
    const string Preference = "Skyline.FirstMission.Result.v1";
    const int Skipped = 1, Complete = 2;
    readonly bool persist;
    readonly Vector3 rooftop;
    readonly GameObject board;
    TextMesh readout, targetLabel;
    Transform skipPad, replayPad, target;
    readonly int[] watching = new int[2];
    readonly float[] holding = new float[2];
    readonly bool[] released = new bool[2];
    int stage, firstRing = -1, secondRing = -1, result;
    bool caseOpen, maskOn, leftOn, rightOn;

    SkylineFirstMission(Vector3 spawn, bool save)
    {
        rooftop = spawn;
        persist = save;
        result = save ? PlayerPrefs.GetInt(Preference,0) : 0;
        if (result != Skipped && result != Complete) result = 0;
        stage = result == Complete ? 7 : 0;
        if (!save) return;

        board = new GameObject("First mission | rooftop instructions");
        board.transform.position = spawn + new Vector3(1.48f,1.35f,1.16f);
        board.transform.rotation = Quaternion.Euler(0,39f,0);
        Label(board.transform,"FIRST SWING",new Vector3(0,.27f,0),.014f,new Color(.43f,.94f,.95f));
        readout = Label(board.transform,"",new Vector3(0,.11f,0),.009f,new Color(.91f,.93f,.95f));
        skipPad = Label(board.transform,"[ SKIP ]",new Vector3(-.25f,-.15f,-.018f),.010f,new Color(1f,.77f,.42f)).transform;
        replayPad = Label(board.transform,"[ REPLAY ]",new Vector3(.21f,-.15f,-.018f),.010f,new Color(.43f,.94f,.95f)).transform;
        Label(board.transform,"PINCH BUTTON OR USE U / O",new Vector3(0,-.27f,0),.006f,new Color(.69f,.82f,.86f));
        Refresh();
    }

    internal static SkylineFirstMission Create(Vector3 spawn) => new SkylineFirstMission(spawn,true);
    internal static SkylineFirstMission Preview(Vector3 spawn) => new SkylineFirstMission(spawn,false);
    internal bool Active => result == 0;
    internal int SuitUpStep => Active && stage < 3 ? stage : -1;
    internal bool Suited => Active && stage == 3 && firstRing < 0 && maskOn && leftOn && rightOn;
    internal string Status
    {
        get
        {
            if (result == Skipped) return "FIRST SWING SKIPPED\nFREE PLAY";
            if (result == Complete) return "FIRST SWING COMPLETE\nFREE PLAY";
            switch (stage)
            {
                case 0: return "1 / 6  OPEN THE SUITCASE\nGRAB THE FRONT OF THE LID AND LIFT";
                case 1: return "2 / 6  PUT ON THE MASK\nTAKE BOTH SIDES TO YOUR FACE";
                case 2: return "3 / 6  CLIP ON BOTH WEB SHOOTERS\nGRAB WITH THE OPPOSITE HAND\n" +
                    (leftOn ? "LEFT: LOCKED" : "LEFT: READY") + "   " +
                    (rightOn ? "RIGHT: LOCKED" : "RIGHT: READY");
                case 3: return "4 / 6  SWING THROUGH TWO RINGS\nFIND THE TEAL LOOPS BESIDE THIS ROOF\n" + (firstRing < 0 ? "0 / 2 RINGS" : "1 / 2 RINGS");
                case 4: return "5 / 6  WEB THE TRAINING DRONE\nPELLET TO BIND, SWING WEB TO TETHER";
                case 5: return "6 / 6  PUNCH THE TETHERED DRONE\nSWING WEB ON THE BOUND DRONE\nTHRUST YOUR FREE FIST FORWARD";
                default: return "FIRST SWING COMPLETE\nFREE PLAY";
            }
        }
    }

    static TextMesh Label(Transform parent,string title,Vector3 position,float size,Color color)
    {
        var label=new GameObject("Mission label");
        label.transform.SetParent(parent,false);
        label.transform.localPosition=position;
        var text=label.AddComponent<TextMesh>();
        text.fontSize=64;
        text.characterSize=size;
        text.anchor=TextAnchor.MiddleCenter;
        text.alignment=TextAlignment.Center;
        text.text=title;
        text.color=color;
        return text;
    }

    internal void SetTrainingDrone(Transform drone)
    {
        if (!drone) return;
        target = drone;
        if (targetLabel) Object.Destroy(targetLabel.gameObject);
        var label = new GameObject("Training drone beacon");
        targetLabel = Label(label.transform,"TRAINING TARGET",Vector3.zero,.018f,new Color(1f,.78f,.36f));
        targetLabel.gameObject.SetActive(false);
    }

    void Refresh()
    {
        if (readout) readout.text=Status;
        if (skipPad) skipPad.gameObject.SetActive(Active);
        if (targetLabel) targetLabel.gameObject.SetActive(Active && stage>=4 && stage<=5);
    }

    internal void ObserveGear(bool open,bool worn,bool left,bool right)
    {
        bool changed = leftOn != left || rightOn != right;
        caseOpen=open; maskOn=worn; leftOn=left; rightOn=right;
        if (!Active) return;
        int previous=stage;
        if (stage < 3)
            stage = !caseOpen ? 0 : !maskOn ? 1 : leftOn && rightOn ? 3 : 2;
        if (stage!=previous || (stage==2 && changed)) Refresh();
    }

    internal void PassRing(int ringId)
    {
        if (!Active || stage!=3 || ringId<0 || ringId==firstRing) return;
        if (firstRing<0) firstRing=ringId;
        else { secondRing=ringId; stage=4; }
        Refresh();
    }

    bool IsTarget(Vector3 location) => target && (target.position-location).sqrMagnitude<1.3225f;

    internal void WebDrone(Vector3 location)
    {
        if (!Active || stage!=4 || !IsTarget(location)) return;
        stage=5;
        Refresh();
    }

    internal void PunchDrone(Vector3 location)
    {
        if (!Active || stage!=5 || !IsTarget(location)) return;
        stage=7;
        Store(Complete);
    }

    void Store(int outcome)
    {
        result=outcome;
        if (persist)
        {
            PlayerPrefs.SetInt(Preference,result);
            PlayerPrefs.Save();
        }
        Refresh();
    }

    internal void Skip()
    {
        if (Active) Store(Skipped);
    }

    internal void Replay()
    {
        stage=0;
        firstRing=secondRing=-1;
        Store(0);
        // Keep real equipment state; replay never takes a player's gear or moves them.
        ObserveGear(caseOpen,maskOn,leftOn,rightOn);
    }

    internal void Step(Vector3 playerFeet,bool vr,SkylineHands.Hand left,SkylineHands.Hand right,Transform rig,bool floorSet)
    {
        if (targetLabel && targetLabel.gameObject.activeSelf && target)
        {
            targetLabel.transform.position=target.position+Vector3.up*1.24f;
            Vector3 away=Vector3.ProjectOnPlane(target.position-playerFeet,Vector3.up);
            if (away.sqrMagnitude>.04f)
                targetLabel.transform.rotation=Quaternion.LookRotation(away);
        }
        if (!vr)
        {
            var keys=Keyboard.current;
            if (keys!=null && keys.uKey.wasPressedThisFrame) Skip();
            else if (keys!=null && keys.oKey.wasPressedThisFrame) Replay();
            return;
        }
        if (!rig || (playerFeet-rooftop).sqrMagnitude>16f) return;
        Vector3 height = floorSet ? Vector3.zero : Vector3.up*1.63f;
        ReadPad(0,left,rig,height);
        ReadPad(1,right,rig,height);
    }

    void ReadPad(int index,SkylineHands.Hand hand,Transform rig,Vector3 height)
    {
        if (hand==null || !hand.Visible || !hand.PinchReliable)
        {
            released[index]=false;
            watching[index]=0;
            holding[index]=0f;
            return;
        }
        if (!hand.Pinch)
        {
            released[index]=true;
            watching[index]=0;
            holding[index]=0f;
            return;
        }
        if (!released[index]) return;
        Vector3 at=rig.TransformPoint(hand.GrabPoint+height);
        int pad=Active && (at-skipPad.position).sqrMagnitude<.021f ? 1 :
            (at-replayPad.position).sqrMagnitude<.021f ? 2 : 0;
        if (pad!=watching[index]) { watching[index]=pad; holding[index]=0f; }
        if (pad==0) { released[index]=false; return; }
        holding[index]+=Mathf.Min(.04f,Time.deltaTime);
        if (holding[index]<.30f) return;
        released[index]=false;
        if (pad==1) Skip();
        else Replay();
    }

    internal bool Verify()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_FIRST_MISSION_FAIL "+issue);
            return false;
        }
        if (!target) return Fail("training target is not connected");
        Vector3 marked=target.position, wrong=marked+Vector3.right*3f;
        var test=new SkylineFirstMission(rooftop,false) {target=target};
        test.PassRing(1);
        test.PunchDrone(Vector3.zero);
        if (test.stage!=0 || !test.Active) return Fail("out-of-order activity advanced mission");
        test.ObserveGear(true,false,false,false);
        if (test.stage!=1) return Fail("suitcase was not credited");
        test.ObserveGear(true,true,false,false);
        if (test.stage!=2) return Fail("mask was not credited");
        test.ObserveGear(true,true,false,true);
        if (test.stage!=2 || !test.Status.Contains("RIGHT: LOCKED") || test.Suited)
            return Fail("one wrist should not finish suit up");
        test.ObserveGear(true,false,true,true);
        if (test.stage!=1 || test.Suited) return Fail("missing mask did not restore fitting step");
        test.ObserveGear(true,true,true,true);
        if (!test.Suited) return Fail("both wrists and mask did not trigger ready");
        if (test.stage!=3) return Fail("shooter was not credited");
        test.PassRing(2);
        test.PassRing(2);
        if (test.stage!=3 || test.secondRing!=-1 || test.Suited) return Fail("same ring was counted twice");
        test.PassRing(3);
        test.PunchDrone(Vector3.zero);
        if (test.stage!=4 || test.secondRing!=3) return Fail("two distinct rings not required");
        test.WebDrone(wrong);
        if (test.stage!=4) return Fail("an unmarked drone advanced the lesson");
        test.WebDrone(marked);
        if (test.stage!=5) return Fail("webbing did not unlock punch");
        test.PunchDrone(wrong);
        if (test.stage!=5) return Fail("punching an unmarked drone finished the lesson");
        test.PunchDrone(marked);
        if (test.result!=Complete || test.Active) return Fail("valid punch did not complete");
        test.Replay();
        if (test.stage!=3 || test.firstRing!=-1 || test.secondRing!=-1 || !test.Active)
            return Fail("replay did not reset ring progress while keeping current gear");
        test.Skip();
        test.PassRing(4);
        if (test.Active || test.result!=Skipped || test.firstRing!=-1)
            return Fail("skip did not stop tutorial tracking");
        test.Replay();
        if (!test.Active || test.stage!=3) return Fail("could not replay after skip");
        Debug.Log("SKYLINE_FIRST_MISSION_OK ordered gear, two distinct rings, web and punch, skip and replay");
        return true;
    }
}
