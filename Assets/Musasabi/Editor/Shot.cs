using System.IO;
using UnityEditor;
using UnityEngine;

namespace Musasabi.EditorTools
{
    /// <summary>検証用: 指定した場所からゲームカメラの設定で撮影する。</summary>
    public static class Shot
    {
        public static string Take(string file, Vector3 pos, Vector3 look, float fov = 58f, int w = 1280, int h = 720)
        {
            var src = Camera.main; var g = new GameObject("ShotCam"); var c = g.AddComponent<Camera>(); c.CopyFrom(src); var a = g.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); a.renderPostProcessing = true; a.requiresDepthTexture = true; a.requiresColorTexture = true; a.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            g.transform.position = pos; g.transform.LookAt(look); c.fieldOfView = fov; var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); c.targetTexture = rt; c.aspect = (float)w / h; c.Render(); c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes("Screenshots/" + file + ".png", t.EncodeToPNG()); c.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(t); Object.DestroyImmediate(g); return file;
        }
        public static string Set(string prefix)
        {
            Take(prefix + "1", new Vector3(-40, 14, -165), new Vector3(0, 38, 42)); Take(prefix + "2", new Vector3(-16, 18.2f, -44), new Vector3(20, 14, -110)); Take(prefix + "3", new Vector3(30, 40, 170), new Vector3(0, 26, 303)); Take(prefix + "4", new Vector3(-190, 95, -210), new Vector3(20, 20, 40)); return "ok";
        }
    }
}
