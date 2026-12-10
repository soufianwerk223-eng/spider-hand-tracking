using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

internal sealed class SkylineRooftopOptions
{
    const string MaskKey = "skyline.reducedMask";
    const string PunchKey = "skyline.gentlePunch";
    readonly TextMesh[] labels = new TextMesh[4];
    readonly Transform[] targets = new Transform[4];
    readonly int[] last = {-1,-1};
    readonly float[] cooldown = new float[4];
    public bool ReducedMask { get; private set; }
    public bool GentlePunch { get; private set; }

    public SkylineRooftopOptions(Vector3 spawn,Mesh sphere,Material marker)
    {
        ReducedMask = PlayerPrefs.GetInt(MaskKey,0)!=0;
        GentlePunch = PlayerPrefs.GetInt(PunchKey,0)!=0;
        Quaternion turn = Quaternion.Euler(0,-38f,0);
        Vector3 middle = spawn+new Vector3(-.72f,1.14f,.78f);
        var board = new GameObject("Rooftop comfort and challenges");
        board.transform.SetPositionAndRotation(middle,turn);
        for (int i=0;i<targets.Length;i++)
        {
            float x = i%2==0 ? -.103f : .103f;
            float y = i<2 ? .067f : -.068f;
            var target = SkylineGame.CreateMarker("Tap "+i,sphere,marker);
            target.transform.SetParent(board.transform,false);
            target.transform.localPosition = new Vector3(x,y,-.008f);
            target.transform.localScale = new Vector3(.051f,.042f,.025f);
            targets[i] = target.transform;
            var row = new GameObject("Option label");
            row.transform.SetParent(board.transform,false);
            row.transform.localPosition = new Vector3(x,y+.037f,-.010f);
            var label = labels[i] = row.AddComponent<TextMesh>();
            label.fontSize = 48;
            label.characterSize = .007f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
        }
        Refresh(false,false);
    }

    public void Refresh(bool profile,bool defense)
    {
        Set(0,ReducedMask,"MASK: SOFT","MASK: FULL");
        Set(1,GentlePunch,"PUNCH: GENTLE","PUNCH: FAST");
        Set(2,profile,"MEASURING","PROFILE 20 SEC");
        Set(3,defense,"STOP DEFENSE","ROOF DEFENSE");
    }

    void Set(int i,bool value,string yes,string no)
    {
        labels[i].text = value ? yes : no;
        labels[i].color = value ? new Color(.56f,1f,.70f) : new Color(.83f,.92f,1f);
    }

    public void Toggle(int index)
    {
        if (index==0)
        {
            ReducedMask = !ReducedMask;
            PlayerPrefs.SetInt(MaskKey,ReducedMask ? 1 : 0);
        }
        else if (index==1)
        {
            GentlePunch = !GentlePunch;
            PlayerPrefs.SetInt(PunchKey,GentlePunch ? 1 : 0);
        }
        else return;
        PlayerPrefs.Save();
    }

    public int Read(int hand,Vector3 finger,bool ready,float now)
    {
        if (!ready) { last[hand]=-1; return -1; }
        if (last[hand]>=0 && Vector3.Distance(targets[last[hand]].position,finger)<.095f) return -1;
        last[hand] = -1;
        for (int i=0;i<targets.Length;i++)
        {
            if (Vector3.Distance(targets[i].position,finger)>.045f) continue;
            last[hand]=i;
            if (now<cooldown[i]) return -1;
            cooldown[i]=now+.55f;
            return i;
        }
        return -1;
    }

    public bool Verify()
    {
        bool pressed = Read(0,targets[0].position,true,0f)==0;
        bool held = Read(0,targets[0].position,true,.9f)==-1;
        bool left = Read(0,targets[0].position+Vector3.up*.22f,true,1f)==-1;
        bool next = Read(0,targets[0].position,true,1.1f)==0;
        last[0]=-1;
        cooldown[0]=0f;
        return pressed && held && left && next;
    }
}

internal sealed class SkylineFrameProfile
{
    struct Window
    {
        public int Count, Slow;
        public float Sum,Worst;
        public void Add(float ms)
        {
            Count++; Sum+=ms; Worst=Mathf.Max(Worst,ms);
            if (ms>14.3f) Slow++;
        }
        public string Describe() => Count==0 ? "no samples" : string.Format(CultureInfo.InvariantCulture,
            "{0} samples, avg {1:F2} ms, worst {2:F2} ms, >14.3ms {3}",Count,Sum/Count,Worst,Slow);
    }

    public bool Active { get; private set; }
    Window all, held, cloth, waves;
    float elapsed;
    bool headset;
    public void Begin(bool vr)
    {
        headset=vr;
        all=held=cloth=waves=default;
        elapsed=0f;
        Active=true;
    }
    public long BeginCloth() => Active ? Stopwatch.GetTimestamp() : 0L;
    public void EndCloth(long start)
    {
        if (start!=0L) cloth.Add((float)((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency));
    }
    public bool Sample(float unscaledDeltaTime,bool maskTwoHands,bool defense)
    {
        if (!Active || unscaledDeltaTime<=0f) return false;
        elapsed+=unscaledDeltaTime;
        float ms=unscaledDeltaTime*1000f;
        all.Add(ms);
        if (maskTwoHands) held.Add(ms);
        if (defense) waves.Add(ms);
        if (elapsed<20f) return false;
        Active=false;
        string report=(headset ? "XR display active" : "Windows simulation")+
            " | frame delta (not GPU time): "+all.Describe()+
            " | two-hand mask frame delta: "+held.Describe()+
            " | two-hand cloth CPU: "+cloth.Describe()+
            " | defense frame delta: "+waves.Describe();
        try { File.WriteAllText(Path.Combine(Application.persistentDataPath,"SkylinePerformance.txt"),report); }
        catch (Exception ex) { Debug.LogWarning("Profile could not be saved: "+ex.Message); }
        Debug.Log("SKYLINE_PROFILE "+report);
        return true;
    }
    public static bool Verify()
    {
        Window w=default;
        w.Add(10f); w.Add(20f);
        return w.Count==2 && w.Slow==1 && w.Sum==30f && w.Worst==20f && w.Describe().Contains("15.00");
    }
}
