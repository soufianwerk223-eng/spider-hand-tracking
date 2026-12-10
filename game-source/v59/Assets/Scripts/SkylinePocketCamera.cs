using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Handheld virtual camera. The sensor is a Unity camera looking only at the game world.
public sealed class SkylinePocketCamera : MonoBehaviour
{
    const int CameraPropLayer = 2;
    const int MaskExteriorLayer = 9;
    const float PreviewInterval = .125f;
    const float LensZ = .036f;
    const int PhotoWidth = 640, PhotoHeight = 360;
    readonly List<Mesh> ownedMeshes = new();
    readonly ShutterGate gate = new();
    readonly MaterialPropertyBlock block = new();
    Transform button;
    Camera sensor;
    Vector3 sensorLocal;
    PhotoPose shutterPose;
    int shutterJob=-1;

    internal readonly struct PhotoPose
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly float FieldOfView, Aspect;
        internal PhotoPose(Vector3 position,Quaternion rotation,float fieldOfView,float aspect)
        {
            Position=position; Rotation=rotation; FieldOfView=fieldOfView; Aspect=aspect;
        }
    }

    internal Func<PhotoPose,int> EvaluateAssignment;
    internal event Action<string,int,bool> PhotoWritten;
    MeshRenderer screen, lamp;
    Material screenMaterial;
    RenderTexture live, photo;
    Texture2D pixels;
    bool held, pending, photoJob, smokeJob, rendered, busy, manualTried;
    float previewAt, deadline, flashUntil;
    public Transform Root => transform;
    public Transform Shutter { get; private set; }
    public string LastPhotoPath { get; private set; } = "";
    public string LastError { get; private set; } = "";
    public int PhotoCount { get; private set; }
    public int ExtraExcludedLayers { get; set; }
    public bool Busy => busy || pending;

    public static SkylinePocketCamera Create(Material lit,Material unlit)
    {
        var obj=new GameObject("Pocket camera");
        var camera=obj.AddComponent<SkylinePocketCamera>();
        camera.Construct(lit ? lit : unlit,unlit ? unlit : lit);
        return camera;
    }

    void Construct(Material casing,Material accents)
    {
        gameObject.layer=CameraPropLayer;
        var cube=Block(.5f,.5f,.5f,.055f);
        var cylinder=Cylinder();
        Part("Chamfered chassis",Block(.071f,.043f,.018f,.007f),casing,
            new Color(.26f,.31f,.33f),Vector3.zero,Vector3.one);
        Part("Black front panel",Block(.064f,.036f,.002f,.004f),casing,
            new Color(.068f,.085f,.097f),new Vector3(0,0,.018f),Vector3.one);
        Part("Finger grip",Block(.015f,.034f,.006f,.004f),casing,
            new Color(.095f,.125f,.14f),new Vector3(.048f,-.001f,.020f),Vector3.one);
        for (int i=0;i<4;i++) Part("Grip rib",cube,casing,new Color(.16f,.19f,.20f),
            new Vector3(.049f,i*.010f-.015f,.026f),new Vector3(.026f,.0013f,.0021f));

        var lens=new Vector3(-.017f,-.002f,0f);
        Part("Lens barrel",cylinder,casing,new Color(.081f,.106f,.135f),
            lens+Vector3.forward*.025f,new Vector3(.030f,.030f,.011f));
        Part("Brushed lens ring",cylinder,casing,new Color(.44f,.56f,.58f),
            lens+Vector3.forward*.032f,new Vector3(.026f,.026f,.003f));
        Part("Recessed aperture",cylinder,accents,new Color(.023f,.061f,.087f),
            lens+Vector3.forward*.034f,new Vector3(.020f,.020f,.0024f));
        Part("Lens glass reflection",cylinder,accents,new Color(.10f,.26f,.29f),
            lens+new Vector3(-.004f,.003f,.036f),new Vector3(.011f,.010f,.0007f));
        Part("Flash diffuser",cube,accents,new Color(.65f,.73f,.70f),new Vector3(.037f,.022f,.023f),
            new Vector3(.016f,.007f,.0035f));

        if (casing)
        {
            screenMaterial=new Material(casing) { name="Pocket viewfinder feed" };
            screenMaterial.SetColor("_Color",Color.black);
            screenMaterial.SetColor("_EmissionColor",Color.white*.92f);
            screenMaterial.SetFloat("_Facade",0f);
            screenMaterial.SetFloat("_WetRoad",0f);
            screenMaterial.SetFloat("_Water",0f);
        }
        Part("Inset screen bezel",Block(.047f,.030f,.002f,.003f),casing,
            new Color(.05f,.065f,.07f),new Vector3(-.010f,-.002f,-.018f),Vector3.one);
        screen=Part("Live viewfinder",RearScreen(),screenMaterial ? screenMaterial : accents,
            Color.white,new Vector3(-.010f,-.002f,-.0205f),Vector3.one,false);
        lamp=Part("Back status LED",cylinder,accents,new Color(.18f,.39f,.39f),
            new Vector3(.052f,.024f,-.019f),new Vector3(.004f,.004f,.002f));
        for (int i=0;i<2;i++) Part("Back control",cylinder,casing,new Color(.41f,.49f,.50f),
            new Vector3(.050f,-.004f-i*.013f,-.020f),new Vector3(.005f,.005f,.003f));
        button=Part("Orange shutter",cylinder,accents,new Color(1f,.43f,.13f),
            new Vector3(.043f,.046f,.002f),new Vector3(.011f,.011f,.0042f)).transform;
        button.localRotation=Quaternion.Euler(-90f,0f,0f);
        var target=new GameObject("Shutter contact").transform;
        target.SetParent(transform,false);
        target.localPosition=new Vector3(.043f,.051f,.002f);
        target.gameObject.layer=CameraPropLayer;
        Shutter=target;

        var sensorMount=new GameObject("Virtual photo sensor").transform;
        sensorMount.SetParent(transform,false);
        sensorLocal=lens+Vector3.forward*(LensZ+.006f);
        sensorMount.localPosition=sensorLocal;
        sensorMount.gameObject.layer=CameraPropLayer;
        sensor=sensorMount.gameObject.AddComponent<Camera>();
        sensor.enabled=false;
        sensor.stereoTargetEye=StereoTargetEyeMask.None;
        sensor.clearFlags=CameraClearFlags.SolidColor;
        sensor.backgroundColor=new Color(.275f,.370f,.545f);
        sensor.fieldOfView=51f;
        sensor.aspect=16f/9f;
        sensor.nearClipPlane=.052f;
        sensor.farClipPlane=650f;
        sensor.depth=-45f;
        sensor.allowHDR=false;
        sensor.allowMSAA=false;
        sensor.useOcclusionCulling=false;
        Camera.onPostRender += OnCameraComplete;
        RenderPipelineManager.endCameraRendering += OnPipelineComplete;
        ShowScreen(false);
    }

    MeshRenderer Part(string title,Mesh mesh,Material mat,Color color,Vector3 position,
        Vector3 scale,bool tintColor=true)
    {
        var obj=new GameObject(title);
        obj.layer=CameraPropLayer;
        obj.transform.SetParent(transform,false);
        obj.transform.localPosition=position;
        obj.transform.localScale=scale;
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=mat;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        if (tintColor) Tint(renderer,color);
        return renderer;
    }

    void Tint(MeshRenderer renderer,Color color)
    {
        block.Clear();
        block.SetColor("_Color",color);
        renderer.SetPropertyBlock(block);
    }

    Mesh FinishMesh(string name,List<Vector3> p,List<int> triangles,List<Vector2> uv=null)
    {
        var mesh=new Mesh {name=name};
        mesh.SetVertices(p); mesh.SetTriangles(triangles,0);
        if (uv!=null) mesh.SetUVs(0,uv);
        mesh.RecalculateNormals();
        ownedMeshes.Add(mesh);
        return mesh;
    }

    Mesh Block(float x,float y,float z,float b)
    {
        Vector2[] outline={new(-x+b,-y),new(x-b,-y),new(x,-y+b),new(x,y-b),
            new(x-b,y),new(-x+b,y),new(-x,y-b),new(-x,-y+b)};
        var p=new List<Vector3>(48);
        var indices=new List<int>(84);
        void Triangle(Vector3 a,Vector3 c,Vector3 d)
        {
            int k=p.Count;
            p.Add(a); p.Add(c); p.Add(d);
            indices.Add(k); indices.Add(k+1); indices.Add(k+2);
        }
        for (int i=0;i<8;i++)
        {
            Vector2 a=outline[i], c=outline[(i+1)%8];
            Vector3 al=new(a.x,a.y,-z), ar=new(a.x,a.y,z);
            Vector3 cl=new(c.x,c.y,-z), cr=new(c.x,c.y,z);
            Triangle(new Vector3(0,0,z),ar,cr);
            Triangle(new Vector3(0,0,-z),cl,al);
            Triangle(al,cl,cr);
            Triangle(al,cr,ar);
        }
        return FinishMesh("Camera chamfer",p,indices);
    }

    Mesh Cylinder()
    {
        const int steps=20;
        var p=new List<Vector3>(44) {new(0,0,-1),new(0,0,1)};
        var ids=new List<int>(steps*12);
        for (int i=0;i<steps;i++)
        {
            float a=i*2f*Mathf.PI/steps;
            p.Add(new Vector3(Mathf.Cos(a),Mathf.Sin(a),-1f));
            p.Add(new Vector3(Mathf.Cos(a),Mathf.Sin(a),1f));
        }
        for (int i=0;i<steps;i++)
        {
            int a=2+i*2,b=2+(i+1)%steps*2;
            ids.Add(0); ids.Add(b); ids.Add(a);
            ids.Add(1); ids.Add(a+1); ids.Add(b+1);
            ids.Add(a); ids.Add(b); ids.Add(b+1);
            ids.Add(a); ids.Add(b+1); ids.Add(a+1);
        }
        return FinishMesh("Camera lens and controls",p,ids);
    }

    Mesh RearScreen()
    {
        const float x=.043f,y=.0242f;
        return FinishMesh("Camera viewfinder glass",new List<Vector3> {
            new(x,-y,0),new(-x,-y,0),new(-x,y,0),new(x,y,0)
        },new List<int>{0,1,2,0,2,3},new List<Vector2>{new(1,0),new(0,0),new(0,1),new(1,1)});
    }

    public void SetHeld(bool value)
    {
        if (held==value) return;
        held=value;
        gate.Reset();
        if (value) previewAt=0f;
        else
        {
            pending=false;
            EndJob();
            ShowScreen(false);
        }
    }

    public bool UpdateShutter(Vector3 indexWorld,bool tracked,float dt)
    {
        if (!held) return false;
        Vector3 local=transform.InverseTransformPoint(indexWorld)-Shutter.localPosition;
        if (gate.Update(local,tracked,dt)) return RequestPhoto();
        return false;
    }

    public bool RequestPhoto(bool smokeTest=false)
    {
        if (!held || pending || (busy && photoJob)) return false;
        LastError="";
        // Sample the game lens on the press, not on the later render frame.
        shutterPose=new PhotoPose(transform.TransformPoint(sensorLocal),transform.rotation,sensor.fieldOfView,sensor.aspect);
        shutterJob=smokeTest ? -1 : (EvaluateAssignment?.Invoke(shutterPose) ?? -1);
        pending=true;
        smokeJob=smokeTest;
        return true;
    }

    void LateUpdate()
    {
        if (!held || !sensor) return;
        float now=Time.unscaledTime;
        if (busy && rendered)
        {
            if (photoJob) SaveFrame();
            else ShowScreen(true);
            EndJob();
        }
        else if (busy && now>=deadline)
        {
            if (!manualTried)
            {
                manualTried=true;
                deadline=now+.10f;
                try
                {
                    sensor.enabled=false;
                    sensor.Render();
                    rendered=true;
                }
                catch (Exception problem) { FailRender(problem.Message); }
            }
            else FailRender("No completed game-world render.");
        }

        if (!busy && pending) Queue(true);
        else if (!busy && now>=previewAt) Queue(false);
        bool flashing=now<flashUntil;
        button.localPosition=new Vector3(.043f,flashing ? .042f : .046f,.002f);
        Tint(lamp,LastError.Length!=0 ? new Color(1f,.34f,.14f) :
            flashing ? new Color(.8f,1f,.93f) : new Color(.22f,.72f,.60f));
    }

    void Queue(bool full)
    {
        if (full) pending=false;
        previewAt=Time.unscaledTime+PreviewInterval;
        if (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
        {
            if (full) LastError="A graphics device is needed to take a game photo.";
            return;
        }
        RenderTexture target=full ? photo : live;
        if (target==null)
        {
            try
            {
                target=new RenderTexture(full ? PhotoWidth : 224,full ? PhotoHeight : 126,16,RenderTextureFormat.ARGB32)
                    {name=full ? "Pocket capture" : "Pocket preview", antiAliasing=1};
                if (full) photo=target;
                else live=target;
                if (!target.Create()) throw new IOException("Could not allocate the viewfinder render target.");
            }
            catch (Exception problem) { FailRender(problem.Message); return; }
        }
        if (!target.IsCreated() && !target.Create()) { FailRender("Viewfinder render target unavailable."); return; }

        photoJob=full;
        busy=true;
        rendered=false;
        manualTried=false;
        deadline=Time.unscaledTime+.26f;
        sensor.cullingMask=~((1<<CameraPropLayer)|(1<<MaskExteriorLayer)|ExtraExcludedLayers);
        sensor.targetTexture=target;
        if (full)
        {
            sensor.transform.SetParent(null,true);
            sensor.transform.SetPositionAndRotation(shutterPose.Position,shutterPose.Rotation);
        }
        // Automatic camera rendering is the primary path, including OpenXR on Quest.
        sensor.enabled=true;
    }

    void OnCameraComplete(Camera camera) { if (camera==sensor && busy) rendered=true; }
    void OnPipelineComplete(ScriptableRenderContext context,Camera camera) => OnCameraComplete(camera);

    void EndJob()
    {
        if (sensor)
        {
            sensor.enabled=false;
            sensor.targetTexture=null;
            if (sensor.transform.parent!=transform)
            {
                sensor.transform.SetParent(transform,false);
                sensor.transform.SetLocalPositionAndRotation(sensorLocal,Quaternion.identity);
            }
        }
        busy=rendered=false;
    }

    void FailRender(string issue)
    {
        LastError=issue;
        ShowScreen(false);
        EndJob();
    }

    void ShowScreen(bool showing)
    {
        if (!screenMaterial || !screenMaterial.HasProperty("_EmissionMap")) return;
        screenMaterial.SetTexture("_EmissionMap",showing && live ? (Texture)live : Texture2D.blackTexture);
        screenMaterial.SetColor("_EmissionColor",showing ? Color.white*.96f : Color.black);
        screenMaterial.SetColor("_Color",showing ? Color.black : new Color(.048f,.088f,.10f));
    }

    void SaveFrame()
    {
        var old=RenderTexture.active;
        try
        {
            if (!photo || !photo.IsCreated()) throw new IOException("Photo render was lost before saving.");
            if (!pixels) pixels=new Texture2D(PhotoWidth,PhotoHeight,TextureFormat.RGB24,false);
            RenderTexture.active=photo;
            pixels.ReadPixels(new Rect(0,0,PhotoWidth,PhotoHeight),0,0,false);
            byte[] png=pixels.EncodeToPNG();
            if (png==null || png.Length<96) throw new IOException("Unity returned an empty photo.");
            string folder=Path.Combine(smokeJob ? Application.temporaryCachePath : Application.persistentDataPath,
                smokeJob ? "SkylinePhotoSmoke" : "Photos");
            Directory.CreateDirectory(folder);
            string baseName=DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff");
            string file=Path.Combine(folder,"Skyline_"+baseName+"_"+PhotoCount+".png");
            File.WriteAllBytes(file,png);
            LastPhotoPath=file;
            LastError="";
            flashUntil=Time.unscaledTime+.22f;
            PhotoCount++;
            Debug.Log("SKYLINE_PHOTO_SAVED "+file);
            try { PhotoWritten?.Invoke(file,shutterJob,smokeJob); }
            catch (Exception issue) { Debug.LogWarning("Photo saved but could not appear in album: "+issue.Message); }
        }
        catch (Exception problem) { LastError=problem.Message; }
        finally { RenderTexture.active=old; }
    }

    sealed class ShutterGate
    {
        bool armed;
        float contact;
        public void Reset() { armed=false; contact=0f; }

        public bool Update(Vector3 tip,bool tracked,float dt)
        {
            if (!tracked) { Reset(); return false; }
            if (tip.sqrMagnitude>.029f*.029f)
            {
                armed=tip.y>.019f;
                contact=0f;
                return false;
            }
            // Only a fingertip arriving from above can close the virtual top switch.
            if (!armed || tip.y<-.006f || tip.sqrMagnitude>.0165f*.0165f)
            { contact=0f; return false; }
            contact+=Mathf.Clamp(dt,0f,.031f);
            if (contact<.046f) return false;
            Reset();
            return true;
        }
    }

    public static bool Verify(out string detail)
    {
        var watch=new ShutterGate();
        Vector3 above=Vector3.up*.053f, touch=Vector3.up*.004f;
        for (int i=0;i<8;i++) if (watch.Update(touch,true,.020f))
        { detail="shutter fired at an already-resting fingertip"; return false; }
        watch.Update(above,true,.020f);
        for (int i=0;i<8;i++) if (watch.Update(Vector3.down*.014f,true,.020f))
        { detail="touch beneath the shutter fired"; return false; }
        int count=0;
        for (int i=0;i<15;i++) if (watch.Update(touch,true,.020f)) count++;
        watch.Update(above,true,.020f);
        watch.Update(touch,true,.020f);
        watch.Update(touch,false,.020f);
        for (int i=0;i<15;i++) if (watch.Update(touch,true,.020f)) count++;
        if (count!=1) { detail="shutter failed debounce or tracking-loss cancellation"; return false; }
        detail="deliberate top press, one shot per press, and tracking-loss gate";
        return true;
    }

    void OnDisable()
    {
        EndJob();
        pending=false;
    }

    void OnDestroy()
    {
        Camera.onPostRender -= OnCameraComplete;
        RenderPipelineManager.endCameraRendering -= OnPipelineComplete;
        if (live) { live.Release(); Destroy(live); }
        if (photo) { photo.Release(); Destroy(photo); }
        if (pixels) Destroy(pixels);
        if (screenMaterial) Destroy(screenMaterial);
        foreach (var mesh in ownedMeshes) if (mesh) Destroy(mesh);
    }
}
