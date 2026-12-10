using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

public static class SkylineBuild
{
    const string ScenePath = "Assets/Scenes/Rooftop.unity";

    static Material MaterialAsset(string name, string shader, Color color)
    {
        string path = "Assets/Resources/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) { m.shader = Shader.Find(shader); EditorUtility.SetDirty(m); return m; }
        m = new Material(Shader.Find(shader));
        m.color = color;
        AssetDatabase.CreateAsset(m,path);
        return m;
    }

    static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var preview = GameObject.CreatePrimitive(type);
        try
        {
            var mesh = preview.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh) throw new Exception("Missing built-in mesh: "+type);
            return mesh;
        }
        finally { UnityEngine.Object.DestroyImmediate(preview); }
    }

    [MenuItem("Skyline/Create rooftop scene")]
    public static void Prepare()
    {
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory("Assets/XR");
        Directory.CreateDirectory("Builds");
        var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VR_Web_Shooter.fbx");
        if (!root || !root.GetComponentsInChildren<Transform>().Any(t=>t.name=="WebOrigin"))
            throw new Exception("Shooter FBX or WebOrigin is missing");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var game = new GameObject("Skyline Web VR").AddComponent<SkylineGame>();
        game.shooterModel = root;
        SkylineMaskImport.Configure(game);
        game.markerMesh = PrimitiveMesh(PrimitiveType.Sphere);
        game.cubeMesh = PrimitiveMesh(PrimitiveType.Cube);
        game.quadMesh = PrimitiveMesh(PrimitiveType.Quad);
        SkylineArmsImport.Configure(game);
        game.metal = MaterialAsset("Graphite","Skyline/City",new Color(.06f,.07f,.09f));
        game.marker = MaterialAsset("HandPoints","Unlit/Color",new Color(.94f,.26f,.13f));
        game.webMaterial = MaterialAsset("WebStrand","Unlit/Color",new Color(.94f,.98f,1f));
        EditorSceneManager.SaveScene(scene,ScenePath);
        EditorBuildSettings.scenes = new[]{new EditorBuildSettingsScene(ScenePath,true)};

        PlayerSettings.bundleVersion = "0.59.0";
        PlayerSettings.runInBackground = true;
        PlayerSettings.productName = "Spider Hand Tracking";
        PlayerSettings.companyName = "Soufian";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.soufian.skylinewebvr");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.Vulkan});
        AssetDatabase.SaveAssets();

        Validate();
    }

    static void Validate()
    {
        SkylineTrackingChecks.Run();
        var thwip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/SkylineWebShot.wav");
        if (!thwip || thwip.samples < 8000 || thwip.length > 2f)
            throw new Exception("The imported web shot sound is missing or not trimmed");
        Debug.Log("SKYLINE_WEB_AUDIO_OK " + thwip.length.ToString("F2") + "s");
        foreach (var clipName in new[]{"SkylineWristAttach", "SkylineWristDetach", "SkylineSilkCatch", "SkylineSilkTension", "SkylinePelletMode", "SkylineSwingMode"})
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/" + clipName + ".wav");
            if (!clip || clip.channels != 1 || clip.length < .15f || clip.length > .95f)
                throw new Exception("Invalid wrist sound: " + clipName);
        }
        var maskOn = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/SkylineMaskOn.wav");
        var maskOff = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/SkylineMaskOff.wav");
        if (!maskOn || !maskOff || maskOn == maskOff || maskOn.channels != 1 || maskOff.channels != 1 ||
            maskOn.length < .25f || maskOff.length < .25f || maskOn.length > 1.1f || maskOff.length > 1.1f)
            throw new Exception("Invalid put-on or take-off mask Foley");
        foreach (var clipName in new[]{"SkylineDroneLock", "SkylineDroneShot", "SkylineDroneHit"})
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/" + clipName + ".wav");
            if (!clip || clip.channels != 1 || clip.length < .2f || clip.length > 1.35f)
                throw new Exception("Invalid drone sound: " + clipName);
        }
        foreach (var clipName in new[]{"SkylineCaseLatch", "SkylineCaseOpen", "SkylineCaseShut"})
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/" + clipName + ".wav");
            if (!clip || clip.channels != 1 || clip.length < .2f || clip.length > 1.4f)
                throw new Exception("Invalid suitcase sound: " + clipName);
        }
        if (!Resources.Load<TextAsset>("SkylineStorm/StormMesh") || !Resources.Load<Texture2D>("SkylineStorm/StormAtlas"))
            throw new Exception("The Storm shooter files are missing");
        SkylineCity.Build();
        Physics.SyncTransforms();
        if (!Physics.Raycast(new Vector3(0,35,0),Vector3.down,out var roof,8f,1<<8) || Mathf.Abs(roof.point.y-32f)>.15f)
            throw new Exception("Spawn roof is not at the expected height");
        if (!Physics.Raycast(new Vector3(0,35,.83f),Vector3.down,out var table,6f) || Mathf.Abs(table.point.y-32.92f)>.08f)
            throw new Exception("Pickup table height is wrong");
        if (!SkylineWeb.FindAnchor(new Vector3(0,33.6f,0),new Vector3(0,.35f,1),35f,out var anchor))
            throw new Exception("No usable web target from the spawn");
        if (!SkylineHands.IsWebPose(.9f,.15f,.2f,.85f,1f,false) ||
            SkylineHands.IsWebPose(.9f,.9f,.9f,.9f,1f,false) ||
            SkylineHands.IsWebPose(.15f,.15f,.15f,.15f,1f,false) ||
            SkylineHands.IsWebPose(.9f,.15f,.2f,.85f,1f,true))
            throw new Exception("Web pose tests failed");
        var gaze = new Vector3(0,.35f,1).normalized;
        if (!SkylineZip.TryPlan(new Vector3(0,33.69f,0),gaze,new Vector3(0,32.06f,0),out var route) ||
            route.Landing.y<roof.point.y+3f || !route.UseApproach ||
            SkylineZip.TryPlan(new Vector3(0,33.69f,0),Vector3.up,new Vector3(0,32.06f,0),out _))
            throw new Exception("Zip planning did not find the first roof or accepted open sky");
        var pinch = new SkylineZip.PinchTrigger();
        if (pinch.Update(true,true,true,.40f)) throw new Exception("Zip fired without a neutral hand");
        pinch.Update(true,false,true,.04f);
        if (pinch.Update(true,true,true,.04f) || !pinch.Update(true,true,true,.13f))
            throw new Exception("Zip pinch timing is wrong");
        pinch.Consume();
        if (pinch.Update(true,true,true,.20f)) throw new Exception("A held pinch fired twice");
        Debug.Log("SKYLINE_ZIP_PLAN_OK spawn roof landing=" + route.Landing);
        Debug.Log("SKYLINE_SMOKE_OK roof=" + roof.point + " table=" + table.point + " anchor=" + anchor);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.OpenScene(ScenePath);
    }

    static void EnableQuest()
    {
        const BuildTargetGroup group = BuildTargetGroup.Android;
        if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,out XRGeneralSettingsPerBuildTarget settings))
        {
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings,"Assets/XR/XRGeneralSettings.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey,settings,true);
        }
        if (!settings.HasSettingsForBuildTarget(group)) settings.CreateDefaultSettingsForBuildTarget(group);
        if (!settings.HasManagerSettingsForBuildTarget(group)) settings.CreateDefaultManagerSettingsForBuildTarget(group);
        var manager = settings.ManagerSettingsForBuildTarget(group);
        const string loader = "UnityEngine.XR.OpenXR.OpenXRLoader";
        if (!manager.activeLoaders.Any(l=>l.GetType().FullName==loader) &&
            !XRPackageMetadataStore.AssignLoader(manager,loader,group))
            throw new Exception("OpenXR loader could not be assigned");
        var general = settings.SettingsForBuildTarget(group);
        general.InitManagerOnStart = true;
        FeatureHelpers.RefreshFeatures(group);
        var config = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        var handTracking = config.GetFeature<UnityEngine.XR.Hands.OpenXR.HandTracking>();
        var quest = config.GetFeature<UnityEngine.XR.OpenXR.Features.MetaQuestSupport.MetaQuestFeature>();
        var touch = config.GetFeature<UnityEngine.XR.OpenXR.Features.Interactions.OculusTouchControllerProfile>();
        var outdatedProfile = config.GetFeature<UnityEngine.XR.OpenXR.Features.Interactions.MicrosoftHandInteraction>();
        if (outdatedProfile)
        {
            outdatedProfile.enabled = false;
            EditorUtility.SetDirty(outdatedProfile);
        }
        foreach (var feature in new UnityEngine.XR.OpenXR.Features.OpenXRFeature[]{handTracking,quest,touch})
        {
            if (!feature) throw new Exception("A required Quest OpenXR feature was not found");
            feature.enabled = true;
            if (!feature.enabled) throw new Exception("Could not enable " + feature.name);
            EditorUtility.SetDirty(feature);
        }
        PlayerSettings.bundleVersion = "0.59.0";
        PlayerSettings.Android.bundleVersionCode = 59;
        Debug.Log("SKYLINE_QUEST_FEATURES: Quest support and XR_EXT_hand_tracking enabled");
        EditorUtility.SetDirty(config);
        EditorUtility.SetDirty(settings);
        EditorUtility.SetDirty(general);
        EditorUtility.SetDirty(manager);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Skyline/Build Quest APK")]
    public static void Quest()
    {
        Prepare();
        EnableQuest();
        Build("Builds/SpiderHandTracking_v59.apk",BuildTarget.Android);
    }

    [MenuItem("Skyline/Build Windows preview")]
    public static void Desktop()
    {
        Prepare();
        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);
        Directory.CreateDirectory("Builds/Windows");
        Build("Builds/Windows/SkylineWebVR.exe",BuildTarget.StandaloneWindows64);
    }

    static void Build(string path, BuildTarget target)
    {
        var result = BuildPipeline.BuildPlayer(new[]{ScenePath},path,target,BuildOptions.None);
        if (result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("Build failed: " + result.summary.result);
        Debug.Log("SKYLINE_BUILD_OK " + path + " " + result.summary.totalSize);
    }
}








