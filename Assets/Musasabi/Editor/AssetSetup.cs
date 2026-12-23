using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musasabi.EditorTools
{
    /// <summary>テクスチャ・モデルの取り込み設定とマテリアル作成。何度実行しても同じ結果になる。</summary>
    public static class AssetSetup
    {
        public const string Root = "Assets/Musasabi/";

        [MenuItem("Musasabi/1. 素材の取り込み設定")]
        public static void Run() { Textures(); Materials(); Models(); AssetDatabase.SaveAssets(); Debug.Log("[Musasabi] 素材の設定が完了"); }

        public static void Textures(string prefix = "")
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string f in Directory.GetFiles(Root + "Textures", "*.png"))
                {
                    string p = f.Replace('\\', '/'), n = Path.GetFileNameWithoutExtension(p); var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti || !n.StartsWith(prefix)) continue;
                    bool normal = n.EndsWith("_N"), mask = n.EndsWith("_M") || n == "squirrel_paint", ui = n.StartsWith("ui_"), fx = n.StartsWith("fx_") || n == "clouds", cut = !n.Contains("_A") && !normal && !mask && !ui && !fx;
                    ti.textureType = ui ? TextureImporterType.Sprite : TextureImporterType.Default; if (ui) { ti.spriteImportMode = SpriteImportMode.Single; ti.mipmapEnabled = n == "ui_logo"; }
                    ti.sRGBTexture = !normal && !mask; ti.alphaIsTransparency = !normal && !mask; ti.wrapMode = ui || fx || cut || n.StartsWith("squirrel") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; if (n.StartsWith("vine_leaves")) { ti.wrapModeU = TextureWrapMode.Clamp; ti.wrapModeV = TextureWrapMode.Repeat; }
                    ti.anisoLevel = ui || fx ? 1 : 6; ti.maxTextureSize = 2048; ti.streamingMipmaps = !ui && !fx; if (cut && !normal && n != "squirrel_face") { ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.42f; }
                    var ps = ti.GetPlatformTextureSettings("Standalone"); ps.overridden = true; ps.maxTextureSize = 2048; ps.format = normal ? TextureImporterFormat.BC5 : (n.EndsWith("_A") ? TextureImporterFormat.DXT1 : TextureImporterFormat.BC7); if (n.EndsWith("_A") || cut || mask) ps.format = normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7; ti.SetPlatformTextureSettings(ps); ti.SaveAndReimport();
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
        }

        public static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + n + ".png");
        public static Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/" + n + ".mat");
        public static Material Make(string n, string shader)
        {
            string p = Root + "Materials/" + n + ".mat"; var sh = Shader.Find(shader); if (!sh) throw new System.Exception("シェーダーがない: " + shader); var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); } else m.shader = sh; m.enableInstancing = true; EditorUtility.SetDirty(m); return m;
        }
        static Material Env(string n, string tex, float tile, Color c, float smooth = 1f, float moss = 0f, bool tri = false, float normal = 1f)
        {
            var m = Make(n, "Musasabi/Environment"); m.SetTexture("_BaseMap", Tex(tex + "_A")); m.SetTexture("_NormalMap", Tex(tex + "_N")); m.SetTexture("_MaskMap", Tex(tex + "_M")); m.SetTexture("_MossMap", Tex("moss_A")); m.SetTexture("_MossNormal", Tex("moss_N"));
            m.SetFloat("_Tiling", tile); m.SetColor("_Color", c); m.SetFloat("_SmoothScale", smooth); m.SetFloat("_MossAmount", moss); m.SetFloat("_NormalScale", normal); m.SetFloat("_Triplanar", tri ? 1 : 0); CoreUtils.SetKeyword(m, "_TRIPLANAR", tri); return m;
        }
        static Material Leaf(string n, string tex, Color a, Color b, float wind, float trans, bool push = false, float fadeS = 0, float fadeE = 1)
        {
            var m = Make(n, "Musasabi/Foliage"); m.SetTexture("_BaseMap", Tex(tex)); m.SetTexture("_NormalMap", Tex(tex + "_N")); m.SetColor("_Color", a); m.SetColor("_ColorB", b); m.SetFloat("_Wind", wind); m.SetFloat("_Trans", trans); m.SetFloat("_Push", push ? 1 : 0); m.SetFloat("_FadeStart", fadeS); m.SetFloat("_FadeEnd", fadeE); m.SetFloat("_NearFade", fadeS > 0 ? 1.6f : 10f); return m;
        }
        static Color H(int rgb, float k = 1f) => new Color(((rgb >> 16) & 255) / 255f * k, ((rgb >> 8) & 255) / 255f * k, (rgb & 255) / 255f * k);

        public static void Materials()
        {
            Env("Bark", "bark", 1f, H(0xFFE2C4, 1.18f), 1f, .62f, false, 1.2f); Env("OldWood", "oldwood", 1f, H(0xE9DCC8, .98f), 1.1f, .50f); Env("Rock", "rock", .22f, H(0xF2EDE2, 1.1f), 1f, .70f, true, 1.2f); Env("Moss", "moss", 1f, Color.white); Env("Stump", "stump", 1f, H(0xFFF0D8, 1.08f), 1f); Env("Lamp", "acorn", 1f, H(0xFFD9A0, 1.2f)).SetColor("_Emission", new Color(2.6f, 1.35f, .36f)); Env("Straw", "straw", 1f, H(0xFFEEC8, 1.15f)); Env("Acorn", "acorn", 1f, H(0xFFD9A0, 1.35f), 1.5f); Env("AcornCap", "bark", 1f, H(0xE2B074, 1.15f));
            Env("LilyPad", "lilypad", 1f, H(0xF0FFD8, 1.25f), 1.2f); Env("Vine", "bark", 1f, H(0x9CB45C, 1.2f), 1f, .8f); Env("Mushroom", "oldwood", 1f, H(0xFFF2DC, 1.7f)); Env("MushroomCap", "acorn", .8f, H(0xFF8A5A, 1.9f), 1.6f, 0f); Env("Banner", "straw", .6f, Color.white);
            var t = Make("Terrain", "Musasabi/Terrain"); foreach (var (k, n) in new[] { ("Grass", "grass"), ("Soil", "soil"), ("Cliff", "cliff"), ("Pebble", "pebble") }) foreach (string s in new[] { "A", "N", "M" }) t.SetTexture($"_{k}{s}", Tex($"{n}_{s}"));
            t.SetColor("_GrassTint", H(0xF4FFD0, 1.12f)); t.SetColor("_CliffTint", H(0xFFE6D2, 1.12f)); Make("Water", "Musasabi/Water"); Make("Fall", "Musasabi/Waterfall"); Make("Sky", "Musasabi/Sky"); Make("Clouds", "Musasabi/Cloud").SetTexture("_BaseMap", Tex("clouds"));
            Leaf("Leaves", "leaves_broad", H(0xBFE09C, .95f), H(0xE4E48E, 1.0f), 1.1f, .62f); Leaf("LeavesAutumn", "leaves_autumn", H(0xFFE2A6, 1.05f), H(0xFFB88A, 1.1f), 1.1f, .9f); Leaf("VineLeaf", "vine_leaves", H(0xE2F6B4, 1.1f), H(0xF4F4A0, 1.1f), .8f, .8f); Leaf("Plants", "fern", H(0xD6F0B4, 1.0f), H(0xF2F0B4, 1.05f), .7f, .5f, true, 58, 78); Leaf("Grass", "grassblades", H(0xB4D88A, .92f), H(0xDDE08C, .96f), 1f, .48f, true, 38, 62); Leaf("Bush", "leaves_broad", H(0xCBE89A), H(0xEBEB90, 1.1f), .7f, .8f);
            var f = Make("Sq_Fur", "Musasabi/Character"); f.SetTexture("_PaintMap", Tex("squirrel_paint")); f.SetTexture("_BaseMap", Tex("fur_A")); f.SetTexture("_NormalMap", Tex("fur_N")); f.SetTexture("_MaskMap", Tex("fur_M")); f.SetFloat("_FurAmount", .32f); f.SetFloat("_Trans", 1.1f); f.SetColor("_ShadeTint", new Color(.84f, .72f, .84f)); f.SetFloat("_Cull", 0);
            var s2 = Make("Sq_Scarf", "Musasabi/Character"); s2.SetColor("_ShadeTint", new Color(.80f, .70f, .80f)); s2.SetTexture("_PaintMap", Texture2D.blackTexture); s2.SetTexture("_BaseMap", Tex("straw_A")); s2.SetTexture("_NormalMap", Tex("straw_N")); s2.SetTexture("_MaskMap", Tex("straw_M")); s2.SetFloat("_FurAmount", .06f); s2.SetColor("_Color", Palette.Team[0]); s2.SetFloat("_Cull", 0);
            var fc = Make("Sq_Face", "Musasabi/Face"); fc.SetTexture("_BaseMap", Tex("squirrel_face")); if (fc.HasColor("_ShadeTint")) fc.SetColor("_ShadeTint", new Color(.84f, .72f, .84f));
            for (int i = 0; i < 4; i++) { var b = Make("Banner" + i, "Musasabi/Foliage"); b.SetTexture("_BaseMap", Texture2D.whiteTexture); b.SetTexture("_NormalMap", Tex("straw_N")); b.SetColor("_Color", Palette.Team[i]); b.SetColor("_ColorB", Palette.Team[i]); b.SetFloat("_Wind", 1.6f); b.SetFloat("_Trans", .7f); }
        }

        public static void Models()
        {
            var mats = new Dictionary<string, string> { ["Fur"] = "Sq_Fur", ["Face"] = "Sq_Face", ["Scarf"] = "Sq_Scarf" };
            foreach (string f in Directory.GetFiles(Root + "Models", "*.fbx"))
            {
                string p = f.Replace('\\', '/'), n = Path.GetFileNameWithoutExtension(p); var mi = (ModelImporter)AssetImporter.GetAtPath(p); bool sq = n == "Squirrel";
                mi.bakeAxisConversion = false; mi.useFileScale = true; mi.globalScale = 1f; mi.importNormals = ModelImporterNormals.Import; mi.importTangents = n is "Terrain" or "Water" or "Waterfall" ? ModelImporterTangents.None : ModelImporterTangents.CalculateMikk; mi.importAnimation = false; mi.importCameras = mi.importLights = false; mi.animationType = sq ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None; if (sq) { mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar; mi.optimizeGameObjects = false; mi.maxBonesPerVertex = 4; }
                mi.isReadable = n is "Terrain" or "GiantTree" or "GrassTuft" || n.StartsWith("Rock") || n.StartsWith("RootArch") || n is "Log" or "ResultStage" or "CaveRoof" or "Nest" or "LilyPadL" or "LilyPadM" or "TallPad" or "Mushroom"; mi.meshCompression = ModelImporterMeshCompression.Off; mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var id in mi.GetExternalObjectMap().Keys.ToList()) mi.RemoveRemap(id);
                foreach (var m in Directory.GetFiles(Root + "Materials", "*.mat")) { string mn = Path.GetFileNameWithoutExtension(m); if (!mn.StartsWith("Sq_")) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mn), Mat(mn)); } if (sq) foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), Mat(kv.Value));
                mi.SaveAndReimport();
            }
        }
    }
}
