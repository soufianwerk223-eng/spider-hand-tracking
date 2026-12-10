using UnityEngine;
using UnityEngine.Rendering;

// One lightweight mesh. The clear center and the player's camera are never moved.
internal sealed class SkylineSpeedWind
{
    const int Count = 22;
    const float FirstSpeed = 8.5f;
    readonly Transform view;
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly Vector3[] vertices = new Vector3[Count*4];
    readonly Color32[] colors = new Color32[Count*4];
    float clock, strength;
    Vector3 airflow = Vector3.back;

    internal SkylineSpeedWind(Transform eye)
    {
        view = eye;
        var shader = Resources.Load<Shader>("SkylineSpeedWind");
        if (!shader)
        {
            Debug.LogWarning("SKYLINE_WIND_SHADER unavailable; speed effect off");
            return;
        }
        var effect=new GameObject("Speed | peripheral airflow").transform;
        effect.SetParent(eye,false);
        mesh=new Mesh {name="Peripheral wind ribbons"};
        mesh.MarkDynamic();
        var indices=new int[Count*6];
        for (int i=0;i<Count;i++)
        {
            int v=i*4, t=i*6;
            indices[t]=v; indices[t+1]=v+2; indices[t+2]=v+1;
            indices[t+3]=v; indices[t+4]=v+3; indices[t+5]=v+2;
        }
        mesh.vertices=vertices;
        mesh.triangles=indices;
        mesh.bounds=new Bounds(Vector3.forward*3,Vector3.one*18);
        effect.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        renderer=effect.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=new Material(shader);
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        renderer.enabled=false;
    }

    internal void Step(Vector3 velocity,float dt)
    {
        if (!renderer) return;
        float speed = velocity.magnitude;
        float target=Mathf.InverseLerp(FirstSpeed,22f,speed);
        strength=Mathf.MoveTowards(strength,target,dt*(target>strength ? 3f : 4.5f));
        renderer.enabled=strength>.008f;
        if (!renderer.enabled) return;
        if (speed>FirstSpeed)
            airflow=Vector3.Slerp(airflow,-view.InverseTransformDirection(velocity).normalized,1f-Mathf.Exp(-11f*dt));
        clock=(clock+dt*Mathf.Lerp(.48f,1.8f,strength))%1f;
        for (int i=0;i<Count;i++)
        {
            // Angles wrap around the outer field only. Keep the streak nearest the
            // eye fairly short so it never crosses the middle even during a sideways swing.
            float a = i*2.399963f;
            Vector2 outward=new(Mathf.Cos(a),Mathf.Sin(a));
            float phase=Mathf.Repeat(clock+i*.381966f,1f);
            float distance=Mathf.Lerp(3.7f,.73f,phase);
            Vector3 far = new(outward.x*distance*1.12f,outward.y*distance*.83f,distance);
            Vector3 along=airflow*(distance*.17f*strength);
            Vector3 near=far+along;
            if (near.z<.52f) near.z=.52f;
            Vector3 width=new(-outward.y,outward.x,0f);
            width*=distance*.0032f;
            int k=i*4;
            vertices[k]=far-width*.47f; vertices[k+1]=far+width*.47f;
            vertices[k+2]=near+width; vertices[k+3]=near-width;
            float fade=Mathf.Min(Mathf.Clamp01(phase*6f),Mathf.Clamp01((1f-phase)*4f));
            colors[k]=colors[k+1]=new Color32(180,214,234,0);
            colors[k+2]=colors[k+3]=new Color32(221,239,250,(byte)(strength*fade*104f));
        }
        mesh.vertices=vertices;
        mesh.colors32=colors;
    }

    internal bool Verify()
    {
        if (!renderer) return false;
        Vector3 forward=view.forward;
        Step(forward*5f,.2f);
        if (renderer.enabled) return false;
        for(int i=0;i<12;i++) Step(forward*24f,.025f);
        bool streamsBack=renderer.enabled && Vector3.Dot(airflow,Vector3.back)>.9f &&
            vertices[2].z<vertices[0].z && colors[2].a>0;
        for(int i=0;i<12;i++) Step(Vector3.zero,.025f);
        if (!streamsBack || renderer.enabled) return false;
        Debug.Log("SKYLINE_WIND_OK stopped, speed ramp, backward stream, fades out");
        return true;
    }
}