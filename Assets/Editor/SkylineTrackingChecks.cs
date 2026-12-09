using System;
using UnityEngine;

public static class SkylineTrackingChecks
{
    static void Check(bool success, string name)
    {
        if (!success) throw new Exception("Tracking check failed: " + name);
    }

    public static void Run()
    {
        foreach (float fps in new float[] { 45, 72, 90, 120 })
        {
            float dt = 1f/fps;
            var tracker = new SkylineGesture();
            int fires = 0, releases = 0;
            void Repeat(float seconds,bool reliable,bool pose,bool relaxed,bool open)
            {
                for (int i=0;i<Mathf.CeilToInt(seconds/dt);i++)
                {
                    var action = tracker.Update(dt,reliable,pose,relaxed,open);
                    if (action == SkylineGesture.Change.Fire) fires++;
                    if (action == SkylineGesture.Change.Release) releases++;
                }
            }

            Repeat(.40f,true,true,true,false);
            Check(fires==0,"no shooting immediately on reacquisition");
            Repeat(.13f,true,false,false,true);
            for (int i=0;i<12;i++)
            {
                Repeat(.019f,true,true,true,false);
                Repeat(.019f,true,false,false,false);
            }
            Check(fires==0,"one-frame pose noise is ignored");
            Repeat(.10f,true,true,true,false);
            Check(fires==1 && tracker.Held,"stable web pose fires once");
            Repeat(.8f,true,true,true,false);
            Check(fires==1,"held gesture never repeats");
            Repeat(.14f,false,false,false,false);
            Repeat(.2f,true,false,true,false);
            Check(releases==0 && tracker.Held,"tracking gap and near pose hold the web");
            Repeat(.19f,true,false,false,true);
            Check(releases==1 && !tracker.Held,"open hand releases");
            Repeat(.12f,true,true,true,false);
            Check(fires==2 && tracker.Held,"next deliberate pose can fire");
            Repeat(.29f,false,false,false,false);
            Check(releases==2 && !tracker.Held,"long tracking loss releases");
            Repeat(.23f,true,true,true,false);
            Check(fires==2,"no surprise shot after a long loss");
        }

        Check(SkylineHands.IsWebPose(.72f,.55f,.56f,.48f,.54f,false,true),"relaxed left hand can fire");
        Check(SkylineHands.IsWebPose(.72f,.55f,.56f,.48f,.30f,false),"relaxed right hand can fire with tucked thumb");
        Check(!SkylineHands.IsWebPose(.88f,.92f,.90f,.83f,.71f,false,true),"open left hand does not fire");
        Check(!SkylineHands.IsWebPose(.42f,.42f,.40f,.38f,.55f,false,true),"left fist does not fire");
        Check(!SkylineHands.IsWebPose(.90f,.40f,.40f,.80f,.63f,true,true),"left pinch does not fire");
        Vector3 subtle = Quaternion.Euler(0,1.3f,0)*Vector3.forward;
        Vector3 quick = Quaternion.Euler(0,40f,0)*Vector3.forward;
        Check(Vector3.Angle(SkylineGesture.SmoothAim(Vector3.forward,subtle,1f/72),Vector3.forward)<.6f,"jitter is reduced");
        Check(Vector3.Angle(SkylineGesture.SmoothAim(Vector3.forward,quick,1f/72),Vector3.forward)>16f,"quick turns stay responsive");
        Debug.Log("SKYLINE_TRACKING_OK synthetic poses, noise, dropout and release at four sample rates");
    }
}


