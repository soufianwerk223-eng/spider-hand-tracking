using System;
using UnityEngine;
using UnityEngine.Rendering;

// The visual rig follows the joints without changing the gestures used by the game.
public sealed class SkylineGlove
{
    static readonly string[] Names = { "Thumb", "Index", "Middle", "Ring", "Little" };
    static readonly int[,] Joint = {
        { 2,16,17,3 }, { 4,5,18,6 }, { 7,8,19,9 }, { 10,11,20,12 }, { 13,14,21,15 }
    };

    sealed class Digit
    {
        public readonly Transform[] Bones = new Transform[3];
        public readonly Quaternion[] Rest = new Quaternion[3], Alignment = new Quaternion[3];
        public readonly Quaternion[] Smoothed = new Quaternion[3];
        public readonly bool[] HasPose = new bool[3];
    }

    readonly Digit[] digits = new Digit[5];
    readonly Transform socket, root, wrist, forearm, mount, upperArm, head;
    readonly Quaternion rootAlignment, wristRest, armRest, upperRest, upperFrame, foreFrame;
    readonly Vector3 armStart, wristStart, upperStart;
    readonly float upperLength, foreLength;
    readonly float palmWidth, palmSide, handSign;
    float size = 1f, desktopCurl;
    public bool Visible => root.gameObject.activeSelf;
    public Transform Wrist => wrist;
    public Vector3 FingerEnd(int digit) => digits[digit].Bones[2].position;

    public SkylineGlove(GameObject prefab, Transform socket, bool left, Transform head = null)
    {
        this.socket = socket;
        this.head = head;
        handSign = left ? -1f : 1f;
        root = UnityEngine.Object.Instantiate(prefab,socket).transform;
        root.name = left ? "Tracked glove L" : "Tracked glove R";
        var parts = root.GetComponentsInChildren<Transform>(true);
        Transform Find(string name) => Array.Find(parts,t => t.name == name) ??
            throw new InvalidOperationException("Glove is missing " + name);
        wrist = Find("Wrist");
        forearm = Find("Forearm");
        upperArm = Array.Find(parts,t => t.name == "UpperArm");
        mount = Find("ShooterMount");
        wristRest = wrist.localRotation;
        armRest = forearm.localRotation;
        armStart = forearm.localPosition;
        wristStart = wrist.localPosition;
        if (upperArm)
        {
            upperRest = upperArm.localRotation;
            upperStart = upperArm.localPosition;
            upperLength = Vector3.Distance(upperArm.position,forearm.position);
            foreLength = Vector3.Distance(forearm.position,wrist.position);
        }

        Vector3 index = Find("Index.01").position, little = Find("Little.01").position;
        Vector3 forward = (Find("Middle.01").position - wrist.position).normalized;
        Vector3 up = Vector3.Cross(forward,index-little).normalized * (left ? -1f : 1f);
        palmSide = Vector3.Dot(mount.position-wrist.position,up) > 0f ? 1f : -1f;
        palmWidth = Vector3.Distance(index,little);
        rootAlignment = Quaternion.Inverse(Quaternion.Inverse(root.rotation) * Quaternion.LookRotation(forward,up));
        if (upperArm)
        {
            upperFrame = Quaternion.Inverse(Quaternion.LookRotation(forearm.position-upperArm.position,up))*upperArm.rotation;
            foreFrame = Quaternion.Inverse(Quaternion.LookRotation(wrist.position-forearm.position,up))*forearm.rotation;
        }

        for (int d=0;d<digits.Length;d++)
        {
            Digit digit = digits[d] = new Digit();
            for (int j=0;j<3;j++)
            {
                Transform b = digit.Bones[j] = Find(Names[d] + ".0" + (j+1));
                digit.Rest[j] = b.localRotation;
            }
            Vector3 first = digit.Bones[1].position - digit.Bones[0].position;
            Vector3 lateral = SideAxis(up,first,forward);
            for (int j=0;j<3;j++)
            {
                var b = digit.Bones[j];
                var direction = j<2 ? digit.Bones[j+1].position-b.position :
                    b.position-digit.Bones[j-1].position;
                digit.Alignment[j] = Quaternion.Inverse(FingerFrame(direction,lateral,up)) * b.rotation;
            }
        }

        foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.localBounds = new Bounds(renderer.localBounds.center,renderer.localBounds.size * 1.65f);
        }
        root.gameObject.SetActive(false);
    }

    public void Hide()
    {
        if (!Visible) return;
        root.gameObject.SetActive(false);
        foreach (var digit in digits) Array.Clear(digit.HasPose,0,3);
    }

    public void PalmFrame(out Vector3 fingers, out Vector3 palm)
    {
        Vector3 index = digits[1].Bones[0].position, little = digits[4].Bones[0].position;
        fingers = ((index+little)*.5f-wrist.position).normalized;
        if (fingers.sqrMagnitude < .5f) fingers = socket.forward;
        palm = Vector3.Cross(fingers,index-little).normalized*handSign;
        if (palm.sqrMagnitude < .5f) palm = socket.up;
    }

    public void FitAttachment(Transform prop, Vector3 strapCentre)
    {
        // Use the glove's palm instead of the estimated sleeve direction.
        PalmFrame(out var fingers,out var palm);
        Quaternion facing = Quaternion.LookRotation(fingers,palm);
        float sleeveScale = root.localScale.x;
        Vector3 strapScale = new Vector3(.98f,1.14f,1f)*sleeveScale;
        Vector3 intended = wrist.position-fingers*(.035f*sleeveScale);
        prop.localScale = strapScale;
        prop.SetPositionAndRotation(intended-facing*Vector3.Scale(strapCentre,strapScale),facing);
    }

    void Place(Vector3 shoulder, float scale)
    {
        if (!Visible) root.gameObject.SetActive(true);
        if (upperArm)
        {
            upperArm.localPosition = upperStart;
            upperArm.localRotation = upperRest;
        }
        forearm.localPosition = armStart;
        forearm.localRotation = armRest;
        wrist.localPosition = wristStart;
        wrist.localRotation = wristRest;
        root.localPosition = Vector3.zero;
        root.localRotation = rootAlignment;
        root.localScale = Vector3.one * scale;
        root.position += socket.position - wrist.position;

        if (upperArm)
        {
            PoseArms(shoulder,scale);
            return;
        }

        // OpenXR has no elbow on its hand skeleton. Aim the sleeve back toward the body.
        Vector3 sleeve = forearm.position-wrist.position;
        Vector3 reach = shoulder-wrist.position;
        if (reach.sqrMagnitude < .01f || sleeve.sqrMagnitude < .0001f) return;
        Quaternion handRotation = wrist.rotation;
        Quaternion swing = Quaternion.FromToRotation(sleeve,reach);
        forearm.rotation = Quaternion.RotateTowards(Quaternion.identity,swing,105f) * forearm.rotation;
        forearm.position += socket.position-wrist.position;
        wrist.rotation = handRotation;
    }

    void PoseArms(Vector3 shoulder,float scale)
    {
        // The wrist is real tracking. Solve the untracked elbow between it and the estimated shoulder.
        Vector3 handPosition = wrist.position;
        Quaternion handRotation = wrist.rotation;
        Vector3 torsoForward = Vector3.ProjectOnPlane(head ? head.forward : socket.parent.forward,Vector3.up).normalized;
        if (torsoForward.sqrMagnitude < .5f) torsoForward = Vector3.forward;
        Vector3 torsoRight = Vector3.Cross(Vector3.up,torsoForward);
        Vector3 reach = handPosition-shoulder;
        float distance = reach.magnitude;
        Vector3 toward = distance > .005f ? reach/distance : torsoForward;
        float upper = upperLength*scale, lower = foreLength*scale;
        float fullLength = upper+lower-.004f;
        if (distance > fullLength)
        {
            shoulder += toward*(distance-fullLength);
            distance = fullLength;
        }
        distance = Mathf.Max(distance,Mathf.Abs(upper-lower)+.008f);
        Vector3 pole = Vector3.ProjectOnPlane(torsoRight*(handSign*.70f)-Vector3.up*.90f-torsoForward*.22f,toward);
        if (pole.sqrMagnitude < .035f) pole = Vector3.ProjectOnPlane(-torsoForward,toward);
        pole.Normalize();
        float along = (upper*upper-lower*lower+distance*distance)/(2f*distance);
        float bend = Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
        Vector3 elbow = shoulder+toward*along+pole*bend;
        Vector3 upperAim = elbow-shoulder;
        Vector3 lowerAim = handPosition-elbow;
        if (lowerAim.sqrMagnitude < .00004f) lowerAim = toward;
        upperArm.SetPositionAndRotation(shoulder,ArmFrame(upperAim,Vector3.up,torsoRight)*upperFrame);
        Vector3 forearmUp = (Vector3.up*.45f+socket.up*.55f).normalized;
        forearm.SetPositionAndRotation(elbow,ArmFrame(lowerAim,forearmUp,torsoRight)*foreFrame);
        wrist.SetPositionAndRotation(handPosition,handRotation);
    }

    static Quaternion ArmFrame(Vector3 forward,Vector3 up,Vector3 fallback)
    {
        Vector3 reference = Vector3.ProjectOnPlane(up,forward);
        if (reference.sqrMagnitude < .025f) reference = Vector3.ProjectOnPlane(fallback,forward);
        if (reference.sqrMagnitude < .001f) reference = Vector3.ProjectOnPlane(Vector3.forward,forward);
        return Quaternion.LookRotation(forward,reference);
    }

    public Vector3 PalmCenter =>
        (wrist.position + (digits[1].Bones[0].position+digits[3].Bones[0].position)*.5f)*.5f;

    // Visual only. The climb solver still uses unmodified tracking data.
    public void PlantPalm(Vector3 contact, Vector3 normal, Vector3 shoulder, float blend)
    {
        if (!Visible || blend <= 0f) return;
        Vector3 pad = contact+normal*.017f;
        Vector3 position = PalmCenter;
        Quaternion flatten = Quaternion.FromToRotation(socket.up,-normal);
        root.rotation = Quaternion.RotateTowards(Quaternion.identity,flatten,45f*blend)*root.rotation;
        root.position += (position-PalmCenter) + Vector3.ClampMagnitude(pad-position,.27f)*blend;
        if (upperArm)
        {
            PoseArms(shoulder,root.localScale.x);
            return;
        }
        Vector3 anchorWrist = wrist.position;
        Vector3 sleeve = forearm.position-anchorWrist, reach = shoulder-anchorWrist;
        if (sleeve.sqrMagnitude < .0001f || reach.sqrMagnitude < .01f) return;
        Quaternion wristPose = wrist.rotation;
        forearm.rotation = Quaternion.RotateTowards(Quaternion.identity,
            Quaternion.FromToRotation(sleeve,reach),36f)*forearm.rotation;
        forearm.position += anchorWrist-wrist.position;
        wrist.rotation = wristPose;
    }

    public void Track(SkylineHands.Hand hand, Transform origin, Vector3 shoulder, float dt)
    {
        float alpha = 1f-Mathf.Exp(-35f*dt);
        if (hand.Valid[4] && hand.Valid[13])
        {
            float target = Mathf.Clamp(Vector3.Distance(hand.Points[4],hand.Points[13])/palmWidth,.64f,1.22f);
            size = Visible ? Mathf.Lerp(size,target,alpha*.45f) : target;
        }
        Place(shoulder,size);
        for (int d=0;d<digits.Length;d++)
        {
            var digit = digits[d];
            int a = Joint[d,0], b = Joint[d,1];
            Vector3 first = hand.Valid[a] && hand.Valid[b] ?
                origin.TransformDirection(hand.Points[b]-hand.Points[a]) : socket.forward;
            Vector3 lateral = SideAxis(socket.up,first,socket.forward);
            for (int j=0;j<3;j++)
            {
                a = Joint[d,j]; b = Joint[d,j+1];
                var bone = digit.Bones[j];
                if (hand.Valid[a] && hand.Valid[b])
                {
                    Vector3 direction = origin.TransformDirection(hand.Points[b]-hand.Points[a]);
                    if (direction.sqrMagnitude > .000004f)
                    {
                        Quaternion frame = FingerFrame(direction,lateral,socket.up);
                        Quaternion want = Quaternion.Inverse(socket.rotation)*frame*digit.Alignment[j];
                        digit.Smoothed[j] = digit.HasPose[j] ? Quaternion.Slerp(digit.Smoothed[j],want,alpha) : want;
                        digit.HasPose[j] = true;
                    }
                }
                if (digit.HasPose[j]) bone.rotation = socket.rotation * digit.Smoothed[j];
                else bone.localRotation = digit.Rest[j];
            }
        }
    }

    public void Desktop(Vector3 shoulder, bool web, float dt)
    {
        Place(shoulder,.86f);
        desktopCurl = Mathf.MoveTowards(desktopCurl,web ? 1f : 0f,dt*13f);
        var axis = Vector3.Cross(socket.forward,socket.up*palmSide).normalized;
        for (int d=0;d<digits.Length;d++)
            for (int j=0;j<3;j++)
            {
                var bone = digits[d].Bones[j];
                bone.localRotation = digits[d].Rest[j];
                float angle = d==2 || d==3 ? desktopCurl * (j==0 ? 44f : 53f) : 0f;
                bone.rotation = Quaternion.AngleAxis(angle + 5f,axis) * bone.rotation;
            }
    }

    static Vector3 SideAxis(Vector3 up,Vector3 direction,Vector3 forward)
    {
        Vector3 axis = Vector3.Cross(up,direction.normalized);
        return (axis.sqrMagnitude > .05f ? axis : Vector3.Cross(up,forward)).normalized;
    }

    static Quaternion FingerFrame(Vector3 direction, Vector3 lateral, Vector3 fallbackUp)
    {
        var up = Vector3.Cross(direction,lateral);
        return Quaternion.LookRotation(direction,up.sqrMagnitude > .00000001f ? up : fallbackUp);
    }
}




