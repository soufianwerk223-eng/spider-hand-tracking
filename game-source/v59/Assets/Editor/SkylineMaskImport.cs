using UnityEditor;
using UnityEngine;

static class SkylineMaskImport
{
    const string Folder = "Assets/SpiderMask/";

    public static void Configure(SkylineGame game)
    {
        AssetDatabase.Refresh();
        game.clothMaskData = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder+"ClothMask.bytes");
        game.clothMaskStand = AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"MaskStand.fbx");
        if (!game.clothMaskData || !game.clothMaskStand)
            throw new System.Exception("The cloth mask or display stand could not be imported");
        game.clothMaskFabric = SetMaterial("ClothMaskFabric","Skyline/Cloth Mask",new Color(.82f,.78f,.78f),0);
        game.clothMaskFabric.SetTexture("_MainTex",Texture("ClothMask_Albedo",false,2048));
        game.clothMaskFabric.SetTexture("_BumpMap",Texture("ClothMask_Normal",true,1024));
        game.clothMaskFrame = SetMaterial("ClothMaskFrame","Standard",new Color(.045f,.047f,.062f),.42f);
        game.clothMaskLens = SetMaterial("ClothMaskLens","Standard",new Color(1f,.96f,.85f),.62f);
        game.clothMaskLens.SetTexture("_MainTex",Texture("ClothMask_Lens",false,512));
        game.clothMaskLens.SetFloat("_Metallic",.3f);
        foreach (var m in new[]{game.clothMaskFabric,game.clothMaskFrame,game.clothMaskLens})
            EditorUtility.SetDirty(m);
        var data = new SkylineClothData(game.clothMaskData.bytes);
        Debug.Log("SKYLINE_CLOTH_ASSET_OK " + data.Rest.Length + " cloth vertices on " + data.CageCount + " simulated points");
    }

    static Material SetMaterial(string name,string shader,Color color,float smoothness)
    {
        string path = Folder+name+".mat";
        var s = Shader.Find(shader);
        if (!s) throw new System.Exception("Missing mask shader " + shader);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(s); AssetDatabase.CreateAsset(m,path); }
        m.shader = s;
        m.color = color;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness",smoothness);
        return m;
    }

    static Texture2D Texture(string name,bool normal,int size)
    {
        string path = Folder+name+".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new System.Exception("Missing mask texture " + name);
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.maxTextureSize != size || importer.anisoLevel != 4)
        {
            importer.textureType = type;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = !normal;
            importer.wrapMode = name.EndsWith("Lens") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.maxTextureSize = size;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
