using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.SinglePlayer;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.VFX;

namespace Musasabi.EditorTools
{
    /// <summary>光・空・カメラ・ネットワーク・試合進行・UI など、地形以外のシーンの中身を組む。</summary>
    public static class SceneBuilder
    {
        const string Root = "Assets/Musasabi/";
        static T Load<T>(string p) where T : Object => AssetDatabase.LoadAssetAtPath<T>(Root + p);
        static void Save(Object o, string path) { var old = AssetDatabase.LoadMainAssetAtPath(path); if (old && old.GetType() == o.GetType()) { EditorUtility.CopySerialized(o, old); EditorUtility.SetDirty(old); } else AssetDatabase.CreateAsset(o, path); }

        public static void Build()
        {
            RenderSettingsAsset(); var acorn = AcornPrefab(); var sq = SquirrelPrefab(); Light(); var cam = Cam(); Net(sq, acorn); Beacons(); Fx(); Audio(); UiBuilder.Build(cam);
        }

        // ------------------------------------------------------------ 描画設定
        [MenuItem("Musasabi/描画設定だけ更新")]
        public static void RenderSettingsAsset()
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset"); var so = new SerializedObject(rp); void I(string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; } void F(string n, float v) { var p = so.FindProperty(n); if (p != null) p.floatValue = v; } void B(string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; }
            F("m_ShadowDistance", 135); I("m_ShadowCascadeCount", 4); so.FindProperty("m_Cascade4Split").vector3Value = new Vector3(.09f, .24f, .52f); I("m_MainLightShadowmapResolution", 2048); F("m_ShadowDepthBias", 1.0f); F("m_ShadowNormalBias", .6f); B("m_RequireDepthTexture", true); B("m_RequireOpaqueTexture", true); I("m_MSAA", 1); I("m_GPUResidentDrawerMode", 0); I("m_ColorGradingMode", 1); so.ApplyModifiedPropertiesWithoutUndo();
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset"); if (!rd.rendererFeatures.Any(f => f is SpeedFxFeature)) { var f = ScriptableObject.CreateInstance<SpeedFxFeature>(); f.name = "Musasabi Speed FX"; f.Shader = Shader.Find("Hidden/Musasabi/SpeedFx"); AssetDatabase.AddObjectToAsset(f, rd); rd.rendererFeatures.Add(f); rd.SetDirty(); EditorUtility.SetDirty(rd); var s2 = new SerializedObject(rd); s2.Update(); var m = typeof(ScriptableRendererData).GetMethod("ValidateRendererFeatures", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); m?.Invoke(rd, null); }
            else foreach (var f in rd.rendererFeatures.OfType<SpeedFxFeature>()) { f.Shader = Shader.Find("Hidden/Musasabi/SpeedFx"); EditorUtility.SetDirty(f); }
            QualitySettings.renderPipeline = rp; GraphicsSettings.defaultRenderPipeline = rp; QualitySettings.lodBias = 1.6f; QualitySettings.vSyncCount = 1; QualitySettings.shadows = UnityEngine.ShadowQuality.All; AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------ プレハブ
        static Mesh Quad() { var g = GameObject.CreatePrimitive(PrimitiveType.Quad); var m = g.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(g); return m; }
        static GameObject AcornPrefab()
        {
            var g = new GameObject("Acorn"); var m = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Models/Acorn.fbx"), g.transform); m.transform.localScale = Vector3.one * .62f; m.transform.localRotation = Quaternion.Euler(14, 0, 9); var q = new GameObject("Glint"); q.transform.SetParent(g.transform, false); q.AddComponent<MeshFilter>().sharedMesh = Quad(); var r = q.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            var mat = AssetSetup.Make("Glint", "Musasabi/Glow"); mat.SetFloat("_Mode", 1); mat.SetFloat("_Size", .8f); mat.SetColor("_Color", new Color(1.5f, 1.15f, .45f, .95f)); r.sharedMaterial = mat; var p = PrefabUtility.SaveAsPrefabAsset(g, Root + "Prefabs/Acorn.prefab"); Object.DestroyImmediate(g); return p;
        }
        static GameObject SquirrelPrefab()
        {
            var g = new GameObject("Squirrel"); g.layer = LayerMask.NameToLayer("Squirrel"); g.AddComponent<NetworkObject>(); var nt = g.AddComponent<NetworkTransform>(); nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner; nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false; nt.Interpolate = true; nt.UseQuaternionSynchronization = true; nt.PositionThreshold = .02f; nt.RotAngleThreshold = .8f;
            var motor = g.AddComponent<SquirrelMotor>(); string tp = Root + "Settings/MotorTuning.asset"; var tun = AssetDatabase.LoadAssetAtPath<MotorTuning>(tp); if (!tun) { tun = ScriptableObject.CreateInstance<MotorTuning>(); AssetDatabase.CreateAsset(tun, tp); } motor.Tuning = tun;
            var vis = new GameObject("Visual"); vis.layer = g.layer; vis.transform.SetParent(g.transform, false); var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Models/Squirrel.fbx"), vis.transform); model.transform.localPosition = new Vector3(0, -.55f, 0); model.transform.localScale = Vector3.one * 1.35f; foreach (var t in model.GetComponentsInChildren<Transform>()) t.gameObject.layer = g.layer;
            var v = g.AddComponent<SquirrelVisual>(); v.Model = model.transform; v.Skin = model.GetComponentInChildren<SkinnedMeshRenderer>(); v.Skin.updateWhenOffscreen = true; v.Skin.sharedMaterials = v.Skin.sharedMaterials.Select(m => m && m.name.Contains("Face") ? AssetSetup.Mat("Sq_Face") : m && m.name.Contains("Scarf") ? AssetSetup.Mat("Sq_Scarf") : AssetSetup.Mat("Sq_Fur")).ToArray();
            // 背中に積むどんぐり(最大8個)
            var chest = model.GetComponentsInChildren<Transform>().First(t => t.name == "Chest"); var slots = new List<Transform>(); var acorn = Load<GameObject>("Models/Acorn.fbx"); Vector3[] at = { new Vector3(-.10f, .30f, -.06f), new Vector3(.10f, .30f, -.06f), new Vector3(0, .30f, -.20f), new Vector3(-.17f, .28f, -.22f), new Vector3(.17f, .28f, -.22f), new Vector3(-.06f, .44f, -.12f), new Vector3(.07f, .44f, -.16f), new Vector3(0, .56f, -.13f) };
            var back = new GameObject("Carry"); back.transform.SetParent(chest, false); back.transform.position = chest.position; back.transform.rotation = g.transform.rotation; for (int i = 0; i < 8; i++) { var a = (GameObject)PrefabUtility.InstantiatePrefab(acorn, back.transform); a.transform.position = chest.position + at[i]; a.transform.rotation = Quaternion.Euler(i * 23 - 60, i * 71, i * 31 - 80); a.transform.localScale *= .23f / 1.0f; foreach (var t in a.GetComponentsInChildren<Transform>()) t.gameObject.layer = g.layer; slots.Add(a.transform); }
            v.CarrySlots = slots.ToArray(); var s = g.AddComponent<Squirrel>(); s.Motor = motor; s.Visual = v; var p = PrefabUtility.SaveAsPrefabAsset(g, Root + "Prefabs/Squirrel.prefab"); Object.DestroyImmediate(g); return p;
        }

        // ------------------------------------------------------------ 光と空
        static void Light()
        {
            var root = new GameObject("Sky").transform; var l = new GameObject("Sun").AddComponent<Light>(); l.transform.SetParent(root); l.type = LightType.Directional; l.shadows = LightShadows.Soft; l.intensity = 2; RenderSettings.sun = l; RenderSettings.skybox = AssetSetup.Mat("Sky"); RenderSettings.fog = false; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.5f, .55f, .55f); RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.reflectionIntensity = 0;
            var sky = root.gameObject.AddComponent<SkyDirector>(); sky.Sun = l; var cl = new GameObject("Clouds"); cl.transform.SetParent(root); sky.Clouds = cl.transform; cl.AddComponent<MeshFilter>().sharedMesh = CloudMesh(); var r = cl.AddComponent<MeshRenderer>(); r.sharedMaterial = AssetSetup.Mat("Clouds"); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }
        static Mesh CloudMesh()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>(); var rnd = new System.Random(5); float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            for (int i = 0; i < 30; i++)
            {
                float a = (i + R(-.35f, .35f)) / 30f * 360f, d = R(1100, 1700), h = i % 3 == 0 ? R(420, 760) : R(110, 330), w = R(330, 640) * (d / 1300f), ht = w * R(.44f, .58f); Vector3 o = Quaternion.Euler(0, a, 0) * new Vector3(0, 0, d) + Vector3.up * h, rt = Quaternion.Euler(0, a, 0) * Vector3.right, f = (-o).normalized, up = Vector3.Cross(f, rt).normalized; if (up.y < 0) up = -up; int k = rnd.Next(4), b = v.Count; float u0 = (k % 2) * .5f, v0 = (k / 2) * .5f; float fl = rnd.Next(2);
                foreach (var (x, y) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }) { v.Add(o + rt * (x * w / 2) + up * (y * ht / 2)); float ux = fl > 0 ? 1 - (x + 1) / 2 : (x + 1) / 2; uv.Add(new Vector2(u0 + Mathf.Lerp(.004f, .496f, ux), v0 + Mathf.Lerp(.004f, .496f, (y + 1) / 2))); c.Add(new Color(1, 1, 1, i % 3 == 0 ? .75f : 1f)); }
                t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            var m = new Mesh { name = "Clouds" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); Save(m, Root + "Models/Clouds.asset"); return Load<Mesh>("Models/Clouds.asset");
        }

        // ------------------------------------------------------------ カメラと画面効果
        static Camera Cam()
        {
            var g = new GameObject("Main Camera") { tag = "MainCamera" }; var c = g.AddComponent<Camera>(); c.nearClipPlane = .15f; c.farClipPlane = 2600; c.allowHDR = true; g.AddComponent<AudioListener>(); var d = g.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = true; d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; d.antialiasingQuality = AntialiasingQuality.Medium; d.requiresDepthTexture = true; d.requiresColorTexture = true; g.AddComponent<ChaseCamera>().Cam = c; g.transform.position = new Vector3(-60, 40, -150); g.transform.LookAt(new Vector3(0, 45, 42)); g.AddComponent<Rumble>();
            var vg = new GameObject("PostFX"); var v = vg.AddComponent<Volume>(); v.isGlobal = true; v.priority = 10; string pp = Root + "Settings/PostFX.asset"; AssetDatabase.DeleteAsset(pp); var p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, pp); T Add<T>() where T : VolumeComponent { var x = p.Add<T>(true); AssetDatabase.AddObjectToAsset(x, p); return x; }
            var b = Add<Bloom>(); b.threshold.value = .95f; b.intensity.value = .55f; b.scatter.value = .66f; b.tint.value = new Color(1, .97f, .9f); var tm = Add<Tonemapping>(); tm.mode.value = TonemappingMode.Neutral; var ca = Add<ColorAdjustments>(); ca.saturation.value = 12; ca.contrast.value = 9; ca.postExposure.value = .06f; var dof = Add<DepthOfField>(); dof.mode.value = DepthOfFieldMode.Gaussian; dof.gaussianStart.value = 95; dof.gaussianEnd.value = 330; dof.gaussianMaxRadius.value = .85f; dof.highQualitySampling.value = false; var vi = Add<Vignette>(); vi.intensity.value = .17f; vi.smoothness.value = .5f; vi.color.value = new Color(.10f, .16f, .22f); var cha = Add<ChromaticAberration>(); cha.intensity.value = 0;
            EditorUtility.SetDirty(p); AssetDatabase.SaveAssets(); v.sharedProfile = p; vg.AddComponent<PostDriver>().Volume = v; return c;
        }

        // ------------------------------------------------------------ ネットワークと試合
        static void Net(GameObject sq, GameObject acorn)
        {
            var g = new GameObject("NetworkManager"); var nm = g.AddComponent<NetworkManager>(); var utp = g.AddComponent<UnityTransport>(); var sp = g.AddComponent<SinglePlayerTransport>(); nm.NetworkConfig = new NetworkConfig { NetworkTransport = sp, ConnectionApproval = true, TickRate = 30, EnableSceneManagement = true, ClientConnectionBufferTimeout = 15 };
            string lp = Root + "Settings/NetworkPrefabs.asset"; var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(lp); if (!list) { list = ScriptableObject.CreateInstance<NetworkPrefabsList>(); AssetDatabase.CreateAsset(list, lp); } if (!list.Contains(sq)) list.Add(new NetworkPrefab { Prefab = sq }); EditorUtility.SetDirty(list); nm.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { list };
            var s = new GameObject("Session").AddComponent<Session>(); s.Net = nm; s.Single = sp; s.Direct = utp;
            var m = new GameObject("Match"); m.AddComponent<NetworkObject>(); m.AddComponent<MatchManager>().SquirrelPrefab = sq; m.AddComponent<AcornField>().AcornPrefab = acorn; new GameObject("Director").AddComponent<MatchDirector>();
        }

        static void Beacons()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); for (int i = 0; i <= 24; i++) { float a = i / 24f * Mathf.PI * 2; Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); for (int j = 0; j < 2; j++) { v.Add(d + Vector3.up * j); n.Add(d); uv.Add(new Vector2(i / 24f, j)); } if (i < 24) { int b = i * 2; t.AddRange(new[] { b, b + 1, b + 3, b, b + 3, b + 2 }); } }
            var m = new Mesh { name = "Pillar" }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); Save(m, Root + "Models/Pillar.asset"); var mesh = Load<Mesh>("Models/Pillar.asset"); var mat = AssetSetup.Make("Pillar", "Musasabi/Glow"); mat.SetFloat("_Mode", 0);
            foreach (var b in Object.FindObjectsByType<NestBeacon>()) { var o = new GameObject("Pillar"); o.transform.SetParent(b.transform, false); o.transform.localScale = new Vector3(3.4f, 150, 3.4f); o.AddComponent<MeshFilter>().sharedMesh = mesh; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; b.Pillar = r; r.enabled = false; }
        }

        // ------------------------------------------------------------ VFX と音
        static VisualEffect Vfx(string asset, Transform parent) { var a = Load<VisualEffectAsset>("VFX/" + asset + ".vfx"); if (!a) return null; var g = new GameObject(asset); g.transform.SetParent(parent, false); var v = g.AddComponent<VisualEffect>(); v.visualEffectAsset = a; var r = g.GetComponent<VFXRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; return v; }
        static void Fx()
        {
            var g = new GameObject("FxHub"); var h = g.AddComponent<FxHub>(); h.Bursts = System.Enum.GetNames(typeof(Fx)).Select(n => Vfx("Fx_" + n, g.transform)).ToArray(); h.Rain = Vfx("Amb_Rain", g.transform); h.SpeedStreaks = Vfx("Amb_Speed", g.transform); h.Leaves = Vfx("Amb_Leaves", g.transform); h.Fireflies = Vfx("Amb_Fireflies", g.transform);
            var fall = GameObject.Find("FallWind"); if (fall) Vfx("Env_WaterfallMist", fall.transform);
        }
        public static void WindFx(WindVolume w) { var v = Vfx(w.Kind == WindKind.Updraft ? "Env_Updraft" : "Env_Stream", w.transform); if (!v) return; if (v.HasFloat("Radius")) v.SetFloat("Radius", w.Radius); if (v.HasFloat("Length")) v.SetFloat("Length", w.Length); }
        static AudioClip Clip(string n) => Load<AudioClip>("Audio/" + n + ".wav") ?? Load<AudioClip>("Audio/" + n + ".ogg");
        static UnityEngine.Audio.AudioMixer Mixer => Load<UnityEngine.Audio.AudioMixer>("Audio/Main.mixer");
        static UnityEngine.Audio.AudioMixerGroup Grp(string n) { var m = Mixer; return m ? m.FindMatchingGroups(n).FirstOrDefault() : null; }
        static void Audio()
        {
            var a = new GameObject("Audio").AddComponent<AudioDirector>(); a.Clips = System.Enum.GetNames(typeof(Sfx)).Select(n => Clip("sfx_" + n)).ToArray(); a.TitleBgm = Clip("bgm_title"); a.MatchBgm = Clip("bgm_match"); a.FinalBgm = Clip("bgm_final"); a.ResultBgm = Clip("bgm_result"); a.WindLoop = Clip("loop_wind"); a.RushLoop = Clip("loop_rush"); a.FlutterLoop = Clip("loop_flutter"); a.BirdsLoop = Clip("loop_birds"); a.NightLoop = Clip("loop_night"); a.RainLoop = Clip("loop_rain"); a.ForestWindLoop = Clip("loop_forest"); a.Mixer = Mixer; a.MusicGroup = Grp("Music"); a.SfxGroup = Grp("SFX"); a.AmbienceGroup = Grp("Ambience"); a.UiGroup = Grp("UI");
        }
        public static void Loop3D(string name, Transform parent, Vector3 p, string clip, float min, float max, float vol)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = p; var s = g.AddComponent<AudioSource>(); s.clip = Clip(clip); s.loop = true; s.playOnAwake = true; s.spatialBlend = 1; s.minDistance = min; s.maxDistance = max; s.rolloffMode = AudioRolloffMode.Linear; s.volume = vol; s.spread = 90; s.outputAudioMixerGroup = Grp("Ambience");
        }
    }
}
