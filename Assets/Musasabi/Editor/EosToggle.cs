using System.Linq; using UnityEditor; using UnityEditor.Build; using UnityEditor.Build.Reporting; using UnityEngine;

namespace Musasabi.EditorTools
{
    /// <summary>
    /// EOS の有効/無効。プラグインは ID が未設定だとビルド自体を止めるため、公式の EOS_DISABLE 定義で切り替える。
    /// 無効のあいだも「ひとりで遊ぶ」と「同じネットワークで遊ぶ」はそのまま使える。
    /// </summary>
    public static class EosToggle
    {
        const string Symbol = "EOS_DISABLE", On = "Musasabi/EOS/有効にする (ID を設定するとき)", Off = "Musasabi/EOS/無効にする";
        public static bool Enabled => !PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone).Split(';').Contains(Symbol);
        [MenuItem(On)] static void Enable() { Set(true); Debug.Log("[EOS] 有効にしました。再コンパイル後にメニュー EOS Plugin > EOS Configuration で ID を入力してください"); }
        [MenuItem(On, true)] static bool CanEnable() => !Enabled;
        [MenuItem(Off)] static void Disable() => Set(false);
        [MenuItem(Off, true)] static bool CanDisable() => Enabled;
        public static void Set(bool enabled)
        {
            var l = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone).Split(';').Where(s => s.Length > 0 && s != Symbol).ToList(); if (!enabled) l.Add(Symbol);
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, string.Join(";", l)); AssetDatabase.SaveAssets();
        }
    }

    /// <summary>
    /// 無効のときは EOS の DLL をビルドに入れない。EOS_DISABLE だけだと描画用 DLL が起動時に自動で読み込まれ、設定が無いため落ちる。
    /// </summary>
    sealed class EosBuildFilter : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report) { foreach (var p in PluginImporter.GetAllImporters()) if (p.assetPath.StartsWith("Packages/com.playeveryware.eos/")) p.SetIncludeInBuildDelegate(_ => EosToggle.Enabled); }
    }
}
