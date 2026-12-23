using System.IO; using System.Linq; using UnityEditor; using UnityEditor.Build; using UnityEditor.Build.Reporting; using UnityEngine;

namespace Musasabi.EditorTools
{
    /// <summary>Windows 版の書き出し。製品版は IL2CPP が無くても作れるよう Mono を使う。</summary>
    public static class BuildTools
    {
        [MenuItem("Musasabi/9. Windows ビルド (製品)")] static void Release() => Debug.Log(Build(false));
        [MenuItem("Musasabi/9. Windows ビルド (開発・検証用)")] static void Dev() => Debug.Log(Build(true));
        public static string Build(bool dev)
        {
            PlayerSettings.productName = "Musasabi"; PlayerSettings.companyName = "Musasabi"; PlayerSettings.bundleVersion = "0.1.0"; PlayerSettings.runInBackground = true; PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow; PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080; PlayerSettings.resizableWindow = true; PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Musasabi/Textures/app_icon.png"); if (icon) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            // ★変更: 書き出し先をリポジトリ内の Builds/ にした（git には入らない）
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/" + (dev ? "Dev" : "Release"))); Directory.CreateDirectory(dir);
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(), locationPathName = Path.Combine(dir, "Musasabi.exe"), target = BuildTarget.StandaloneWindows64, options = dev ? BuildOptions.Development : BuildOptions.None });
            var e = string.Join("\n", r.steps.SelectMany(s => s.messages).Where(m => m.type == LogType.Error || m.type == LogType.Exception).Select(m => m.content).Take(8));
            return $"{r.summary.result} {r.summary.totalSize / 1048576} MB {r.summary.totalTime.TotalSeconds:0}s errors={r.summary.totalErrors} {dir}\n{e}";
        }
    }
}
