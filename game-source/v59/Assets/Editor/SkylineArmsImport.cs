using System;
using UnityEditor;
using UnityEngine;

static class SkylineArmsImport
{
    const string Folder = "Assets/ClaudeTrackedArms/";
    static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Little" };

    public static void Configure(SkylineGame game)
    {
        AssetDatabase.Refresh();
        var cloth = MaterialFor("ClaudeArmCloth",Color.white,.29f);
        cloth.SetTexture("_MainTex",Texture("ArmAlbedo",false,2048));
        cloth.SetTexture("_BumpMap",Texture("ArmNormal",true,1024));
        cloth.SetFloat("_BumpScale",.8f);
        cloth.EnableKeyword("_NORMALMAP");
        var web = MaterialFor("ClaudeArmWeb",new Color(.095f,.035f,.055f),.31f);
        EditorUtility.SetDirty(cloth);
        EditorUtility.SetDirty(web);
        game.leftGlove = CreateArm("L",cloth,web);
        game.rightGlove = CreateArm("R",cloth,web);
        AssetDatabase.SaveAssets();
    }

    static Material MaterialFor(string name,Color color,float smoothness)
    {
        string path = Folder+name+".mat";
        var shader = Shader.Find("Standard");
        if (!shader) throw new InvalidOperationException("Arm cloth shader is unavailable");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material,path);
        }
        material.shader = shader;
        material.color = color;
        material.SetFloat("_Glossiness",smoothness);
        return material;
    }

    static Texture2D Texture(string name,bool normal,int size)
    {
        string path = Folder+name+".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Missing arm texture "+name);
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        var android = importer.GetPlatformTextureSettings("Android");
        var format = normal ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_8x8;
        if (importer.textureType != type || importer.maxTextureSize != size ||
            importer.wrapMode != TextureWrapMode.Clamp || importer.anisoLevel != 4 ||
            !importer.mipmapEnabled || !android.overridden || android.format != format ||
            android.maxTextureSize != size)
        {
            importer.textureType = type;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = !normal;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = size;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = format;
            android.compressionQuality = 75;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static GameObject CreateArm(string side,Material cloth,Material web)
    {
        string modelPath = Folder+"ClaudeArm_"+side+".fbx";
        var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (!importer) throw new InvalidOperationException("Missing tracked arm "+side);
        if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation ||
            importer.optimizeGameObjects || importer.importTangents != ModelImporterTangents.CalculateMikk)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.optimizeGameObjects = false;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var preview = UnityEngine.Object.Instantiate(model);
        preview.name = "ClaudeTrackedArm_"+side;
        try
        {
            var bones = preview.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => Array.Find(bones,x => x.name == name) ??
                throw new InvalidOperationException("Tracked arm "+side+" is missing "+name);
            var upper = Find("UpperArm");
            var fore = Find("Forearm");
            var wrist = Find("Wrist");
            Find("ShooterMount");
            foreach (var digit in Digits)
                for (int j=1;j<=3;j++) Find(digit+".0"+j);
            float length = Vector3.Distance(wrist.position,upper.position);
            float palm = Vector3.Distance(Find("Index.01").position,Find("Little.01").position);
            if (fore.parent != upper || wrist.parent != fore || length < .50f || length > .60f ||
                palm < .055f || palm > .075f)
                throw new InvalidOperationException("Tracked arm scale or chain is invalid: "+length+" / "+palm);
            int triangles = 0, clothCount = 0, webCount = 0;
            foreach (var skin in preview.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool isWeb = skin.name.StartsWith("RaisedWeb",StringComparison.Ordinal);
                if (isWeb) webCount++;
                else clothCount++;
                skin.sharedMaterial = isWeb ? web : cloth;
                skin.quality = SkinQuality.Bone4;
                long count = 0;
                for (int sub=0;sub<skin.sharedMesh.subMeshCount;sub++) count += skin.sharedMesh.GetIndexCount(sub)/3;
                triangles += (int)count;
                if (!isWeb) VerifyDeform(skin,Find("Middle.02"),Find("Middle.03"));
            }
            if (clothCount != 1 || webCount != 1 || triangles < 9000 || triangles > 11200)
                throw new InvalidOperationException("Unexpected tracked arm renderer or triangle budget "+triangles);
            var prefab = PrefabUtility.SaveAsPrefabAsset(preview,Folder+preview.name+".prefab");
            if (!prefab) throw new InvalidOperationException("Could not save tracked arm "+side);
            Debug.Log("SKYLINE_CLAUDE_ARM_OK "+side+" "+triangles+" triangles, 18 weighted joints and verified bend");
            return prefab;
        }
        finally { UnityEngine.Object.DestroyImmediate(preview); }
    }

    static void VerifyDeform(SkinnedMeshRenderer skin,Transform finger,Transform distal)
    {
        var before = new Mesh();
        var after = new Mesh();
        var rest = finger.localRotation;
        try
        {
            skin.BakeMesh(before);
            Vector3 direction = distal.position-finger.position;
            Vector3 axis = Vector3.Cross(direction,Vector3.up).normalized;
            if (axis.sqrMagnitude < .5f) axis = Vector3.Cross(direction,Vector3.forward).normalized;
            finger.rotation = Quaternion.AngleAxis(60f,axis)*finger.rotation;
            skin.BakeMesh(after);
            var a = before.vertices;
            var b = after.vertices;
            float moved = 0f;
            for (int i=0;i<a.Length;i++) moved = Mathf.Max(moved,(a[i]-b[i]).sqrMagnitude);
            if (moved < .00010f || moved > .015f)
                throw new InvalidOperationException("Tracked arm cloth did not flex correctly: "+Mathf.Sqrt(moved));
        }
        finally
        {
            finger.localRotation = rest;
            UnityEngine.Object.DestroyImmediate(before);
            UnityEngine.Object.DestroyImmediate(after);
        }
    }
}
