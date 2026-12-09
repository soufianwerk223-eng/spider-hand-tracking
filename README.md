# Spider Hand Tracking

A Unity VR prototype for using your real hands to swing between buildings, climb with open palms and switch wrist gadgets between swing webs and web pellets.

This first GitHub milestone is the **hand-tracking module and its checks**. It is not the full game or an installable Quest build.

- `SkylineHands.cs` reads XR hand joints and distinguishes open hands, fists, pinches and the web gesture.
- `SkylineGesture.cs` decides when a pose is deliberate and when to release, even if the camera briefly loses the hand.
- `SkylineModeTap.cs` recognizes one inward tap from an open palm without repeatedly toggling on a held touch.

## Run the tracking checks

Open this folder as a project in Unity 6.2 (6000.2.2f1). The package manifest installs XR Hands. No headset is needed for the synthetic checks.

```powershell
Unity.exe -batchmode -nographics -quit -projectPath "<project folder>" -executeMethod SkylineTrackingChecks.Run -logFile "tracking-checks.log"
```

Look for `SKYLINE_TRACKING_OK`. The checks replay gesture noise and brief tracking loss at 45, 72, 90 and 120 samples per second. They do not measure headset performance.
