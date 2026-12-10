using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public sealed class SkylineGame : MonoBehaviour
{
    static readonly Vector3 Spawn = new(0,32.06f,0);
    public Material metal, marker, webMaterial;
    public Mesh markerMesh, cubeMesh, quadMesh;
    public GameObject shooterModel, leftGlove, rightGlove;
    public TextAsset clothMaskData;
    public GameObject clothMaskStand;
    public Material clothMaskFabric, clothMaskFrame, clothMaskLens;
    SkylineMask mask;
    SkylineDroneCombat combat;
    SkylineCase gearCase;
    SkylineFirstMission mission;
    SkylineSuitUp suitUp;
    SkylineSpeedWind speedWind;
    TextMesh objective;
    SkylineRooftopOptions rooftopOptions;
    readonly SkylineFrameProfile frameProfile = new();
    SkylinePhotoJobs photoJobs;
    bool defenseWasActive, defenseWasCleared;
    int defenseWaveBefore;
    bool caseStocked;
    SkylineBench bench;
    SkylineStormWeb stormWeb;
    bool testingBench;
    bool UsesFluid => (!smoke && !capture) || testingBench;
    readonly SkylineHands handInput = new();
    readonly SkylineRun runner = new();
    readonly SkylineHands.Hand[] tracked = { new(), new() };
    readonly List<XRDisplaySubsystem> displays = new();
    readonly Vector3[] displayPos = { new(-.28f,32.98f,.737f), new(.28f,32.98f,.737f) };
    readonly string[] labels = { "LEFT", "RIGHT" };

    // The last three belong to the Storm shooters
    enum WebMode { Swing, Pellets, Climb, Bomb, Shock, Shield }
    const int Prototype = 0, SmartModel = 1, StormModel = 2;

    sealed class Gear
    {
        public Transform model, socket, emitter, prototypeMesh, prototypeDisplay, prototypeEmitter;
        public SkylineSmartShooter Smart;
        public SkylineStormShooter Storm;
        public bool UsingStorm;
        public Vector3 PrototypeStrap;
        public bool UsingSmart;
        public GameObject[] joints;
        public Transform wristGuide;
        public SkylineWeb web;
        public SkylineGroundSling ground;
        public SkylineWebAim aimGuide;
        public AudioSource wristSound;
        public Renderer modeLamp;
        public readonly GameObject[] fluidPips = new GameObject[4];
        public WebMode Mode;
        public bool PelletMode => Mode == WebMode.Pellets;
        public readonly SkylineModeTap ModeTap = new();
        public SkylineGlove glove;
        public bool Equipped, Held, Launched, HasWrist, GrabReady;
        public float GripTime, LostTime, GrabGap, PalmBlend, LastTension, CreakAfter;
        public bool HeardCatch;
        public bool Lifted, NearWrist, FromWrist;
        public int Carrier = -1, CastOrder;
        public Vector3 StrapCentre;
        public readonly SkylineGesture Gesture = new();
        public readonly SkylineSwingPull Pull = new();
        public readonly SkylineSwingGrip Grip = new();
        public Vector3 GripPoint;
        public readonly SkylineZip.PinchTrigger ZipPinch = new();
    }
    readonly Gear[] gear = { new(), new() };
    readonly SkylineSwingPair swingPair = new();
    Camera eye;
    Transform rig;
    CharacterController body;
    AudioSource sound;
    AudioClip thwip, wristAttach, wristDetach, webCatch, webCreak, modeUp, modeDown;
    int attachChecks, detachChecks, catchChecks, creakChecks, modeChecks;
    Vector3 velocity;
    float yaw, pitch;
    int castSequence;
    bool vr;
    TextMesh sign;
    bool smoke, capture, ready, reportedXR;
    string note = "";
    float noteUntil;
    SkylineZip zip;
    SkylineClimb climb;
    SkylineWebPellets pellets;
    SkylineWebDrones drones;
    SkylineBossTrap bossTrap;
    SkylineAtlasBoss atlas;
    bool bossWasCaught, bossWasDefeated;
    SkylineFluidPouch pouch;
    readonly SkylineVialRelease vialRelease = new();
    SkylineBackpack backpack;
    SkylineCameraItem cameraItem;
    int lastPhotoCount;
    AudioClip emptyFluid;
    float nextEmptyCue;
    int emptyCueChecks;
    readonly SkylineDronePunch dronePunch = new();
    Vector3 dronePunchFist;
    readonly Vector3[] droneWrists = new Vector3[2];
    SkylineClimbWeb climbWeb;
    MaterialPropertyBlock lampTint;
    SkylineZip.Route zipRoute;
    int zipHand = -1;
    float zipGap, nextZipScan;
    bool zipReady;

    void Start()
    {
        lampTint = new MaterialPropertyBlock();
        QualitySettings.antiAliasing = 4;
        Application.targetFrameRate = 72;
        SkylineCity.Build();
        SkylineSwingRings.Build();
        SkylineCityDamage.Create(cubeMesh,quadMesh);
        var player = new GameObject("Player Rig");
        rig = player.transform;
        rig.position = Spawn;
        body = player.AddComponent<CharacterController>();
        body.height = 1.68f;
        body.radius = .30f;
        body.center = new Vector3(0,.84f,0);
        body.stepOffset = .27f;

        var head = new GameObject("Head Camera");
        head.tag = "MainCamera";
        head.transform.SetParent(rig,false);
        eye = head.AddComponent<Camera>();
        eye.nearClipPlane = .035f;
        eye.farClipPlane = 1100f;
        eye.fieldOfView = 72;
        eye.clearFlags = CameraClearFlags.Skybox;
        eye.backgroundColor = new Color(.27f,.36f,.51f);
        head.AddComponent<AudioListener>();
        if (clothMaskData)
            mask = new SkylineMask(clothMaskData,clothMaskStand,clothMaskFabric,clothMaskFrame,clothMaskLens,metal,eye);
        sound = player.AddComponent<AudioSource>();
        sound.volume = .35f;
        thwip = Resources.Load<AudioClip>("SkylineWebShot");
        if (!thwip) thwip = MakeSound();
        wristAttach = Resources.Load<AudioClip>("SkylineWristAttach");
        wristDetach = Resources.Load<AudioClip>("SkylineWristDetach");
        webCatch = Resources.Load<AudioClip>("SkylineSilkCatch");
        webCreak = Resources.Load<AudioClip>("SkylineSilkTension");
        zip = new SkylineZip(webMaterial);
        climb = new SkylineClimb(markerMesh, marker);
        drones = SkylineWebDrones.Create(webMaterial,markerMesh);
        combat = new SkylineDroneCombat(drones,webMaterial,eye.transform);
        pellets = SkylineWebPellets.Create(webMaterial,markerMesh);
        stormWeb = new SkylineStormWeb(drones,webMaterial,markerMesh);
        combat.Shield = stormWeb.Blocks;
        bossTrap = new SkylineBossTrap(webMaterial,markerMesh);
        atlas = new SkylineAtlasBoss(bossTrap,markerMesh,cubeMesh,metal,webMaterial);
        bossTrap.SetActive(false);
        pellets.DroneHit = (origin,dir,range) => atlas.Pellet(origin,dir,range) || drones.TryPellet(origin,dir,range);
        pellets.TrackDrone = drones.TryTrackPellet;
        emptyFluid = Resources.Load<AudioClip>("SkylineEmptyFluid");
        if (!emptyFluid) emptyFluid = wristDetach;
        climbWeb = new SkylineClimbWeb(webMaterial,markerMesh,marker);
        modeUp = Resources.Load<AudioClip>("SkylinePelletMode");
        modeDown = Resources.Load<AudioClip>("SkylineSwingMode");

        for (int i=0;i<gear.Length;i++) SetupGear(i);
        pouch = new SkylineFluidPouch(markerMesh,metal,webMaterial,gear[0].Smart?.Vial.gameObject);
        backpack = new SkylineBackpack(markerMesh,metal,webMaterial);
        cameraItem = new SkylineCameraItem(SkylinePocketCamera.Create(metal,webMaterial),backpack.Storage);
        var notice = new GameObject("Rooftop Instructions");
        notice.transform.position = new Vector3(0,33.62f,1.50f);     // above the suitcase lid
        sign = notice.AddComponent<TextMesh>();
        sign.anchor = TextAnchor.MiddleCenter;
        sign.alignment = TextAlignment.Center;
        sign.fontSize = 64;
        sign.characterSize = .014f;
        sign.color = new Color(1f,.88f,.72f);
        eye.transform.localPosition = Vector3.up * 1.63f;
        Physics.SyncTransforms();
        smoke = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-smoke");
        capture = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-capture");
        bench = new SkylineBench(markerMesh,metal,webMaterial);
        gearCase = SkylineCase.Create();
        rooftopOptions = new SkylineRooftopOptions(Spawn,markerMesh,marker);
        mission = capture ? SkylineFirstMission.Preview(Spawn) : SkylineFirstMission.Create(Spawn);
        mission.SetTrainingDrone(drones.Body(0));
        suitUp = new SkylineSuitUp(Spawn,markerMesh,marker);
        speedWind = new SkylineSpeedWind(eye.transform);
        var objectiveObject = new GameObject("Brief mission and defense prompt");
        objectiveObject.transform.SetParent(eye.transform,false);
        objectiveObject.transform.localPosition = new Vector3(0f,-.265f,.93f);
        objective = objectiveObject.AddComponent<TextMesh>();
        objective.anchor = TextAnchor.MiddleCenter;
        objective.alignment = TextAlignment.Center;
        objective.fontSize = 64;
        objective.characterSize = .0086f;
        objective.color = new Color(.84f,1f,.96f,.86f);
        objectiveObject.SetActive(false);
        photoJobs = new SkylinePhotoJobs(cameraItem.Lens,backpack.Storage,markerMesh,metal,webMaterial);
        mask?.Visor.SetReduced(!smoke && rooftopOptions.ReducedMask);
        dronePunch.Gentle = !smoke && rooftopOptions.GentlePunch;
        for (int i=0;i<gear.Length;i++)
        {
            Vector3 at = displayPos[i];
            bench.Label("PROTOTYPE  " + labels[i],new Vector3(at.x,32.967f,.662f),new Color(.77f,.87f,.95f));
            if (gear[i].Smart != null)
                bench.Label("SMART  " + labels[i],new Vector3(at.x,32.967f,.965f),new Color(.47f,.88f,1f));
        }
        RefreshBench();
        if (smoke || capture) gearCase.OpenNow();     // the other checks start with the gear laid out
        ShowCaseContents();
        ready = true;
        var district = GameObject.Find("Manhattan | city blocks");
        int cityMeshes = district.GetComponentsInChildren<MeshRenderer>().Length;
        Debug.Log($"SKYLINE_STARTUP_OK {Application.version}: {cityMeshes} city meshes, {gear.Length} wrist attachments, head height {eye.transform.position.y:F2}");
        if (capture) StartCoroutine(CapturePreview());
        else if (smoke) StartCoroutine(Smoke());
    }

    void SetupGear(int index)
    {
        Gear g = gear[index];
        g.socket = new GameObject(labels[index] + " Wrist").transform;
        g.socket.SetParent(rig,false);
        var gloveModel = index==0 ? leftGlove : rightGlove;
        if (gloveModel) g.glove = new SkylineGlove(gloveModel,g.socket,index==0,eye.transform);
        g.model = Instantiate(shooterModel).transform;
        g.model.name = labels[index] + " Shooter";
        foreach (var t in g.model.GetComponentsInChildren<Transform>(true))
            if (t.name == "WebOrigin") g.emitter = t;
        var prop = new GameObject(labels[index] + " Attachment").transform;
        Transform imported = g.model;
        imported.SetParent(prop,false);
        g.model = prop;
        g.wristSound = prop.gameObject.AddComponent<AudioSource>();
        g.wristSound.playOnAwake = false;
        g.wristSound.spatialBlend = .55f;
        g.wristSound.dopplerLevel = 0f;
        g.wristSound.minDistance = .45f;
        g.wristSound.maxDistance = 4f;
        g.wristSound.volume = .50f;
        // The FBX may have a rotated root. Measure the actual imported band in prop space.
        foreach (var renderer in g.model.GetComponentsInChildren<MeshRenderer>())
            if (renderer.sharedMaterial != null && renderer.sharedMaterial.name.Contains("navy"))
            {
                g.StrapCentre = prop.InverseTransformPoint(renderer.bounds.center);
                break;
            }
        // Bring the real nozzle forward of the band and put the housing above it.
        Vector3 nozzleOffset = prop.InverseTransformPoint(g.emitter.position)-g.StrapCentre;
        Vector3 barrelHeading = Vector3.ProjectOnPlane(nozzleOffset,Vector3.up);
        Quaternion correction = barrelHeading.sqrMagnitude > .000001f
            ? Quaternion.AngleAxis(-Mathf.Atan2(barrelHeading.x,barrelHeading.z)*Mathf.Rad2Deg,Vector3.up) : Quaternion.identity;
        if (nozzleOffset.y < 0f)
            correction = Quaternion.AngleAxis(180f,Vector3.forward)*correction;
        imported.localPosition = correction*imported.localPosition;
        imported.localRotation = correction*imported.localRotation;
        g.StrapCentre = correction*g.StrapCentre;
        g.model.position = displayPos[index];
        g.model.rotation = Quaternion.Euler(0,index == 0 ? 13 : -13,0);
        g.model.localScale = Vector3.one * 1.25f;
        g.prototypeMesh = imported;
        g.prototypeEmitter = g.emitter;
        g.PrototypeStrap = g.StrapCentre;
        g.prototypeDisplay = new GameObject(labels[index] + " Prototype Display").transform;
        g.Smart = SkylineSmartShooter.Create(index,null);
        if (g.Smart != null) SetTablePose(g.Smart.Model.transform,index,SmartModel);
        g.Storm = SkylineStormShooter.Create(labels[index],webMaterial);
        SetTablePose(g.Storm.Model.transform,index,StormModel);

        var guide = CreateMarker(labels[index] + " Wrist Guide", markerMesh, marker);
        g.wristGuide = guide.transform;
        g.wristGuide.SetParent(g.socket,false);
        g.wristGuide.localPosition = Vector3.up*.044f;
        g.wristGuide.localScale = Vector3.one * .042f;
        guide.SetActive(false);

        var lamp = CreateMarker(labels[index] + " Mode light",markerMesh,webMaterial);
        lamp.transform.SetParent(prop,false);
        lamp.transform.localPosition = g.StrapCentre + new Vector3(0f,.052f,.018f);
        lamp.transform.localScale = new Vector3(.012f,.007f,.024f);
        g.modeLamp = lamp.GetComponent<Renderer>();
        UpdateModeLamp(g);
        for (int j=0;j<g.fluidPips.Length;j++)
        {
            var pip = CreateMarker(labels[index]+" fluid cell "+j,markerMesh,webMaterial);
            pip.transform.SetParent(prop,false);
            pip.transform.localPosition = g.StrapCentre + new Vector3((index==0 ? .032f : -.032f),.034f,-.020f+j*.013f);
            pip.transform.localScale = new Vector3(.008f,.009f,.009f);
            pip.SetActive(false);
            g.fluidPips[j] = pip;
        }
        g.web = new SkylineWeb(labels[index] + " Web", webMaterial);
        g.ground = new SkylineGroundSling(labels[index] + " Ground Web",webMaterial);
        g.aimGuide = new SkylineWebAim(labels[index] + " Web Aim", webMaterial);
        g.joints = new GameObject[tracked[index].Points.Length];
        for (int j=0;j<g.joints.Length;j++)
        {
            var dot = CreateMarker(labels[index] + " Joint " + j, markerMesh, marker);
            dot.transform.SetParent(rig,false);
            dot.transform.localScale = Vector3.one * (j<2 ? .026f : .0125f);

            dot.SetActive(false);
            g.joints[j] = dot;
        }
    }

    // These are visual cues only. Creating them from a mesh avoids a physics component
    // that Unity can strip from the Quest build.
    internal static GameObject CreateMarker(string label, Mesh mesh, Material material)
    {
        var marker = new GameObject(label);
        marker.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = marker.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return marker;
    }

    void Update()
    {
        if (!ready) return;
        SubsystemManager.GetSubsystems(displays);
        vr = displays.Exists(d => d.running);
        if (vr) UpdateVR();
        else if (!smoke && !capture)
        {
            pouch.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,Time.deltaTime,false);
            UpdateDesktop();
        }

        if (vr && !reportedXR)
        {
            reportedXR = true;
            StartCoroutine(ReportXRFrame());
        }

        UpdateAimGuides();
        vialRelease.Step(Mathf.Min(Time.deltaTime,.04f));
        cameraItem.Step(Mathf.Min(Time.deltaTime,.04f));
        if (cameraItem.Lens.PhotoCount>lastPhotoCount)
        {
            lastPhotoCount = cameraItem.Lens.PhotoCount;
            note = string.IsNullOrEmpty(photoJobs.LastNotice) ? "PHOTO SAVED" : photoJobs.LastNotice;
            noteUntil = Time.time+2f;
        }
        atlas.Update(Mathf.Min(Time.deltaTime,.04f));
        if (atlas.Caught && !bossWasCaught) ShowBossNote("ATLAS CAUGHT\nUSE AMBER PELLETS ON THE GREEN CORE",3.6f);
        if (atlas.Defeated && !bossWasDefeated) ShowBossNote("ATLAS DEFEATED",5f);
        bossWasCaught=atlas.Caught;
        bossWasDefeated=atlas.Defeated;
        drones.Step(Mathf.Min(Time.deltaTime,.04f));
        if (!smoke && !capture) FightDrones(Mathf.Min(Time.deltaTime,.04f));
        pellets.Step(Mathf.Min(Time.deltaTime,.04f));
        stormWeb.Step(Mathf.Min(Time.deltaTime,.04f));
        float moveTime = Mathf.Min(Time.deltaTime,.04f);
        Vector3 previousFeet = rig.position;
        MovePlayer(moveTime);
        if (!smoke && !capture && moveTime > 0f)
            speedWind.Step((rig.position-previousFeet)/moveTime,moveTime);
        if (!smoke && !capture)
        {
            mission.ObserveGear(gearCase.Ready,mask != null && mask.Worn,gear[0].Equipped,gear[1].Equipped);
            mission.Step(rig.position,vr,tracked[0],tracked[1],rig,handInput.FloorSet);
            UpdateSuitUp();
            UpdateObjectivePrompt();
            if (drones.DefenseActive && drones.DefenseWave>defenseWaveBefore)
                ShowBossNote("ROOFTOP DEFENSE\nWAVE "+drones.DefenseWave+" / 3",2.6f);
            if (drones.DefenseCleared && !defenseWasCleared)
            {
                combat.Clear();
                ShowBossNote("ROOFTOP SECURED\nALL THREE WAVES CLEARED",4f);
            }
            if (defenseWasActive!=drones.DefenseActive)
                rooftopOptions.Refresh(frameProfile.Active,drones.DefenseActive);
            defenseWasCleared=drones.DefenseCleared;
            defenseWasActive=drones.DefenseActive;
            defenseWaveBefore=drones.DefenseWave;
            if (frameProfile.Sample(Time.unscaledDeltaTime,mask!=null && mask.SupportCount==2,drones.DefenseActive))
            {
                rooftopOptions.Refresh(false,drones.DefenseActive);
                ShowBossNote("PERFORMANCE REPORT SAVED",2.5f);
            }
        }
        UpdateSign();
    }

    void LateUpdate()
    {
        if (!ready) return;
        // after the hands have been read, so the fabric never trails them by a frame
        gearCase.Step(Mathf.Min(Time.deltaTime,.04f));
        ShowCaseContents();
        long clothSample = mask != null && mask.SupportCount==2 ? frameProfile.BeginCloth() : 0L;
        mask?.Step(Mathf.Min(Time.deltaTime,.04f));
        if (clothSample!=0L) frameProfile.EndCloth(clothSample);
        for (int i=0;vr && i<gear.Length;i++)
        {
            Gear g = gear[i];
            bool planted = climb.TryGetPalmAnchor(i,out var point,out var normal);
            if (!planted) { g.PalmBlend = 0f; continue; }
            g.PalmBlend = Mathf.MoveTowards(g.PalmBlend,1f,Time.deltaTime*14f);
            g.glove?.PlantPalm(point,normal,Shoulder(i),g.PalmBlend);
            PositionAttachment(g);
        }
        // Paint after locomotion, so the web's origin stays exactly on the moving wrist.
        foreach (var g in gear)
        {
            if (g.Held) g.web.Draw(SwingOrigin(g));
            drones.RedrawGrip(g==gear[0] ? 0 : 1,g.emitter.position);
            g.ground.Draw(g.emitter.position);
            stormWeb.Pose(g==gear[0] ? 0 : 1,g.emitter.position,WebDirection(g));
            g.Storm.Step(Time.deltaTime);
        }
    }

    void UpdateVR()
    {
        handInput.Read(tracked[0],tracked[1]);
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition,out var pos))
            eye.transform.localPosition = pos + Vector3.up * (handInput.FloorSet ? 0f : 1.63f);
        if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation,out var rotation))
            eye.transform.localRotation = rotation;
        for (int i=0;i<gear.Length;i++) UpdateHand(i);
        Vector3 height = handInput.FloorSet ? Vector3.zero : Vector3.up * 1.63f;
        float handStep = Mathf.Min(.05f,Time.deltaTime);
        if (dronePunch.Active)
        {
            UpdateDronePunchHands(height,handStep);
            return;
        }
        ReadRooftopOptions(height);
        ReadBossSwitch(height,handStep);
        pouch.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,handStep,true);
        bool nearWorkbench = Vector3.Distance(rig.position,Spawn) < 1.65f;
        if (pouch.TickRestock(nearWorkbench,handStep))
        {
            note = "POUCH RESTOCKED";
            noteUntil = Time.time+1.6f;
        }
        bool inventoryHands = ReadBackpackVR(height,handStep);
        bool vialHands = ReadVialRelease(height,handStep);
        if (inventoryHands || vialHands || ReadPouchVR(height,handStep) || ReadBenchVR(height,handStep))
        {
            dronePunch.ForgetReach();
            return;
        }
        if (!gearCase.Ready)
        {
            for (int i=0;i<tracked.Length;i++) ReadCaseHand(i,height,handStep);
            if (gearCase.Holder >= 0) { dronePunch.ForgetReach(); return; }
        }
        if (mask != null)
        {
            for (int i=0;i<gear.Length;i++)
            {
                var hand = tracked[i];
                bool busy = !gearCase.Ready || gear[0].Carrier >= 0 || gear[1].Carrier >= 0 || gear[0].Held ||
                    gear[1].Held || climb.Active || climbWeb.Active || zip.Active || NearOtherShooter(i,height);
                mask.ReadHand(i,hand.Visible && hand.GrabReliable,hand.Grab,busy,
                    rig.TransformPoint(hand.PalmGripPoint + height));
            }
            mask.ResolveHands(Mathf.Min(Time.deltaTime,.05f));
            if (mask.Carrier >= 0) { dronePunch.ForgetReach(); return; }
        }
        for (int i=0;i<gear.Length;i++) UpdatePickup(i,height,Mathf.Min(.05f,Time.deltaTime));
        UpdateModeTaps(height,Time.deltaTime);
        UpdateClimbVR(height,Mathf.Min(.05f,Time.deltaTime));
        UpdateClimbWebVR(height,Mathf.Min(.05f,Time.deltaTime));
        if (!climb.Active && !climbWeb.Active) UpdateZipVR(Mathf.Min(.05f,Time.deltaTime));
        if (!zip.Active && !climb.Active && !climbWeb.Active)
        {
            bool leftReliable = SwingGripReliable(tracked[0]), rightReliable = SwingGripReliable(tracked[1]);
            swingPair.Step(BothSwingGrips(),leftReliable && rightReliable,
                tracked[0].GrabReliable && tracked[0].Grab && tracked[1].GrabReliable && tracked[1].Grab,Time.deltaTime);
            for (int i=0;i<gear.Length;i++)
            {
                UpdateWebGesture(i,height,Time.deltaTime);
            }
            ReadDroneReach(height,Time.deltaTime);
        }
        else dronePunch.ForgetReach();
    }

    System.Collections.IEnumerator ReportXRFrame()
    {
        yield return new WaitForEndOfFrame();
        Debug.Log("SKYLINE_XR_FRAME_READY "+Application.version);
    }

    void UpdateSuitUp()
    {
        bool nearby = (rig.position-Spawn).sqrMagnitude < 10f;
        suitUp.Step(nearby && !cameraItem.Holding && !drones.DefenseActive && !atlas.Running,
            mission.SuitUpStep,mission.Suited,eye.transform,Time.unscaledTime);
        if (!suitUp.Guiding) { suitUp.HideUnused(); return; }

        if (mission.SuitUpStep == 0)
        {
            suitUp.Mark(0,gearCase.FrontEdge+Vector3.up*.034f,.133f);
        }
        else if (mission.SuitUpStep == 1 && mask != null && !mask.Dropping && mask.SupportCount < 2)
        {
            for (int i=0;i<2;i++)
            {
                if (mask.SupportCount != 0 && mask.Carrier == i) continue;
                Vector3 grip = mask.SupportCount == 0 ? mask.TableGrip(i) : mask.HeldGrip(i);
                suitUp.Mark(i,grip,.045f);
            }
        }
        else if (mission.SuitUpStep == 2)
        {
            for (int i=0;i<2;i++)
            {
                var g=gear[i];
                if (g.Equipped) continue;
                if (g.Carrier >= 0)
                {
                    if (tracked[i].Visible)
                        suitUp.Mark(i,g.socket.position,.060f,g.NearWrist);
                }
                else
                {
                    Vector3 middle=(TableSpot(i,Prototype)+TableSpot(i,SmartModel))*.5f;
                    suitUp.Mark(i,middle+Vector3.up*.07f,.122f);
                }
            }
        }
        suitUp.HideUnused();
    }

    void UpdateObjectivePrompt()
    {
        bool clearView = (mask==null || !mask.Visor.FullObstruction) && !cameraItem.Holding;
        bool away = (rig.position-Spawn).sqrMagnitude>16f;
        string message = null;
        if (drones.DefenseActive)
            message = "ROOF DEFENSE  "+drones.DefenseWave+" / 3   |   "+drones.DefenseRemaining+" LEFT";
        else if (away && mission.Active) message=mission.Status;
        if (clearView && message!=null)
        {
            if (objective.text!=message) objective.text=message;
            if (!objective.gameObject.activeSelf) objective.gameObject.SetActive(true);
        }
        else if (objective.gameObject.activeSelf) objective.gameObject.SetActive(false);
    }

    void ReadRooftopOptions(Vector3 height)
    {
        bool nearby = Vector3.Distance(rig.position,Spawn)<2.2f;
        bool free = nearby && !bench.Carrying && !pouch.Carrying && !vialRelease.Holding &&
            !cameraItem.Holding && !backpack.InUse && !backpack.Open && gearCase.Holder<0 &&
            (mask==null || mask.Carrier<0) && !gear[0].Held && !gear[1].Held &&
            !climb.Active && !climbWeb.Active && !zip.Active;
        for (int i=0;i<2;i++)
        {
            var h = tracked[i];
            int choice = rooftopOptions.Read(i,rig.TransformPoint(h.Points[6]+height),
                free && h.Visible && h.Valid[6] && !h.Grab && !h.WebPose && !(h.PinchReliable && h.Pinch),
                Time.unscaledTime);
            if (choice>=0) RooftopOption(choice);
        }
    }

    void RooftopOption(int choice)
    {
        if (Vector3.Distance(rig.position,Spawn)>2.2f) return;
        if (choice==0 || choice==1)
        {
            rooftopOptions.Toggle(choice);
            mask?.Visor.SetReduced(rooftopOptions.ReducedMask);
            dronePunch.Gentle=rooftopOptions.GentlePunch;
            ShowBossNote(choice==0
                ? (rooftopOptions.ReducedMask ? "MASK: SOFT FADE" : "MASK: FULL EFFECT")
                : (rooftopOptions.GentlePunch ? "PUNCH: GENTLE PULL" : "PUNCH: FAST PULL"),2f);
        }
        else if (choice==2 && !frameProfile.Active)
        {
            frameProfile.Begin(vr);
            ShowBossNote("20 SEC PERFORMANCE CHECK\nHOLD THE MASK WITH BOTH HANDS",3.3f);
        }
        else if (choice==3)
        {
            if (drones.DefenseActive)
            {
                drones.StopDefense();
                combat.Clear();
                ShowBossNote("DEFENSE STOPPED",2f);
            }
            else if ((!atlas.Running || atlas.Defeated) && gearCase.Ready &&
                     (gear[0].Equipped || gear[1].Equipped) &&
                     !drones.IsGripped(0) && !drones.IsGripped(1) &&
                     drones.StartDefense(Spawn))
            {
                combat.Clear();
                ShowBossNote("ROOFTOP DEFENSE\nWAVE 1 / 3",3f);
            }
            else ShowBossNote("EQUIP A SHOOTER AND FINISH ATLAS FIRST",2.5f);
        }
        rooftopOptions.Refresh(frameProfile.Active,drones.DefenseActive);
    }

    void ReadDesktopPunch(Keyboard keys,Mouse mouse)
    {
        bool Held(int i) => i==0 ? mouse.leftButton.isPressed : mouse.rightButton.isPressed;
        float dt = Mathf.Min(.05f,Time.deltaTime);
        if (dronePunch.Active)
        {
            int side = dronePunch.Tether;
            if (!dronePunch.ReadHands(true,keys.hKey.isPressed,Held(side),dt))
                drones.CancelGrip(side);
            return;
        }

        if (!keys.hKey.wasPressedThisFrame) return;
        for (int side=0;side<2;side++)
        {
            if (!Held(side) || !drones.PunchTarget(side,out var target)) continue;
            Vector3 from = eye.transform.position;
            Vector3 delta = target-from;
            Vector3 normal = rig.InverseTransformDirection(delta.normalized);
            Vector3 headForward = rig.InverseTransformDirection(eye.transform.forward);
            dronePunch.ForgetReach();
            dronePunch.ReadReach(side,true,normal*.35f,headForward,normal,delta.magnitude,.025f);
            if (dronePunch.ReadReach(side,true,normal*.44f,headForward,normal,delta.magnitude,.025f))
                dronePunchFist = rig.InverseTransformPoint(from+delta.normalized*.53f);
            return;
        }
    }

    bool VerifyRooftopOptions()
    {
        if (!rooftopOptions.Verify() || !SkylineFrameProfile.Verify()) return false;
        if (mask==null) return false;
        var visor=mask.Visor;
        visor.Wear(false);
        visor.SetReduced(true);
        visor.Wear(true);
        visor.Step(.02f);
        bool hasClearView = visor.Open>=1f && visor.Cover>0f && visor.Cover<1f && !visor.FullObstruction;
        visor.Wear(false);
        visor.Step(.25f);
        hasClearView &= visor.Cover<=.001f;
        visor.SetReduced(rooftopOptions.ReducedMask);
        return hasClearView && SkylineDronePunch.VerifyComfort();
    }

    void ReadDroneReach(Vector3 height,float dt)
    {
        if (gear[0].Held || gear[1].Held || gear[0].ground.Active || gear[1].ground.Active ||
            gear[0].Carrier >= 0 || gear[1].Carrier >= 0)
        {
            dronePunch.ForgetReach();
            return;
        }

        for (int tether=0;tether<2;tether++)
        {
            int free = 1-tether;
            var hand = tracked[free];
            if (drones.IsGripped(free) || !drones.PunchTarget(tether,out var target)) continue;
            bool fist = hand.Visible && hand.GrabReliable && hand.Grab && !NearOtherShooter(free,height);
            Vector3 fromHead = hand.PalmGripPoint+height-eye.transform.localPosition;
            Vector3 delta = target-rig.TransformPoint(hand.PalmGripPoint+height);
            if (dronePunch.ReadReach(tether,fist,fromHead,eye.transform.localRotation*Vector3.forward,
                rig.InverseTransformDirection(delta.normalized),delta.magnitude,dt))
            {
                dronePunchFist = hand.PalmGripPoint+height;
                runner.Reset();
                ShowBossNote("WEB PUNCH",.85f);
            }
            return;
        }
        dronePunch.ForgetReach();
    }

    void UpdateDronePunchHands(Vector3 height,float dt)
    {
        int tether = dronePunch.Tether;
        var webHand = tracked[tether];
        var fist = tracked[1-tether];
        bool seen = fist.Visible && fist.GrabReliable && webHand.Visible &&
            (webHand.GrabReliable || webHand.GestureReliable);
        bool webHeld = !(webHand.GrabReliable && webHand.PalmOpen) &&
            !(webHand.GestureReliable && webHand.Open);
        if (dronePunch.ReadHands(seen,fist.Grab,webHeld,dt))
            dronePunchFist = fist.PalmGripPoint+height;
        if (!dronePunch.Active) drones.CancelGrip(tether);
    }

    bool MoveDronePunch(float dt)
    {
        if (!dronePunch.Active) return false;
        int tether = dronePunch.Tether;
        if (!drones.PunchTarget(tether,out var target)) { dronePunch.Cancel(); return false; }
        velocity = Vector3.zero;
        if (dronePunch.Step(body,rig.TransformPoint(dronePunchFist),target,dt))
        {
            if (drones.Punch(tether))
            {
                if (!smoke && !capture) mission.PunchDrone(target);
                if (webCatch) gear[tether].wristSound.PlayOneShot(webCatch,.6f);
                ShowBossNote("DRONE KNOCKED OUT",1.8f);
            }
            dronePunch.Cancel();
        }
        else if (!dronePunch.Active) drones.CancelGrip(tether);
        return true;
    }

    void ShowBossNote(string message,float seconds)
    {
        note=message;
        noteUntil=Time.time+seconds;
    }

    void ReadBossSwitch(Vector3 height,float dt)
    {
        bool free = Vector3.Distance(rig.position,Spawn)<2.2f && !pouch.Carrying && !backpack.InUse &&
            !cameraItem.Holding && !bench.Carrying && !vialRelease.Holding && !zip.Active && !climb.Active &&
            !gear[0].Held && !gear[1].Held && (mask==null || mask.Carrier<0);
        for (int i=0;i<2;i++)
        {
            var h=tracked[i];
            if (atlas.ReadStart(i,rig.TransformPoint(h.Points[6]+height),free && h.Visible && h.Valid[6] && !h.Grab && !h.WebPose,dt))
                ShowBossNote("ATLAS ACTIVE  •  EAST AVENUE\nGREEN MODE: WEB THE SIX ORANGE SOCKETS",5f);
        }
    }

    bool ReadBackpackVR(Vector3 height,float dt)
    {
        backpack.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,dt,true);
        bool free = !pouch.Carrying && !bench.Carrying && !zip.Active && !climb.Active && !climbWeb.Active &&
            (mask == null || mask.Carrier < 0) && !drones.IsGripped(0) && !drones.IsGripped(1) &&
            !gear[0].Held && !gear[1].Held && !gear[0].ground.Active && !gear[1].ground.Active &&
            gear[0].Carrier < 0 && gear[1].Carrier < 0;
        bool handled = false;
        for (int i=0;i<2;i++)
        {
            var h = tracked[i];
            bool seen = h.Visible && h.GrabReliable;
            Vector3 point = rig.TransformPoint(h.PalmGripPoint+height);
            Quaternion turn = gear[i].socket.rotation;
            bool bagHand = false;
            if (cameraItem.Hand!=i)
                bagHand = backpack.ReadHand(i,seen,h.Grab,h.PalmOpen,point,turn,dt,
                    free && !vialRelease.Holding && !cameraItem.Holding);
            if (!bagHand && backpack.Carrier!=i)
                handled |= cameraItem.ReadHand(i,seen,h.Grab,h.PalmOpen,point,turn,dt,free && !vialRelease.Holding,backpack.Open);
            else handled = true;
            photoJobs.ReadTip(i,rig.TransformPoint(h.Points[6]+height),backpack.Open && !backpack.InUse &&
                !cameraItem.Holding && free && h.Visible && h.Valid[6] && !h.Grab,dt);
        }
        if (cameraItem.Holding)
        {
            int wrist = 1-cameraItem.Hand;
            var index = tracked[wrist];
            bool shutterHand = index.Visible && index.Valid[6] && !index.Grab && !index.WebPose && backpack.Carrier!=wrist;
            if (cameraItem.Lens.UpdateShutter(rig.TransformPoint(index.Points[6]+height),shutterHand,dt))
            {
                note = "TAKING PHOTO";
                noteUntil = Time.time+1.4f;
            }
        }
        return handled || backpack.InUse || cameraItem.Holding;
    }

    bool ReadVialRelease(Vector3 height,float dt)
    {
        bool free = !pouch.Carrying && !bench.Carrying && !zip.Active && !climb.Active && !climbWeb.Active &&
            (mask == null || mask.Carrier < 0) && !drones.IsGripped(0) && !drones.IsGripped(1) &&
            !gear[0].Held && !gear[1].Held && !gear[0].ground.Active && !gear[1].ground.Active &&
            gear[0].Carrier < 0 && gear[1].Carrier < 0;
        bool handled = vialRelease.Holding;
        for (int i=0;i<2;i++)
        {
            int wrist = 1-i;
            var hand = tracked[i];
            var target = gear[wrist];
            bool smartWrist = target.UsingSmart && target.Equipped && tracked[wrist].Visible;
            if (vialRelease.ReadHand(i,hand.Visible && hand.GrabReliable,hand.Grab,hand.PalmOpen,
                rig.TransformPoint(hand.PalmGripPoint+height),gear[i].socket.rotation,dt,free && !handled && !cameraItem.Holding && backpack.Carrier!=i,
                smartWrist && vialRelease.Removed(wrist),RefillPoint(target),RestoreVial,
                backpack.Open ? backpack.Storage : null)) handled = true;
            bool touch = free && !handled && !cameraItem.Holding && !backpack.InUse && smartWrist && hand.Visible && hand.Valid[6] && !hand.Grab && !hand.WebPose;
            if (vialRelease.Press(wrist,touch,rig.TransformPoint(hand.Points[6]+height),RefillPoint(target),dt) && EjectVial(wrist))
                handled = true;
        }
        return handled;
    }

    bool EjectVial(int wrist)
    {
        Gear target = gear[wrist];
        if (!target.Equipped || !target.UsingSmart ||
            !vialRelease.Pop(wrist,bench.Charges(wrist,true),target.Smart.Vial,-target.model.forward,velocity)) return false;
        bench.SetSmartCharges(wrist,0);
        RefreshFluidPips(wrist);
        PlayWristSound(target,false);
        note = "VIAL EJECTED\nGRAB IT OR LOAD A SPARE";
        noteUntil = Time.time+2.25f;
        return true;
    }

    void RestoreVial(int wrist,int charges)
    {
        Gear target = gear[wrist];
        target.Smart.Vial.gameObject.SetActive(true);
        bench.SetSmartCharges(wrist,charges);
        RefreshFluidPips(wrist);
        PlayWristSound(target,true);
        note = labels[wrist]+" VIAL SEATED: "+charges+" SHOTS";
        noteUntil = Time.time+1.6f;
    }

    bool ReadBenchVR(Vector3 height,float dt)
    {
        bool hadPart = bench.Carrying;
        bool free = (mask == null || mask.Carrier < 0) && !climb.Active && !climbWeb.Active && !zip.Active &&
            !gear[0].Held && !gear[1].Held && !drones.IsGripped(0) && !drones.IsGripped(1) &&
            !gear[0].ground.Active && !gear[1].ground.Active &&
            gear[0].Carrier < 0 && gear[1].Carrier < 0;
        for (int i=0;i<2;i++)
        {
            var sample = tracked[i];
            var other = gear[1-i];
            bool refill = other.Equipped ? tracked[1-i].Visible : other.Carrier < 0;
            int complete = bench.ReadHand(i,sample.Visible && sample.GrabReliable,sample.Grab,
                rig.TransformPoint(sample.PalmGripPoint + height),gear[i].socket.rotation,dt,free,refill,RefillPoint(other));
            BenchResult(complete);
        }
        return hadPart || bench.Carrying;
    }

    bool ReadPouchVR(Vector3 height,float dt)
    {
        bool hadVial = pouch.Carrying;
        bool free = !bench.Carrying && !zip.Active && !climb.Active && !climbWeb.Active &&
            (mask == null || mask.Carrier < 0) && !drones.IsGripped(0) && !drones.IsGripped(1) &&
            !gear[0].Held && !gear[1].Held && !gear[0].ground.Active && !gear[1].ground.Active &&
            gear[0].Carrier < 0 && gear[1].Carrier < 0;
        for (int i=0;i<2;i++)
        {
            var hand = tracked[i];
            Gear target = gear[1-i];
            int complete = pouch.ReadHand(i,hand.Visible && hand.GrabReliable,hand.Grab,hand.PalmOpen,
                rig.TransformPoint(hand.PalmGripPoint+height),gear[i].socket.rotation,dt,free,
                tracked[1-i].Visible && target.Equipped && bench.Charges(1-i)<SkylineBench.Capacity,
                RefillPoint(target),target.model.rotation,bench.TryRefill);
            BenchResult(complete);
        }
        return hadVial || pouch.Carrying;
    }

    void BenchResult(int complete)
    {
        if (complete >= 0)
        {
            Gear target = gear[complete];
            if (target.UsingSmart && vialRelease.Removed(complete))
            {
                vialRelease.Seat(complete);
                target.Smart.Vial.gameObject.SetActive(true);
            }
            RefreshBench();
            note = labels[complete]+" WRIST: FLUID FULL";
            noteUntil = Time.time+1.6f;
            if (wristAttach) sound.PlayOneShot(wristAttach,.7f);
        }
    }

    void RefreshBench()
    {
        for (int i=0;i<2;i++) RefreshFluidPips(i);
    }

    // The Storm tricks drink more than a web line does.
    void FireStorm(Gear g,int hand,Vector3 aim)
    {
        int cost = g.Mode == WebMode.Shield ? 2 : 3;
        if (UsesFluid && bench.Charges(hand) < cost)
        {
            note = labels[hand]+" NOT ENOUGH FLUID\nRELOAD FROM YOUR POUCH";
            noteUntil = Time.time+2.2f;
            PlayEmptyFluidCue();
            return;
        }
        Vector3 origin = g.emitter.position;
        if (g.Mode == WebMode.Shield) stormWeb.Raise(hand,origin,aim);
        else if (g.Mode == WebMode.Bomb)
        {
            // the same gentle aim help as a pellet
            drones.PreparePellet(hand,origin,aim,out var heading);
            if (!stormWeb.Bomb(hand,origin,heading)) return;
            if (thwip) g.wristSound.PlayOneShot(thwip,.85f);
        }
        else
        {
            if (!stormWeb.ShockReady(hand)) return;
            stormWeb.Shock(hand,origin,aim);
            if (thwip) g.wristSound.PlayOneShot(thwip,.55f);
        }
        for (int i=0;i<cost;i++) SpendFluid(g);
    }

    bool HasFluid(Gear g) => !UsesFluid || bench.Charges(g==gear[0] ? 0 : 1)>0;

    bool SpendFluid(Gear g)
    {
        if (!UsesFluid) return true;
        int i = g==gear[0] ? 0 : 1;
        if (!bench.Spend(i))
        {
            note = g.UsingSmart && vialRelease.Removed(i) ? labels[i]+" MISSING A VIAL\nLOAD A SPARE" :
                labels[i]+" WRIST EMPTY\nRELOAD FROM YOUR POUCH";
            PlayEmptyFluidCue();
            noteUntil = Time.time+2.7f;
            return false;
        }
        RefreshFluidPips(i);
        int charges = bench.Charges(i);
        if (charges == 0) PlayEmptyFluidCue();
        if (charges == 5 || charges == 0)
        {
            note = labels[i]+(charges==0 ? " WRIST EMPTY" : " WRIST LOW ON FLUID");
            noteUntil = Time.time+2.4f;
        }
        return true;
    }

    void PlayEmptyFluidCue()
    {
        if (!emptyFluid || Time.unscaledTime < nextEmptyCue) return;
        nextEmptyCue = Time.unscaledTime+1.35f;
        sound.PlayOneShot(emptyFluid,.80f);
        StartCoroutine(SecondEmptyClick());
        if (smoke) emptyCueChecks++;
    }

    System.Collections.IEnumerator SecondEmptyClick()
    {
        yield return new WaitForSecondsRealtime(.18f);
        if (emptyFluid) sound.PlayOneShot(emptyFluid,.56f);
    }

    void RefreshFluidPips(int i)
    {
        int lit = UsesFluid ? (bench.Charges(i)+5)/6 : 4;
        Gear g = gear[i];
        for (int j=0;j<g.fluidPips.Length;j++)
            g.fluidPips[j].SetActive(!g.UsingSmart && g.Equipped && j<lit);
        g.Smart?.SetCharges(UsesFluid ? bench.Charges(i,true) : SkylineBench.Capacity);
    }

    void UpdateHand(int index)
    {
        Gear g = gear[index];
        var hand = tracked[index];
        float dt = Mathf.Min(.05f,Time.deltaTime);
        Vector3 height = handInput.FloorSet ? Vector3.zero : Vector3.up * 1.63f;
        for (int j=0;j<g.joints.Length;j++)
        {
            bool visible = g.glove==null && hand.Visible && hand.Valid[j];
            if (g.joints[j].activeSelf != visible) g.joints[j].SetActive(visible);
            if (visible) g.joints[j].transform.localPosition = hand.Points[j] + height;
        }

        if (hand.Visible)
        {
            g.LostTime = 0;
            Vector3 position = hand.Wrist + height;
            Quaternion rotation = Quaternion.LookRotation(hand.Forward,hand.PalmNormal);
            float motion = Vector3.Distance(g.socket.localPosition,position);
            float follow = 1f-Mathf.Exp(-Mathf.Lerp(21f,68f,Mathf.InverseLerp(.008f,.075f,motion))*dt);
            g.socket.localPosition = g.HasWrist ? Vector3.Lerp(g.socket.localPosition,position,follow) : position;
            g.socket.localRotation = g.HasWrist ? Quaternion.Slerp(g.socket.localRotation,rotation,follow) : rotation;
            g.HasWrist = true;
            if (g.glove != null) g.glove.Track(hand,rig,Shoulder(index),dt);
            PositionAttachment(g);
            if (g.Equipped && !g.model.gameObject.activeSelf) g.model.gameObject.SetActive(true);


        }
        else
        {
            g.LostTime += dt;
            if (g.LostTime > .24f)
            {
                g.HasWrist = false;
                g.glove?.Hide();

                if (g.Equipped) g.model.gameObject.SetActive(false);
            }
        }

    }

    Vector3 TapPoint(Gear target) => target.model.TransformPoint(target.StrapCentre+new Vector3(0f,.05f,.012f));

    void UpdateModeTaps(Vector3 height,float dt)
    {
        bool blocked = climb.Active || climbWeb.Active || zip.Active || gear[0].Carrier>=0 || gear[1].Carrier>=0;
        for (int i=0;i<gear.Length;i++)
        {
            Gear target = gear[i];
            var palm = tracked[1-i];
            bool valid = !blocked && target.Equipped && tracked[i].Visible && palm.Visible &&
                palm.GrabReliable && palm.PalmOpen;
            Vector3 fromShooter = valid ? rig.TransformPoint(palm.PalmGripPoint+height)-TapPoint(target) : default;
            // The fingertip latch is separate from the palm-tap switch on the housing.
            if (valid && target.UsingSmart && !vialRelease.Removed(i) && palm.Valid[6] &&
                Vector3.Distance(rig.TransformPoint(palm.Points[6]+height),RefillPoint(target))<.055f) valid = false;
            if (target.ModeTap.Sample(fromShooter,rig.TransformDirection(palm.PalmNormal),valid,dt))
                ToggleMode(i);
        }
    }

    static Color ModeColor(WebMode mode) => mode switch
    {
        WebMode.Pellets => new Color(1f,.49f,.12f),
        WebMode.Climb => new Color(.30f,1f,.53f),
        WebMode.Bomb => new Color(.72f,.36f,1f),
        WebMode.Shock => new Color(1f,.90f,.16f),
        WebMode.Shield => new Color(.94f,.97f,1f),
        _ => new Color(.25f,.76f,1f)
    };

    void UpdateModeLamp(Gear g)
    {
        // the Storm shooter lights up all over instead
        g.modeLamp.enabled = g.Equipped && !g.UsingStorm;
        lampTint.SetColor("_Color",ModeColor(g.Mode));
        g.modeLamp.SetPropertyBlock(lampTint);
        g.Storm?.SetColor(ModeColor(g.Mode));
    }

    static WebMode NextMode(Gear g) => g.UsingStorm
        ? g.Mode == WebMode.Swing ? WebMode.Bomb : g.Mode == WebMode.Bomb ? WebMode.Shock :
          g.Mode == WebMode.Shock ? WebMode.Shield : WebMode.Swing
        : (WebMode)(((int)g.Mode+1)%3);

    bool CanZip(int index) => gear[index].Equipped && gear[index].Mode == WebMode.Swing && HasFluid(gear[index]);

    void ToggleMode(int index)
    {
        Gear g = gear[index];
        if (!g.Equipped || g.Carrier >= 0 || zip.Active || climb.Active || climbWeb.Active) return;
        Release(g);
        g.Gesture.Reset();
        g.ZipPinch.Consume();
        g.aimGuide.Hide();
        g.Mode = NextMode(g);
        if (g.UsingStorm) g.Storm.Turn();
        if (!CanZip(0) && !CanZip(1))
        {
            zipReady = false;
            zip.ShowTarget(false,default);
        }
        UpdateModeLamp(g);
        var modeSound = g.PelletMode || g.Mode == WebMode.Bomb || g.Mode == WebMode.Shock ? modeUp :
            g.Mode == WebMode.Climb || g.Mode == WebMode.Shield ? webCatch : modeDown;
        if (modeSound != null) g.wristSound.PlayOneShot(modeSound,.91f);
        if (smoke) modeChecks++;
        note = labels[index] + (g.Mode switch
        {
            WebMode.Pellets => ": WEB PELLETS", WebMode.Climb => ": CLIMB WEB",
            WebMode.Bomb => ": WEB BOMB", WebMode.Shock => ": SHOCK WEB",
            WebMode.Shield => ": WEB SHIELD\nHOLD THE WEB POSE AT THE DRONE", _ => ": SWING WEB"
        });
        noteUntil = Time.time+1.5f;
    }

    void UpdateClimbVR(Vector3 height,float dt)
    {
        bool carrying = gear[0].Carrier>=0 || gear[1].Carrier>=0;
        bool grabbed = false;
        for (int i=0;i<gear.Length;i++)
        {
            var h = tracked[i];
            if (h.Visible && h.GrabReliable)
            {
                Vector3 palm = h.PalmGripPoint + height;
                grabbed |= climb.UpdatePalm(i,eye.transform.position,rig.TransformPoint(palm),
                    rig.TransformVector(palm),rig.TransformDirection(h.PalmNormal),true,h.PalmOpen,!carrying && !zip.Active && !climbWeb.Active,dt);
            }
            else climb.UpdatePalm(i,default,default,default,default,false,false,!carrying && !zip.Active && !climbWeb.Active,dt);
        }
        if (grabbed) OnWallGrab();
    }

    void UpdateClimbWebVR(Vector3 height,float dt)
    {
        bool carrying = gear[0].Carrier >= 0 || gear[1].Carrier >= 0;
        bool grabbed = false;
        for (int i=0;i<gear.Length;i++)
        {
            var h = tracked[i];
            Vector3 palm = h.PalmGripPoint + height;
            bool allowed = !carrying && !zip.Active && !climb.Active &&
                (climbWeb.IsHolding(i) || !NearOtherShooter(i,height));
            grabbed |= climbWeb.ReadHand(i,rig.TransformPoint(palm),palm,
                h.Visible && h.GrabReliable,h.Grab,allowed,dt);
        }
        if (grabbed) OnWallGrab();
    }

    void OnWallGrab()
    {
        StopZip();
        zipReady = false;
        zip.ShowTarget(false,default);
        velocity = Vector3.zero;
        foreach (var g in gear)
        {
            Release(g);
            g.Gesture.Reset();
            g.ZipPinch.Consume();
        }
    }

    void ScanZip()
    {
        if (zip.Active || Time.time < nextZipScan) return;
        nextZipScan = Time.time+.10f;
        zipReady = (CanZip(0) || CanZip(1)) &&
            SkylineZip.TryPlan(eye.transform.position,eye.transform.forward,rig.position,out zipRoute);
        zip.ShowTarget(zipReady,zipRoute);
    }

    void UpdateZipVR(float dt)
    {
        if (zip.Active)
        {
            var h = tracked[zipHand];
            if (h.Visible && h.PinchReliable)
            {
                zipGap = 0;
                if (!h.Pinch) StopZip();
            }
            else if ((zipGap += dt) > .20f) StopZip();
            return;
        }

        ScanZip();
        bool carrying = gear[0].Carrier>=0 || gear[1].Carrier>=0;
        for (int i=0;i<gear.Length;i++)
        {
            var h = tracked[i];
            Vector3 height = handInput.FloorSet ? Vector3.zero : Vector3.up*1.63f;
            bool allowed = CanZip(i) && !(h.GrabReliable && h.Grab) && !carrying && !NearOtherShooter(i,height);
            // Do not turn a pickup pinch at the table into a zip.
            if (allowed && !gear[1-i].Equipped && h.Visible && h.PinchReliable)
                allowed = Vector3.Distance(rig.TransformPoint(h.GrabPoint +
                    (handInput.FloorSet ? Vector3.zero : Vector3.up*1.63f)),displayPos[1-i]) > .32f;
            if (gear[i].ZipPinch.Update(h.Visible && h.PinchReliable,h.Pinch,allowed,dt) && zipReady)
            {
                StartZip(i);
                return;
            }
        }
    }

    void StartZip(int index)
    {
        // Recheck the target at takeoff in case the player has turned since the preview.
        if (!CanZip(index) ||
            !SkylineZip.TryPlan(eye.transform.position,eye.transform.forward,rig.position,out zipRoute))
            return;
        if (SpendFluid(gear[index])) BeginZip(index,zipRoute);
    }

    void BeginZip(int index,SkylineZip.Route route)
    {
        foreach (var g in gear)
        {
            Release(g);
            g.Gesture.Reset();
            g.ZipPinch.Consume();
        }
        zipHand = index;
        zipGap = 0;
        velocity = Vector3.zero;
        zip.Begin(route);
        zip.ShowTarget(true,route);
        sound.PlayOneShot(thwip);
    }

    void StopZip()
    {
        if (zipHand < 0) return;
        zip.End();
        zip.ShowTarget(false,default);
        zipHand = -1;
        zipReady = false;
        nextZipScan = 0;
    }
    Vector3 WebDirection(Gear g) => vr ? g.model.forward : eye.transform.forward;

    bool AimForward(Gear g)
    {
        Vector3 aim = WebDirection(g);
        Vector3 forward = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up).normalized;
        return Vector3.Dot(aim, forward) > -.25f && (aim.y > -.42f || g.Mode == WebMode.Swing);
    }

    void UpdateAimGuides()
    {
        bool desktopAim = !vr && Cursor.lockState == CursorLockMode.Locked;
        for (int i=0;i<gear.Length;i++)
        {
            Gear g = gear[i];
            if (g.ground.Active)
            {
                drones.ClearAim(i);
                g.aimGuide.ShowGround(g.emitter.position,g.ground.Anchor,g.ground.Charge,g.ground.Ready);
                continue;
            }
            if (g.Held || drones.IsGripped(i)) { drones.ClearAim(i); g.aimGuide.Fade(Time.deltaTime); continue; }
            bool trackedAim = vr && tracked[i].Visible && !(tracked[i].PinchReliable && tracked[i].Pinch) && !(tracked[i].GrabReliable && tracked[i].Grab) && AimForward(g);
            bool handsBusy = gear[0].Carrier >= 0 || gear[1].Carrier >= 0 || pouch.Carrying || (mask != null && mask.Carrier >= 0) ||
                backpack.InUse || cameraItem.Holding;
            if (!g.Equipped || handsBusy || zip.Active || climb.Active || climbWeb.Active || !(trackedAim || desktopAim))
            {
                drones.ClearAim(i);
                g.aimGuide.Hide();
                continue;
            }
            Vector3 origin = g.emitter.position, aim = WebDirection(g);
            if (g.Mode==WebMode.Shield) { drones.ClearAim(i); g.aimGuide.Hide(); continue; }
            if (g.Mode==WebMode.Climb) drones.ClearAim(i);
            if (g.Mode==WebMode.Climb && atlas.Running && !atlas.Defeated && bossTrap.Preview(origin,aim,out var socket))
                g.aimGuide.ShowDrone(origin,socket,true);
            else if (g.PelletMode && atlas.Preview(origin,aim,out var core))
                g.aimGuide.ShowDrone(origin,core,true);
            else if (g.Mode != WebMode.Climb && drones.UpdateAim(i,origin,aim,g.Mode==WebMode.Swing,Time.deltaTime,out var drone))
                g.aimGuide.ShowDrone(origin,drone,g.Mode==WebMode.Swing);
            else if (g.Mode == WebMode.Swing && SkylineGroundSling.TryTarget(origin,aim,out var floor))
                g.aimGuide.ShowGround(origin,floor,0f,false);
            else if (g.Mode == WebMode.Swing || g.Mode == WebMode.Climb) g.aimGuide.Show(origin,aim,rig.position+Vector3.up*.8f,g.Mode==WebMode.Swing);
            else if (SkylineWebPellets.Preview(origin,aim,out var impact)) g.aimGuide.ShowPellet(origin,impact);
            else g.aimGuide.Hide();
        }
    }

    void UpdateWebGesture(int index,Vector3 height,float dt)
    {
        Gear g = gear[index];
        var hand = tracked[index];
        if (!g.Equipped || gear[1-index].Carrier == index) return;

        // Sample relative to the head so flying through the city does not count as a pull.
        Vector3 wristFromHead = hand.Wrist + height - eye.transform.localPosition;
        bool closed = hand.Visible && hand.GrabReliable && hand.Grab;
        bool open = hand.Visible && ((hand.GestureReliable && hand.Open) ||
                                     (hand.GrabReliable && hand.PalmOpen));
        bool reliable = hand.Visible && (hand.GrabReliable || open);
        if (hand.Visible && hand.Valid[1])
            g.GripPoint = hand.PalmGripPoint + height;
        droneWrists[index] = wristFromHead;
        if (drones.IsGripped(index))
        {
            // A fist keeps the captured drone on the line. An open palm releases it.
            bool seen = hand.Visible && (hand.GrabReliable || hand.GestureReliable);
            drones.SetSlingAim(index,WebDirection(g));
            if (drones.UpdateGrip(index,g.emitter.position,wristFromHead,seen,seen && !open,dt))
                DroneThrown(g);
            if (!drones.IsGripped(index)) g.Gesture.Reset();
            return;
        }
        if (ReadSwingGrip(g,wristFromHead,reliable,closed,open,dt)) return;

        // Keep the original web pose and reel when the player does not make a fist.
        ReadPose(g,Mathf.Min(.05f,dt),hand.Visible && hand.GestureReliable,
            hand.WebPose && AimForward(g),hand.RelaxedPose,hand.Open,WebDirection(g));
        if (g.Held) g.Pull.Sample(wristFromHead,hand.Visible,dt);
    }

    Vector3 SwingOrigin(Gear g) => g.Grip.Active ? rig.TransformPoint(g.GripPoint) : g.emitter.position;

    static bool SwingGripReliable(SkylineHands.Hand hand) =>
        hand.Visible && (hand.GrabReliable || (hand.GestureReliable && hand.Open));

    bool BothSwingGrips() => gear[0].Held && gear[1].Held && gear[0].web.Taut && gear[1].web.Taut &&
        gear[0].Grip.Active && gear[1].Grip.Active;

    bool LaunchSwingPair(Gear source)
    {
        if (!BothSwingGrips() || !swingPair.Take(out float strength)) return false;
        Vector3 heading = SkylineSwingPair.Direction(gear[0].web.PullDirection(rig.position),
            gear[1].web.PullDirection(rig.position),eye.transform.forward);
        Vector3 chest = rig.position+Vector3.up;
        bool Blocked(Vector3 direction) => Physics.SphereCast(chest,.28f,direction.normalized,
            out _,2.5f,1<<8,QueryTriggerInteraction.Ignore);
        if (Blocked(heading+Vector3.up*.64f))
        {
            Vector3 gaze = Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
            if (gaze.sqrMagnitude>.5f && !Blocked(gaze+Vector3.up*.72f)) heading = gaze;
            else if (!Blocked(Vector3.up)) heading = Vector3.zero;
            else return false;
        }

        velocity = SkylineSwingPair.Velocity(velocity,heading,strength);
        foreach (var other in gear)
        {
            Release(other);
            other.Gesture.Reset();
        }
        if (webCatch) source.wristSound.PlayOneShot(webCatch,.88f);
        return true;
    }

    bool ReadSwingGrip(Gear g,Vector3 wristFromHead,bool reliable,bool closed,bool open,float dt)
    {
        if (!g.Held || !g.web.HasAnchor || g.Mode != WebMode.Swing) return false;
        if (!g.Grip.Active)
        {
            if (!reliable || !closed || dt <= 0f || dt > .085f) return false;
            Vector3 direction = rig.InverseTransformDirection(g.web.PullDirection(rig.position));
            if (Vector3.ProjectOnPlane(direction,Vector3.up).sqrMagnitude < .01f)
                direction = eye.transform.localRotation*Vector3.forward;
            g.Grip.Begin(direction);
            g.Pull.Begin(Vector3.zero);
        }

        var result = g.Grip.Step(wristFromHead,reliable,closed,open,g.web.Taut,dt,out var boost);
        if (result != SkylineSwingGrip.Result.Hold)
        {
            if (result == SkylineSwingGrip.Result.Release && LaunchSwingPair(g)) return true;
            Release(g);
            g.Gesture.Reset();
            if (result == SkylineSwingGrip.Result.Release && boost.sqrMagnitude > 0f)
                velocity = Vector3.ClampMagnitude(velocity+rig.TransformDirection(boost),25f);
        }
        return true;
    }

    bool NearOtherShooter(int handIndex, Vector3 height)
    {
        Gear opposite = gear[1-handIndex];
        var hand = tracked[handIndex];
        if (!opposite.Equipped || !tracked[1-handIndex].Visible || !hand.Visible ||
            !hand.GrabReliable || !opposite.model.gameObject.activeSelf) return false;
        Vector3 grip = rig.TransformPoint(hand.PalmGripPoint + height);
        return Vector3.Distance(grip,opposite.model.TransformPoint(opposite.StrapCentre)) < .145f ||
               Vector3.Distance(grip,opposite.emitter.position) < .125f;
    }

    void UpdatePickup(int index, Vector3 height, float dt)
    {
        Gear g = gear[index];
        int other = 1-index;
        var hand = tracked[other];
        bool canReadGrip = hand.Visible && hand.GrabReliable;
        if (!gearCase.Ready && g.Carrier < 0 && !g.Equipped) { g.GrabReady = false; g.GripTime = 0; return; }

        // Only the opposite hand can carry this attachment to its wrist
        if (g.Carrier < 0)
        {
            bool removing = g.Equipped;
            if (!canReadGrip || gear[other].Carrier >= 0 || (gear[other].Held && gear[other].web.HasAnchor) ||
                (removing && (zip.Active || climb.Active || climbWeb.Active)))
            {
                g.GrabReady = false;
                g.GripTime = 0;
                return;
            }

            Vector3 point = rig.TransformPoint(hand.PalmGripPoint + height);
            int nearest = Prototype;
            for (int kind=SmartModel;!removing && kind<=StormModel;kind++)
                if ((point-TableSpot(index,kind)).sqrMagnitude < (point-TableSpot(index,nearest)).sqrMagnitude) nearest = kind;
            bool inReach = removing ? NearOtherShooter(other,height) :
                Vector3.Distance(point,TableSpot(index,nearest)) < .15f;
            if (!hand.Grab)
            {
                g.GrabReady = !removing || inReach;
                g.GripTime = 0;
                return;
            }
            if (!inReach && removing) g.GrabReady = false;
            g.GripTime = g.GrabReady && inReach ? g.GripTime + dt : 0f;
            if (g.GripTime < (removing ? .085f : .045f)) return;
            if (!removing) SelectShooter(index,nearest);
            g.Carrier = other;
            g.GrabGap = 0;
            g.FromWrist = removing;
            if (removing)
            {
                g.Equipped = false;
                RefreshFluidPips(index);
                UpdateModeLamp(g);
                g.Lifted = g.NearWrist = false;
                g.model.SetParent(null,true);
                PlayWristSound(g,false);
                Release(g);
                g.Gesture.Reset();
                g.ZipPinch.Consume();
            }
            Release(gear[other]);
            gear[other].Gesture.Reset();
            gear[other].ZipPinch.Consume();

        }

        bool wristVisible = tracked[index].Visible;
        g.wristGuide.gameObject.SetActive(wristVisible);
        if (!canReadGrip)
        {
            g.GrabGap += dt;
            g.NearWrist = false;
            if (g.GrabGap >= .30f) ReturnToTable(index);
            return;
        }

        Vector3 grip = rig.TransformPoint(hand.PalmGripPoint + height);
        float wristDistance = Vector3.Distance(grip,g.socket.position);
        if (!hand.Grab)
        {
            if (wristVisible && (g.NearWrist || (g.FromWrist && !g.Lifted)) && wristDistance < .25f) Equip(index);
            else ReturnToTable(index);
            return;
        }

        g.GrabGap = 0;
        g.model.SetPositionAndRotation(grip,gear[other].socket.rotation);
        if (g.FromWrist ? wristDistance > .22f : Vector3.Distance(grip,TableSpot(index,ModelOf(g))) > .10f) g.Lifted = true;
        g.NearWrist = g.Lifted && wristVisible && wristDistance < (g.NearWrist ? .21f : .16f);
        g.wristGuide.localScale = Vector3.one * (g.NearWrist ? .075f : .042f);
    }

    Vector3 SmartTable(int index) => new(displayPos[index].x,32.98f,1.06f);
    Vector3 StormTable(int index) => new(displayPos[index].x,32.98f,.882f);
    Vector3 TableSpot(int index,int kind) => kind == SmartModel ? SmartTable(index) :
        kind == StormModel ? StormTable(index) : displayPos[index];
    static int ModelOf(Gear g) => g.UsingStorm ? StormModel : g.UsingSmart ? SmartModel : Prototype;

    void SetTablePose(Transform model,int index,int kind)
    {
        model.SetPositionAndRotation(TableSpot(index,kind),
            Quaternion.Euler(0,index==0 ? 13f : -13f,0));
        model.localScale = Vector3.one * 1.25f;
    }

    Vector3 RefillPoint(Gear g) => g.UsingSmart && g.Smart.Refill ? g.Smart.Refill.position : g.model.TransformPoint(g.StrapCentre);

    void SelectShooter(int index,bool smart) => SelectShooter(index,smart ? SmartModel : Prototype);

    void SelectShooter(int index,int kind)
    {
        Gear g = gear[index];
        if (kind == SmartModel && g.Smart == null) kind = Prototype;
        int was = ModelOf(g);
        if (was == kind) return;
        // Move only the meshes. The interaction root, wrist and web stay the same.
        void Park(Transform visual,int spot)
        {
            visual.SetParent(null,false);
            SetTablePose(visual,index,spot);
        }
        void Wear(Transform visual)
        {
            visual.SetParent(g.model,false);
            visual.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            visual.localScale = Vector3.one;
        }
        if (was == SmartModel) Park(g.Smart.Model.transform,SmartModel);
        else if (was == StormModel) Park(g.Storm.Model.transform,StormModel);
        else
        {
            SetTablePose(g.prototypeDisplay,index,Prototype);
            g.prototypeMesh.SetParent(g.prototypeDisplay,false);
        }
        g.UsingSmart = kind == SmartModel;
        g.UsingStorm = kind == StormModel;
        if (kind == SmartModel) Wear(g.Smart.Model.transform);
        else if (kind == StormModel) Wear(g.Storm.Model.transform);
        else g.prototypeMesh.SetParent(g.model,false);
        g.emitter = kind == SmartModel ? g.Smart.Emitter : kind == StormModel ? g.Storm.Emitter : g.prototypeEmitter;
        g.StrapCentre = kind == SmartModel ? g.Smart.StrapCentre : kind == StormModel ? g.Storm.StrapCentre : g.PrototypeStrap;
        g.modeLamp.transform.localPosition = g.StrapCentre + new Vector3(0f,.052f,.018f);
        // modes differ between the pairs, so a swap starts on swing
        if (was == StormModel || kind == StormModel) g.Mode = WebMode.Swing;
        bench.Select(index,kind);
        SetTablePose(g.model,index,kind);
        UpdateModeLamp(g);
        RefreshFluidPips(index);
    }

    void ReturnToTable(int index)
    {
        Gear g = gear[index];
        g.Carrier = -1;
        g.Equipped = false;
        g.FromWrist = g.GrabReady = g.Lifted = g.NearWrist = false;
        g.model.SetParent(null,false);
        g.model.localScale = Vector3.one * 1.25f;
        g.model.gameObject.SetActive(true);
        RefreshFluidPips(index);
        g.GripTime = g.GrabGap = 0;
        g.wristGuide.gameObject.SetActive(false);
        SetTablePose(g.model,index,ModelOf(g));
    }
    void ReadPose(Gear g,float dt,bool reliable,bool pose,bool relaxed,bool open,Vector3 aim)
    {
        switch (g.Gesture.Update(dt,reliable,pose,relaxed,open))
        {
            case SkylineGesture.Change.Fire: Fire(g,aim); break;
            case SkylineGesture.Change.Release: FinishShot(g,reliable && open); break;
        }
    }

    void Equip(int index)
    {
        Gear g = gear[index];
        g.Equipped = true;
        RefreshFluidPips(index);
        UpdateModeLamp(g);
        g.FromWrist = g.GrabReady = g.Lifted = g.NearWrist = false;
        g.GripTime = g.GrabGap = 0f;
        g.model.gameObject.SetActive(true);
        g.Carrier = -1;
        g.wristGuide.gameObject.SetActive(false);
        g.model.SetParent(g.socket,false);
        g.model.localPosition = Vector3.zero;
        g.model.localRotation = Quaternion.identity;
        g.model.localScale = Vector3.one;
        PositionAttachment(g);
        g.Gesture.Reset();
        PlayWristSound(g,true);
        note = labels[index] + (g.UsingStorm ? " STORM" : g.UsingSmart ? " SMART" : " PROTOTYPE") + " EQUIPPED";
        noteUntil = Time.time + 1.1f;
    }

    void PlayWristSound(Gear gear, bool attached)
    {
        AudioClip clip = attached ? wristAttach : wristDetach;
        if (!clip) return;
        gear.wristSound.PlayOneShot(clip);
        if (!smoke) return;
        if (attached) attachChecks++;
        else detachChecks++;
    }

    void WebCaught(Gear g)
    {
        if (g.HeardCatch) return;
        g.HeardCatch = true;
        g.aimGuide.Fade(.055f);
        if (!webCatch) return;
        g.wristSound.PlayOneShot(webCatch,.68f);
        if (smoke) catchChecks++;
    }

    void WebLoaded(Gear g, float tension, bool yanked)
    {
        bool loading = tension > .23f && tension > g.LastTension+.043f;
        if (webCreak && Time.time >= g.CreakAfter && (loading || yanked))
        {
            g.CreakAfter = Time.time+.56f;
            g.wristSound.PlayOneShot(webCreak,Mathf.Lerp(.29f,.58f,Mathf.Max(tension,yanked ? .45f : 0f)));
            if (smoke) creakChecks++;
        }
        g.LastTension = tension;
    }

    void Fire(Gear g, Vector3 aim)
    {
        if (g.ground.Active) return;
        if (!HasFluid(g)) { SpendFluid(g); return; }
        if (g.Mode == WebMode.Swing && SkylineGroundSling.TryTarget(g.emitter.position,aim,out var floor))
        {
            // Ground webs can coexist, but shouldn't cancel a swing anchor or start a mixed move.
            if (gear[0].web.HasAnchor || gear[1].web.HasAnchor) return;
            if (!SpendFluid(g)) return;
            Release(g);
            g.ground.Start(g.emitter.position,floor,eye.transform.forward);
            if (thwip) g.wristSound.PlayOneShot(thwip,.72f);
            return;
        }
        if (gear[0].ground.Active || gear[1].ground.Active) return;
        int droneHand = g == gear[0] ? 0 : 1;
        if (g.Mode >= WebMode.Bomb) { FireStorm(g,droneHand,aim); return; }
        if (g.Mode == WebMode.Swing && !g.Held && !drones.IsGripped(droneHand) &&
            drones.TryGrip(droneHand,g.emitter.position,aim,droneWrists[droneHand]))
        {
            SpendFluid(g);
            if (!smoke && !capture && drones.PunchTarget(droneHand,out var trainingTarget))
                mission.WebDrone(trainingTarget);
            if (thwip) g.wristSound.PlayOneShot(thwip,.72f);
            note = "PUNCH WITH YOUR FREE HAND\nOR PULL BACK AND OPEN TO SLING";
            noteUntil = Time.time+2.6f;
            return;
        }
        if (g.Mode == WebMode.Climb)
        {
            int side = g == gear[0] ? 0 : 1;
            if (atlas.Running && !atlas.Defeated && bossTrap.TryShot(g.emitter.position,aim,out _))
            {
                SpendFluid(g);
                if (thwip) g.wristSound.PlayOneShot(thwip,.72f);
                if (webCatch) g.wristSound.PlayOneShot(webCatch,.52f);
                ShowBossNote(bossTrap.ReadyGates>0 ? "WEB TRAP READY" : "WEB STRANDS  "+bossTrap.BuiltStrands,2.4f);
                return;
            }
            if (climbWeb.Cast(side,g.emitter.position,aim,rig.position+Vector3.up*.8f))
            {
                SpendFluid(g);
                if (thwip) g.wristSound.PlayOneShot(thwip,.72f);
                if (webCatch) g.wristSound.PlayOneShot(webCatch,.52f);
                note = "GRAB THE WEB, THEN PULL";
                noteUntil = Time.time+1.6f;
            }
            return;
        }
        if (g.PelletMode)
        {
            Vector3 origin = g.emitter.position;
            Vector3 heading;
            int ticket;
            if (atlas.Preview(origin,aim,out var target)) { heading=(target-origin).normalized; ticket=0; }
            else ticket=drones.PreparePellet(droneHand,origin,aim,out heading);
            if (pellets.Fire(origin,heading,ticket)) { SpendFluid(g); g.wristSound.PlayOneShot(thwip,.58f); }
            return;
        }
        if (!SpendFluid(g)) return;
        g.Held = true;
        g.HeardCatch = false;
        g.LastTension = 0f;
        g.CreakAfter = 0f;
        g.Launched = false;
        g.CastOrder = ++castSequence;
        g.web.Fire(g.emitter.position,aim,rig.position+Vector3.up*.8f);
        g.Pull.Begin(rig.InverseTransformDirection(g.web.PullDirection(rig.position)));
        sound.PlayOneShot(thwip);
    }

    void FinishShot(Gear g,bool deliberate)
    {
        if (deliberate && g.Mode == WebMode.Shield &&
            stormWeb.Fling(g == gear[0] ? 0 : 1,g.emitter.position,WebDirection(g)) && thwip)
            g.wristSound.PlayOneShot(thwip,.8f);
        if (!deliberate || !g.ground.Active) { Release(g); return; }

        int otherIndex = g == gear[0] ? 1 : 0;
        Gear other = gear[otherIndex];
        if (other.ground.Active)
        {
            // Either hand can finish the charge. Disarm both before the other opening is processed.
            bool otherTracked = !vr || (tracked[otherIndex].Visible && tracked[otherIndex].GestureReliable);
            if (g.ground.Ready && other.ground.Ready && otherTracked)
            {
                bool room = g.ground.TryPairLaunch(other.ground,rig.position,eye.transform.forward,out var dual);
                Release(g);
                Release(other);
                if (room) LaunchGround(g,dual);
                return;
            }
            // Let the remaining wrist keep charging if this one opened early.
            Release(g);
            return;
        }

        if (g.ground.Release(rig.position,velocity,out var launch))
            LaunchGround(g,launch);
        g.aimGuide.Hide();
        Release(g);
    }

    void LaunchGround(Gear source,Vector3 launch)
    {
        velocity = launch;
        if (webCatch) source.wristSound.PlayOneShot(webCatch,.88f);
    }

    void TickGround(float dt)
    {
        for (int i=0;i<gear.Length;i++)
        {
            Gear g = gear[i];
            if (!g.ground.Active) continue;
            bool ready = g.ground.Ready;
            bool reliable = !vr || (tracked[i].Visible && tracked[i].GestureReliable && tracked[i].RelaxedPose);
            if (g.ground.Step(dt,reliable,rig.position) && webCatch)
                g.wristSound.PlayOneShot(webCatch,.55f);
            if (!ready && g.ground.Ready && webCreak)
                g.wristSound.PlayOneShot(webCreak,.73f);
        }
    }

    void DroneThrown(Gear g)
    {
        if (webCatch) g.wristSound.PlayOneShot(webCatch,.62f);
        note = "DRONE SLUNG";
        noteUntil = Time.time+1.4f;
    }

    void Release(Gear g)
    {
        drones?.CancelGrip(g==gear[0] ? 0 : 1);
        stormWeb?.Drop(g==gear[0] ? 0 : 1);
        if (g.ground.Active) { g.ground.Cancel(); g.aimGuide.Hide(); }
        if (g.Grip.Active) swingPair.Reset();
        g.Grip.Reset();
        if (!g.Held) return;
        g.Held = false;
        g.Launched = false;
        g.web.Release();
        g.aimGuide.Hide();
        g.Pull.Begin(Vector3.zero);
    }

    void UpdateDesktop()
    {
        Keyboard keys = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keys == null || mouse == null) return;
        if (keys.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
        if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            Cursor.lockState = CursorLockMode.Locked;
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 look = mouse.delta.ReadValue() * .12f;
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y,-80f,80f);
        }
        eye.transform.localPosition = Vector3.up * 1.63f;
        eye.transform.localRotation = Quaternion.Euler(pitch,yaw,0);
        if (keys.rKey.wasPressedThisFrame) ResetPlayer();
        if (keys.vKey.wasPressedThisFrame) RooftopOption(0);
        if (keys.jKey.wasPressedThisFrame) RooftopOption(1);
        if (keys.f8Key.wasPressedThisFrame) RooftopOption(2);
        if (keys.f9Key.wasPressedThisFrame) RooftopOption(3);
        if (keys.tKey.wasPressedThisFrame && Vector3.Distance(rig.position,Spawn)<2.2f && atlas.Start())
            ShowBossNote("ATLAS ACTIVE  •  EAST AVENUE\nGREEN MODE: WEB THE SIX ORANGE SOCKETS",5f);
        if (keys.mKey.wasPressedThisFrame && Vector3.Distance(rig.position,Spawn) < 2.4f && gearCase.Ready) mask?.Toggle();
        if (keys.digit1Key.wasPressedThisFrame) ToggleMode(0);
        if (keys.digit2Key.wasPressedThisFrame) ToggleMode(1);
        PlaceDesktopHands(Time.deltaTime);
        backpack.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,Time.deltaTime,true);
        if (keys.bKey.wasPressedThisFrame) backpack.ToggleDesktop();
        if (keys.cKey.wasPressedThisFrame) cameraItem.DesktopToggle(eye.transform,backpack.Open);
        cameraItem.DesktopPose(eye.transform);
        if (backpack.Open && !cameraItem.Holding)
        {
            if (keys.leftBracketKey.wasPressedThisFrame) photoJobs.Page(-1);
            if (keys.rightBracketKey.wasPressedThisFrame) photoJobs.Page(1);
        }
        if (dronePunch.Active)
        {
            ReadDesktopPunch(keys,mouse);
            return;
        }
        if (cameraItem.Holding)
        {
            if (keys.pKey.wasPressedThisFrame) cameraItem.Lens.RequestPhoto();
            Release(gear[0]);
            Release(gear[1]);
            return;
        }

        bool interact = keys.eKey.wasPressedThisFrame;
        var view = new Ray(eye.transform.position,eye.transform.forward);
        bool interactFree = interact && !gear[0].Held && !gear[1].Held && !zip.Active;
        if (bench.Desktop(view,interactFree,RefillPoint(gear[0]),RefillPoint(gear[1]),out var filled))
        {
            BenchResult(filled);
            return;
        }
        if (interactFree && Vector3.Distance(rig.position,Spawn)<2.4f && !gearCase.Ready) gearCase.Open();
        else if (interactFree && Vector3.Distance(rig.position,Spawn)<2.4f)
        {
            int side = -1, model = Prototype;
            float best = .121f;
            for (int i=0;i<2;i++)
                for (int kind=Prototype;kind<=StormModel;kind++)
                    if ((kind != SmartModel || gear[i].Smart != null) && (!gear[i].Equipped || ModelOf(gear[i]) != kind))
                        FindDisplay(i,kind);
            if (side<0) side = !gear[0].Equipped ? 0 : !gear[1].Equipped ? 1 : -1;
            if (side>=0)
            {
                ReturnToTable(side);
                SelectShooter(side,model);
                Equip(side);
            }
            void FindDisplay(int i,int kind)
            {
                float distance = SkylineBench.RayDistance(view,TableSpot(i,kind));
                if (distance>=best) return;
                best = distance;
                side = i;
                model = kind;
            }
        }

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float side = (keys.dKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed ? 1f : 0f);
            float up = (keys.wKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed ? 1f : 0f);
            if (climbWeb.Desktop(keys.gKey.isPressed && !zip.Active && !climb.Active,
                keys.gKey.wasPressedThisFrame,eye.transform.TransformPoint(new Vector3(0,-.20f,.52f)),
                up,Mathf.Min(.04f,Time.deltaTime))) OnWallGrab();
            if (climbWeb.Active) return;
            if (climb.UpdateDesktop(keys.fKey.wasPressedThisFrame && !zip.Active,keys.fKey.isPressed,
                eye.transform.position,eye.transform.forward,side,up)) OnWallGrab();
            if (climb.Active) return;
            ScanZip();
            if (keys.qKey.wasPressedThisFrame && zipReady)
                StartZip(CanZip(0) ? 0 : 1);
            if (!keys.qKey.isPressed && zip.Active) StopZip();
            if (zip.Active) return;
            Button(gear[0], mouse.leftButton.wasPressedThisFrame,mouse.leftButton.isPressed);
            Button(gear[1], mouse.rightButton.wasPressedThisFrame,mouse.rightButton.isPressed);
            ReadDesktopPunch(keys,mouse);
        }
        else
        {
            StopZip();
            climb.Reset();
            climbWeb.ReleaseGrips();
            zipReady = false;
            zip.ShowTarget(false,default);
            Release(gear[0]);
            Release(gear[1]);
        }
    }

    Vector3 Shoulder(int index)
    {
        // Use the head yaw, not pitch, so sleeves do not swivel when looking down.
        Vector3 flat = Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
        Vector3 side = Vector3.Cross(Vector3.up,flat);
        return eye.transform.position + side*(index==0 ? -.24f : .24f) - Vector3.up*.42f - flat*.10f;
    }

    static void PositionAttachment(Gear g)
    {
        if (g.Equipped && g.glove != null && g.glove.Visible)
            g.glove.FitAttachment(g.model,g.StrapCentre);
    }

    void PlaceDesktopHands(float dt)
    {
        for (int i=0;i<gear.Length;i++)
        {
            Gear g = gear[i];
            float side = i==0 ? -1f : 1f;
            Vector3 at = new Vector3(side*.225f,-.203f,.455f);
            Vector3 direction = new Vector3(-side*.16f,.19f,1f);
            if (g.Held || (zip.Active && zipHand==i))
            {
                at += new Vector3(-side*.04f,.05f,.06f);
                direction = new Vector3(-side*.13f,.29f,1f);
            }
            g.socket.SetPositionAndRotation(eye.transform.TransformPoint(at),
                Quaternion.LookRotation(eye.transform.TransformDirection(direction),
                    eye.transform.TransformDirection(new Vector3(side*.40f,1f,0))));
            g.glove?.Desktop(Shoulder(i),g.Held,dt);
            if (g.Equipped) g.model.gameObject.SetActive(true);
            PositionAttachment(g);
        }
    }

    void Button(Gear g, bool press, bool hold)
    {
        int i = g == gear[0] ? 0 : 1;
        Vector3 wrist = -eye.transform.forward*(Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed ? .30f : 0f);
        if (press && g.Equipped) { droneWrists[i] = Vector3.zero; Fire(g,WebDirection(g)); }
        if (drones.IsGripped(i))
        {
            drones.SetSlingAim(i,eye.transform.forward);
            if (drones.UpdateGrip(i,g.emitter.position,wrist,true,hold,Mathf.Min(Time.deltaTime,.05f))) DroneThrown(g);
            return;
        }
        if (!hold) FinishShot(g,true);
    }

    Vector3 RunMotion(float dt)
    {
        bool clear = !bench.Carrying && !pouch.Carrying && !vialRelease.Holding && !backpack.InUse && !cameraItem.Holding && !drones.IsGripped(0) && !drones.IsGripped(1) &&
                     !zip.Active && !climb.Active && !climbWeb.Active &&
                     (mask == null || mask.Carrier < 0);
        bool fistsSeen = true;
        for (int i=0;i<gear.Length;i++)
        {
            var hand = tracked[i];
            bool known = hand.Visible && hand.GrabReliable;
            clear &= gear[i].Carrier < 0 && !gear[i].Held && !gear[i].ground.Active &&
                     (!known || hand.Grab);
            fistsSeen &= known && hand.Grab;
        }
        Vector3 forward = Vector3.ProjectOnPlane(eye.transform.localRotation*Vector3.forward,Vector3.up).normalized;
        if (forward.sqrMagnitude < .01f)
            forward = Vector3.Cross(eye.transform.localRotation*Vector3.right,Vector3.up).normalized;
        Vector3 adjust = (handInput.FloorSet ? Vector3.zero : Vector3.up*1.63f) - eye.transform.localPosition;
        // A brief loss of floor contact is tolerable only while already running and not rising.
        clear &= body.isGrounded || velocity.y <= 0f;
        float speed = runner.Step(clear,tracked[0].Wrist+adjust,tracked[1].Wrist+adjust,forward,dt,
            fistsSeen,body.isGrounded);
        return rig.TransformDirection(forward)*speed;
    }

    void ApplySwingGripAssist(Gear leading,Gear supporting,Vector3 center,Vector3 steer)
    {
        Vector2 assist = leading.Grip.TakeAssist();
        // Both strands may catch during one frame; never add two takeoff impulses.
        if (supporting != null) assist = Vector2.Max(assist,supporting.Grip.TakeAssist());
        if (assist == Vector2.zero) return;
        Vector3 forward = Vector3.ProjectOnPlane(steer,Vector3.up).normalized;
        Vector3 anchor = leading.web.PullDirection(center).normalized;
        Vector3 along = Vector3.ProjectOnPlane(forward,anchor);
        if (along.sqrMagnitude < .04f) along = anchor;
        if (Vector3.Dot(along,forward) < -.05f) along = forward;
        velocity += along.normalized*assist.x+Vector3.up*assist.y;
    }

    void MovePlayer(float dt)
    {
        if (dt <= 0f) return;
        if (MoveDronePunch(dt)) return;
        TickGround(dt);
        Vector3 run = vr ? RunMotion(dt) : Vector3.zero;
        if (climbWeb.Active)
        {
            velocity = Vector3.zero;
            body.Move(climbWeb.Movement(rig.position+Vector3.up*.8f,dt));
            return;
        }
        if (climb.Active)
        {
            climb.Step(body,dt);
            return;
        }
        if (zip.Active)
        {
            zip.Step(body,gear[zipHand].emitter.position,dt);
            if (!zip.Active) StopZip();
            return;
        }
        if (body.isGrounded && velocity.y < 0f) velocity.y = -2f;
        float gravity = 11.5f;
        Gear pulling = null, supporting = null;
        bool catchingSwing = false;
        foreach (Gear g in gear)
        {
            if (!g.Held) continue;
            g.web.Draw(SwingOrigin(g),false);
            // A valid web can catch a last-second shot while it is still travelling.
            catchingSwing |= g.web.HasAnchor;
            if (!g.web.Taut) continue;
            WebCaught(g);
            // Keep the first line in charge of steering; a catch on the other hand adds support.
            if (pulling == null || (g.Launched && !pulling.Launched) ||
                (g.Launched == pulling.Launched && g.CastOrder < pulling.CastOrder))
            {
                supporting = pulling;
                pulling = g;
            }
            else supporting = g;
        }


        if (pulling != null)
            gravity = pulling.Grip.Supporting || (supporting != null && supporting.Grip.Supporting) ?
                3.25f : SkylineWeb.SwingGravity;
        velocity.y -= gravity*dt;

        Vector3 walk = run;
        var keys = Keyboard.current;
        if (!vr && keys != null)
        {
            float x = (keys.dKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed ? 1f : 0f);
            float z = (keys.wKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed ? 1f : 0f);
            walk = Quaternion.Euler(0,yaw,0) * Vector3.ClampMagnitude(new Vector3(x,0,z),1f) * 4f;
            if (body.isGrounded && keys.spaceKey.wasPressedThisFrame) velocity.y = 5f;
        }
        if (pulling != null)
        {
            bool reelKey = !vr && keys != null && keys.leftShiftKey.isPressed;
            Vector3 center = rig.position+Vector3.up*.8f;
            Vector3 steer = walk.sqrMagnitude > .02f ? walk.normalized : eye.transform.forward;
            if (!pulling.Launched)
            {
                velocity = pulling.web.BeginSwing(center,velocity,steer,pulling==gear[0] ? 1f : -1f,
                    body.isGrounded);
                pulling.Launched = true;
            }
            if (supporting != null && !supporting.Launched)
            {
                supporting.web.BeginSwing(center,velocity,steer,supporting==gear[0] ? 1f : -1f,false);
                supporting.Launched = true;
            }
            ApplySwingGripAssist(pulling,supporting,center,steer);
            if (supporting != null)
            {
                velocity = supporting.web.FollowSecondRope(center,velocity,steer,dt,supporting.Pull,reelKey);
                WebLoaded(supporting,supporting.web.Tension,supporting.Pull.LastBoost > .008f);
            }
            velocity = pulling.web.Swing(rig.position,center,velocity,steer,dt,pulling.Pull,supporting==null,reelKey);
            if (supporting != null)
                velocity = pulling.web.ConstrainTogether(supporting.web,center,velocity,dt);
            WebLoaded(pulling,pulling.web.Tension,pulling.Pull.LastBoost > .008f);
            walk = Vector3.zero;
        }
        velocity = Vector3.ClampMagnitude(velocity,pulling!=null ? 23f : 25f);
        if (catchingSwing)
            velocity.y = SkylineWeb.KeepAboveStreet(rig.position.y,velocity.y,dt);
        Vector3 before = rig.position;
        CollisionFlags collision = body.Move((velocity + walk) * dt);
        if (pulling != null && (collision & CollisionFlags.Sides) != 0)
        {
            Vector3 actual = (rig.position-before)/dt;
            velocity.x = actual.x;
            velocity.z = actual.z;
        }
        if ((collision & CollisionFlags.Above) != 0 && velocity.y > 0) velocity.y = 0;
        if ((collision & CollisionFlags.Below) != 0)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(velocity,Vector3.up);
            velocity -= horizontal * Mathf.Min(1,dt*4f);
        }
        if (pulling != null)
        {
            velocity = SkylineSwingRings.Pass(before+Vector3.up,rig.position+Vector3.up,velocity,
                collision==CollisionFlags.None,Time.time,out int ringId);
            if (ringId>=0 && !smoke && !capture) mission.PassRing(ringId);
        }
        // Only reset after falling below the map. A normal street landing is playable.
        if (rig.position.y < -5f || Mathf.Abs(rig.position.x) > 400f || Mathf.Abs(rig.position.z) > 400f)
            ResetPlayer();
    }

    // The rooftop with the workbench is safe, and nothing shoots until you have a shooter on.
    void FightDrones(float dt)
    {
        bool armed = gear[0].Equipped || gear[1].Equipped;
        bool bossFight = atlas.Running && !atlas.Defeated;
        if (drones.DefenseActive && (Vector3.Distance(rig.position,Spawn)>20f || bossFight))
        {
            drones.StopDefense();
            combat.Clear();
            ShowBossNote("DEFENSE ENDED\nRETURN TO THE ROOFTOP TO RETRY",3f);
        }
        bool allowed = armed && !bossFight && (drones.DefenseActive ||
            Vector3.Distance(rig.position,Spawn)>9f) && (mask==null || mask.Carrier<0);
        if (!combat.Step(dt,eye.transform.position,allowed)) return;
        ResetPlayer();
        note = "THE DRONES KNOCKED YOU BACK";
        noteUntil = Time.time+3.5f;
    }

    void ResetPlayer()
    {
        combat?.Clear();
        if (drones!=null && drones.DefenseActive) drones.StopDefense();
        dronePunch.Cancel();
        runner.Reset();
        bench?.Drop();
        pouch?.Drop();
        vialRelease.DropHeld();
        backpack?.Close();
        cameraItem?.ResetIntoBag();
        mask?.CancelCarry();
        climb.Reset();
        pellets.Clear();
        stormWeb.Clear();
        climbWeb.Clear();
        StopZip();
        zipReady = false;
        zip.ShowTarget(false,default);
        foreach (Gear g in gear)
        {
            Release(g);
            g.Gesture.Reset();
        }
        for (int i=0;i<gear.Length;i++)
            if (!gear[i].Equipped) ReturnToTable(i);
        body.enabled = false;
        rig.position = Spawn;
        body.enabled = true;
        velocity = Vector3.zero;
    }

    void UpdateSign()
    {
        if (sign == null) return;
        if (mask != null && mask.Carrier >= 0) sign.text = mask.SupportCount < 2
            ? "GRAB THE OTHER SIDE\nTHE CLOTH WILL SLIP"
            : "LIFT THE MASK TO YOUR FACE\nIT FITS AUTOMATICALLY";
        else if (gear[0].Carrier >= 0 || gear[1].Carrier >= 0) sign.text = PickupPrompt();
        else if (gear[0].ground.Active || gear[1].ground.Active)
        {
            var left = gear[0].ground;
            var right = gear[1].ground;
            if (left.Active && right.Active)
                sign.text = left.Ready && right.Ready ? "BOTH WEBS READY\nOPEN EITHER HAND TO LAUNCH" : "HOLD BOTH HANDS TO CHARGE";
            else
                sign.text = left.Ready || right.Ready ? "SLINGSHOT READY\nOPEN TO LAUNCH OR ADD A SECOND WEB" : "HOLD TO CHARGE SLINGSHOT";
        }
        else if (pouch.Carrying) sign.text = pouch.Prompt;
        else if (Time.time < noteUntil) sign.text = note;
        else if (vr && gear[0].LostTime > .7f && gear[1].LostTime > .7f)
            sign.text = "HANDS NOT VISIBLE\nBRING YOUR HANDS IN FRONT OF THE HEADSET";
        else if (bench.Carrying)
            sign.text = bench.Prompt(vr);
        else if (!gearCase.Ready)
            sign.text = vr ? "OPEN THE SUITCASE\nGRAB THE FRONT OF THE LID AND LIFT" : "E: OPEN THE SUITCASE";
        else if (!gear[0].Equipped || !gear[1].Equipped)
            sign.text = vr ? PickupPrompt() + "\nCENTER: GRAB THE MASK WITH BOTH HANDS" :
                            "AIM AT A SHOOTER + E TO EQUIP\nM  TRY ON THE MASK";
        else if (drones.DefenseActive)
            sign.text = "ROOFTOP DEFENSE  "+drones.DefenseWave+" / 3\nDRONES LEFT: "+drones.DefenseRemaining;
        else if (mission.Active) sign.text = mission.Status;
        else sign.text = vr ? "SWING: FIST TO GRIP THE WEB\nPULL BACK FOR SPEED\nHOLD BOTH FISTS, OPEN ONE TO SLINGSHOT\nAIM DOWN TO CHARGE A LAUNCH\nTAP TO SWITCH MODE" :
                                "F: CLIMB WALL  G + W/S: CLIMB WEB\n1 / 2: SWITCH WRIST MODE";
    }

    // A fist or a pinch both lift the lid.
    void ReadCaseHand(int index, Vector3 height, float dt)
    {
        var hand = tracked[index];
        bool pinch = hand.PinchReliable && hand.Pinch;
        bool free = gear[index].Carrier < 0 && !bench.Carrying && !pouch.Carrying;
        Vector3 point = pinch && !hand.Grab ? hand.GrabPoint : hand.PalmGripPoint;
        gearCase.ReadHand(index,free && hand.Visible && (hand.GrabReliable || pinch),hand.Grab || pinch,
            rig.TransformPoint(point + height),dt);
    }

    // Gear stays out of sight and out of reach until the lid is up.
    void ShowCaseContents()
    {
        bool laidOut = gearCase.Ready;
        if (laidOut && caseStocked) return;
        caseStocked = laidOut;
        bool show = gearCase.ContentsVisible;
        foreach (var g in gear)
        {
            if (!g.Equipped && g.Carrier < 0) g.model.gameObject.SetActive(show);
            if (g.Smart != null && !g.UsingSmart) g.Smart.Model.SetActive(show);
            if (!g.UsingStorm) g.Storm.Model.SetActive(show);
            g.prototypeDisplay.gameObject.SetActive(show);
        }
        mask?.Present(gearCase.MaskVisible,gearCase.MaskSunk);
    }

    bool VerifyStorm(out string detail)
    {
        const float dt = .02f;
        Gear g = gear[0];
        bool wasTesting = testingBench;
        testingBench = true;            // spend fluid like a real game
        string failed = null;
        try
        {
            drones.Clear(); combat.Clear(); stormWeb.Clear();
            ReturnToTable(0);

            // reach into the middle row with the other hand
            tracked[1].Visible = tracked[1].GrabReliable = true;
            tracked[1].Points[1] = rig.InverseTransformPoint(StormTable(0));
            tracked[1].Grab = false;
            UpdatePickup(0,Vector3.zero,dt);
            tracked[1].Grab = true;
            for (int i=0;i<6;i++) UpdatePickup(0,Vector3.zero,dt);
            tracked[1].Grab = false;
            if (!g.UsingStorm || g.emitter != g.Storm.Emitter || g.Carrier != 1)
                failed = "the Storm shooter was not picked from the middle row";
            if (failed != null) return false;
            Equip(0);
            g.socket.SetPositionAndRotation(new Vector3(4f,39f,9f),Quaternion.identity);

            var order = new[]{WebMode.Bomb,WebMode.Shock,WebMode.Shield,WebMode.Swing};
            foreach (var mode in order)
            {
                ToggleMode(0);
                if (g.Mode != mode) { failed = "palm taps did not cycle swing, bomb, shock, shield"; return false; }
            }
            if (g.modeLamp.enabled || g.Storm.DrumAngle < 479f) { failed = "the drum did not turn with the mode"; return false; }

            Vector3 muzzle = g.emitter.position;
            void Put(int i,Vector3 from) => drones.Body(i).position = muzzle + from;
            Vector3 Aim(int i) => (drones.Body(i).position-muzzle).normalized;

            // bomb: wraps the two light drones near the burst, strips a plate from the heavy, misses the far one
            g.Mode = WebMode.Bomb;
            Put(0,new Vector3(0f,0f,13f)); Put(1,new Vector3(2.8f,.5f,13.5f));
            Put(2,new Vector3(-3f,.8f,13f)); Put(3,new Vector3(16f,2f,15f));
            Fire(g,Aim(0));
            if (bench.Charges(0) != SkylineBench.Capacity-3) { failed = "a web bomb did not cost three charges"; return false; }
            for (int i=0;i<80 && stormWeb.BallsFlying;i++) stormWeb.Step(dt);
            if (drones.CanFight(0) || drones.CanFight(1) || !drones.CanFight(2) || drones.PlatingAt(2) != 1 || !drones.CanFight(3))
            { failed = "the web burst caught the wrong drones"; return false; }

            // shock: jumps along three, spares the far one, then needs to recharge
            drones.Clear(); stormWeb.Clear();
            g.Mode = WebMode.Shock;
            Put(0,new Vector3(0f,0f,13f)); Put(1,new Vector3(4f,1f,15f));
            Put(2,new Vector3(8f,0f,17f)); Put(3,new Vector3(-18f,2f,20f));
            int zapped = stormWeb.Zapped, fluid = bench.Charges(0);
            Fire(g,Aim(0));
            if (stormWeb.Zapped != zapped+3 || drones.CanFight(0) || drones.CanFight(1) || drones.PlatingAt(2) != 1 || !drones.CanFight(3))
            { failed = "the shock did not chain along three drones"; return false; }
            Fire(g,Aim(3));
            if (!drones.CanFight(3) || bench.Charges(0) != fluid-3) { failed = "the shock fired again without recharging"; return false; }

            // shield: stops only what comes at its face, and returns fire when let go
            drones.Clear(); stormWeb.Clear();
            g.Mode = WebMode.Shield;
            Fire(g,Vector3.forward);
            Vector3 centre = muzzle + Vector3.forward*SkylineStormWeb.ShieldReach;
            if (!stormWeb.ShieldUp(0) || stormWeb.Blocks(centre+new Vector3(.8f,0,.4f),centre+new Vector3(.8f,0,-.4f)) ||
                stormWeb.Blocks(centre-Vector3.forward*.4f,centre+Vector3.forward*.4f) ||
                !stormWeb.Blocks(centre+Vector3.forward*.4f,centre-Vector3.forward*.4f))
            { failed = "the shield did not stop exactly the shots at its face"; return false; }
            FinishShot(g,true);
            if (stormWeb.ShieldUp(0) || !stormWeb.BallsFlying) { failed = "letting go after a catch did not return fire"; return false; }
            stormWeb.Clear();
            Fire(g,Vector3.forward);
            FinishShot(g,true);
            if (stormWeb.ShieldUp(0) || stormWeb.BallsFlying) { failed = "an empty shield threw something"; return false; }

            // real gunfire against a shield held toward the attacker
            drones.Clear(); combat.Clear(); stormWeb.Clear();
            Vector3 stand = new(5.7f,36.4f,9f), chest = stand + Vector3.down*.28f;
            Fire(g,Vector3.forward);
            int fired = combat.Fired, hits = combat.Hits, blocked = stormWeb.Blocked;
            for (int step=0;step<700 && combat.Fired < fired+5;step++)
            {
                Vector3 nearest = drones.Body(0).position;
                for (int i=1;i<drones.Count;i++)
                    if ((drones.Body(i).position-chest).sqrMagnitude < (nearest-chest).sqrMagnitude) nearest = drones.Body(i).position;
                Vector3 toward = (nearest-chest).normalized;
                stormWeb.Pose(0,chest+toward*.2f,toward);
                combat.Step(dt,stand,true);
            }
            for (int step=0;step<60;step++) combat.Step(dt,stand,false);
            if (combat.Fired <= fired || combat.Hits != hits || stormWeb.Blocked <= blocked)
            { failed = $"shield against gunfire: {combat.Fired-fired} fired, {combat.Hits-hits} hit, {stormWeb.Blocked-blocked} caught"; return false; }

            ReturnToTable(0);
            SelectShooter(0,false);
            if (g.UsingStorm || g.Mode != WebMode.Swing || g.emitter != g.prototypeEmitter || g.Storm.Model.transform.parent != null ||
                Vector3.Distance(g.Storm.Model.transform.position,StormTable(0)) > .001f)
            { failed = "swapping back to the prototype left the Storm shooter behind"; return false; }
            return true;
        }
        finally
        {
            testingBench = wasTesting;
            stormWeb.Clear(); drones.Clear(); combat.Clear();
            tracked[1].Visible = tracked[1].GrabReliable = tracked[1].Grab = false;
            ReturnToTable(0);
            SelectShooter(0,false);
            detail = failed ?? "picked from the case, four modes, bomb, chain shock, shield against gunfire and return fire";
        }
    }

    void CaptureStorm()
    {
        sign.gameObject.SetActive(false);
        foreach (var name in new[]{"Rooftop comfort and challenges","First mission | rooftop instructions","Atlas start instructions"})
            GameObject.Find(name)?.SetActive(false);
        void Look(Vector3 from,Vector3 to,float view)
        {
            eye.fieldOfView = view;
            eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
        }
        Look(new Vector3(0,33.63f,.02f),new Vector3(0,33.02f,.92f),56f);
        SaveView("Builds/Storm_Case.png");
        Look(new Vector3(-.09f,33.30f,.60f),StormTable(0)+new Vector3(0,0,.03f),36f);
        SaveView("Builds/Storm_Close.png");

        for (int i=0;i<2;i++)
        {
            SelectShooter(i,StormModel);
            Equip(i);
            gear[i].Mode = WebMode.Bomb;
            UpdateModeLamp(gear[i]);
        }
        eye.fieldOfView = 70f;
        eye.transform.localRotation = Quaternion.Euler(20f,0f,0f);
        eye.transform.localPosition = Vector3.up*1.63f;
        PlaceDesktopHands(.2f);
        SaveView("Builds/Storm_Wrist.png");
        foreach (var g in gear) g.model.gameObject.SetActive(false);
        foreach (var hand in gear) hand.glove?.Hide();

        Vector3 stand = new(4f,39f,6f);
        void Arrange()
        {
            drones.Clear(); stormWeb.Clear();
            drones.Body(0).position = stand + new Vector3(0f,.2f,12f);
            drones.Body(1).position = stand + new Vector3(3.4f,1.4f,14f);
            drones.Body(2).position = stand + new Vector3(-3.6f,.8f,14f);
            drones.Body(3).position = stand + new Vector3(30f,8f,30f);
            for (int i=0;i<3;i++) drones.Body(i).rotation = Quaternion.Euler(0,180f,0);
        }
        Look(stand,stand+new Vector3(0,.4f,12f),66f);
        Arrange();
        stormWeb.Detonate(drones.Body(0).position);
        stormWeb.Step(.3f);
        SaveView("Builds/Storm_Bomb.png");
        Arrange();
        Vector3 from = stand + new Vector3(-.25f,-.35f,.7f);
        stormWeb.Shock(0,from,(drones.Body(0).position-from).normalized);
        SaveView("Builds/Storm_Shock.png");
        Arrange();
        stormWeb.Raise(0,stand+new Vector3(-.16f,-.22f,.45f),Vector3.forward);
        stormWeb.Step(.3f);
        SaveView("Builds/Storm_Shield.png");
        Debug.Log("SKYLINE_STORM_CAPTURE_OK case, close, wrist, bomb, shock and shield views");
    }

    bool VerifyCase(out string detail)
    {
        const float dt = .02f;
        Vector3 hinge = SkylineCase.Place + new Vector3(0f,.058f,.28f);
        void Run(int frames) { for (int i=0;i<frames;i++) { gearCase.Step(dt); ShowCaseContents(); } }
        void Hand(Vector3 at, bool closed) { gearCase.ReadHand(0,true,closed,at,dt); ShowCaseContents(); }
        // where the front edge is after lifting it by this much
        Vector3 Arc(float degrees) => hinge + Quaternion.Euler(degrees,0,0)*new Vector3(.05f,.012f,-.55f);
        bool Hidden() => !gear[0].model.gameObject.activeSelf && !gear[1].Smart.Model.activeSelf &&
            !mask.Preview.gameObject.activeSelf;

        gearCase.Shut();
        caseStocked = false;
        ShowCaseContents();
        int cues = gearCase.LatchCues, lids = gearCase.LidCues;
        if (gearCase.Ready || !Hidden()) { detail = "gear can be seen in the shut case"; return false; }

        tracked[1].Visible = tracked[1].GrabReliable = true;
        tracked[1].Points[1] = rig.InverseTransformPoint(displayPos[0]);
        tracked[1].Grab = false;
        UpdatePickup(0,Vector3.zero,dt);
        tracked[1].Grab = true;
        for (int i=0;i<10;i++) UpdatePickup(0,Vector3.zero,dt);
        tracked[1].Grab = false;
        if (gear[0].Carrier >= 0 || gear[0].Equipped) { detail = "a shooter was taken from the shut case"; return false; }

        Hand(Arc(0),true);
        Hand(Arc(40),true);
        if (gearCase.Holder >= 0 || gearCase.Angle > 0f) { detail = "an already closed fist lifted the lid"; return false; }

        Hand(Arc(0),false);
        Hand(Arc(0),true);
        Hand(Arc(18),true);
        if (gearCase.Holder != 0 || Mathf.Abs(gearCase.Angle-18f) > 2f) { detail = "the lid did not follow the hand"; return false; }
        Hand(Arc(18),false);
        Run(80);
        if (gearCase.Angle > 0f || gearCase.Ready || !Hidden() || gearCase.LatchCues != cues+2 || gearCase.LidCues != lids)
        { detail = "a small lift did not drop shut with two clicks"; return false; }

        Hand(Arc(0),false);
        Hand(Arc(0),true);
        for (int a=4;a<=64 && gearCase.Holder==0;a+=4) Hand(Arc(a),true);
        Run(150);
        if (!gearCase.Ready || gearCase.LatchCues != cues+3 || gearCase.LidCues != lids+1)
        { detail = "lifting the lid did not open it with one latch and one lid sound"; return false; }
        if (!gear[0].model.gameObject.activeSelf || !gear[1].Smart.Model.activeSelf || !mask.Preview.gameObject.activeSelf ||
            Vector3.Distance(mask.Preview.position,mask.FittingPoint) > .002f)
        { detail = "the gear was not laid out after opening"; return false; }
        detail = "starts shut with gear locked away, small lift drops back, full lift opens and raises the mask";
        return true;
    }

    string PickupPrompt()
    {
        for (int i=0;i<gear.Length;i++)
            if (gear[i].Carrier >= 0)
                return gear[i].FromWrist ? "RELEASE AT WRIST TO RECLIP\nRELEASE AWAY TO RETURN TO TABLE" :
                    gear[i].NearWrist ? "OPEN YOUR HAND TO CLIP IT ON" :
                    "KEEP HOLDING\nBRING IT TO YOUR " + labels[i] + " WRIST";
        int target = gear[0].Equipped ? 1 : 0;
        return "USE YOUR " + labels[1-target] + " HAND TO GRAB\nA " + labels[target] + " PROTOTYPE OR SMART";
    }

    void OnGUI()
    {
        if (vr || capture || eye == null) return;
        GUI.Label(new Rect(18,18,920,28),"SPIDER HAND TRACKING  |  E: equip  |  Mouse: swing  |  Shift: reel  |  Q: zip  |  F + WASD: climb  |  1/2: mode  |  M: mask  |  R: reset");
        if (UsesFluid) GUI.Label(new Rect(18,44,800,26),$"Web fluid  |  Left {bench.Charges(0)}/{SkylineBench.Capacity}  Right {bench.Charges(1)}/{SkylineBench.Capacity}");
        GUI.Label(new Rect(Screen.width/2f-4,Screen.height/2f-10,20,20),"+");
    }

    static AudioClip MakeSound()
    {
        const int rate = 22050;
        float[] data = new float[2800];
        var random = new System.Random(87);
        for (int i=0;i<data.Length;i++)
        {
            float t = i/(float)rate;
            float noise = (float)random.NextDouble()*2f-1f;
            data[i] = Mathf.Min(1,t*280f) * Mathf.Exp(-28f*t) *
                (.32f*noise + .22f*Mathf.Sin(2f*Mathf.PI*(1140f*t-2800f*t*t)));
        }
        var audio = AudioClip.Create("Web snap",data.Length,1,rate,false);
        audio.SetData(data,0);
        return audio;
    }

    void VerifyGloveTracking()
    {
        int[,] ids = {{2,16,17,3},{4,5,18,6},{7,8,19,9},{10,11,20,12},{13,14,21,15}};
        for (int i=0;i<gear.Length;i++)
        {
            Gear g = gear[i];
            if (g.glove == null) throw new System.Exception("Missing glove");
            g.socket.SetPositionAndRotation(rig.TransformPoint(new Vector3(0,1.3f,.50f)),Quaternion.identity);
            var h = new SkylineHands.Hand();
            for (int d=0;d<5;d++)
                for (int j=0;j<4;j++)
                {
                    int id = ids[d,j];
                    h.Valid[id] = true;
                    h.Points[id] = new Vector3((d-2)*.024f,1.3f,.55f+j*.018f);
                }
            g.glove.Track(h,rig,Shoulder(i),.04f);
            var open = g.glove.FingerEnd(2);
            for (int j=1;j<4;j++) h.Points[ids[2,j]] += new Vector3(0,-j*.018f,-j*.010f);
            for (int j=0;j<3;j++) g.glove.Track(h,rig,Shoulder(i),.04f);
            var bent = g.glove.FingerEnd(2);
            if (!g.glove.Visible || Vector3.Distance(g.glove.Wrist.position,g.socket.position) > .003f ||
                Vector3.Distance(open,bent) < .024f)
                throw new System.Exception("Wrist or finger did not follow synthetic tracking");
            var before = g.glove.FingerEnd(2);
            h.Valid[19] = h.Valid[9] = false;
            g.glove.Track(h,rig,Shoulder(i),.04f);
            if (Vector3.Distance(before,g.glove.FingerEnd(2)) > .01f)
                throw new System.Exception("A missing fingertip moved the glove");
            g.glove.Hide();
            if (g.glove.Visible) throw new System.Exception("Untracked glove stayed visible");
        }
        Debug.Log("SKYLINE_GLOVES_OK both wrists, finger flex and missing fingertip");
    }

    bool VerifyFistRun()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_FIST_RUN_FAIL "+issue);
            return false;
        }
        const float dt=.02f;
        Vector3 l = new(-.24f,-.52f,.25f), r = new(.24f,-.52f,.25f);
        foreach (int hz in new[]{45,72,90,120})
        {
            var probe = new SkylineRun();
            float frame = 1f/hz;
            for (int i=0;i<2*hz;i++)
            {
                float wave = .14f*Mathf.Sin(i*frame*9.5f);
                var p = new Vector3(0,wave*.55f,wave);
                if (probe.Step(true,l+p,r+p*.65f,Vector3.forward,frame)>.01f)
                    return Fail("parallel hand motion moved the player");
            }
            probe.Reset();
            for (int i=0;i<2*hz;i++)
            {
                float wave = .14f*Mathf.Sin(i*frame*9.5f);
                if (probe.Step(true,l+Vector3.forward*wave,r,Vector3.forward,frame)>.01f)
                    return Fail("one moving fist started a run");
            }
            probe.Reset();
            int firstRun = -1;
            for (int i=0;i<2*hz;i++)
            {
                float t = i*frame;
                float a = .058f*Mathf.Sin(t*9.5f);
                float b = -.034f*Mathf.Sin(t*9.5f-.3f);
                float speed = probe.Step(true,l+new Vector3(0,a*.6f,a),r+new Vector3(0,b*.25f,b),
                    Vector3.forward,frame);
                if (firstRun < 0 && speed > .1f) firstRun = i;
                if (speed > 5.61f) return Fail("run exceeded the speed cap");
            }
            if (firstRun < 0 || firstRun*frame > .65f || probe.Speed < 2f)
                return Fail("small uneven pumps did not start or sustain a run at "+hz);
            float before = probe.Speed;
            for (int i=0;i<Mathf.FloorToInt(hz*.12f);i++)
            {
                if (probe.Step(true,l,r,Vector3.forward,frame,false) < before-.03f)
                    return Fail("short tracking gap cut the run");
            }
            float after = probe.Step(true,l+Vector3.forward*.18f,r-Vector3.forward*.10f,Vector3.forward,frame);
            if (Mathf.Abs(after-before)>.03f) return Fail("tracking return registered as a fresh stroke");
            for (int i=0;i<Mathf.CeilToInt(hz*.23f);i++)
                probe.Step(true,l,r,Vector3.forward,frame,false);
            if (probe.Speed > .01f) return Fail("long tracking gap left the run active");
        }

        bool wasVR = vr;
        Quaternion look = eye.transform.localRotation;
        try
        {
            ResetPlayer();
            vr = true;
            eye.transform.localRotation = Quaternion.identity;
            body.enabled = false;
            rig.position = Spawn+Vector3.left*5.5f;
            body.enabled = true;
            body.Move(Vector3.down*.14f);
            Vector3 start = rig.position;
            Vector3 height = eye.transform.localPosition - (handInput.FloorSet ? Vector3.zero : Vector3.up*1.63f);
            void Fists(Vector3 a,Vector3 b,bool closed,bool leftSeen=true)
            {
                for (int h=0;h<2;h++)
                {
                    var hand = tracked[h];
                    hand.Visible = hand.GrabReliable = h!=0 || leftSeen;
                    hand.Grab = closed;
                    hand.Points[0] = (h==0 ? a : b) + height;
                }
                MovePlayer(dt);
            }
            for (int i=0;i<30;i++) Fists(l,r,true);
            if (Vector3.ProjectOnPlane(rig.position-start,Vector3.up).magnitude > .02f)
                return Fail("still fists moved the rig");
            for (int i=0;i<100;i++)
            {
                float a = .058f*Mathf.Sin(i*dt*9.5f);
                float b = -.034f*Mathf.Sin(i*dt*9.5f-.3f);
                Fists(l+new Vector3(0,a*.6f,a),r+new Vector3(0,b*.25f,b),true,i<51 || i>55);
            }
            if (rig.position.z-start.z < 3.2f || runner.Speed>5.61f)
                return Fail("small alternating fists did not produce bounded forward motion");
            Vector3 stop = rig.position;
            Fists(l,r,false);
            if (runner.Speed > .01f || Mathf.Abs(rig.position.z-stop.z)>.02f)
                return Fail("opening the fists did not stop movement");
        }
        finally
        {
            foreach (var hand in tracked) hand.Visible = hand.GrabReliable = hand.Grab = false;
            eye.transform.localRotation = look;
            vr = wasVR;
            ResetPlayer();
        }
        Debug.Log("SKYLINE_FIST_RUN_OK small asymmetric strokes, 45-120 Hz, tracking grace, no stationary or parallel drift, stops when opened");
        return true;
    }

    bool VerifyEmptyFluid()
    {
        if (!emptyFluid) { Debug.LogError("SKYLINE_EMPTY_CUE_FAIL clip unavailable"); return false; }
        nextEmptyCue = 0f;
        int prior = emptyCueChecks;
        PlayEmptyFluidCue();
        PlayEmptyFluidCue();
        if (emptyCueChecks != prior+1) { Debug.LogError("SKYLINE_EMPTY_CUE_FAIL repeat throttle"); return false; }
        Debug.Log("SKYLINE_EMPTY_CUE_OK one low double-click per warning, repeated attempts throttled");
        return true;
    }

    void VerifyClothMask()
    {
        if (mask == null) throw new System.Exception("No rooftop fitting mask");
        Vector3 l = mask.TableGrip(0), r = mask.TableGrip(1);
        int beforeOn = mask.MaskOnCues, beforeOff = mask.MaskOffCues;
        void Sample(bool left, bool right, Vector3 a, Vector3 b, bool validLeft = true,
            bool validRight = true, bool busy = false)
        {
            mask.ReadHand(0,validLeft,left,busy,a);
            mask.ReadHand(1,validRight,right,busy,b);
            mask.ResolveHands(.05f);
            mask.Step(.05f);
        }

        Sample(true,false,l,r);
        if (mask.Carrier >= 0) throw new System.Exception("Mask grabbed without opening hand first");
        Sample(false,false,l,r,true,true,true);
        Sample(true,false,l,r,true,true,true);
        if (mask.Carrier >= 0) throw new System.Exception("Mask stole an occupied hand");

        Sample(false,false,l,r);
        Sample(true,false,l,r);
        if (mask.SupportCount != 1 || !mask.Carry.gameObject.activeSelf || mask.Preview.gameObject.activeSelf)
            throw new System.Exception("Mask did not lift from one corner");
        for (int i=0;i<8;i++) Sample(true,false,l+Vector3.up*.38f,r);
        if (mask.Drape < .4f) throw new System.Exception("Unsupported fabric did not sag");
        if (mask.Cloth.Centre.y > l.y+.38f-.045f) throw new System.Exception("The simulated fabric did not hang below the hand");
        for (int i=0;i<14 && !mask.Dropping;i++) Sample(true,false,l+Vector3.up*.38f,r);
        if (!mask.Dropping || mask.Worn || mask.Carrier >= 0 || !mask.Carry.gameObject.activeSelf)
            throw new System.Exception("One-handed hold did not slip into a visible fall");
        float fallStart = mask.Carry.position.y;
        for (int i=0;i<4;i++) Sample(false,false,l,r);
        if (mask.Carry.position.y > fallStart-.025f) throw new System.Exception("Mask fell without gravity");
        for (int i=0;i<80;i++) Sample(false,false,l,r);
        if (mask.Dropping || !mask.Preview.gameObject.activeSelf)
            throw new System.Exception("Dropped mask did not return to the stand");

        Sample(false,false,l,r);
        Sample(true,false,l,r);
        Vector3 second = mask.HeldGrip(1);
        Sample(true,false,l,second);
        Sample(true,true,l,second);
        if (mask.SupportCount != 2) throw new System.Exception("Second hand did not secure the cloth");
        for (int i=0;i<25;i++) Sample(true,true,l,second);
        if (mask.Dropping || mask.Drape > .13f) throw new System.Exception("Two hands did not support the cloth");
        Vector3 apart = (second-l).normalized;
        float narrow = mask.Cloth.Width(apart);
        for (int i=0;i<12;i++) Sample(true,true,l-apart*.07f,second+apart*.07f);
        float wide = mask.Cloth.Width(apart);
        if (wide < narrow+.012f || wide > narrow+.11f || !float.IsFinite(wide))
            throw new System.Exception("Pulling the hands apart should stretch the fabric a little: " + narrow + " to " + wide);
        for (int i=0;i<12;i++) Sample(true,true,l,second);
        Debug.Log("SKYLINE_CLOTH_SIM_OK hangs from one hand, stretches " + (wide-narrow).ToString("F3") + " m between two");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i=0;i<360;i++)
        {
            mask.ReadHand(0,true,true,false,l);
            mask.ReadHand(1,true,true,false,second);
            mask.ResolveHands(1f/72f);
            mask.Step(1f/72f);
        }
        Debug.Log("SKYLINE_CLOTH_COST " + (clock.Elapsed.TotalMilliseconds/360.0).ToString("F2") + " ms per held frame on this PC");

        // A brow-down look, off-center lift and a single occluded hand shouldn't block fitting.
        var oldLook = eye.transform.rotation;
        Vector3 center = eye.transform.position;
        eye.transform.rotation = Quaternion.Euler(38f,0f,0f);
        Vector3 faceL = center + new Vector3(-.061f,-.09f,.14f);
        Vector3 faceR = center + new Vector3(.103f,-.09f,.14f);
        Vector3 away = Vector3.forward*.20f;
        for (int i=0;i<8;i++) Sample(true,true,faceL+away,faceR+away);
        if (mask.Worn) throw new System.Exception("Hovering near the face equipped the mask");
        Sample(true,true,faceL,faceR);
        if (mask.Worn) throw new System.Exception("A single close frame equipped the mask");
        Sample(true,true,faceL,faceR);
        Sample(true,true,faceL,faceR,true,false);
        eye.transform.rotation = oldLook;
        if (!mask.Worn || mask.Carrier >= 0 || !mask.Preview.gameObject.activeSelf ||
            mask.Exterior.parent != eye.transform || !mask.Exterior.gameObject.activeSelf ||
            (eye.cullingMask & (1 << mask.Exterior.gameObject.layer)) != 0)
            throw new System.Exception("Two-handed wearing or camera clearance failed");
        if (mask.MaskOnCues != beforeOn+1 || mask.MaskOffCues != beforeOff)
            throw new System.Exception("Putting on the mask did not play exactly one cue");
        for (int i=0;i<60;i++) mask.Step(.05f);
        if (mask.Visor.Cover < 1f || mask.Visor.Open < 1f || mask.Cloth.Visual.gameObject.activeSelf)
            throw new System.Exception("The put-on view did not finish with open eye holes");
        Vector3 removeL = eye.transform.TransformPoint(new Vector3(-.061f,-.041f,.099f));
        Vector3 removeR = eye.transform.TransformPoint(new Vector3(.061f,-.041f,.099f));
        Sample(false,false,removeL,removeR);
        Sample(true,true,removeL,removeR);
        if (!mask.Worn) throw new System.Exception("A stationary grab took the mask off");
        Sample(true,true,removeL+away,removeR+away);
        if (mask.Worn || mask.MaskOffCues != beforeOff+1 || mask.MaskOnCues != beforeOn+1)
            throw new System.Exception("Taking off the mask did not play exactly one cue");
        for (int i=0;i<5;i++) Sample(true,true,removeL,removeR);
        if (mask.Worn) throw new System.Exception("Removing the mask snapped it straight back on");
        mask.CancelCarry();

        Sample(false,false,l,r);
        Sample(true,true,l,r);
        Sample(true,true,faceL,faceR);
        for (int i=0;i<25;i++) Sample(false,false,faceL,faceR,false,false);
        if (mask.Worn || mask.Carrier >= 0) throw new System.Exception("Tracking loss equipped or held the mask");
        mask.CancelCarry();
        if (mask.MaskOffCues != beforeOff+1 || mask.MaskOnCues != beforeOn+1)
            throw new System.Exception("Ordinary handling or tracking loss played a mask cue");
        // Remove the mask and rewear it directly without returning it to the table.
        mask.Toggle();
        Sample(false,false,removeL,removeR);
        Sample(true,true,removeL,removeR);
        Vector3 forward = Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
        for (int i=0;i<4;i++) Sample(true,true,removeL+forward*.25f,removeR+forward*.25f);
        if (mask.Worn || mask.SupportCount!=2) throw new System.Exception("The mask refitted while taking it away");
        for (int i=0;i<3;i++) Sample(true,true,removeL,removeR);
        if (!mask.Worn || mask.Carrier>=0) throw new System.Exception("Couldn't refit the mask from the hands");
        mask.Toggle();
        Debug.Log("SKYLINE_MASK_REWEAR_OK two hands remove, move away and refit without the stand");
        Debug.Log("SKYLINE_MASK_AUDIO_OK one equip sound, one removal sound, silent failed grip and drop");
        Debug.Log("SKYLINE_MASK_INTENT_OK distant hover rejected, deliberate close pull accepted, outward removal, no immediate re-equip");
        Debug.Log("SKYLINE_CLOTH_MASK_OK one hand sag and drop, two-hand support and fitting, tracking loss, clear view");
    }


    System.Collections.IEnumerator CapturePreview()
    {
        yield return new WaitForSeconds(.45f);
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-suit-up"))
        {
            CaptureSuitUp();
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-storm-only"))
        {
            CaptureStorm();
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-v55"))
        {
            Equip(0);
            Equip(1);
            eye.transform.localRotation = Quaternion.Euler(12f,0f,0f);
            PlaceDesktopHands(.10f);
            sign.gameObject.SetActive(false);
            GameObject.Find("Rooftop comfort and challenges")?.SetActive(false);
            GameObject.Find("First mission | rooftop instructions")?.SetActive(false);
            GameObject.Find("Atlas start instructions")?.SetActive(false);
            SaveView("Builds/Skyline_V55_TrackedArms.png");
            Debug.Log("SKYLINE_V55_CAPTURE_OK");
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-mask-only"))
        {
            sign.gameObject.SetActive(false);
            if (mask == null) throw new System.Exception("Mask preview is missing");
            var center = mask.FittingPoint + Vector3.down*.050f;
            foreach (var renderer in mask.Preview.GetComponentsInChildren<Renderer>())
                if (renderer.name=="MaskFabric") center=renderer.bounds.center;
            eye.fieldOfView = 42f;
            void MaskShot(string file,Vector3 offset)
            {
                eye.transform.SetPositionAndRotation(center+offset,Quaternion.LookRotation(-offset));
                SaveView(file);
            }
            MaskShot("Builds/ClothMask_Profile.png",new(.40f,.052f,-.41f));
            MaskShot("Builds/ClothMask_Front.png",new(-.025f,.055f,-.57f));

            Vector3 at = new(0,33.40f,.50f), side = new(.068f,0,0);
            void Look(Vector3 from) => eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(at-from));
            void Hold(bool a,bool b,Vector3 left,Vector3 right,int frames)
            {
                for (int i=0;i<frames;i++)
                {
                    mask.ReadHand(0,true,a,false,left);
                    mask.ReadHand(1,true,b,false,right);
                    mask.ResolveHands(1f/72f);
                    mask.Step(1f/72f);
                }
            }
            Look(new Vector3(0,33.92f,.02f));
            Vector3 l0 = mask.TableGrip(0), r0 = mask.TableGrip(1);
            Hold(false,false,l0,r0,2);
            Hold(true,true,l0,r0,2);
            for (int i=1;i<=36;i++)
                Hold(true,true,Vector3.Lerp(l0,at-side,i/36f),Vector3.Lerp(r0,at+side,i/36f),1);
            Hold(true,true,at-side,at+side,60);
            eye.fieldOfView = 40f;
            SaveView("Builds/ClothMask_TwoHands.png");
            Hold(true,true,at-side*1.7f,at+side*1.7f,30);
            SaveView("Builds/ClothMask_Stretched.png");
            Hold(true,false,at-side,at+side*3f,48);
            SaveView("Builds/ClothMask_OneHand.png");
            Hold(false,false,at-side,at+side*3f,95);
            at = mask.Cloth.Centre;
            Look(at+new Vector3(.05f,.52f,-.40f));
            SaveView("Builds/ClothMask_Dropped.png");
            mask.CancelCarry();

            eye.transform.SetPositionAndRotation(new Vector3(0,33.65f,0),Quaternion.Euler(6f,0,0));
            eye.fieldOfView = 96f;
            mask.Toggle();
            mask.Step(.2f);
            SaveView("Builds/ClothMask_PullingOn.png");
            mask.Step(.2f);
            mask.Step(.55f);
            SaveView("Builds/ClothMask_Opening.png");
            mask.Step(1.2f);
            mask.Step(1.2f);
            SaveView("Builds/ClothMask_Worn.png");
            Debug.Log("SKYLINE_CLOTH_CAPTURE_OK table, held, stretched, hanging, dropped and put-on views");
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-case-only"))
        {
            // standing where the game starts, then leaning in over the case
            eye.fieldOfView = 56f;
            eye.transform.SetPositionAndRotation(new Vector3(0,33.63f,.02f),
                Quaternion.LookRotation(new Vector3(0,33.05f,.92f)-new Vector3(0,33.63f,.02f)));
            gearCase.Shut();
            caseStocked = false;
            ShowCaseContents();
            SaveView("Builds/Case_Shut.png");
            gearCase.Pose(118f,.45f);
            caseStocked = false;
            ShowCaseContents();
            SaveView("Builds/Case_Rising.png");
            gearCase.OpenNow();
            caseStocked = false;
            ShowCaseContents();
            eye.fieldOfView = 70f;
            eye.transform.SetPositionAndRotation(new Vector3(0,33.63f,.02f),
                Quaternion.LookRotation(new Vector3(0,33.08f,.95f)-new Vector3(0,33.63f,.02f)));
            yield return null;
            eye.transform.SetPositionAndRotation(new Vector3(0,33.63f,.02f),
                Quaternion.LookRotation(new Vector3(0,33.08f,.95f)-new Vector3(0,33.63f,.02f)));
            SaveView("Builds/Case_Player.png");
            sign.gameObject.SetActive(false);
            eye.fieldOfView = 52f;
            eye.transform.SetPositionAndRotation(new Vector3(.36f,33.72f,.12f),
                Quaternion.LookRotation(new Vector3(0,33.07f,.95f)-new Vector3(.36f,33.72f,.12f)));
            SaveView("Builds/Case_Close.png");
            Debug.Log("SKYLINE_CASE_CAPTURE_OK player and close views");
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-drone-only"))
        {
            sign.gameObject.SetActive(false);
            drones.Clear();
            combat.Clear();
            Vector3 stand = new(2.4f,35.4f,10.5f);
            Transform one = drones.Body(0);
            eye.fieldOfView = 40f;
            one.rotation = Quaternion.LookRotation(stand-one.position)*Quaternion.Euler(0,-24f,0);
            eye.transform.SetPositionAndRotation(one.position+new Vector3(-1.1f,.25f,-3.6f),Quaternion.identity);
            eye.transform.LookAt(one.position);
            SaveView("Builds/Drone_Close.png");
            for (int i=0;i<260 && !combat.Aiming;i++) combat.Step(.02f,stand,true);
            for (int i=0;i<40;i++) combat.Step(.02f,stand,true);
            eye.fieldOfView = 70f;
            eye.transform.SetPositionAndRotation(stand,Quaternion.LookRotation(one.position-stand));
            SaveView("Builds/Drone_Aiming.png");
            for (int i=0;i<80 && combat.Aiming;i++) combat.Step(.02f,stand,true);
            for (int i=0;i<12;i++) combat.Step(.02f,stand,true);
            SaveView("Builds/Drone_Firing.png");
            Debug.Log("SKYLINE_DRONE_CAPTURE_OK close, aiming and firing views");
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-city-only"))
        {
            sign.gameObject.SetActive(false);
            eye.fieldOfView = 62f;
            void CityShot(string file,Vector3 position,Vector3 lookAt)
            {
                eye.transform.SetPositionAndRotation(position,Quaternion.LookRotation(lookAt-position));
                SaveView(file);
            }
            CityShot("Skyline_V42_Skyline.png",new(-35f,54f,-25f),new(23f,56f,96f));
            CityShot("Skyline_V42_Avenue.png",new(21.3f,2.65f,13.2f),new(28.6f,4.45f,92f));
            CityShot("Skyline_V42_Waterfront.png",new(-215f,22f,-6f),new(-288f,19f,94f));
            Debug.Log("SKYLINE_CITY_CAPTURE_OK three game camera views");
            Application.Quit(0);
            yield break;
        }
        if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-loadout-only"))
        {
            sign.gameObject.SetActive(false);
            eye.fieldOfView = 54f;
            Vector3 from = new(0,34.07f,-.145f), focus = new(0,32.95f,.93f);
            eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(focus-from));
            SaveView("Skyline_V41_Loadout.png");
            Debug.Log("SKYLINE_LOADOUT_CAPTURE_OK workbench with both pairs");
            Application.Quit(0);
            yield break;
        }
        VerifyGloveTracking();
        Equip(0);
        Equip(1);
        eye.transform.localRotation = Quaternion.Euler(10f,-3f,0f);
        PlaceDesktopHands(.10f);
        sign.gameObject.SetActive(false);
        var tableCam = eye.transform.position;
        var tableRot = eye.transform.rotation;
        var tableFov = eye.fieldOfView;
        foreach (var g in gear)
        {
            g.glove?.Hide();
            g.model.gameObject.SetActive(false);
        }
        eye.fieldOfView = 59f;
        eye.transform.position = new Vector3(.04f,33.99f,-.11f);
        eye.transform.rotation = Quaternion.LookRotation(new Vector3(0,33.01f,.82f)-eye.transform.position);
        SaveView("Skyline_V40_Workbench.png");
        eye.fieldOfView = tableFov;
        eye.transform.SetPositionAndRotation(tableCam,tableRot);
        foreach (var g in gear) g.model.gameObject.SetActive(true);
        PlaceDesktopHands(.10f);
        if (mask != null)
        {
            var oldPosition = eye.transform.position;
            var oldRotation = eye.transform.rotation;
            float oldView = eye.fieldOfView;
            foreach (var g in gear)
            {
                g.glove?.Hide();
                g.model.gameObject.SetActive(false);
            }
            Vector3 look = mask.FittingPoint + Vector3.down*.055f;
            eye.fieldOfView = 46f;
            eye.transform.position = look + new Vector3(.25f,.13f,-.50f);
            eye.transform.rotation = Quaternion.LookRotation(look-eye.transform.position);
            SaveView("SpiderMask_InGame.png");
            eye.fieldOfView = oldView;
            eye.transform.SetPositionAndRotation(oldPosition,oldRotation);
            foreach (var g in gear) g.model.gameObject.SetActive(true);
            PlaceDesktopHands(.10f);
        }
        var savedPosition = eye.transform.position;
        var savedRotation = eye.transform.rotation;
        foreach (var g in gear)
        {
            g.glove?.Hide();
            g.model.gameObject.SetActive(false);
        }
        void CityView(string image,Vector3 from,Vector3 toward)
        {
            eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(toward-from));
            SaveView(image);
        }
        CityView("Skyline_V38_Rooftop.png",new Vector3(-23f,55f,-18f),new Vector3(-40f,40f,105f));
        CityView("Skyline_V38_Street.png",new Vector3(24.5f,3.2f,-20f),new Vector3(23f,10f,101f));
        eye.transform.SetPositionAndRotation(savedPosition,savedRotation);
        foreach (var g in gear) g.model.gameObject.SetActive(true);
        PlaceDesktopHands(.10f);
        var preview = gear[1];
        preview.aimGuide.Show(preview.emitter.position,new Vector3(0,.25f,1f).normalized,rig.position+Vector3.up*.8f);
        SaveView("Skyline_V25_Aim.png");
        preview.aimGuide.Hide();
        eye.transform.localRotation = Quaternion.Euler(-9f,0f,0f);
        Fire(gear[1],new Vector3(0,.35f,1).normalized);
        PlaceDesktopHands(.1f);
        yield return new WaitForSeconds(.24f);
        PlaceDesktopHands(.10f);
        gear[1].web.Draw(gear[1].emitter.position);
        yield return new WaitForSeconds(.14f);
        SaveView("Skyline_V40_Web.png");
        Vector3 hand = gear[1].emitter.position;
        Vector3 target = hand+gear[1].web.PullDirection(hand);
        Vector3 line = (target-hand).normalized;
        Vector3 dramatic = hand+line*2.35f+Vector3.Cross(Vector3.up,line)*1.12f+Vector3.up*.46f;
        eye.transform.SetPositionAndRotation(dramatic,Quaternion.LookRotation(Vector3.Lerp(hand,target,.23f)-dramatic));
        SaveView("Skyline_V40_SilkDetail.png");
        eye.transform.SetPositionAndRotation(savedPosition,Quaternion.Euler(-9f,0f,0f));
        ToggleMode(1);
        Fire(gear[1],new Vector3(0,.36f,1f).normalized);
        pellets.Step(.037f);
        SaveView("Skyline_V25_Pellet.png");
        Debug.Log("SKYLINE_CAPTURE_OK rendered both first-person views");
        Application.Quit(0);
    }

    void CaptureSuitUp()
    {
        if (mask==null) throw new System.Exception("Suit up requires the cloth mask");
        sign.gameObject.SetActive(false);
        eye.transform.localRotation=Quaternion.Euler(12,0,0);
        gearCase.Shut();
        ShowCaseContents();
        Draw(0,"01_Case");
        gearCase.OpenNow();
        ShowCaseContents();
        Draw(1,"02_Mask");
        mask.Toggle();
        mask.Visor.SetReduced(true);
        Draw(2,"03_Shooters");
        Equip(0);
        mission.ObserveGear(true,true,true,false);
        if (!mission.Active || mission.SuitUpStep!=2) throw new System.Exception("One wrist incorrectly finished suit up");
        Equip(1);
        PlaceDesktopHands(.10f);
        Draw(-1,"04_Ready");
        Debug.Log("SKYLINE_SUIT_UP_CAPTURE_OK closed case, mask, wrist stage, and full loadout");

        void Draw(int expected,string file)
        {
            mission.ObserveGear(gearCase.Ready,mask.Worn,gear[0].Equipped,gear[1].Equipped);
            UpdateSuitUp();
            if (mission.SuitUpStep!=expected || (expected==-1 && !mission.Suited))
                throw new System.Exception("Unexpected suit up stage: "+file);
            SaveView("Builds/Skyline_V57_"+file+".png");
        }
    }

    void SaveView(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new System.Exception("A graphics device is needed for the screenshot");
        var target = new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32) { antiAliasing=4 };
        var pixels = new Texture2D(1600,900,TextureFormat.RGB24,false);
        var previous = RenderTexture.active;
        var oldTarget = eye.targetTexture;
        try
        {
            eye.targetTexture = target;
            eye.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,1600,900),0,0);
            pixels.Apply();
            System.IO.File.WriteAllBytes(name,pixels.EncodeToPNG());
        }
        finally
        {
            eye.targetTexture = oldTarget;
            RenderTexture.active = previous;
            target.Release();
            Destroy(target);
            Destroy(pixels);
        }
    }
    bool VerifyWorkbench()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_WORKBENCH_FAIL " + issue);
            testingBench = false;
            return false;
        }
        const float dt=.025f;
        void Grab(int slot,Vector3 position,bool closed,bool visible=true)
        {
            int hand=1-slot;
            tracked[hand].Visible = tracked[hand].GrabReliable = visible;
            tracked[hand].Grab = closed;
            tracked[hand].Points[1] = rig.InverseTransformPoint(position);
            for (int i=0;i<(closed ? 4 : 1);i++) UpdatePickup(slot,Vector3.zero,dt);
        }
        ResetPlayer();
        testingBench = true;
        for (int i=0;i<2;i++)
        {
            Gear g=gear[i];
            ReturnToTable(i);
            if (g.Smart==null || !g.Smart.Model.activeInHierarchy || !g.model.gameObject.activeInHierarchy)
                return Fail("both shooter models were not on the table");
            g.socket.position = rig.position + new Vector3(i==0 ? -.38f : .38f,1.30f,.42f);
            tracked[i].Visible = true;
            Vector3 home=SmartTable(i), wrist=g.socket.position;
            Grab(i,home,false);
            Grab(i,home,true);
            if (!g.UsingSmart || g.Carrier!=1-i || g.emitter!=g.Smart.Emitter ||
                g.prototypeMesh.parent!=g.prototypeDisplay || !g.prototypeMesh.gameObject.activeInHierarchy)
                return Fail("smart pickup did not leave the prototype on its stand");
            Grab(i,wrist,true);
            Grab(i,wrist,false);
            if (!g.Equipped || g.model.parent!=g.socket) return Fail("ready-made Smart did not clip");
        }
        PlaceDesktopHands(.10f);
        Gear left=gear[0];
        left.Mode=WebMode.Swing;
        int full=SkylineBench.Capacity;
        Fire(left,new Vector3(0,.35f,1).normalized);
        if (!left.Held || bench.Charges(0,true)!=full-1 || bench.Charges(0,false)!=full || bench.Charges(1,true)!=full)
            return Fail("shots did not use only their own model and wrist");
        Release(left);
        for (int i=1;i<full;i++) if (!SpendFluid(left)) return Fail("ran out early");
        Fire(left,Vector3.forward);
        if (left.Held || bench.Charges(0,true)!=0 || left.Smart.DisplayedCharges!=0 || left.Smart.VisibleFillHeight!=0f)
            return Fail("empty wrist was able to fire or still showed fluid");
        Vector3 seat=RefillPoint(left), homeFluid=bench.Home(0);
        int Read(bool seen,bool closed,Vector3 at) =>
            bench.ReadHand(1,seen,closed,at,Quaternion.identity,.025f,true,true,seat);
        Read(true,false,homeFluid);
        Read(true,true,homeFluid);
        for(int i=0;i<11;i++) Read(false,false,seat);
        if (bench.Carrying || bench.Charges(0,true)!=0) return Fail("lost hand refilled or retained a capsule");
        Read(true,false,homeFluid);
        Read(true,true,homeFluid);
        Read(true,true,seat);
        if (Read(true,false,seat)!=0 || bench.Charges(0,true)!=full) return Fail("replacement fluid did not load");
        BenchResult(0);
        if(left.Smart.DisplayedCharges!=full || left.Smart.VisibleDots!=4 || left.Smart.VisibleFillHeight<=0f)
            return Fail("refilled Smart did not display a full vial");
        Fire(left,new Vector3(0,.35f,1).normalized);
        if (!left.Held || bench.Charges(0,true)!=full-1) return Fail("reloaded shooter did not fire");
        Release(left);
        ReturnToTable(0);
        SelectShooter(0,false);
        Equip(0);
        if (left.UsingSmart || left.emitter!=left.prototypeEmitter || left.Smart.Model.transform.parent!=null ||
            bench.Charges(0)!=full || bench.Charges(0,true)!=full-1) return Fail("prototype swap lost either model or charge");
        testingBench = false;
        Debug.Log("SKYLINE_WORKBENCH_OK both sets ready, smart wrist pickup and clip, tracked refill, independent charge per model and wrist, prototype swap");
        return true;
    }

    bool VerifyReelAndGlide()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_REEL_FAIL " + issue);
            return false;
        }

        ResetPlayer();
        Physics.SyncTransforms();
        body.Move(Vector3.down*.14f);
        PlaceDesktopHands(.10f);
        Gear shot = gear[0];
        shot.Mode = WebMode.Swing;
        Fire(shot,new Vector3(0,.35f,1).normalized);
        shot.web.AdvanceForTest(.25f);
        shot.web.Draw(shot.emitter.position,false);
        if (!shot.web.Taut) return Fail("no anchor");
        Vector3 center = rig.position+Vector3.up*.8f;
        Vector3 anchor = center+shot.web.PullDirection(center);
        // Keep the test at a fixed point first, so taking up slack cannot pass for reeling.
        var pull = shot.Pull;
        shot.web.BeginSwing(center,Vector3.zero,Vector3.forward,1f,false);
        float original = shot.web.RopeLength;
        Vector3 idleHand = new(-.22f,0f,.59f);
        for (int i=0;i<60;i++)
        {
            pull.Sample(idleHand,true,.02f);
            shot.web.Swing(rig.position,center,Vector3.zero,Vector3.forward,.02f,pull);
        }
        if (Mathf.Abs(shot.web.RopeLength-original)>.01f) return Fail("still wrists reeled a taut web");
        Vector3 first = center;
        for (int i=0;i<65;i++)
        {
            float stroke = i<15 ? 0f : Mathf.Clamp((i-15)*.024f,0f,.30f);
            pull.Sample(idleHand-Vector3.forward*stroke,true,.02f);
            center += shot.web.Swing(first-Vector3.up*.8f,center,Vector3.zero,
                Vector3.forward,.02f,pull)*.02f;
        }
        if (shot.web.RopeLength > original-1f ||
            Vector3.Distance(center,anchor) > Vector3.Distance(first,anchor)-1f)
            return Fail("backward stroke did not shorten the web and pull the player");

        pull.Begin(Vector3.forward);
        for (int i=0;i<12;i++)
            pull.Sample(idleHand-Vector3.forward*(i*.025f),true,.02f);
        pull.Sample(default,false,.02f);
        pull.Sample(idleHand,true,.02f);
        if (pull.TakeReel(.02f) > 0f) return Fail("tracking dropout reeled the web");
        if (Vector3.Dot(SkylineWeb.Glide(Vector3.zero,Vector3.right,.02f),Vector3.right) < .18f)
            return Fail("no steering from rest");

        ResetPlayer();
        // Catch a high anchor while falling slowly off-roof, without the grounded launch.
        rig.position = new Vector3(0,35f,17f);
        Physics.SyncTransforms();
        PlaceDesktopHands(.10f);
        Fire(shot,new Vector3(0,.32f,1).normalized);
        shot.web.AdvanceForTest(.25f);
        Vector3 start = rig.position;
        for (int i=0;i<55;i++) MovePlayer(.02f);
        if (!shot.web.Taut || Vector3.ProjectOnPlane(rig.position-start,Vector3.up).magnitude < 3f ||
            rig.position.y < start.y-4f)
            return Fail("slow airborne catch did not glide: " + (rig.position-start));
        Release(shot);
        float vertical = velocity.y;
        MovePlayer(.02f);
        if (Mathf.Abs(velocity.y-(vertical-11.5f*.02f))>.02f)
            return Fail("swing gravity lingered after release");
        Debug.Log("SKYLINE_REEL_GLIDE_OK stationary wrist, deliberate shortening, tracking loss, slow catch, normal fall on release");
        return true;
    }

    bool VerifySwingPhysics()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_SWING: " + issue);
            return false;
        }

        // An outward pull is removed, but a sideways swing keeps its speed.
        Vector3 input = new Vector3(12,0,9);
        Vector3 adjusted = SkylineWeb.Constrain(Vector3.forward*10f,Vector3.zero,10f,input,.02f);
        if (adjusted.x < 11.6f || adjusted.z > .05f) return Fail("rope constraint deleted tangential momentum");
        Vector3 deflected = new Vector3(0,0,20f);
        for (int i=0;i<30;i++)
            deflected = SkylineWeb.SteerClear(new Vector3(0,35f,27.25f),deflected,Vector3.forward,1f,.02f);
        if (deflected.z>4f || Mathf.Abs(deflected.x)<3f) return Fail("near-wall speed was not redirected: " + deflected);

        ResetPlayer();
        Physics.SyncTransforms();
        body.Move(Vector3.down*.14f);
        Vector3 start = rig.position;
        Gear side = gear[0];
        PlaceDesktopHands(.10f);
        Fire(side,new Vector3(0,.35f,1).normalized);
        // Let the real-time strand reach its anchor before the deterministic movement steps.
        side.web.AdvanceForTest(.25f);
        float highest = start.y, outsideSeconds=0f;
        for (int i=0;i<175;i++)
        {
            MovePlayer(.02f);
            highest = Mathf.Max(highest,rig.position.y);
            if (!body.isGrounded && rig.position.z>13.3f) outsideSeconds += .02f;
            if (!side.web.Taut || (rig.position.z>29.55f && Mathf.Abs(rig.position.x)<14.15f))
                return Fail("a centered shot lost tension or reached the facade after " + (i*.02f) + " s, feet=" + rig.position);
        }
        Vector3 reached = rig.position;
        if (highest<start.y+1.6f || Vector3.Distance(start,reached)<15f ||
            Mathf.Abs(reached.x)<3.5f || reached.y<6f || outsideSeconds<1.3f)
            return Fail("swing did not clear the roof and arc sideways: " + reached + " peak=" + highest +
                " seconds outside=" + outsideSeconds);
        // Release while moving through the arc, not at an endpoint where pendulum speed can be low.
        ResetPlayer();
        body.Move(Vector3.down*.14f);
        PlaceDesktopHands(.10f);
        Fire(side,new Vector3(0,.35f,1).normalized);
        side.web.AdvanceForTest(.25f);
        for (int i=0;i<78;i++) MovePlayer(.02f);
        Vector3 before = Vector3.ProjectOnPlane(velocity,Vector3.up);
        Release(side);
        MovePlayer(.02f);
        Vector3 after = Vector3.ProjectOnPlane(velocity,Vector3.up);
        if (before.magnitude<5f || Vector3.Dot(before,after)<before.sqrMagnitude*.85f)
            return Fail("mid-arc release did not carry momentum: " + before + " -> " + after);
        Debug.Log("SKYLINE_ARC_OK 3.5s held from spawn, clear of face, "
            + "peak=" + highest.ToString("F1") + ", end=" + reached + ", airborne beyond rooftop=" + outsideSeconds.ToString("F2") + "s, mid-arc exit=" + before.magnitude.ToString("F1"));
        return true;
    }
    bool VerifyPullMomentum()
    {
        bool Fail(string detail)
        {
            Debug.LogError("SKYLINE_PULL_FAIL " + detail);
            return false;
        }

        float Stroke(int hz)
        {
            var pull = new SkylineSwingPull();
            float dt = 1f/hz, result = 0f;
            pull.Begin(Vector3.forward);
            for (int i=0;i<hz;i++)
            {
                float t = i*dt;
                // A left or right wrist can start offset; only the backward motion matters.
                pull.Sample(new Vector3(.3f,0f,.6f - Mathf.Clamp(t-.06f,0f,.25f)),true,dt);
                result += pull.TakeBoost(dt);
            }
            return result;
        }

        float slowRate = Stroke(45), fastRate = Stroke(120);
        if (slowRate < 3.5f || fastRate > 4.81f || Mathf.Abs(slowRate-fastRate) > .5f)
            return Fail("stroke strength changed with frame rate: " + slowRate + " / " + fastRate);
        var noise = new SkylineSwingPull();
        noise.Begin(Vector3.forward);
        for (int i=0;i<80;i++)
        {
            noise.Sample(new Vector3(0,0,.4f+i*.006f + (i%2)*.003f),true,.02f);
            if (noise.TakeBoost(.02f) > 0) return Fail("advancing or jittering triggered a boost");
        }
        noise.Sample(default,false,.02f);
        noise.Sample(Vector3.forward*.14f,true,.02f);
        if (noise.TakeBoost(.02f) > 0) return Fail("tracking reacquisition triggered a boost");
        noise.Begin(Vector3.zero);
        for (int i=0;i<15;i++)
        {
            noise.Sample(Vector3.forward*(.6f - i*.02f),true,.02f);
            if (noise.TakeBoost(.02f) > 0) return Fail("a missed web triggered a boost");
        }

        (float speed,float reach,float released,bool safe) FromRoof(bool pullBack)
        {
            ResetPlayer();
            Physics.SyncTransforms();
            body.Move(Vector3.down*.14f);
            PlaceDesktopHands(.10f);
            Gear hand = gear[0];
            Fire(hand,new Vector3(0,.35f,1).normalized);
            hand.web.AdvanceForTest(.25f);
            bool safe = true;
            float speed = 0f;
            for (int i=0;i<32;i++)
            {
                float stroke = pullBack ? Mathf.Clamp((i-3)*.024f,0f,.27f) : 0f;
                hand.Pull.Sample(new Vector3(-.25f,0,.6f-stroke),true,.02f);
                MovePlayer(.02f);
                if (rig.position.z > 29.55f && Mathf.Abs(rig.position.x) < 14.15f) safe = false;
                speed = Mathf.Max(speed,velocity.z);
            }
            float reach = rig.position.z;
            float before = velocity.z;
            Release(hand);
            MovePlayer(.02f);
            return (speed,reach,velocity.z-before,safe);
        }

        var normal = FromRoof(false);
        var boosted = FromRoof(true);
        if (!boosted.safe || boosted.speed < normal.speed+1.5f || boosted.reach < normal.reach+.55f ||
            Mathf.Abs(boosted.released) > .6f)
            return Fail($"expected faster, farther and no release spike, got {normal} -> {boosted}");

        Debug.Log($"SKYLINE_PULL_OK 45/120 Hz boost={slowRate:F2}/{fastRate:F2}, peak forward speed {normal.speed:F2}->{boosted.speed:F2} m/s, no release spike");
        return true;
    }
    bool VerifyClimb()
    {
        bool Fail(string text)
        {
            Debug.LogError("SKYLINE_CLIMB: " + text);
            return false;
        }
        StopZip();
        climb.Reset();
        body.enabled=false;
        rig.position=new Vector3(0,35f,29.4f);
        body.enabled=true;
        Physics.SyncTransforms();
        Vector3 eyePos = rig.position+Vector3.up*1.63f;
        Vector3 grip = eyePos+new Vector3(.10f,0,.52f);
        if (!SkylineClimb.FindWall(eyePos,grip,.175f,out var wall) ||
            SkylineClimb.FindWall(eyePos,eyePos+new Vector3(.10f,0,.22f),.175f,out _))
            return Fail("near wall must grab; far hand must not");
        Vector3 wrist = new Vector3(.10f,1.56f,.52f);
        bool Input(int i,bool open,Vector3 palm,bool seen=true,float dt=.02f,Vector3? normal=null) =>
            climb.UpdatePalm(i,rig.position+Vector3.up*1.63f,rig.position+palm,palm,
                normal ?? Vector3.forward,seen,open,true,dt);
        if (!SkylineHands.IsOpenPalm(.9f,.9f,.8f,-1f,false,false) ||
            SkylineHands.IsOpenPalm(.9f,.9f,.8f,.9f,true,false) ||
            SkylineHands.IsOpenPalm(.9f,.2f,.2f,.9f,false,false))
            return Fail("palm shape did not distinguish open hand from a pinch or web sign");
        if (Input(0,false,wrist) || Input(0,true,wrist,normal:Vector3.back) ||
            Input(0,true,wrist-Vector3.forward*.32f)) return Fail("closed, backward or distant palm grabbed");
        if (!Input(0,true,wrist)) return Fail("an open palm touching the wall did not stick");
        Input(0,true,wrist-Vector3.forward*.32f);
        if (climb.Active) return Fail("pulling the palm away did not release");
        if (!Input(0,true,wrist)) return Fail("repeated palm contact did not stick");
        if (!climb.TryGetPalmAnchor(0,out var contact,out var face)) return Fail("no planted palm anchor");
        var glove = gear[0].glove;
        Vector3 sample = glove.PalmCenter;
        Vector3 shoulder = sample-Vector3.forward*.42f;
        Vector3 visualTarget = sample+new Vector3(.06f,.03f,.05f);
        glove.PlantPalm(visualTarget,face,shoulder,1f);
        if (Vector3.Distance(glove.PalmCenter,visualTarget+face*.017f)>.012f)
            return Fail("visual palm did not stay at the selected contact");
        float y = rig.position.y;
        Input(0,true,wrist-Vector3.up*.066f);
        MovePlayer(.02f);
        if (rig.position.y<y+.05f) return Fail("pull did not move up");
        Input(1,false,wrist);
        if (!Input(1,true,wrist)) return Fail("second hand could not grab");
        Input(0,true,wrist,normal:Vector3.right);
        if (!climb.Active) return Fail("switching hands released both grips");
        float before = rig.position.y;
        Input(1,true,wrist+Vector3.up*.50f,false,.07f);
        MovePlayer(.02f);
        if (Mathf.Abs(rig.position.y-before)>.01f || !climb.Active) return Fail("short tracking gap moved or released player");
        Input(1,true,wrist,false,.16f);
        if (climb.Active) return Fail("long tracking gap did not release");

        // Test an actual pull-over at the first building's roof, including its projecting trim.
        float top = wall.collider.bounds.max.y;
        Vector3 feet = new Vector3(0,top-.62f,29.42f);
        if (!SkylineClimb.TryLip(feet,wall,out _,out _,out var over))
            return Fail("reachable roof edge did not offer a pull-over");
        climb.Reset();
        body.enabled=false;
        Vector3 start = feet-Vector3.up*1.65f;
        rig.position=start;
        body.enabled=true;
        Physics.SyncTransforms();
        if (!climb.UpdateDesktop(true,true,start+Vector3.up*1.63f,Vector3.forward,0,1))
            return Fail("near-ledge desktop grip failed");
        for (int i=0;i<220 && climb.Active;i++) MovePlayer(.02f);
        if (climb.Active || Vector3.Distance(rig.position,over)>.12f)
            return Fail("pull-over did not reach roof: " + rig.position + " / " + over);

        Debug.Log("SKYLINE_CLIMB_OK open palm contact, turn or lift to release, hand switch, tracking loss and rooftop pull-over");
        return true;
    }
    bool VerifyZip()
    {
        ResetPlayer();
        Physics.SyncTransforms();
        Vector3 look = new Vector3(0,.35f,1).normalized;
        if (!SkylineZip.TryPlan(eye.transform.position,look,rig.position,out var route)) return false;
        BeginZip(0,route);
        for (int i=0;i<16 && zip.Active;i++) MovePlayer(.02f);
        if (!zip.Active || Vector3.Distance(rig.position,Spawn)<.15f)
        {
            Debug.LogError("Zip did not start");
            return false;
        }
        StopZip();
        if (zip.Active)
        {
            Debug.LogError("Zip did not cancel");
            return false;
        }
        ResetPlayer();
        BeginZip(1,route);
        for (int i=0;i<280 && zip.Active;i++) MovePlayer(.02f);
        float distance = Vector3.Distance(rig.position,route.Landing);
        if (zip.Active || distance>.20f)
        {
            Debug.LogError("Zip did not reach roof: distance=" + distance + " feet=" + rig.position +
                " target=" + route.Landing);
            return false;
        }
        Debug.Log("SKYLINE_ZIP_RUNTIME_OK start, cancel and arrive on roof");
        return true;
    }
    bool SmokePickups()
    {
        // A pinch or a web sign is not a grab. An almost-closed fist stays held.
        if (SkylineHands.IsFullGrab(.1f,.9f,.9f,.9f,false) ||
            SkylineHands.IsFullGrab(.9f,.2f,.2f,.9f,false) ||
            !SkylineHands.IsFullGrab(.2f,.25f,.31f,1f,false) ||
            !SkylineHands.IsFullGrab(.6f,.63f,.65f,.7f,true) ||
            SkylineHands.IsFullGrab(.8f,.9f,.9f,.8f,true)) return false;
        const float dt = .025f;
        void Grip(int hand, Vector3 world, bool closed, bool visible = true)
        {
            tracked[hand].Visible = tracked[hand].GrabReliable = visible;
            tracked[hand].Grab = closed;
            tracked[hand].Points[1] = rig.InverseTransformPoint(world);
        }
        void Tick(int slot, int frames)
        {
            for (int i=0;i<frames;i++) UpdatePickup(slot,Vector3.zero,dt);
        }

        // Closing the receiving hand alone cannot pick up the shooter
        Grip(0,displayPos[0],true);
        Tick(0,5);
        if (gear[0].Carrier >= 0 || gear[0].Equipped) return false;

        for (int slot=0;slot<2;slot++)
        {
            int carrier = 1-slot;
            Gear g = gear[slot];
            Vector3 wrist = rig.position + new Vector3(slot == 0 ? -.38f : .38f,1.30f,.42f);
            g.socket.position = wrist;
            Grip(slot,wrist,false);
            Grip(carrier,displayPos[slot],false);
            Tick(slot,1);
            tracked[carrier].Pinch = true;
            Tick(slot,5);
            tracked[carrier].Pinch = false;
            if (g.Carrier >= 0 || g.Equipped) return false;
            Grip(carrier,displayPos[slot],true);
            Tick(slot,3);
            if (g.Carrier != carrier || g.Equipped) return false;
            Grip(carrier,displayPos[slot],false);
            Tick(slot,1);
            if (g.Carrier >= 0 || g.Equipped) return false;

            Tick(slot,1);
            Grip(carrier,displayPos[slot],true);
            Tick(slot,3);
            Grip(carrier,wrist,true);
            Tick(slot,1);
            if (g.Equipped || !g.NearWrist || Vector3.Distance(g.model.position,wrist) > .01f) return false;
            Grip(carrier,wrist,true,false);
            Tick(slot,4);
            if (g.Carrier != carrier || g.Equipped) return false;
            Grip(carrier,wrist,true);
            Tick(slot,1);
            Grip(carrier,wrist,false);
            Tick(slot,1);
            if (!g.Equipped || g.model.parent != g.socket || g.wristGuide.gameObject.activeSelf) return false;
        }
        return true;
    }

    bool VerifyAimAndRemoval()
    {
        int attachStart = attachChecks, detachStart = detachChecks;
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_GEAR_FAIL " + issue);
            return false;
        }
        ResetPlayer();
        Physics.SyncTransforms();
        PlaceDesktopHands(.10f);
        foreach (var g in gear)
        {
            g.glove.PalmFrame(out var fingers,out var palm);
            Vector3 strap = g.model.TransformPoint(g.StrapCentre);
            Vector3 nozzle = g.emitter.position-strap;
            if (Vector3.Dot(g.model.forward,fingers) < .98f || Vector3.Dot(g.model.up,palm) < .96f ||
                Vector3.Dot(nozzle,palm)<.009f || Vector3.Dot(nozzle,fingers)<.022f)
                return Fail($"nozzle fit: palm={Vector3.Dot(nozzle,palm):F3} front={Vector3.Dot(nozzle,fingers):F3} alignment={Vector3.Dot(g.model.up,palm):F3}");
        }
        Debug.Log("SKYLINE_NOZZLE_OK left and right point along the palm, with origins at the nozzle");
        Gear shot = gear[1];
        Vector3 aim = new Vector3(0,.35f,1).normalized;
        Vector3 from = shot.emitter.position, center = rig.position+Vector3.up*.8f;
        if (!shot.aimGuide.Show(from,aim,center) || !shot.aimGuide.Visible)
            return Fail("no aim outline on the building");
        Vector3 target = shot.aimGuide.Target;
        Fire(shot,aim);
        int catches = catchChecks, creaks = creakChecks;
        shot.web.AdvanceForTest(.25f);
        shot.web.Draw(from);
        if (!shot.web.Taut) return Fail("expected silk to catch before its sound");
        WebCaught(shot);
        WebCaught(shot);
        WebLoaded(shot,0f,false);
        WebLoaded(shot,.6f,false);
        WebLoaded(shot,.7f,true);
        shot.aimGuide.Fade(.11f);
        if (catchChecks != catches+1 || creakChecks != creaks+1) return Fail("wrong silk audio timing");
        if (shot.aimGuide.Visible || Vector3.Distance(target,from+shot.web.PullDirection(from)) > .002f)
            return Fail("outline did not match the fired web");
        Release(shot);
        if (shot.aimGuide.Show(from,Vector3.up,center) || shot.aimGuide.Visible)
            return Fail("outline appeared in open sky");

        void Grip(int hand, Vector3 world, bool closed, bool visible = true)
        {
            tracked[hand].Visible = tracked[hand].GrabReliable = visible;
            tracked[hand].Grab = closed;
            tracked[hand].Points[1] = rig.InverseTransformPoint(world);
        }
        void Tick(int slot, int frames)
        {
            for (int i=0;i<frames;i++) UpdatePickup(slot,Vector3.zero,.025f);
        }

        for (int slot=0;slot<2;slot++)
        {
            Gear g = gear[slot];
            int carrier = 1-slot;
            Vector3 wrist = g.socket.position;
            Vector3 strap = g.model.TransformPoint(g.StrapCentre);
            Grip(slot,wrist,true);
            Grip(carrier,strap+Vector3.right*.28f,false);
            Tick(slot,1);
            Grip(carrier,strap,true);
            Tick(slot,5);
            if (!g.Equipped) return Fail("an already-closed hand removed the strap");

            Grip(carrier,strap,false);
            Tick(slot,1);
            Grip(carrier,strap,true);
            if (!NearOtherShooter(carrier,Vector3.zero)) return Fail("zip/climb input not reserved near strap");
            Tick(slot,1);
            if (!g.Equipped) return Fail("brief contact removed the strap");
            Fire(g,aim);
            g.web.AdvanceForTest(.25f);
            g.web.Draw(g.emitter.position,false);
            if (g.web.Taut) WebCaught(g);
            Tick(slot,4);
            if (g.Equipped || g.Carrier != carrier || g.Held || g.web.Taut ||
                g.model.parent != null) return Fail("shooter did not detach or web stayed attached");

            Grip(carrier,wrist+Vector3.forward*.30f,true);
            Tick(slot,1);
            Grip(carrier,wrist,true);
            Tick(slot,1);
            Grip(carrier,wrist,false);
            Tick(slot,1);
            if (!g.Equipped || g.model.parent != g.socket) return Fail("shooter did not reclip");

            strap = g.model.TransformPoint(g.StrapCentre);
            Grip(carrier,strap,false);
            Tick(slot,1);
            Grip(carrier,strap,true);
            Tick(slot,4);
            if (g.Equipped || g.Carrier < 0) return Fail("could not take it off a second time");
            Grip(carrier,wrist+Vector3.forward*.30f,true);
            Tick(slot,1);
            Grip(carrier,wrist+Vector3.forward*.30f,false);
            Tick(slot,1);
            if (g.Equipped || g.Carrier >= 0 || g.model.parent != null ||
                Vector3.Distance(g.model.position,displayPos[slot]) > .01f)
                return Fail("releasing away did not return it to the table");
            Equip(slot);
        }
        if (attachChecks != attachStart + 4 || detachChecks != detachStart + 4 ||
            !wristAttach || !wristDetach || wristAttach == wristDetach)
            return Fail("expected two distinct clips and one sound per transition");
        Debug.Log("SKYLINE_WRIST_AUDIO_OK distinct attach and detach cues, one per transition");
        Debug.Log("SKYLINE_SILK_AUDIO_OK a single catch and a rate-limited tension cue");
        Debug.Log("SKYLINE_GEAR_OK aim matches shot, no sky target, detaches and releases web, reclip or return both wrists");
        return true;
    }
    bool VerifyPelletMode()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_PELLET_FAIL " + issue);
            return false;
        }
        ResetPlayer();
        PlaceDesktopHands(.10f);
        Gear left = gear[0], right = gear[1];
        tracked[0].Visible = tracked[1].Visible = true;
        tracked[0].PalmOpen = false;
        tracked[1].GrabReliable = true;
        Vector3 outside = left.model.up;
        void Tap(float distance,bool open=true,bool facing=true)
        {
            tracked[1].PalmOpen = open;
            tracked[1].PalmNormal = rig.InverseTransformDirection(facing ? -outside : outside);
            tracked[1].Points[1] = rig.InverseTransformPoint(TapPoint(left)+outside*distance);
            UpdateModeTaps(Vector3.zero,.04f);
        }

        int switches = modeChecks;
        Tap(.24f); Tap(.11f); Tap(.099f);
        if (left.PelletMode) return Fail("a slow touch switched modes");
        Tap(.23f); Tap(.08f,false); Tap(.08f);
        if (left.PelletMode) return Fail("an already touching hand switched modes");
        Tap(.23f); Tap(.14f); Tap(.08f,true,false);
        if (left.PelletMode) return Fail("the back of the hand switched modes");
        Tap(.23f); Tap(.14f); Tap(.08f);
        for (int i=0;i<12;i++) Tap(.085f);
        if (!left.PelletMode || right.PelletMode || CanZip(0) || !CanZip(1) ||
            modeChecks != switches+1 || !modeUp || !modeDown || modeUp.name != "SkylinePelletMode" || modeDown.name != "SkylineSwingMode")
            return Fail("a tap should switch only its target wrist and play one cue");
        Vector3 direction = new Vector3(0,.15f,1f).normalized;
        if (!SkylineWebPellets.Preview(left.emitter.position,direction,out var wall) || !wall.collider)
            return Fail("pellet aim did not find the facing building");
        left.aimGuide.ShowPellet(left.emitter.position,wall);
        if (!left.aimGuide.Visible) return Fail("pellet reticle hidden on a valid target");
        Fire(left,direction);
        if (left.Held || left.web.Taut || pellets.FlyingCount != 1)
            return Fail("pellet mode started swing motion instead of firing one pellet");
        Vector3 feet = rig.position;
        for (int i=0;i<40;i++) pellets.Step(.02f);
        if (pellets.ImpactCount != 1 || pellets.FlyingCount != 0 || rig.position != feet)
            return Fail("pellet did not stick on impact or moved the player");
        Fire(left,Vector3.up);
        for (int i=0;i<65;i++) pellets.Step(.02f);
        if (pellets.ImpactCount != 1 || pellets.FlyingCount != 0)
            return Fail("missed pellet did not expire cleanly");
        Tap(.23f); Tap(.14f); Tap(.08f);
        if (left.Mode != WebMode.Climb || right.Mode != WebMode.Swing || CanZip(0) ||
            modeChecks != switches+2) return Fail("second tap did not switch to climb only on the left");
        for (int i=0;i<7;i++) Tap(.24f);
        Tap(.14f); Tap(.08f);
        if (left.Mode != WebMode.Swing || modeChecks != switches+3 || !CanZip(0))
            return Fail("third tap did not restore swing");
        Fire(left,direction);
        left.web.AdvanceForTest(.25f);
        left.web.Draw(left.emitter.position);
        if (!left.Held || !left.web.Taut || pellets.FlyingCount != 0)
            return Fail("swing mode did not restore its tether");
        Release(left);
        Debug.Log("SKYLINE_PELLET_OK independent palm tap, ignores slow touch and back of hand, mode sounds, impact, expiry and restored swing");
        return true;
    }
    bool VerifyClimbWebMode()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_CLIMB_WEB_FAIL " + issue);
            return false;
        }
        ResetPlayer();
        if (!gear[0].Equipped) Equip(0);
        PlaceDesktopHands(.10f);
        Gear left = gear[0];
        left.Mode = WebMode.Climb;
        Vector3 start = left.emitter.position;
        Vector3 aim = new Vector3(0,.35f,1).normalized;
        if (!SkylineWeb.TryShotAnchor(start,aim,rig.position+Vector3.up*.8f,out var wall))
            return Fail("no test anchor");
        Vector3 axis = (wall.point-start).normalized;
        Fire(left,Vector3.down);
        if (climbWeb.HasLine(0)) return Fail("shot accepted an invalid anchor");
        Fire(left,aim);
        Release(left);
        if (!climbWeb.HasLine(0) || left.Held || CanZip(0)) return Fail("standalone climb web not created");

        const float dt = .025f;
        Vector3 palm = start + axis*.13f;
        Vector3 local = rig.InverseTransformPoint(palm);
        Vector3 before = rig.position;
        Vector3 oldVelocity = velocity;
        climbWeb.ReadHand(0,palm,local,true,true,true,dt);
        if (climbWeb.Active || velocity != oldVelocity || rig.position != before)
            return Fail("shot moved the player or an already closed hand grabbed");
        climbWeb.ReadHand(0,palm,local,true,false,true,dt);
        if (!climbWeb.ReadHand(0,palm,local,true,true,true,dt)) return Fail("open and close to grab failed");
        MovePlayer(dt);
        if (Vector3.Distance(rig.position,before) > .005f) return Fail("stationary grip moves the body");
        for (int i=0;i<6;i++)
        {
            local -= axis*.045f;
            climbWeb.ReadHand(0,rig.TransformPoint(local),local,true,true,true,dt);
            MovePlayer(dt);
        }
        Vector3 displacement = rig.position-before;
        if (displacement.y < .03f || displacement.z < .13f || displacement.magnitude > .50f)
            return Fail("pull did not move up and forward at a capped speed: " + displacement);
        Vector3 secondPalm = start+axis*.38f;
        Vector3 secondLocal = rig.InverseTransformPoint(secondPalm);
        climbWeb.ReadHand(1,secondPalm,secondLocal,true,false,true,dt);
        if (!climbWeb.ReadHand(1,secondPalm,secondLocal,true,true,true,dt)) return Fail("second hand could not regrip");
        climbWeb.ReadHand(0,palm,local,true,false,true,dt);
        if (climbWeb.IsHolding(0) || !climbWeb.IsHolding(1)) return Fail("alternating hands dropped the other grip");
        climbWeb.ReadHand(1,default,default,false,false,true,dt);
        Vector3 lost = rig.position;
        climbWeb.ReadHand(1,secondPalm+Vector3.up*.30f,secondLocal+Vector3.up*.30f,true,true,true,dt);
        MovePlayer(dt);
        if (!climbWeb.Active || Vector3.Distance(lost,rig.position) > .005f) return Fail("tracking dropout caused a jump");
        for (int i=0;i<9;i++) climbWeb.ReadHand(1,default,default,false,false,true,dt);
        if (climbWeb.Active || !climbWeb.HasLine(0)) return Fail("tracking loss should drop only the grip");
        ResetPlayer();
        left.Mode = WebMode.Swing;
        if (climbWeb.HasLine(0) || climbWeb.Active) return Fail("reset leaves old lines");
        Debug.Log("SKYLINE_CLIMB_WEB_OK fixed strand, deliberate grab, capped upward and forward pull, alternating hands, tracking loss and reset");
        return true;
    }

    bool VerifyGroundSling()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_GROUND_SLING_FAIL " + issue);
            return false;
        }
        ResetPlayer();
        body.enabled = false;
        rig.position = Spawn+Vector3.left*5f;
        body.enabled = true;
        if (!gear[0].Equipped) Equip(0);
        Gear g = gear[0];
        g.Mode = WebMode.Swing;
        PlaceDesktopHands(.10f);
        Vector3 aim = new Vector3(0,-.43f,1f).normalized;
        if (!SkylineGroundSling.TryTarget(g.emitter.position,aim,out var floor) || floor.normal.y < .8f)
            return Fail("expected a rooftop floor target");
        if (SkylineGroundSling.TryTarget(g.emitter.position,Vector3.up,out _))
            return Fail("aiming up counted as ground");
        const float dt = .025f;
        void Cast()
        {
            g.Gesture.Reset();
            for (int i=0;i<6;i++) ReadPose(g,dt,true,false,false,true,aim);
            for (int i=0;i<4;i++) ReadPose(g,dt,true,true,true,false,aim);
        }
        void Hold(int frames) { for (int i=0;i<frames;i++) TickGround(dt); }
        void Open() { for (int i=0;i<6;i++) ReadPose(g,dt,true,false,false,true,aim); }
        Cast();
        if (!g.ground.Active || g.Held || g.ground.Anchor.point != floor.point)
            return Fail("ground aim and actual attachment differ");
        Vector3 baseVelocity = velocity;
        Hold(12);
        Open();
        if (g.ground.Active || velocity != baseVelocity) return Fail("short hold launched");
        Cast();
        Hold(65);
        if (!g.ground.Ready) return Fail("held web never became ready");
        for (int i=0;i<13;i++) ReadPose(g,dt,false,false,false,false,aim);
        if (g.ground.Active || velocity != baseVelocity) return Fail("tracking loss triggered launch");
        Cast();
        Hold(45);
        if (!g.ground.Ready) return Fail("expected launch to charge");
        Open();
        Vector3 shortLaunch = velocity;
        if (g.ground.Active || shortLaunch.y < 6f || shortLaunch.z < 9f)
            return Fail("release did not launch up and toward the anchor");
        velocity = baseVelocity;
        Cast();
        Hold(80);
        Open();
        if (velocity.y <= shortLaunch.y || velocity.z <= shortLaunch.z || velocity.magnitude > 21f)
            return Fail("longer hold did not add bounded power");
        Vector3 before = rig.position;
        MovePlayer(.04f);
        if (rig.position.y-before.y < .12f || rig.position.z-before.z < .25f)
            return Fail("verified launch did not actually move the player");
        ResetPlayer();
        Debug.Log("SKYLINE_GROUND_SLING_OK floor aim, no early or tracking-loss launch, scaled charge and actual forward/up movement");
        return true;
    }


    bool VerifyDualGroundSling()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_DUAL_GROUND_FAIL " + issue);
            return false;
        }
        const float dt = .025f;
        Vector3[] aim = {new Vector3(-.25f,-.45f,1f).normalized,new Vector3(.25f,-.45f,1f).normalized};
        void Stage()
        {
            ResetPlayer();
            body.enabled = false;
            rig.position = Spawn+Vector3.left*5f;
            body.enabled = true;
            for (int i=0;i<2;i++)
            {
                if (!gear[i].Equipped) Equip(i);
                gear[i].Mode = WebMode.Swing;
            }
            PlaceDesktopHands(.10f);
        }
        void PoseBoth(int frames,bool open,bool posed)
        {
            for (int f=0;f<frames;f++)
                for (int i=0;i<2;i++) ReadPose(gear[i],dt,true,posed,posed,open,aim[i]);
        }
        void Cast() { PoseBoth(6,true,false); PoseBoth(4,false,true); }
        void Hold(int frames) { for (int f=0;f<frames;f++) TickGround(dt); }
        Vector3 firstLaunch = default;
        for (int first=0;first<2;first++)
        {
            Stage();
            Cast();
            if (!gear[0].ground.Active || !gear[1].ground.Active ||
                Vector3.Distance(gear[0].ground.Anchor.point,gear[1].ground.Anchor.point)<.7f ||
                gear[0].Held || gear[1].Held)
                return Fail("the two gestures did not attach distinct ground webs");
            Hold(80);
            if (!gear[0].ground.Ready || !gear[1].ground.Ready)
                return Fail("both anchors did not charge");
            for (int f=0;f<6;f++) ReadPose(gear[first],dt,true,false,false,true,aim[first]);
            var launch = velocity;
            if (gear[0].ground.Active || gear[1].ground.Active || launch.z<18f || launch.y<11f ||
                Mathf.Abs(launch.x)>3f || launch.magnitude>23.1f)
                return Fail("charged pair didn't launch once, forward, inside the speed cap: " + launch);
            if (first==0) firstLaunch=launch;
            else if (Vector3.Distance(firstLaunch,launch)>.05f)
                return Fail("release order changed the launch");
            for (int f=0;f<6;f++) ReadPose(gear[1-first],dt,true,false,false,true,aim[1-first]);
            if (launch != velocity) return Fail("the second hand added a second impulse");
            Vector3 before = rig.position;
            MovePlayer(.04f);
            if (rig.position.y-before.y<.2f || rig.position.z-before.z<.4f)
                return Fail("paired launch did not move the player");
        }
        Stage();
        Cast();
        Hold(12);
        for (int f=0;f<6;f++) ReadPose(gear[0],dt,true,false,false,true,aim[0]);
        if (gear[0].ground.Active || !gear[1].ground.Active || velocity != Vector3.zero)
            return Fail("opening early launched or canceled the remaining wrist");
        Hold(80);
        for (int f=0;f<6;f++) ReadPose(gear[1],dt,true,false,false,true,aim[1]);
        if (velocity.y<9f || velocity.y>10.6f || gear[1].ground.Active)
            return Fail("the remaining wrist could not finish a normal slingshot");
        Stage();
        Cast();
        Hold(80);
        for (int f=0;f<14;f++) ReadPose(gear[0],dt,false,false,false,false,aim[0]);
        if (gear[0].ground.Active || !gear[1].ground.Active || velocity != Vector3.zero)
            return Fail("tracking loss auto-launched the pair or canceled the healthy wrist");
        ResetPlayer();
        Debug.Log("SKYLINE_DUAL_GROUND_OK distinct feet anchors, both charges, order-independent bounded launch, solo fallback, no tracker auto-launch");
        return true;
    }

    bool VerifySwingClearance()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_SWING_CLEARANCE_FAIL " + issue);
            return false;
        }
        void Place(Vector3 point)
        {
            body.enabled = false;
            rig.position = point;
            body.enabled = true;
        }

        ResetPlayer();
        Gear g = gear[0];
        if (!g.Equipped) Equip(0);
        g.Mode = WebMode.Swing;
        PlaceDesktopHands(.10f);
        Vector3 aim = new Vector3(0,.35f,1f).normalized;
        Vector3 street = new Vector3(24f,0f,20f);
        if (!Physics.Raycast(street+Vector3.up*10f,Vector3.down,out var road,11f,1<<8) || road.point.y > 1f)
            return Fail("the test location is not a street");
        Fire(g,aim);
        if (!g.web.HasAnchor) return Fail("no valid web anchor");
        Place(street+Vector3.up*(SkylineWeb.StreetClearance+.04f));
        velocity = new Vector3(0,-24f,10f);
        MovePlayer(.04f);
        if (rig.position.y < SkylineWeb.StreetClearance-.01f)
            return Fail("descending before the tether caught hit the clearance");
        g.web.AdvanceForTest(.40f);
        float min = rig.position.y;
        for (int i=0;i<34;i++)
        {
            MovePlayer(.025f);
            min = Mathf.Min(min,rig.position.y);
            if (!g.web.Taut || body.isGrounded) return Fail("held swing touched ground or disconnected");
        }
        if (min < SkylineWeb.StreetClearance-.01f)
            return Fail("a caught swing dipped below the clearance");

        Release(g);
        Place(street+Vector3.up*1.50f);
        velocity = new Vector3(0,-8f,0);
        for (int i=0;i<18;i++) MovePlayer(.025f);
        if (!body.isGrounded || rig.position.y > .25f) return Fail("release should allow a street landing");
        Place(street+Vector3.up*1.5f);
        PlaceDesktopHands(.10f);
        Fire(g,Vector3.up);
        if (g.web.HasAnchor) return Fail("the test miss found an anchor");
        velocity = new Vector3(0,-8f,0);
        MovePlayer(.04f);
        MovePlayer(.04f);
        if (rig.position.y >= 1.35f) return Fail("missed web gave an invisible lift");
        if (SkylineWeb.KeepAboveStreet(24f,-12f,.025f) != -12f)
            return Fail("normal high swing was altered");
        ResetPlayer();
        Debug.Log("SKYLINE_SWING_CLEARANCE_OK late anchor, held swing, clean miss, street landing and unchanged high arc");
        return true;
    }


    bool VerifyDualWristSwing()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_DUAL_WEB_FAIL " + issue);
            return false;
        }
        const float dt = .02f;
        Vector3 leftAim = new Vector3(-.19f,.35f,1f).normalized;
        Vector3 rightAim = new Vector3(.19f,.35f,1f).normalized;
        for (int releaseFirst=0;releaseFirst<2;releaseFirst++)
        {
            ResetPlayer();
            Physics.SyncTransforms();
            body.Move(Vector3.down*.14f);
            foreach (var g in gear)
            {
                if (!g.Equipped) Equip(g==gear[0] ? 0 : 1);
                g.Mode = WebMode.Swing;
            }
            PlaceDesktopHands(.10f);
            for (int i=0;i<8;i++)
            {
                ReadPose(gear[0],dt,true,false,false,true,leftAim);
                ReadPose(gear[1],dt,true,false,false,true,rightAim);
            }
            for (int i=0;i<4;i++)
            {
                ReadPose(gear[0],dt,true,true,true,false,leftAim);
                ReadPose(gear[1],dt,true,true,true,false,rightAim);
            }
            if (!gear[0].web.HasAnchor || !gear[1].web.HasAnchor ||
                Vector3.Distance(gear[0].web.PullDirection(rig.position),gear[1].web.PullDirection(rig.position)) < 2f)
                return Fail("simultaneous gestures did not cast toward distinct anchors");
            gear[0].web.AdvanceForTest(.40f);
            gear[1].web.AdvanceForTest(.40f);
            Vector3 before = rig.position;
            bool leftLoaded = false, rightLoaded = false;
            for (int i=0;i<35;i++)
            {
                MovePlayer(dt);
                if (!gear[0].web.Taut || !gear[1].web.Taut || !gear[0].Launched || !gear[1].Launched)
                    return Fail("one line disappeared after the second caught");
                leftLoaded |= gear[0].web.Tension > .01f;
                rightLoaded |= gear[1].web.Tension > .01f;
                if (!(velocity.sqrMagnitude <= 23.05f*23.05f)) return Fail("unbounded dual acceleration");
            }
            if (Vector3.Distance(before,rig.position) < 1f) return Fail("two lines stalled movement");
            // Both lines should take load on catch, then can go slack as the player travels inward.
            if (!leftLoaded || !rightLoaded) return Fail("a wrist never took load");
            Gear released = gear[releaseFirst], other = gear[1-releaseFirst];
            Vector3 aim = releaseFirst==0 ? leftAim : rightAim;
            for (int i=0;i<7;i++) ReadPose(released,dt,true,false,false,true,aim);
            MovePlayer(dt);
            if (released.Held || released.web.HasAnchor || !other.web.Taut || !other.Held)
                return Fail("opening one hand released the other");
        }

        // A shared proposal must satisfy both lines, regardless of iteration order.
        Vector3 a = new(-6f,0f,0f), b = new(6f,0f,0f), center = new(0f,-8f,0f);
        Vector3 input = new(6f,-14f,5f);
        Vector3 constrained = SkylineWeb.ConstrainPair(center,input,dt,a,10f,b,10f);
        Vector3 swapped = SkylineWeb.ConstrainPair(center,input,dt,b,10f,a,10f);
        Vector3 next = center+constrained*dt;
        if (Vector3.Distance(a,next)>10.03f || Vector3.Distance(b,next)>10.03f ||
            Vector3.Distance(constrained,swapped)>.001f || constrained.z<4.7f)
            return Fail("shared constraints did not preserve the common tangent");
        ResetPlayer();
        Debug.Log("SKYLINE_DUAL_WEB_OK concurrent poses, distinct anchors, both tethers held, individual release and common tangent");
        return true;
    }

    bool VerifySwingPairBoost()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_SWING_PAIR_FAIL " + issue);
            return false;
        }

        for (int opening=0;opening<2;opening++)
        {
            // Make the shot from mid-air, using the same real city colliders as play.
            ResetPlayer();
            rig.position += Vector3.up*5f;
            Physics.SyncTransforms();
            for (int side=0;side<2;side++)
            {
                if (!gear[side].Equipped) Equip(side);
                gear[side].Mode = WebMode.Swing;
            }
            PlaceDesktopHands(.10f);
            for (int side=0;side<2;side++)
            {
                Gear g = gear[side];
                Fire(g,new Vector3(side==0 ? -.19f : .19f,.35f,1f).normalized);
                g.web.AdvanceForTest(.40f);
                g.web.Draw(g.emitter.position,false);
                if (!g.web.Taut) return Fail("mid-air cast did not catch a building");
            }
            if ((gear[0].web.PullDirection(rig.position)-gear[1].web.PullDirection(rig.position)).sqrMagnitude<4f)
                return Fail("mid-air anchors were not distinct");

            for (int frame=0;frame<55;frame++)
            {
                ReadSwingGrip(gear[0],new Vector3(-.25f,0f,.5f),true,true,false,.02f);
                ReadSwingGrip(gear[1],new Vector3(.25f,0f,.5f),true,true,false,.02f);
                swingPair.Step(BothSwingGrips(),true,true,.02f);
            }
            if (!swingPair.Ready || velocity != Vector3.zero)
                return Fail("pair charged without holding or launched early");
            for (int frame=0;frame<4;frame++)
            {
                swingPair.Step(BothSwingGrips(),true,false,.02f);
                ReadSwingGrip(gear[opening],Vector3.forward*.5f,true,false,true,.02f);
            }
            if (gear[0].Held || gear[1].Held || swingPair.Ready || velocity.z<12f ||
                velocity.y<8f || velocity.magnitude>25.1f)
                return Fail("mid-air dual launch missed or fired twice: "+velocity);
        }

        var pair = new SkylineSwingPair();
        for (int i=0;i<42;i++) pair.Step(true,true,true,.02f);
        pair.Step(true,false,false,.02f);
        if (pair.Take(out _)) return Fail("track loss left a charged launch");
        for (int i=0;i<42;i++) pair.Step(false,true,true,.02f);
        if (pair.Take(out _)) return Fail("fists without two anchors charged");
        var grip = new SkylineSwingGrip();
        grip.Begin(Vector3.forward);
        grip.Step(Vector3.forward*.60f,true,true,false,false,.02f,out _);
        if (grip.TakeAssist()!=Vector2.zero) return Fail("uncaught grip kicked off");
        grip.Step(Vector3.forward*.60f,true,true,false,true,.02f,out _);
        Vector2 catchKick = grip.TakeAssist();
        if (catchKick.x<1.9f || catchKick.y<1.5f || !grip.Supporting || grip.TakeAssist()!=Vector2.zero)
            return Fail("catch did not add one bounded momentum and lift kick");
        for (int i=1;i<15;i++) grip.Step(Vector3.forward*(.60f-i*.013f),true,true,false,true,.02f,out _);
        Vector2 tug = grip.TakeAssist();
        if (tug.x<3.7f || tug.y<.5f || grip.TakeAssist()!=Vector2.zero)
            return Fail("first pull did not give one forward tug");
        for (int i=0;i<60;i++)
            grip.Step(Vector3.forward*(.50f+Mathf.Sin(i*.32f)*.13f),true,true,false,true,.02f,out _);
        if (grip.TakeAssist()!=Vector2.zero)
            return Fail("repeated pulls stacked the first tug kick");
        ResetPlayer();
        Debug.Log("SKYLINE_SWING_PAIR_OK real mid-air anchors, either wrist releases once, safe cancellation, catch lift and first tug");
        return true;
    }

    bool VerifySwingGrip()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_SWING_GRIP_FAIL " + issue);
            return false;
        }

        for (int first=0;first<2;first++)
        {
            ResetPlayer();
            Physics.SyncTransforms();
            PlaceDesktopHands(.10f);
            for (int side=0;side<2;side++)
            {
                Gear g = gear[side];
                if (!g.Equipped) Equip(side);
                g.Mode = WebMode.Swing;
                Fire(g,new Vector3(side==0 ? -.19f : .19f,.35f,1f).normalized);
                g.web.AdvanceForTest(.40f);
                g.web.Draw(g.emitter.position,false);
                if (!g.web.Taut) return Fail("no valid test anchor");
            }
            Gear grip = gear[first], other = gear[1-first];
            Vector3 direction = rig.InverseTransformDirection(grip.web.PullDirection(rig.position));
            direction = Vector3.ProjectOnPlane(direction,Vector3.up).normalized;
            Vector3 start = new Vector3(first==0 ? -.25f : .25f,-.2f,.55f);
            Vector3 before = velocity;
            for (int frame=0;frame<20;frame++)
            {
                if (!ReadSwingGrip(grip,start-direction*Mathf.Min(.26f,frame*.015f),true,true,false,.02f))
                    return Fail("closed fist dropped the caught web");
                if (!grip.Held || velocity != before) return Fail("boost fired before an open hand");
            }
            for (int frame=0;frame<4;frame++)
                ReadSwingGrip(grip,start-direction*.26f,true,false,true,.02f);
            Vector3 added = rig.InverseTransformDirection(velocity-before);
            if (grip.Held || Vector3.Dot(added,direction)<6.5f || added.magnitude>7.1f || !other.Held)
                return Fail("release did not boost forward or dropped the other wrist: " + added);

            // Recast, build a charge, then lose tracking. Reopening must not launch.
            Fire(grip,new Vector3(first==0 ? -.19f : .19f,.35f,1f).normalized);
            grip.web.AdvanceForTest(.40f);
            grip.web.Draw(grip.emitter.position,false);
            if (!grip.web.Taut) return Fail("second anchor did not catch");
            before = velocity;
            for (int frame=0;frame<20;frame++)
                ReadSwingGrip(grip,start-direction*Mathf.Min(.26f,frame*.015f),true,true,false,.02f);
            ReadSwingGrip(grip,start,false,false,false,.02f);
            for (int frame=0;frame<5;frame++)
                ReadSwingGrip(grip,start,true,false,true,.02f);
            if (grip.Held || velocity != before) return Fail("tracking dropout triggered a launch");
        }

        var test = new SkylineSwingGrip();
        test.Begin(Vector3.forward);
        for (int frame=0;frame<24;frame++)
            if (test.Step(Vector3.forward*(.3f+frame*.016f),true,true,false,true,.02f,out var early) !=
                SkylineSwingGrip.Result.Hold || early != Vector3.zero)
                return Fail("forward movement released the web or boosted");
        Vector3 launch = Vector3.zero;
        var result = SkylineSwingGrip.Result.Hold;
        for (int frame=0;frame<4;frame++)
            result = test.Step(Vector3.forward*.68f,true,false,true,true,.02f,out launch);
        if (result != SkylineSwingGrip.Result.Release || launch != Vector3.zero)
            return Fail("forward-only pull generated a boost");

        ResetPlayer();
        Debug.Log("SKYLINE_SWING_GRIP_OK both wrists, charge only on pull back, boost on opening, independent release and dropout");
        return true;
    }

    bool VerifyDronePunch()
    {
        bool Fail(string issue)
        {
            Debug.LogError("SKYLINE_DRONE_PUNCH " + issue);
            return false;
        }

        try
        {
            for (int tether=0;tether<2;tether++)
            {
                ResetPlayer();
                drones.Clear();
                body.enabled = false;
                rig.position = Spawn+Vector3.right*2.2f;
                body.enabled = true;
                Vector3 muzzle = new(2.37f,33.75f,.39f);
                Vector3 aim = new Vector3(5.7f,36.4f,18.01f)-muzzle;
                if (!drones.TryPellet(muzzle,aim,30f) || !drones.TryGrip(tether,muzzle,aim,Vector3.zero) ||
                    !drones.PunchTarget(tether,out var target) || drones.PunchTarget(1-tether,out _))
                    return Fail("one wrist must tether the bound drone");
                Vector3 direction = (target-muzzle).normalized;
                Vector3 close = direction*.30f;
                for (int i=0;i<20;i++)
                    if (dronePunch.ReadReach(tether,true,close,direction,direction,18f,.02f))
                        return Fail("holding a stationary fist started a pull");
                for (int i=0;i<8;i++)
                    if (dronePunch.ReadReach(tether,false,close+direction*i*.02f,direction,direction,18f,.02f))
                        return Fail("open hand started a pull");

                Arm();
                Vector3 before = rig.position;
                if (!MoveDronePunch(.02f) || !dronePunch.Active ||
                    Vector3.Dot(rig.position-before,direction) <= 0f)
                    return Fail("deliberate reach did not pull the player");

                if (tether == 0)
                {
                    Vector3 stopped = rig.position;
                    for (int i=0;i<8;i++)
                    {
                        if (dronePunch.Active) dronePunch.ReadHands(false,false,false,.02f);
                        if (dronePunch.Active) MoveDronePunch(.02f);
                    }
                    if (dronePunch.Active || rig.position != stopped)
                        return Fail("lost hand tracking moved the rig or kept the pull armed");
                    Arm();

                    var wall = new GameObject("Drone punch cover check");
                    wall.layer = 8;
                    wall.transform.position = Vector3.Lerp(rig.TransformPoint(dronePunchFist),target,.4f);
                    var blocker = wall.AddComponent<BoxCollider>();
                    blocker.size = Vector3.one*3f;
                    Physics.SyncTransforms();
                    stopped = rig.position;
                    MoveDronePunch(.02f);
                    blocker.enabled = false;
                    Destroy(wall);
                    Physics.SyncTransforms();
                    if (dronePunch.Active || rig.position != stopped || drones.IsGripped(tether))
                        return Fail("cover did not stop the pull");
                }
                else
                {
                    for (int i=0;i<155 && dronePunch.Active;i++) MoveDronePunch(.02f);
                    if (dronePunch.Active || drones.IsGripped(tether) ||
                        Vector3.Distance(rig.TransformPoint(dronePunchFist),target) > .71f ||
                        drones.TryGrip(tether,muzzle,aim,Vector3.zero))
                        return Fail("fist did not reach and knock out the drone");
                }

                void Arm()
                {
                    dronePunch.ForgetReach();
                    for (int i=0;i<8 && !dronePunch.Active;i++)
                        dronePunch.ReadReach(tether,true,close+direction*i*.022f,direction,direction,18f,.02f);
                    dronePunchFist = rig.InverseTransformPoint(muzzle+direction*.22f)+(rig.InverseTransformDirection(direction)*.04f);
                }
            }

            Debug.Log("SKYLINE_DRONE_PUNCH_OK left/right tether, intentional fist, tracking loss, solid cover and knockout");
            return true;
        }
        finally
        {
            dronePunch.Cancel();
            drones.Clear();
            ResetPlayer();
        }
    }

    // Exercise the same gear and movement code in an unattended Windows preview
    System.Collections.IEnumerator Smoke()
    {
        yield return new WaitForSeconds(.65f);
        if (!System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skyline-smoke")) yield break;

        if (!VerifyCase(out var caseChecks)) { Debug.LogError("SKYLINE_CASE_FAIL " + caseChecks); Application.Quit(56); yield break; }
        if (!VerifyStorm(out var stormChecks)) { Debug.LogError("SKYLINE_STORM_FAIL " + stormChecks); Application.Quit(70); yield break; }
        Debug.Log("SKYLINE_STORM_OK " + stormChecks);
        Debug.Log("SKYLINE_CASE_OK " + caseChecks);
        VerifyGloveTracking();
        yield return new WaitForSeconds(.35f);
        if (!SmokePickups())
        {
            Debug.LogError("SKYLINE_RUNTIME: wrist pickup checks failed");
            Application.Quit(13);
            yield break;
        }
        Debug.Log("SKYLINE_WRIST_OK full-hand pickup, rejects pinch and web pose, wrong hand, early release and tracking dropout");
        Gear g = gear[0];
        g.socket.position = eye.transform.TransformPoint(new Vector3(.24f,-.27f,.36f));
        Vector3 launch = rig.position;
        if (g.Held || !gear[1].Equipped || g.model.parent != g.socket)
        {
            Debug.LogError("SKYLINE_RUNTIME: pickup failed");
            Application.Quit(11);
            yield break;
        }

        Vector3 aim = new Vector3(0,.35f,1).normalized;
        for (int i=0;i<8;i++) ReadPose(g,1f/72f,true,false,false,true,aim);
        for (int i=0;i<6;i++) ReadPose(g,1f/72f,true,true,true,false,aim);
        yield return new WaitForSeconds(.61f);
        for (int i=0;i<10;i++) ReadPose(g,1f/72f,false,false,false,false,aim);
        bool fired = g.Held && g.web.Taut && rig.position.z > launch.z + .8f;
        for (int i=0;i<12;i++) ReadPose(g,1f/72f,true,false,false,true,aim);
        if (!fired || g.Held || g.web.Taut)
        {
            Debug.LogError("SKYLINE_RUNTIME: expected flight and release, moved " + (rig.position - launch));
            Application.Quit(12);
            yield break;
        }
        Debug.Log("SKYLINE_RUNTIME_OK pickup, fire, motion and release");
        if (!VerifySwingPhysics()) { Application.Quit(17); yield break; }
        if (!VerifyPullMomentum()) { Application.Quit(18); yield break; }
        if (!VerifyZip()) { Application.Quit(14); yield break; }
        if (!VerifyClimb()) { Application.Quit(15); yield break; }
        if (!VerifyAimAndRemoval()) { Application.Quit(19); yield break; }
        if (!VerifyPelletMode()) { Application.Quit(20); yield break; }
        if (!VerifyClimbWebMode()) { Application.Quit(21); yield break; }
        if (!VerifyGroundSling()) { Application.Quit(22); yield break; }
        if (!VerifyDualGroundSling()) { Application.Quit(26); yield break; }
        if (!VerifySwingClearance()) { Application.Quit(23); yield break; }
        if (!SkylineCityRoute.Verify()) { Application.Quit(42); yield break; }
        if (!SkylineSwingRings.Verify()) { Application.Quit(43); yield break; }
        if (!drones.Verify(out var droneChecks)) { Debug.LogError(droneChecks); Application.Quit(44); yield break; }
        Debug.Log("SKYLINE_WEB_DRONES_OK " + droneChecks);
        if (!combat.Verify(out var fightChecks)) { Debug.LogError("SKYLINE_DRONE_FIGHT_FAIL " + fightChecks); Application.Quit(55); yield break; }
        Debug.Log("SKYLINE_DRONE_FIGHT_OK " + fightChecks);
        if (!VerifyDronePunch()) { Application.Quit(54); yield break; }
        if (!drones.VerifyDefense(out var defenseDetail)) { Debug.LogError("SKYLINE_DEFENSE_FAIL "+defenseDetail); Application.Quit(60); yield break; }
        Debug.Log("SKYLINE_DEFENSE_OK "+defenseDetail);
        if (!mission.Verify()) { Debug.LogError("SKYLINE_MISSION_FAIL"); Application.Quit(61); yield break; }
        Debug.Log("SKYLINE_MISSION_OK");
        if (!SkylinePhotoJobs.Verify()) { Debug.LogError("SKYLINE_PHOTO_JOBS_FAIL"); Application.Quit(62); yield break; }
        Debug.Log("SKYLINE_PHOTO_JOBS_OK");
        if (!VerifyRooftopOptions()) { Debug.LogError("SKYLINE_COMFORT_FAIL"); Application.Quit(63); yield break; }
        Debug.Log("SKYLINE_COMFORT_OK");
        if (!SkylineCityDamage.Verify()) { Application.Quit(51); yield break; }
        bossTrap.SetActive(true);
        if (!bossTrap.Verify()) { Application.Quit(52); yield break; }
        if (!atlas.Verify()) { Application.Quit(53); yield break; }
        if (!SkylineFluidPouchChecks.Run(pouch)) { Application.Quit(36); yield break; }
        if (!backpack.Verify()) { Application.Quit(47); yield break; }
        if (!cameraItem.Verify()) { Application.Quit(48); yield break; }
        if (!SkylinePocketCamera.Verify(out var shutterCheck)) { Debug.LogError(shutterCheck); Application.Quit(49); yield break; }
        Debug.Log("SKYLINE_CAMERA_SHUTTER_OK " + shutterCheck);
        backpack.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,.025f,true);
        if (!backpack.Open) backpack.ToggleDesktop();
        if (!backpack.Open || !vialRelease.Verify(gear[0].Smart?.Vial,backpack.Storage)) { Application.Quit(46); yield break; }
        backpack.Close();
        if (!VerifyDualWristSwing()) { Application.Quit(24); yield break; }
        if (!VerifySwingGrip()) { Application.Quit(30); yield break; }
        if (!VerifySwingPairBoost()) { Application.Quit(43); yield break; }
        if (!VerifyWorkbench()) { Application.Quit(29); yield break; }
        if (!VerifyReelAndGlide()) { Application.Quit(28); yield break; }
        if (!VerifyFistRun()) { Application.Quit(27); yield break; }
        if (!VerifyEmptyFluid()) { Application.Quit(45); yield break; }
        if (!speedWind.Verify()) { Debug.LogError("SKYLINE_WIND_FAIL"); Application.Quit(66); yield break; }
        try { VerifyClothMask(); } catch (System.Exception ex) { Debug.LogException(ex); Application.Quit(25); yield break; }
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            SkylinePocketCamera lens = cameraItem.Lens;
            cameraItem.ResetIntoBag();
            backpack.Place(eye.transform.position,eye.transform.forward,eye.transform.localPosition.y,.025f,true);
            if (!backpack.Open) backpack.ToggleDesktop();
            cameraItem.DesktopToggle(eye.transform,true);
            int beforePhotos = lens.PhotoCount;
            if (!lens.RequestPhoto(true)) { Debug.LogError("SKYLINE_PHOTO_FAIL shutter rejected"); Application.Quit(50); yield break; }
            float until = Time.realtimeSinceStartup+4f;
            while (lens.PhotoCount==beforePhotos && Time.realtimeSinceStartup<until) yield return null;
            if (lens.PhotoCount!=beforePhotos+1 || !System.IO.File.Exists(lens.LastPhotoPath))
            { Debug.LogError("SKYLINE_PHOTO_FAIL "+lens.LastError); Application.Quit(50); yield break; }
            byte[] png = System.IO.File.ReadAllBytes(lens.LastPhotoPath);
            if (png.Length<1024 || png[0]!=137 || png[1]!=80 || png[2]!=78 || png[3]!=71)
            { Debug.LogError("SKYLINE_PHOTO_FAIL invalid PNG"); Application.Quit(50); yield break; }
            if (!photoJobs.VerifyAlbum(lens.LastPhotoPath)) { Debug.LogError("SKYLINE_ALBUM_FAIL"); Application.Quit(64); yield break; }
            Debug.Log("SKYLINE_ALBUM_OK");
            Debug.Log("SKYLINE_PHOTO_OK actual rendered PNG "+png.Length+" bytes "+lens.LastPhotoPath);
            cameraItem.ResetIntoBag();
            backpack.Close();
        }
        Application.Quit(0);
    }

}
















