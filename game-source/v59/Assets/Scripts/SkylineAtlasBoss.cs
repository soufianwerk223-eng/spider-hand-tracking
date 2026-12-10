using UnityEngine;

// A fictional encounter. Atlas stays in the avenue and can only be defeated while caught.
internal sealed class SkylineAtlasBoss
{
    const int City = 1 << 8;
    const int Armor = 3;
    const float Speed = 4.7f;
    const float TrapHeight = 11f;
    readonly SkylineBossTrap trap;
    readonly Transform stand, switchCap;
    readonly TextMesh startText;
    readonly Renderer switchRenderer, coreLamp;
    readonly Renderer[] remaining = new Renderer[Armor];
    readonly MaterialPropertyBlock block = new();
    readonly GameObject model;
    readonly Transform rig, core, head, torso, jaw;
    readonly Quaternion headRest, torsoRest, jawRest;
    readonly SkylineDreadGait[] legs = new SkylineDreadGait[4];
    readonly bool[] ready = new bool[2];
    readonly float[] press = new float[2];
    int direction, hitSide, health, wallHits;
    float pace, attackIn, attack, trapTime, hitGap, collapse;
    bool impactDone, turning;
    internal bool Running { get; private set; }
    internal bool Caught { get; private set; }
    internal bool Defeated { get; private set; }
    internal bool Available => model && core;
    internal string Status => !Available ? "ATLAS MODEL MISSING" : Defeated ? "ATLAS DOWN" :
        Caught ? "ATLAS TRAPPED  |  AMBER WEBS ON THE CORE  "+health+"/"+Armor :
        Running ? "ATLAS PATROLLING  |  BUILD THE WEB NET" : "ATLAS ENCOUNTER";

    internal SkylineAtlasBoss(SkylineBossTrap trap,Mesh sphere,Mesh cube,Material lit,Material bright)
    {
        this.trap = trap;
        var zone = new GameObject("Atlas rooftop start");
        zone.transform.position = new Vector3(1.11f,33.02f,.9f);
        stand = zone.transform;
        var pillar = SkylineGame.CreateMarker("Atlas encounter stand",cube,lit);
        pillar.transform.SetParent(stand,false);
        pillar.transform.localPosition = new Vector3(0f,-.5f,0f);
        pillar.transform.localScale = new Vector3(.16f,1f,.14f);
        pillar.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var plate = SkylineGame.CreateMarker("Start Atlas encounter",sphere,bright);
        switchCap = plate.transform;
        switchCap.SetParent(stand,false);
        switchCap.localScale = new Vector3(.125f,.039f,.12f);
        switchRenderer = plate.GetComponent<Renderer>();
        var label = new GameObject("Atlas start instructions");
        label.transform.SetParent(stand,false);
        label.transform.localPosition = new Vector3(0f,.145f,.018f);
        label.transform.localRotation = Quaternion.identity;
        startText = label.AddComponent<TextMesh>();
        startText.anchor = TextAnchor.MiddleCenter;
        startText.alignment = TextAlignment.Center;
        startText.characterSize = .032f;
        startText.fontSize = 48;
        startText.color = new Color(1f,.76f,.44f);
        startText.text = "ATLAS\nPRESS TO START";
        Tint(switchRenderer,new Color(1f,.49f,.13f));

        var asset = Resources.Load<GameObject>("SkylineBoss/AtlasDread");
        if (!asset) { Debug.LogError("SKYLINE_ATLAS_ASSET missing Blender FBX"); return; }
        model = new GameObject("ATLAS | runaway city maintenance robot");
        rig = model.transform;
        Transform art = Object.Instantiate(asset,rig,false).transform;
        Transform[] bones = model.GetComponentsInChildren<Transform>(true);
        Transform Find(string name)
        {
            foreach (var b in bones) if (b.name==name) return b;
            return null;
        }
        // Keep the imported transform separate from the gameplay root. Correct the FBX using its authored axes.
        Transform ground = Find("Atlas_Rig") ?? art;
        Transform hipsAxis = Find("Atlas_Hips"), forwardAxis = Find("Atlas_Forward");
        if (hipsAxis && forwardAxis)
        {
            Vector3 vertical = (hipsAxis.position-ground.position).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(forwardAxis.position-ground.position,vertical).normalized;
            if (vertical.sqrMagnitude>.8f && forward.sqrMagnitude>.8f)
            {
                Quaternion correction = Quaternion.Inverse(Quaternion.LookRotation(forward,vertical));
                art.rotation = correction*art.rotation;
                art.position += rig.position-ground.position;
            }
        }
        core = Find("Atlas_CoreTarget") ?? Find("Atlas_Core");
        head = Find("Atlas_Head");
        torso = Find("Atlas_Torso");
        jaw = Find("Atlas_Jaw");
        Quaternion Rest(Transform part) => part ? part.localRotation : Quaternion.identity;
        headRest=Rest(head); torsoRest=Rest(torso); jawRest=Rest(jaw);
        legs[0] = new SkylineDreadGait(rig,Find("Atlas_Shoulder_L"),Find("Atlas_Elbow_L"),Find("Atlas_Hand_L"),.00f,-1f);
        legs[1] = new SkylineDreadGait(rig,Find("Atlas_Shoulder_R"),Find("Atlas_Elbow_R"),Find("Atlas_Hand_R"),.50f,1f);
        legs[2] = new SkylineDreadGait(rig,Find("Atlas_Hip_L"),Find("Atlas_Knee_L"),Find("Atlas_Ankle_L"),.50f,-1f);
        legs[3] = new SkylineDreadGait(rig,Find("Atlas_Hip_R"),Find("Atlas_Knee_R"),Find("Atlas_Ankle_R"),.00f,1f);
        var eyeMat = new Material(bright) { name="Dreadform hot optics", color=new Color(.97f,.075f,.024f) };
        var furnaceMat = new Material(bright) { name="Dreadform ember vents", color=new Color(.83f,.18f,.040f) };
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            var mats=renderer.sharedMaterials;
            bool replaced=false;
            for (int i=0;i<mats.Length;i++)
            {
                if (!mats[i]) continue;
                if (mats[i].name.StartsWith("Dread_HeatEye")) { mats[i]=eyeMat; replaced=true; }
                else if (mats[i].name.StartsWith("Dread_Furnace")) { mats[i]=furnaceMat; replaced=true; }
            }
            if (replaced) renderer.sharedMaterials=mats;
        }
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled=false;
        if (core)
        {
            coreLamp = SkylineGame.CreateMarker("Shield status",sphere,bright).GetComponent<Renderer>();
            coreLamp.transform.SetParent(core,false);
            coreLamp.transform.localScale = Vector3.one*.90f;
            for (int i=0;i<Armor;i++)
            {
                remaining[i] = SkylineGame.CreateMarker("Exposed core charge "+i,sphere,bright).GetComponent<Renderer>();
                remaining[i].transform.SetParent(core,false);
                remaining[i].transform.localPosition = new Vector3((i-1)*.65f,-.77f,0f);
                remaining[i].transform.localScale = Vector3.one*.21f;
                Tint(remaining[i],new Color(.44f,1f,.77f));
            }
        }
        model.SetActive(false);
    }

    void Tint(Renderer renderer,Color c)
    {
        if (!renderer) return;
        block.SetColor("_Color",c);
        renderer.SetPropertyBlock(block);
    }

    internal bool ReadStart(int hand,Vector3 finger,bool tracked,float dt)
    {
        if (!tracked || !Available || (Running && !Defeated))
        { ready[hand]=false; press[hand]=0f; return false; }
        float d = Vector3.Distance(finger,switchCap.position);
        if (d>.12f) { ready[hand]=true; press[hand]=0f; }
        if (!ready[hand] || d>.072f) { press[hand]=0f; return false; }
        press[hand]+=dt;
        if (press[hand]<.045f) return false;
        ready[hand]=false; press[hand]=0f;
        return Start();
    }

    internal bool Start()
    {
        if (!Available || (Running && !Defeated)) return false;
        if (Defeated) { trap.Reset(); SkylineCityDamage.Reset(); }
        trap.SetActive(true);
        health=Armor; direction=1; hitSide=1; wallHits=0;
        pace=attack=trapTime=hitGap=collapse=0f;
        attackIn=2.75f; impactDone=false; turning=false;
        Running=true; Caught=false; Defeated=false;
        float z = trap.FirstGateCenter.z-27f;
        rig.SetPositionAndRotation(new Vector3(24.5f,.06f,z),Quaternion.identity);
        model.SetActive(true);
        UpdateCore();
        startText.text = "ATLAS ACTIVE\nEAST AVENUE";
        Tint(switchRenderer,new Color(1f,.27f,.10f));
        return true;
    }

    internal void Update(float dt)
    {
        if (!Running) return;
        dt=Mathf.Clamp(dt,0f,.06f);
        hitGap=Mathf.Max(0f,hitGap-dt);
        if (Defeated)
        {
            collapse = Mathf.MoveTowards(collapse,1f,dt*.63f);
            float tip = Mathf.SmoothStep(0f,1f,collapse);
            rig.rotation = Quaternion.Euler(0f,direction<0 ? 180f : 0f,0f);
            Pose(0f,0f,0f,tip);
            return;
        }
        if (Caught)
        {
            trapTime+=dt;
            rig.rotation=Quaternion.RotateTowards(rig.rotation,Quaternion.Euler(0f,direction>0 ? 180f : 0f,0f),dt*85f);
            Pose(Mathf.Sin(trapTime*10f)*.10f,0f,1f,0f);
            return;
        }
        Vector3 before = rig.position;
        pace+=dt*(attack>0f ? .40f : .91f);
        attackIn-=dt;
        if (attack<=0f && attackIn<=0f)
        {
            attack=dt;
            impactDone=false;
            hitSide=-hitSide;
        }
        float swing=0f;
        bool strike=false;
        if (attack>0f)
        {
            attack+=dt;
            swing=attack<.72f ? Mathf.Lerp(0f,-.55f,attack/.72f) :
                attack<.94f ? Mathf.Lerp(-.55f,1f,(attack-.72f)/.22f) : Mathf.Lerp(1f,0f,(attack-.94f)/.76f);
            if (!impactDone && attack>=.92f)
            {
                impactDone=true;
                strike=true;
            }
            if (attack>=1.70f) { attack=0f; attackIn=4.5f; }
        }
        const float lo=-23.5f, hi=70.5f;
        float z=before.z+(turning ? 0f : direction*Speed*(attack>0f ? .21f : 1f)*dt);
        if (z>hi || z<lo) { direction=-direction; z=Mathf.Clamp(z,lo,hi); turning=true; }
        var after = new Vector3(24.5f+.63f*Mathf.Max(0f,swing)*hitSide,.06f,z);
        rig.position = after;
        Quaternion facing=Quaternion.Euler(0f,direction>0 ? 0f : 180f,0f);
        rig.rotation = Quaternion.RotateTowards(rig.rotation,facing,dt*137f);
        if (Quaternion.Angle(rig.rotation,facing)<1f) turning=false;
        if (trap.TryCatch(new Vector3(24.5f,TrapHeight,before.z),new Vector3(24.5f,TrapHeight,after.z),out var contact))
        {
            rig.position = new Vector3(24.5f,.06f,contact.z);
            Caught=true; trapTime=0f;
            UpdateCore();
            startText.text = "ATLAS TRAPPED";
        }
        Pose(turning ? .54f : attack>0f ? .24f : 1f,swing,0f,0f);
        if (strike && !Caught)
        {
            Vector3 foot = legs[hitSide*direction<0 ? 0 : 1].Foot;
            var from = new Vector3(24.5f,Mathf.Clamp(foot.y,6.0f,18f),foot.z);
            Vector3 side = Vector3.right*hitSide;
            if (SkylineCityDamage.ImpactToward(from,side,22f,1f) ||
                SkylineCityDamage.ImpactToward(from,side+Vector3.forward*.28f,22f,.92f)) wallHits++;
        }
    }

    void Pose(float stride,float hit,float tied,float down)
    {
        void Turn(Transform transform,Quaternion rest,float x,float y,float z)
        {
            if (!transform) return;
            // Animate in gameplay axes, even if Blender stored a Z-up local joint basis.
            Quaternion parent = transform.parent.rotation;
            Quaternion localAxes = Quaternion.Inverse(parent)*rig.rotation;
            transform.localRotation=localAxes*Quaternion.Euler(x,y,z)*Quaternion.Inverse(localAxes)*rest;
        }
        float lurch=Mathf.Sin(pace*Mathf.PI*2f)*stride;
        Turn(torso,torsoRest,4f*tied+15f*down,8f*hit*hitSide,1.8f*lurch+8f*down);
        Turn(head,headRest,-6f*hit+4f*tied+16f*down,9f*hit*hitSide,1f*lurch);
        Turn(jaw,jawRest,Mathf.Max(0f,hit)*22f+tied*(6f+Mathf.Sin(trapTime*7f)*3f)+down*8f,0f,0f);
        int striker = hitSide*direction<0 ? 0 : 1;
        for (int i=0;i<legs.Length;i++) legs[i].Pose(pace,Mathf.Abs(stride),striker==i ? hit : 0f,tied,down);
    }

    void UpdateCore()
    {
        if (coreLamp) Tint(coreLamp,Defeated ? new Color(.15f,.18f,.18f) :
            Caught ? new Color(.32f,1f,.64f) : new Color(1f,.28f,.09f));
        for (int i=0;i<remaining.Length;i++) if (remaining[i])
            remaining[i].enabled=Caught && !Defeated && i<health;
    }

    internal bool Preview(Vector3 start,Vector3 aim,out Vector3 target)
    {
        target=default;
        if (!Running || !Caught || Defeated || aim.sqrMagnitude<.1f) return false;
        Vector3 to=core.position-start;
        if (to.magnitude>68f || Vector3.Dot(to.normalized,aim.normalized)<.987f ||
            Physics.Raycast(start,to.normalized,to.magnitude,City,QueryTriggerInteraction.Ignore)) return false;
        target=core.position;
        return true;
    }

    internal bool Pellet(Vector3 start,Vector3 unit,float segment)
    {
        if (!Running || !Caught || Defeated || hitGap>0f) return false;
        Vector3 delta=core.position-start;
        float t=Mathf.Clamp(Vector3.Dot(delta,unit),0f,segment);
        if ((delta-unit*t).sqrMagnitude>2.65f*2.65f) return false;
        if (Physics.Raycast(start,delta.normalized,delta.magnitude,City,QueryTriggerInteraction.Ignore)) return false;
        health--;
        hitGap=.28f;
        if (health<=0)
        {
            Defeated=true;
            trap.SetActive(false);
            startText.text = "ATLAS DOWN\nPRESS TO REPLAY";
            Tint(switchRenderer,new Color(.43f,1f,.64f));
        }
        UpdateCore();
        return true;
    }

    internal bool Verify()
    {
        bool Fail(string why) { Debug.LogError("SKYLINE_ATLAS_FAIL "+why); return false; }
        if (!Available || !torso || !jaw) return Fail("Blender rig markers missing");
        foreach (var leg in legs) if (leg==null || !leg.Valid) return Fail("one of the four leg chains is missing");
        try
        {
            if (!Start()) return Fail("cannot start");
            float height=core.position.y-rig.position.y;
            if (height<8f || height>14f) return Fail("wrong imported model scale or orientation: "+height);
            float spread=Vector3.Distance(legs[0].Foot,legs[1].Foot);
            float length=Vector3.Distance(legs[0].Foot,legs[2].Foot);
            if (spread<7f || spread>12f || length<8f) return Fail("four-foot stance does not fit the avenue");
            var first=legs[0].Foot; var last=legs[3].Foot;
            pace=.7f;
            Pose(1f,0f,0f,0f);
            if (Vector3.Distance(legs[0].Foot,first)<.35f || Vector3.Distance(legs[3].Foot,last)<.35f)
                return Fail("the diagonal four-foot gait did not move its planted chain");
            pace=0f; Pose(0f,0f,0f,0f);
            Vector3 from = core.position-Vector3.forward*10f;
            if (Pellet(from,Vector3.forward,11f)) return Fail("untrapped armor accepted a shot");
            if (!trap.ArmFirstForSmoke()) return Fail("could not arm a real trap with wall shots");
            for (int i=0;i<700 && !Caught;i++) Update(.04f);
            if (!Caught) return Fail("Atlas walked through the armed trap");
            if (wallHits==0) return Fail("Atlas did not damage a nearby building before reaching the trap");
            for (int i=0;i<Armor;i++)
            {
                from = core.position-Vector3.forward*8f;
                if (!Pellet(from,Vector3.forward,8f)) return Fail("no exposed-core hit "+i);
                Update(.06f); Update(.06f); Update(.06f); Update(.06f); Update(.06f);
            }
            if (!Defeated || Pellet(from,Vector3.forward,8f)) return Fail("three hits did not defeat Atlas once");
            Debug.Log("SKYLINE_ATLAS_OK Dreadform Blender rig, four-foot gait, claw strike, real trap crossing, three core hits and defeat");
            return true;
        }
        finally
        {
            Running=Caught=Defeated=false;
            if (model) model.SetActive(false);
            trap.Reset();
            trap.SetActive(false);
            SkylineCityDamage.Reset();
            startText.text="ATLAS\nPRESS TO START";
            Tint(switchRenderer,new Color(1f,.49f,.13f));
        }
    }
}