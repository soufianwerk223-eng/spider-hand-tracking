using UnityEngine;

// The real case, mask and attachment interactions still handle all grabs.
internal sealed class SkylineSuitUp
{
    readonly Transform[] marks = new Transform[2];
    readonly Renderer[,] pieces = new Renderer[2,8];
    readonly bool[] shown = new bool[2];
    readonly MaterialPropertyBlock tint = new();
    readonly TextMesh title, hint;
    readonly Mesh mesh;
    readonly Material material;
    bool previouslySuited;
    float readyUntil, time;
    Transform eye;

    internal bool Guiding { get; private set; }

    internal SkylineSuitUp(Vector3 spawn,Mesh mesh,Material material)
    {
        this.mesh=mesh;
        this.material=material;
        var panel=new GameObject("Suit up | rooftop callout").transform;
        panel.position=spawn+new Vector3(0,1.52f,1.51f);
        title=Label(panel,Vector3.zero,.012f,new Color(.43f,1f,.88f));
        hint=Label(panel,Vector3.down*.102f,.007f,new Color(.91f,.95f,1f));
    }

    static TextMesh Label(Transform parent,Vector3 position,float size,Color color)
    {
        var label=new GameObject("Suit up text").AddComponent<TextMesh>();
        label.transform.SetParent(parent,false);
        label.transform.localPosition=position;
        label.anchor=TextAnchor.MiddleCenter;
        label.alignment=TextAlignment.Center;
        label.fontSize=64;
        label.characterSize=size;
        label.color=color;
        label.gameObject.SetActive(false);
        return label;
    }

    internal void Step(bool nearby,int step,bool suited,Transform view,float now)
    {
        eye=view;
        time=now;
        if (suited && !previouslySuited) readyUntil=now+3.4f;
        previouslySuited=suited;
        Guiding=nearby && step>=0;
        bool visible=Guiding || (nearby && suited && now<readyUntil);
        if (title.gameObject.activeSelf!=visible) title.gameObject.SetActive(visible);
        if (hint.gameObject.activeSelf!=visible) hint.gameObject.SetActive(visible);
        shown[0]=shown[1]=false;
        if (!visible) return;

        string heading, instruction;
        switch(step)
        {
            case 0: heading="01   OPEN THE CASE"; instruction="GRAB THE FRONT EDGE AND LIFT"; break;
            case 1: heading="02   MASK ON"; instruction="GRAB BOTH SIDES AND PULL IT ALL THE WAY TO YOUR FACE"; break;
            case 2: heading="03   LOCK IN"; instruction="PICK ANY TWO   /   CLIP ONE TO EACH WRIST"; break;
            default: heading="SUITED UP"; instruction="TWO TEAL RINGS   /   FIRST SWING STARTS HERE"; break;
        }
        if (title.text!=heading) title.text=heading;
        if (hint.text!=instruction) hint.text=instruction;
    }

    internal void HideUnused()
    {
        for (int i=0;i<marks.Length;i++)
            if (marks[i] && marks[i].gameObject.activeSelf!=shown[i])
                marks[i].gameObject.SetActive(shown[i]);
    }

    internal void Mark(int index,Vector3 point,float size,bool locked=false)
    {
        if (!Guiding || !eye) return;
        Vector3 facing=point-eye.position;
        if (facing.sqrMagnitude < .035f) return;
        var marker=marks[index] ? marks[index] : MakeMark(index);
        float pulse=.5f+.5f*Mathf.Sin(time*5.2f);
        marker.SetPositionAndRotation(point,Quaternion.LookRotation(facing,eye.up));
        marker.localScale=Vector3.one*size*(locked ? .87f : 1f+.09f*pulse);
        tint.SetColor("_Color",locked ? new Color(.55f,1f,.42f) :
            Color.Lerp(new Color(.29f,.69f,.70f),new Color(.57f,1f,.92f),pulse));
        for (int i=0;i<8;i++) pieces[index,i].SetPropertyBlock(tint);
        shown[index]=true;
    }

    Transform MakeMark(int index)
    {
        var root=new GameObject("Suit up | grab corners").transform;
        marks[index]=root;
        int k=0;
        foreach (int x in new[]{-1,1})
        foreach (int y in new[]{-1,1})
        {
            Part(x*.81f,y,new Vector3(.43f,.049f,.042f));
            Part(x,y*.81f,new Vector3(.049f,.43f,.042f));
        }
        return root;

        void Part(float x,float y,Vector3 scale)
        {
            var part=SkylineGame.CreateMarker("Guide corner",mesh,material);
            part.transform.SetParent(root,false);
            part.transform.localPosition=new Vector3(x,y,0);
            part.transform.localScale=scale;
            pieces[index,k++]=part.GetComponent<Renderer>();
        }
    }
}