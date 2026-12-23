using System; using System.Linq; using System.Reflection; using UnityEditor; using UnityEditor.Audio; using UnityEngine; using UnityEngine.Audio;

namespace Musasabi.EditorTools
{
    /// <summary>音の取り込み設定とミキサーの作成。ミキサーはエディタの公開 API に作成手段がないため、内部 API を反射で呼ぶ。</summary>
    public static class AudioSetup
    {
        const string Dir = "Assets/Musasabi/Audio", MixerPath = Dir + "/Main.mixer";
        [MenuItem("Musasabi/4. 音の取り込み設定")]
        public static void Run() { Import(); Mixer(); AssetDatabase.SaveAssets(); }

        public static void Import()
        {
            foreach (var g in AssetDatabase.FindAssets("t:AudioClip", new[] { Dir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var i = (AudioImporter)AssetImporter.GetAtPath(p); var n = System.IO.Path.GetFileNameWithoutExtension(p); var s = i.defaultSampleSettings; bool bgm = n.StartsWith("bgm_"), loop = n.StartsWith("loop_");
                // 曲: ストリーミング / 環境ループ: 圧縮したままメモリへ / 効果音: 遅れなく鳴るよう展開しておく
                s.loadType = bgm ? AudioClipLoadType.Streaming : loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad; s.compressionFormat = bgm || loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM; s.quality = bgm ? .75f : .6f; s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = !bgm;
                i.loadInBackground = bgm; i.defaultSampleSettings = s; i.SaveAndReimport();
            }
        }

        static object Call(object o, string m, params object[] a)
        {
            var t = o as Type ?? o.GetType(); var f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var mi = t.GetMethods(f).FirstOrDefault(x => x.Name == m && x.GetParameters().Length == a.Length && x.GetParameters().Zip(a, (q, v) => v == null || q.ParameterType.IsInstanceOfType(v)).All(b => b)); if (mi == null) throw new MissingMethodException(t.Name, m); return mi.Invoke(o is Type ? null : o, a);
        }
        static object Get(object o, string p) => o.GetType().GetProperty(p, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        static void Set(object o, string p, object v) => o.GetType().GetProperty(p, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, v);

        public static AudioMixer Mixer()
        {
            var old = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath); if (old) return old;
            var asm = typeof(Editor).Assembly; var ct = asm.GetType("UnityEditor.Audio.AudioMixerController"); var mx = Call(ct, "CreateMixerControllerAtPath", MixerPath); var master = Get(mx, "masterGroup");
            object Group(string n, float db) { var g = Call(mx, "CreateNewGroup", n, false); Call(mx, "AddChildToParent", g, master); var guid = Call(g, "GetGUIDForVolume"); var snap = Get(mx, "TargetSnapshot"); Call(g, "SetValueForVolume", mx, snap, db); return g; }
            var music = Group("Music", 0); var sfx = Group("SFX", 0); var amb = Group("Ambience", 0); var ui = Group("UI", 0);
            // 環境音と UI も「効果音」の音量に従わせるため、SFX の子にする
            var kids = ((Array)Get(sfx, "children")).Cast<object>().ToList(); var mk = ((Array)Get(master, "children")).Cast<object>().Where(x => x != amb && x != ui).ToArray(); var gt = master.GetType(); Array Arr(object[] a) { var r = Array.CreateInstance(gt, a.Length); a.CopyTo(r, 0); return r; }
            Set(master, "children", Arr(mk)); Set(sfx, "children", Arr(new[] { amb, ui }));
            // 表示用のビュー: 全グループをミキサー窓に出す
            var vt = asm.GetType("UnityEditor.Audio.MixerGroupView"); var view = Activator.CreateInstance(vt); vt.GetField("name").SetValue(view, "View"); vt.GetField("guids").SetValue(view, new[] { master, music, sfx, amb, ui }.Select(x => (GUID)Get(x, "groupID")).ToArray()); var views = Array.CreateInstance(vt, 1); views.SetValue(view, 0); Set(mx, "views", views); Set(mx, "currentViewIndex", 0);
            Expose(mx, music, "MusicVol"); Expose(mx, sfx, "SFXVol"); EditorUtility.SetDirty((UnityEngine.Object)mx); AssetDatabase.SaveAssets(); AssetDatabase.ImportAsset(MixerPath); return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }
        static void Expose(object mx, object group, string name)
        {
            var asm = typeof(Editor).Assembly; var guid = Call(group, "GetGUIDForVolume"); var path = Activator.CreateInstance(asm.GetType("UnityEditor.Audio.AudioGroupParameterPath"), group, guid); Call(mx, "AddExposedParameter", path);
            var ps = (Array)Get(mx, "exposedParameters"); for (int i = 0; i < ps.Length; i++) { var e = ps.GetValue(i); var gf = e.GetType().GetField("guid"); if (gf.GetValue(e).Equals(guid)) { e.GetType().GetField("name").SetValue(e, name); ps.SetValue(e, i); } } Set(mx, "exposedParameters", ps);
        }
    }
}
