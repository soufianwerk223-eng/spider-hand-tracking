using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

public sealed class SkylineHands
{
    static readonly XRHandJointID[] Joints = {
        XRHandJointID.Wrist, XRHandJointID.Palm,
        XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbTip,
        XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexTip,
        XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleTip,
        XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingTip,
        XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleTip,
        XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal,
        XRHandJointID.IndexDistal, XRHandJointID.MiddleDistal,
        XRHandJointID.RingDistal, XRHandJointID.LittleDistal
    };

    readonly List<XRHandSubsystem> subsystems = new();
    readonly List<XRInputSubsystem> inputs = new();
    XRHandSubsystem hands;
    public bool FloorSet { get; private set; }

    public sealed class Hand
    {
        public readonly Vector3[] Points = new Vector3[Joints.Length];
        public readonly bool[] Valid = new bool[Joints.Length];
        public bool Visible, GestureReliable, PinchReliable, Pinch, WebPose, RelaxedPose, Open;
        public bool GrabReliable, Grab, PalmOpen;
        public Vector3 PalmGripPoint => Points[1];
        public Vector3 Wrist => Points[0];
        public Vector3 GrabPoint => (Points[3] + Points[6]) / 2f;
        public Vector3 Aim, PalmNormal, Forward;
    }

    public void Read(Hand left, Hand right)
    {
        if (hands == null || !hands.running)
        {
            SubsystemManager.GetSubsystems(subsystems);
            hands = subsystems.Find(item => item.running);
        }

        if (!FloorSet)
        {
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
                if (input.running)
                {
                    FloorSet = input.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor ||
                               input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                    break;
                }
        }

        if (hands == null || !hands.running)
        {
            left.Visible = right.Visible = false;
            left.PinchReliable = right.PinchReliable = false;
            left.GestureReliable = right.GestureReliable = false;
            left.GrabReliable = right.GrabReliable = false;
            left.PalmOpen = right.PalmOpen = false;
            return;
        }

        ReadHand(hands.leftHand, left, true);
        ReadHand(hands.rightHand, right, false);
    }

    static void ReadHand(XRHand tracked, Hand hand, bool left)
    {
        hand.Visible = hand.PinchReliable = hand.GestureReliable = hand.GrabReliable = false;
        if (!tracked.isTracked) return;
        var p = hand.Points;
        var valid = hand.Valid;
        for (int i = 0; i < Joints.Length; i++)
        {
            valid[i] = tracked.GetJoint(Joints[i]).TryGetPose(out Pose pose);
            if (valid[i]) p[i] = pose.position;
        }
        // Keep the wrist stable even when one fingertip cannot be seen
        if (!valid[0] || !valid[4] || !valid[7] || !valid[13]) return;

        float palmWidth = Vector3.Distance(p[4], p[13]);
        if (palmWidth < .025f) return;
        Vector3 forward = p[7] - p[0];
        Vector3 normal = Vector3.Cross(forward, p[4] - p[13]);
        if (normal.sqrMagnitude < .00000001f) return;
        hand.Forward = forward.normalized;
        hand.PalmNormal = normal.normalized * (left ? -1 : 1);
        hand.Visible = true;
        hand.Aim = valid[6]
            ? Vector3.Slerp(hand.Forward, (p[6] - p[4]).normalized, .35f)
            : hand.Forward;

        hand.PinchReliable = valid[3] && valid[6];
        if (hand.PinchReliable)
        {
            float ratio = Vector3.Distance(p[3],p[6]) / palmWidth;
            hand.Pinch = ratio < (hand.Pinch ? .46f : .31f);
        }

        // A whole-hand grab uses finger bend, not contact between thumb and index.
        bool indexSeen = valid[4] && valid[5] && valid[6], middleSeen = valid[7] && valid[8] && valid[9];
        bool ringSeen = valid[10] && valid[11] && valid[12], pinkySeen = valid[13] && valid[14] && valid[15];
        hand.GrabReliable = valid[1] && ((indexSeen ? 1 : 0) + (middleSeen ? 1 : 0) + (ringSeen ? 1 : 0) + (pinkySeen ? 1 : 0) >= 3);
        if (hand.GrabReliable)
        {
            float a = indexSeen ? Curl(p,4) : -1f, b = middleSeen ? Curl(p,7) : -1f;
            float c = ringSeen ? Curl(p,10) : -1f, d = pinkySeen ? Curl(p,13) : -1f;
            hand.Grab = IsFullGrab(indexSeen ? a : 1f, middleSeen ? b : 1f,
                ringSeen ? c : 1f, pinkySeen ? d : 1f, hand.Grab);
            hand.PalmOpen = IsOpenPalm(a,b,c,d,hand.PinchReliable && hand.Pinch,hand.PalmOpen);
        }

        hand.GestureReliable = valid[1] && valid[5] && valid[6] &&
            valid[8] && valid[9] && valid[10] && valid[11] && valid[12] && valid[14] && valid[15];
        if (!hand.GestureReliable) return;

        float index = Curl(p,4), middle = Curl(p,7), ring = Curl(p,10), pinky = Curl(p,13);
        float thumb = valid[3] ? Vector3.Distance(p[3],p[1]) / palmWidth : .60f;
        bool pinching = hand.PinchReliable && hand.Pinch;
        bool grabbing = hand.GrabReliable && hand.Grab;
        hand.WebPose = !grabbing && IsWebPose(index,middle,ring,pinky,thumb,pinching,left);
        hand.RelaxedPose = !pinching && !grabbing && index > .43f && pinky > .25f &&
                           middle < .83f && ring < .83f;
        hand.Open = !pinching && index > .65f && middle > .65f && ring > .65f && pinky > .50f;
    }

    internal static bool IsOpenPalm(float index, float middle, float ring, float pinky, bool pinch, bool held)
    {
        if (pinch) return false;
        float straight = held ? .52f : .63f;
        int extended = (index > straight ? 1 : 0) + (middle > straight ? 1 : 0) +
                       (ring > straight ? 1 : 0) + (pinky > straight ? 1 : 0);
        return extended >= 3;
    }

    internal static bool IsFullGrab(float index, float middle, float ring, float pinky, bool held)
    {
        float threshold = held ? .69f : .45f;
        int bent = (index < threshold ? 1 : 0) + (middle < threshold ? 1 : 0) +
                   (ring < threshold ? 1 : 0) + (pinky < threshold ? 1 : 0);
        return bent >= 3;
    }

    static float Curl(Vector3[] p, int start)
    {
        Vector3 first = (p[start+1] - p[start]).normalized;
        Vector3 second = (p[start+2] - p[start+1]).normalized;
        return Vector3.Dot(first,second);
    }

    // An open hand or a fist cannot fire
    public static bool IsWebPose(float index, float middle, float ring, float pinky, float thumb, bool pinch, bool left = false)
    {
        // Curl the middle and ring fingers and leave index and pinky mostly out.
        // Thumb contact matters for pinching, but thumb extension is not required.
        return !pinch && index > .57f && pinky > (left ? .38f : .42f) &&
               middle < .67f && ring < .67f;
    }
}



