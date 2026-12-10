using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Four real locations, evaluated against the pocket camera's sampled sensor pose.
internal sealed class SkylinePhotoJobs
{
    const int CityGeometry = 1 << 8;
    const int RecentLimit = 12;
    sealed class Job
    {
        internal readonly string Name, Clue;
        internal readonly Vector3 Target;
        internal readonly float Min, Max;

        internal Job(string name,string clue,Vector3 target,float min,float max)
        {
            Name=name; Clue=clue; Target=target; Min=min; Max=max;
        }
    }

    // Existing props and landmarks in SkylineCity, not separate photo-only models.
    static readonly Job[] jobs =
    {
        new("ROOFTOP WATER TANK","Behind the starting table.\nFrame the wooden tank.",new(7.7f,34.35f,-7.10f),2.2f,37f),
        new("EAST GREENWAY","Two blocks east.\nFrame the park's crossing paths.",new(98f,.76f,47f),3f,56f),
        new("SILVER SPIRE","Northwest of the launch roof.\nFrame its highest lit crown.",new(-49f,122.4f,94f),20f,182f),
        new("HUDSON SUSPENSION","Far west by the river.\nFrame a tall bridge pylon.",new(-250f,28.76f,76f),15f,118f)
    };
    [Serializable] sealed class Record
    {
        public string[] completed = new string[4];
        public List<string> recent = new();
    }

    readonly Transform card;
    readonly Transform[] controls = new Transform[2];
    readonly bool[] ready = new bool[2];
    readonly float[] press = new float[2];
    readonly MeshRenderer photoSurface;
    readonly TextMesh title, caption, status;
    readonly Material display;
    readonly string folder;
    readonly Record record;
    Texture2D image;
    int page;
    internal string LastNotice { get; private set; } = "PHOTO SAVED";
    internal int CompletedCount => Count(record);

    internal SkylinePhotoJobs(SkylinePocketCamera lens,Transform storage,Mesh markerMesh,Material metal,Material indicator)
    {
        folder=Path.Combine(Application.persistentDataPath,"Photos");
        record=ReadRecord(folder);
        lens.EvaluateAssignment=EvaluateWorld;
        lens.PhotoWritten+=PhotoWritten;

        card=new GameObject("Photo assignments and album").transform;
        card.SetParent(storage,false);
        card.SetLocalPositionAndRotation(new Vector3(0,.222f,.056f),Quaternion.Euler(23f,0f,0f));
        Face("Charcoal album cover",.223f,.202f,.001f,metal,new Color(.078f,.105f,.134f),true);
        Face("Album viewing well",.190f,.111f,-.003f,metal,new Color(.112f,.154f,.194f),true).transform.localPosition+=
            Vector3.up*.005f;

        display=new Material(metal) {name="Local album image"};
        display.SetColor("_Color",Color.black);
        display.SetColor("_EmissionColor",Color.white);
        photoSurface=Face("Saved camera photograph",.181f,.102f,-.005f,display,Color.white,false);
        photoSurface.transform.localPosition+=Vector3.up*.005f;
        title=Label("Page heading",new Vector3(0,.079f,-.006f),.0062f,new Color(.56f,.88f,.99f));
        caption=Label("Page description",new Vector3(0,.005f,-.006f),.0059f,new Color(.84f,.88f,.92f));
        status=Label("Album status",new Vector3(0,-.077f,-.006f),.0049f,new Color(.72f,.81f,.86f));

        for (int i=0;i<2;i++)
        {
            float side=i==0 ? -1f : 1f;
            Vector3 at=new(side*.092f,-.078f,-.009f);
            var pad=SkylineGame.CreateMarker(i==0 ? "Previous photo pad" : "Next photo pad",markerMesh,indicator);
            pad.transform.SetParent(card,false);
            pad.transform.localPosition=at;
            pad.transform.localScale=new Vector3(.039f,.030f,.008f);
            var block=new MaterialPropertyBlock();
            block.SetColor("_Color",new Color(.14f,.38f,.46f));
            pad.GetComponent<Renderer>().SetPropertyBlock(block);
            Label("Page direction",at+Vector3.back*.005f,.0066f,Color.white).text=i==0 ? "<" : ">";
            controls[i]=pad.transform;
        }
        Draw();
    }

    MeshRenderer Face(string label,float width,float height,float depth,Material material,Color color,bool tint)
    {
        var mesh=new Mesh {name=label};
        float a=width*.5f,b=height*.5f;
        mesh.vertices=new[] {new Vector3(a,-b,0),new Vector3(-a,-b,0),new Vector3(-a,b,0),new Vector3(a,b,0)};
        mesh.uv=new[] {new Vector2(1,0), new Vector2(0,0), new Vector2(0,1), new Vector2(1,1)};
        mesh.triangles=new[]{0,1,2,0,2,3};
        mesh.RecalculateNormals();
        GameObject surface=SkylineGame.CreateMarker(label,mesh,material);
        surface.transform.SetParent(card,false);
        surface.transform.localPosition=new Vector3(0,0,depth);
        var renderer=surface.GetComponent<MeshRenderer>();
        if (tint)
        {
            var props=new MaterialPropertyBlock();
            props.SetColor("_Color",color);
            renderer.SetPropertyBlock(props);
        }
        return renderer;
    }

    TextMesh Label(string label,Vector3 local,float size,Color color)
    {
        var text=new GameObject(label).AddComponent<TextMesh>();
        text.transform.SetParent(card,false);
        text.transform.localPosition=local;
        text.anchor=TextAnchor.MiddleCenter;
        text.alignment=TextAlignment.Center;
        text.fontSize=44;
        text.characterSize=size;
        text.color=color;
        text.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
        return text;
    }

    internal bool ReadTip(int who,Vector3 point,bool tracked,float dt)
    {
        if (who<0 || who>1) return false;
        if (!tracked || !card.gameObject.activeInHierarchy)
        {
            ready[who]=false;
            press[who]=0;
            return false;
        }

        float a=(point-controls[0].position).sqrMagnitude;
        float b=(point-controls[1].position).sqrMagnitude;
        float d=Mathf.Min(a,b);
        if (d>.033f*.033f)
        {
            ready[who]=true;
            press[who]=0;
            return false;
        }
        if (!ready[who] || d>.020f*.020f || card.InverseTransformPoint(point).z>.005f)
        {
            press[who]=0;
            return false;
        }
        press[who]+=Mathf.Clamp(dt,0f,.033f);
        if (press[who]<.065f) return false;
        ready[who]=false;
        press[who]=0;
        Page(a<b ? -1 : 1);
        return true;
    }

    internal void Page(int direction)
    {
        if (direction==0) return;
        int pages=1+jobs.Length+record.recent.Count;
        page=(page+Math.Sign(direction)+pages)%pages;
        Draw();
    }

    void Draw()
    {
        bool show=false;
        if (page==0)
        {
            title.text="FIELD ALBUM";
            caption.text="CITY PHOTO ASSIGNMENTS: "+CompletedCount+"/"+jobs.Length+
                "\n\nPeek through the camera.\nCenter the landmark. Press the orange shutter.";
            status.text=record.recent.Count==0 ? "TAP A PAD TO BROWSE" : record.recent.Count+" SAVED IN ALBUM";
        }
        else if (page<=jobs.Length)
        {
            int number=page-1;
            var assignment=jobs[number];
            title.text=assignment.Name;
            bool complete=!string.IsNullOrEmpty(record.completed[number]);
            show=complete && ShowImage(Path.Combine(folder,record.completed[number]));
            caption.text=show ? "" : assignment.Clue;
            status.text=complete ? "ASSIGNMENT COMPLETE" : "ASSIGNMENT "+page+" / "+jobs.Length;
        }
        else
        {
            int recent=page-jobs.Length-1;
            title.text="RECENT PHOTO "+(recent+1);
            show=ShowImage(Path.Combine(folder,record.recent[recent]));
            caption.text=show ? "" : "PHOTO NO LONGER ON THIS DEVICE";
            status.text=(recent+1)+" / "+record.recent.Count;
        }
        photoSurface.enabled=show;
        if (!show && image)
        {
            UnityEngine.Object.Destroy(image);
            image=null;
            display.SetTexture("_EmissionMap",Texture2D.blackTexture);
        }
    }

    static bool TryDecode(string path,out Texture2D texture)
    {
        texture=null;
        if (!File.Exists(path) || new FileInfo(path).Length>12*1024*1024) return false;
        var read=new Texture2D(2,2,TextureFormat.RGB24,false) {name="Album photograph"};
        try
        {
            if (!ImageConversion.LoadImage(read,File.ReadAllBytes(path),true) || read.width<120 || read.height<64)
            {
                UnityEngine.Object.Destroy(read);
                return false;
            }
            texture=read;
            return true;
        }
        catch (Exception)
        {
            UnityEngine.Object.Destroy(read);
            return false;
        }
    }

    bool ShowImage(string path)
    {
        if (!TryDecode(path,out var thumbnail)) return false;
        if (image) UnityEngine.Object.Destroy(image);
        image=thumbnail;
        display.SetTexture("_EmissionMap",image);
        return true;
    }

    static int Count(Record album)
    {
        int n=0;
        foreach (var filename in album.completed)
            if (!string.IsNullOrEmpty(filename)) n++;
        return n;
    }

    static bool OwnPhotoName(string name) =>
        !string.IsNullOrEmpty(name) && Path.GetFileName(name)==name &&
        name.StartsWith("Skyline_",StringComparison.Ordinal) && name.EndsWith(".png",StringComparison.OrdinalIgnoreCase);

    static Record ReadRecord(string directory)
    {
        Record value=new();
        try
        {
            string path=Path.Combine(directory,"Album.json");
            if (File.Exists(path) && new FileInfo(path).Length<65536)
                value=JsonUtility.FromJson<Record>(File.ReadAllText(path)) ?? new Record();
            if (value.completed==null || value.completed.Length!=jobs.Length)
                value.completed=new string[jobs.Length];
            if (value.recent==null) value.recent=new List<string>();
            value.recent.RemoveAll(item=>!OwnPhotoName(item) || !File.Exists(Path.Combine(directory,item)));
            for (int i=0;i<jobs.Length;i++)
                if (!OwnPhotoName(value.completed[i])) value.completed[i]="";
            if (Directory.Exists(directory))
            {
                var old=Directory.GetFiles(directory,"Skyline_*.png");
                Array.Sort(old,StringComparer.Ordinal);
                for (int i=old.Length-1;i>=0 && value.recent.Count<RecentLimit;i--)
                {
                    string name=Path.GetFileName(old[i]);
                    if (OwnPhotoName(name) && !value.recent.Contains(name)) value.recent.Add(name);
                }
            }
            if (value.recent.Count>RecentLimit) value.recent.RemoveRange(RecentLimit,value.recent.Count-RecentLimit);
        }
        catch (Exception issue)
        {
            Debug.LogWarning("Skyline album index unavailable: "+issue.Message);
            return new Record();
        }
        return value;
    }

    static bool TrackPhoto(Record album,string file,int index)
    {
        if (!OwnPhotoName(file)) return false;
        album.recent.Remove(file);
        album.recent.Insert(0,file);
        if (album.recent.Count>RecentLimit) album.recent.RemoveAt(album.recent.Count-1);
        if (index<0 || index>=jobs.Length || !string.IsNullOrEmpty(album.completed[index])) return false;
        album.completed[index]=file;
        return true;
    }

    void PhotoWritten(string path,int job,bool smoke)
    {
        if (smoke) return;
        bool done=TrackPhoto(record,Path.GetFileName(path),job);
        LastNotice=done ? "PHOTO ASSIGNMENT COMPLETE\n"+jobs[job].Name+"  "+CompletedCount+"/"+jobs.Length : "PHOTO SAVED TO ALBUM";
        try
        {
            // Files and progress live only in this game's device-local Photos directory.
            string index=Path.Combine(folder,"Album.json");
            string temp=index+".tmp";
            File.WriteAllText(temp,JsonUtility.ToJson(record));
            if (!File.Exists(index)) File.Move(temp,index);
            else
            {
                try { File.Replace(temp,index,null); }
                catch (Exception issue) when (issue is PlatformNotSupportedException || issue is IOException)
                {
                    File.Copy(temp,index,true);
                    File.Delete(temp);
                }
            }
        }
        catch (Exception issue) { Debug.LogWarning("Photo is saved; album progress not indexed: "+issue.Message); }
        Draw();
    }

    static bool ClearView(Vector3 origin,Vector3 direction,float distance) =>
        !Physics.Raycast(origin,direction,Mathf.Max(0,distance-.20f),CityGeometry,QueryTriggerInteraction.Ignore);

    static int EvaluateWorld(SkylinePocketCamera.PhotoPose shot) => Evaluate(shot,ClearView);

    static int Evaluate(SkylinePocketCamera.PhotoPose shot,Func<Vector3,Vector3,float,bool> clear)
    {
        Quaternion inverse=Quaternion.Inverse(shot.Rotation);
        float vertical=Mathf.Tan(shot.FieldOfView*.5f*Mathf.Deg2Rad);
        float aspect=Mathf.Max(1f,shot.Aspect);
        int selected=-1;
        float best=2f;
        for (int i=0;i<jobs.Length;i++)
        {
            Job job=jobs[i];
            Vector3 offset=job.Target-shot.Position;
            float distance=offset.magnitude;
            if (distance<job.Min || distance>job.Max) continue;
            Vector3 view=inverse*offset;
            if (view.z<=0) continue;
            Vector2 frame=new(view.x/(view.z*vertical*aspect),view.y/(view.z*vertical));
            if (Mathf.Abs(frame.x)>.70f || Mathf.Abs(frame.y)>.68f || frame.sqrMagnitude>=best) continue;
            if (!clear(shot.Position,offset/distance,distance)) continue;
            best=frame.sqrMagnitude;
            selected=i;
        }
        return selected;
    }

    internal static bool Verify()
    {
        bool Fail(string issue) {Debug.LogError("SKYLINE_PHOTO_JOBS_FAIL "+issue); return false;}
        bool Clear(Vector3 origin,Vector3 direction,float range) => range>0 && direction.sqrMagnitude>.99f;
        bool Occluded(Vector3 origin,Vector3 direction,float range) => false;
        for (int i=0;i<jobs.Length;i++)
        {
            Job job=jobs[i];
            Vector3 origin=job.Target-Vector3.forward*((job.Min+job.Max)*.5f);
            var shot=new SkylinePocketCamera.PhotoPose(origin,Quaternion.identity,51f,16f/9f);
            if (Evaluate(shot,Clear)!=i) return Fail("centered subject didn't qualify: "+job.Name);
            if (Evaluate(shot,Occluded)!=-1) return Fail("looked through a solid wall");
            var backwards=new SkylinePocketCamera.PhotoPose(origin,Quaternion.Euler(0,180,0),51f,16f/9f);
            if (Evaluate(backwards,Clear)==i) return Fail("lens pointed the wrong way");
            var nearby=new SkylinePocketCamera.PhotoPose(job.Target-Vector3.forward*(job.Min*.5f),Quaternion.identity,51f,16f/9f);
            if (Evaluate(nearby,Clear)==i) return Fail("accepted an unrecognizable extreme close-up");
        }
        Vector3 tank=jobs[0].Target;
        var rooftopPosition=new SkylinePocketCamera.PhotoPose(tank+Vector3.up*8f,
            Quaternion.LookRotation(Vector3.down,Vector3.forward),51f,16f/9f);
        Physics.SyncTransforms();
        if (EvaluateWorld(rooftopPosition)!=0) return Fail("the real water tank was not attainable from above");
        var wall=new GameObject("Photo test obstruction") {layer=8};
        wall.transform.position=tank+Vector3.up*4f;
        var collider=wall.AddComponent<BoxCollider>();
        collider.size=new Vector3(3f,.30f,3f);
        Physics.SyncTransforms();
        int hidden=EvaluateWorld(rooftopPosition);
        collider.enabled=false;
        UnityEngine.Object.Destroy(wall);
        if (hidden!=-1) return Fail("actual city-layer collider did not block a photo assignment");
        var records=new Record();
        if (!TrackPhoto(records,"Skyline_first.png",0) || TrackPhoto(records,"Skyline_duplicate.png",0) ||
            TrackPhoto(records,"../Skyline_private.png",1) || Count(records)!=1 ||
            records.completed[0]!="Skyline_first.png" || records.recent.Count!=2)
            return Fail("assignment or local album counted an invalid duplicate");
        var roundTrip=JsonUtility.FromJson<Record>(JsonUtility.ToJson(records));
        if (roundTrip==null || Count(roundTrip)!=1 || roundTrip.recent.Count!=2)
            return Fail("album index persistence round trip");
        Debug.Log("SKYLINE_PHOTO_JOBS_OK shutter pose, framing, range, line of sight and persistent assignment state");
        return true;
    }

    internal bool VerifyAlbum(string path)
    {
        if (!ShowImage(path))
        {
            Debug.LogError("SKYLINE_ALBUM_FAIL did not display the real camera capture "+path);
            return false;
        }
        bool ok=image.width==640 && image.height==360 && display.GetTexture("_EmissionMap")==image;
        Draw();
        if (ok) Debug.Log("SKYLINE_ALBUM_OK real pocket-camera PNG decoded for the physical album");
        else Debug.LogError("SKYLINE_ALBUM_FAIL wrong camera image dimensions");
        return ok;
    }
}