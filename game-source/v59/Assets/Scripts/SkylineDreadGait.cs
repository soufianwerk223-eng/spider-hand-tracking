using UnityEngine;

// Two-joint feet for the fictional quadruped. Stance moves backward; swing returns forward.
internal sealed class SkylineDreadGait
{
    readonly Transform root, hip, knee, foot;
    readonly Quaternion hipRest, kneeRest, footFacing;
    readonly Vector3 standingFoot, standingKnee;
    readonly float upper, lower, shift, hand;
    internal bool Valid => hip && knee && foot && upper>2f && lower>2f;
    internal Vector3 Foot => foot ? foot.position : Vector3.zero;

    internal SkylineDreadGait(Transform root,Transform hip,Transform knee,Transform foot,float shift,float side)
    {
        this.root=root; this.hip=hip; this.knee=knee; this.foot=foot;
        this.shift=shift; hand=side;
        if (!hip || !knee || !foot) return;
        hipRest=hip.localRotation;
        kneeRest=knee.localRotation;
        footFacing=Quaternion.Inverse(root.rotation)*foot.rotation;
        standingFoot=root.InverseTransformPoint(foot.position);
        standingKnee=root.InverseTransformPoint(knee.position);
        upper=Vector3.Distance(hip.position,knee.position);
        lower=Vector3.Distance(knee.position,foot.position);
    }

    internal void Pose(float phase,float walking,float strike,float snared,float down)
    {
        if (!Valid) return;
        hip.localRotation=hipRest;
        knee.localRotation=kneeRest;
        float cycle=Mathf.Repeat(phase+shift,1f);
        const float stance=.61f;
        const float reach=1.61f;
        float step,lift=0f;
        if (cycle<stance) step=Mathf.Lerp(reach,-reach,cycle/stance);
        else
        {
            float t=(cycle-stance)/(1f-stance);
            step=Mathf.SmoothStep(-reach,reach,t);
            lift=Mathf.Sin(t*Mathf.PI)*.82f;
        }
        float extension=Mathf.Max(0f,strike);
        float windup=Mathf.Max(0f,-strike);
        Vector3 targetLocal = standingFoot + new Vector3(hand*(3.25f*extension-.48f*windup+.62f*snared+.60f*down),
            lift*walking+6.5f*extension+1.55f*windup,step*walking-.47f*down);
        Vector3 target=root.TransformPoint(targetLocal);
        Vector3 a=hip.position, line=target-a;
        float length=line.magnitude;
        if (length<.001f) return;
        Vector3 forward=line/length;
        float d=Mathf.Clamp(length,Mathf.Abs(upper-lower)+.04f,upper+lower-.035f);
        Vector3 bend=Vector3.ProjectOnPlane(root.TransformPoint(standingKnee)-a,forward).normalized;
        if (bend.sqrMagnitude<.3f) bend=Vector3.ProjectOnPlane(root.right*hand,forward).normalized;
        float along=(upper*upper-lower*lower+d*d)/(2f*d);
        float elbow=Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
        Vector3 newKnee=a+forward*along+bend*elbow;
        Vector3 newFoot=a+forward*d;
        hip.rotation=Quaternion.FromToRotation(knee.position-a,newKnee-a)*hip.rotation;
        knee.rotation=Quaternion.FromToRotation(foot.position-knee.position,newFoot-knee.position)*knee.rotation;
        foot.rotation=root.rotation*footFacing*Quaternion.AngleAxis(-windup*11f+extension*9f,Vector3.right);
    }
}