# Spider Hand Tracking

Een VR-prototype voor de Quest 3S. Maak het webgebaar om tussen gebouwen te slingeren of zet je handpalmen tegen een muur om omhoog te klimmen. Tik met je open hand tegen je pols om van slingerweb naar webprojectiel te wisselen.

In de hoofdmap staat de demo voor handtracking. De [momentopname van de gamecode](game-source/v59/README.md) laat ook het slingeren, de drones en het aantrekken van je uitrusting zien. Er zit geen installeerbare Quest-versie bij.

## Waar staat wat?

- `SkylineHands.cs` leest de vingergewrichten en herkent de gebaren.
- `SkylineGesture.cs` houdt bij hoe lang je het webgebaar vasthoudt en wanneer je weer loslaat.
- `SkylineModeTap.cs` herkent één bewuste tik op je pols. Je hand laten liggen wisselt de stand niet opnieuw.

## Handtracking testen

Open de hoofdmap in Unity 6.2 (6000.2.2f1). Voor deze tests heb je geen headset nodig.

```powershell
Unity.exe -batchmode -nographics -quit -projectPath "<project folder>" -executeMethod SkylineTrackingChecks.Run -logFile "tracking-checks.log"
```

Zoek in het logbestand naar `SKYLINE_TRACKING_OK`. De tests spelen gebaren en korte trackingonderbrekingen na met 45, 72, 90 en 120 metingen per seconde. Ze meten niet hoe snel het spel draait op de headset.
