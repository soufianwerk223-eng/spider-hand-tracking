# Spider Hand Tracking game source · v0.59.0

This snapshot contains the Unity gameplay scripts, shaders, build scripts and package requirements. It preserves the play and smoke tests alongside the code. The repository root remains the runnable hand-tracking demo. This folder alone is **not** a complete Unity project or a Quest download; models, textures, audio, generated scenes and APKs are not included.

## What’s in the game

- Movement: independent left and right city webs, one-fist grip and reel, immediate backward-tug boost, charged two-web slingshots, ground launches, palm climbing, web climbing, zip routes, and arm-pump running.
- City: boost rings with aimable anchors on both approaches, after-speed wind streaks, and visible damage without removing the collision surfaces used for swinging.
- Combat: fast retargeting on web shots, separate hits, sparks and mechanical bursts, web and punch combos, rooftop defense, Storm web modes, and the four-legged Atlas encounter.
- Rooftop: playable suit-up sequence, tracked arms, cloth mask, optional First Swing mission, gear case, and the Prototype, Smart and Storm shooters.
- Inventory: hip pouch, removable web-fluid vials and reloads, shoulder backpack, pocket camera, photo assignments and in-game album.
- Comfort: mask fade and gentler punch pull options, with an in-game performance sampler.

## Controls added in v59

| Action | How |
| --- | --- |
| Catch and climb the swing arc | Close a fist after a swing web attaches. Pull the hand backward for a boost without letting go. |
| Two-web slingshot | Attach to two different points, close both fists for about 0.6 seconds, and open either hand to launch. |
| Swing through a ring | Aim through the opening from either side. The preview points to the far attachment. |
| Chain drone hits | Use amber pellets and move your aim to the next drone as soon as the first is defeated. Cover still blocks your shot. |
| Put on or remove the mask | Lift it with both hands and pull it close to your face, then hold briefly. Grip both sides and pull it away to remove it. |

## Verification

Built with Unity 6000.2.2f1. The Windows player smoke run exited successfully. It verified eight rings from both directions, a four-pellet chain across two drones, both hands releasing a midair two-web launch, the immediate pull boost, wind at speed, and deliberate mask fitting and removal. Also passed the existing defense, Atlas, photo, inventory and comfort checks. Android v0.59.0 was built and its arm64 package metadata checked. v59 has not been playtested on the headset.
