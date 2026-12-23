using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.SinglePlayer;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musasabi.EditorTools
{
    /// <summary>ワールドの自動構築。Blender の地形に植生・ギミック・どんぐりを配置してシーンを保存する。</summary>
    public static class WorldBuilder
    {
        const string Root = "Assets/Musasabi/"; public const string ScenePath = Root + "Scenes/Forest.unity";
        static JObject _map, _props; static System.Random _r; static Transform _world; static MapInfo _info;
        static readonly List<Vector3> _acorns = new List<Vector3>(); static readonly List<MapInfo.LaunchTree> _trees = new List<MapInfo.LaunchTree>(); static readonly List<Vector4> _blocked = new List<Vector4>();
        static float R(float a, float b) => a + (float)_r.NextDouble() * (b - a);
        static int L(string n) => LayerMask.NameToLayer(n);
        static int TerrainMask => LayerMask.GetMask("Terrain"); static int SolidMask => LayerMask.GetMask("Default", "Terrain", "Climbable", "Bounce");
        static GameObject Model(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Models/" + n + ".fbx");

        [MenuItem("Musasabi/2. ワールドを構築")]
        public static void Build()
        {
            _r = new System.Random(20); _acorns.Clear(); _trees.Clear(); _blocked.Clear(); _map = JObject.Parse(File.ReadAllText(Root + "Data/map.json")); _props = JObject.Parse(File.ReadAllText(Root + "Data/props.json"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); _world = new GameObject("World").transform; _info = _world.gameObject.AddComponent<MapInfo>();
            _info.River = _map["river"].Select(p => new Vector2((float)p[0], (float)p[1])).ToArray();
            Terrain(); Physics.SyncTransforms(); Nests(); GiantTree(); Physics.SyncTransforms(); Stage(); Falls(); Water(); Trees(); Physics.SyncTransforms(); Rocks(); Physics.SyncTransforms(); Pond(); Mushrooms(); Vines(); Winds(); Grass(); Physics.SyncTransforms(); Acorns();
            BalanceAcorns(); _info.AcornPoints = _acorns.ToArray(); _info.Trees = _trees.ToArray(); SceneBuilder.Build(); foreach (var t in _world.GetComponentsInChildren<Transform>()) if (!t.GetComponentInParent<LODGroup>() && t.TryGetComponent<MeshRenderer>(out _) && t.gameObject.layer == L("Terrain")) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            EditorSceneManager.SaveScene(scene, ScenePath); FixIds(); EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }; Debug.Log($"[Musasabi] 構築完了 どんぐり地点={_acorns.Count} 木={_trees.Count}");
        }

        /// <summary>シーン内の NetworkObject は、保存されて初めて固有IDが決まる。開き直して計算させ、もう一度保存する。</summary>
        static void FixIds()
        {
            var sc = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); var m = typeof(NetworkObject).GetMethod("OnValidate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); foreach (var n in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include)) { m?.Invoke(n, null); EditorUtility.SetDirty(n); var so = new SerializedObject(n); Debug.Log($"[Musasabi] {n.name} の固有ID={so.FindProperty("GlobalObjectIdHash").uintValue}"); }
            EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc);
        }

        // ------------------------------------------------------------ 補助
        static Transform Group(string n) { var g = new GameObject(n).transform; g.SetParent(_world, false); return g; }
        static GameObject Put(string model, Transform parent, Vector3 p, Quaternion q, float s = 1f) { var g = (GameObject)PrefabUtility.InstantiatePrefab(Model(model), parent); g.transform.SetPositionAndRotation(p, q); g.transform.localScale = Vector3.one * s; return g; }
        static void Layer(GameObject g, int l) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = l; }
        static void MeshCol(GameObject g, int layer, params string[] only) { foreach (var mf in g.GetComponentsInChildren<MeshFilter>()) { if (only.Length > 0 && !only.Any(o => mf.name.StartsWith(o))) continue; mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; mf.gameObject.layer = layer; } }
        /// <summary>どの巣も、100m 以内のどんぐりの場所が同じ数になるように足す。巣の位置による有利不利をなくす</summary>
        static void BalanceAcorns()
        {
            int solid = LayerMask.GetMask("Default", "Climbable", "Bounce"); int Near(Vector3 n) => _acorns.Count(p => (p - n).sqrMagnitude < 100f * 100f); int want = _info.Nests.Max(Near); var log = "";
            foreach (var n in _info.Nests)
            {
                int before = Near(n);
                for (int t = 0; t < 6000 && Near(n) < want; t++)
                {
                    float a = R(0, Mathf.PI * 2), d = R(22, 98), x = n.x + Mathf.Cos(a) * d, z = n.z + Mathf.Sin(a) * d; if (Mathf.Abs(x) > 290 || Mathf.Abs(z) > 290 || !Hit(x, z, out var h) || h.normal.y < .86f || h.point.y < 1.2f) continue;
                    Vector3 p = h.point + Vector3.up * .45f; if (_acorns.Any(q => (q - p).sqrMagnitude < 81f) || Physics.CheckSphere(h.point + Vector3.up * 1.6f, 1.4f, solid, QueryTriggerInteraction.Ignore)) continue; _acorns.Add(p);
                }
                log += before + "→" + Near(n) + " ";
            }
            Debug.Log("[World] 巣から100m以内のどんぐりの場所: " + log + " 合計 " + _acorns.Count);
        }
        static bool Hit(float x, float z, out RaycastHit h) => Physics.Raycast(new Vector3(x, 230, z), Vector3.down, out h, 300f, TerrainMask);
        static float River(float x, float z) { float b = 1e9f; var q = new Vector2(x, z); for (int i = 0; i < _info.River.Length - 1; i++) { Vector2 a = _info.River[i], d = _info.River[i + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, d) / d.sqrMagnitude); b = Mathf.Min(b, (q - a - d * t).magnitude); } return b; }
        static float Path(float x, float z) { float b = 1e9f; var q = new Vector2(x, z); foreach (var p in _map["paths"]) foreach (var c in p) b = Mathf.Min(b, (q - new Vector2((float)c[0], (float)c[1])).magnitude); return b; }
        static bool Blocked(float x, float z, float r) { foreach (var b in _blocked) if ((new Vector2(b.x, b.z) - new Vector2(x, z)).magnitude < b.w + r) return true; return false; }
        static void Block(Vector3 p, float r) => _blocked.Add(new Vector4(p.x, p.y, p.z, r));

        static void Terrain()
        {
            var g = Put("Terrain", _world, Vector3.zero, Quaternion.identity); MeshCol(g, L("Terrain")); foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.TwoSided;
            var b = Put("Backdrop", _world, Vector3.zero, Quaternion.identity); foreach (var r in b.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.sharedMaterial = AssetSetup.Mat("Terrain"); }
            // 遠くの丘に立つ巨木の影(本物と同じモデルを霞ませて使う)
            for (int i = 0; i < 8; i++) { float a = (i + R(-.25f, .25f)) * Mathf.PI / 4f + .35f, d = R(520, 700), s = R(1.0f, 1.5f); var fg = Put("GiantTree", _world, new Vector3(Mathf.Sin(a) * d, R(70, 95), Mathf.Cos(a) * d), Quaternion.Euler(0, R(0, 360), 0), s); fg.name = "FarGiant"; foreach (var r in fg.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; if (r.name != "Giant_Leaves" && r.name != "Giant_Trunk") r.enabled = false; } }
        }
        static void Nests()
        {
            var g = Group("Nests"); var list = new List<Vector3>(); int i = 0;
            foreach (var n in _map["nests"])
            {
                Hit((float)n[0], (float)n[1], out var h); list.Add(h.point); var o = Put("Nest", g, h.point, Quaternion.Euler(0, i * 77, 0)); MeshCol(o, L("Default"), "Nest_Bowl"); o.name = "Nest" + i; Vector3 d = (new Vector3(0, 0, 42) - h.point); d.y = 0; d.Normalize(); Vector3 side = Vector3.Cross(Vector3.up, d);
                foreach (int s in new[] { -1, 1 }) { Vector3 p = h.point + side * (s * 4.6f) - d * 1.5f; Hit(p.x, p.z, out var hb); var b = Put("Banner", g, hb.point, Quaternion.LookRotation(d) * Quaternion.Euler(0, s < 0 ? 180 : 0, 0), .8f); foreach (var r in b.GetComponentsInChildren<MeshRenderer>()) { var ms = r.sharedMaterials; for (int k = 0; k < ms.Length; k++) if (ms[k] && ms[k].name == "Banner") ms[k] = AssetSetup.Mat("Banner" + i); r.sharedMaterials = ms; } }
                var beacon = new GameObject("NestBeacon" + i).AddComponent<NestBeacon>(); beacon.transform.SetParent(g, false); beacon.transform.position = h.point; beacon.Slot = i; Block(h.point, 13); i++;
            }
            _info.Nests = list.ToArray();
        }
        static void GiantTree()
        {
            Hit(0, 42, out var h); _info.GiantTree = new Vector3(0, h.point.y, 42); var o = Put("GiantTree", _world, new Vector3(0, h.point.y - 1f, 42), Quaternion.identity); MeshCol(o, L("Climbable"), "Giant_Trunk"); MeshCol(o, L("Climbable"), "Giant_Roots"); MeshCol(o, L("Default"), "Giant_Shelves"); Block(new Vector3(0, 0, 42), 30);
            foreach (var s in _props["GiantTree"]["shelves"]) _acorns.Add(o.transform.position + new Vector3((float)s[0], (float)s[1], (float)s[2]));
        }
        /// <summary>結果発表の舞台: 巨木を背にできる、平らで開けた場所を探す</summary>
        static void Stage()
        {
            float best = 1e9f; Vector3 bp = Vector3.zero; float by = 0;
            for (int a = 0; a < 360; a += 6) for (int r = 52; r <= 78; r += 6)
                {
                    Vector3 d = Quaternion.Euler(0, a, 0) * Vector3.forward, c = new Vector3(0, 0, 42) + d * r; if (River(c.x, c.z) < 22) continue; float lo = 1e9f, hi = -1e9f; bool ok = true;
                    for (int i = -3; i <= 3 && ok; i++) for (int j = -1; j <= 4; j++) { Vector3 q = c + Vector3.Cross(Vector3.up, d) * (i * 2.4f) + d * (j * 2.6f); if (!Physics.Raycast(q + Vector3.up * 150, Vector3.down, out var h, 260, SolidMask) || h.collider.gameObject.layer != L("Terrain") || h.point.y < 1.2f) { ok = false; break; } lo = Mathf.Min(lo, h.point.y); hi = Mathf.Max(hi, h.point.y); }
                    if (ok && hi - lo < best) { best = hi - lo; bp = c; by = Quaternion.LookRotation(d).eulerAngles.y; }
                }
            Hit(bp.x, bp.z, out var g); _info.StageCenter = g.point; _info.StageYaw = by; Block(g.point, 15); Block(g.point + Quaternion.Euler(0, by, 0) * Vector3.forward * 14, 12); var stg = Put("ResultStage", _world, g.point, Quaternion.Euler(0, by, 0)); MeshCol(stg, L("Climbable"), "Stage_Wood"); MeshCol(stg, L("Climbable"), "Stage_Gate"); Debug.Log($"[Musasabi] 舞台 {g.point} 起伏={best:0.0}");
        }
        static void Falls()
        {
            var o = Put("Waterfall", _world, new Vector3(0, 0, 303), Quaternion.identity); foreach (var r in o.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            var w = new GameObject("FallWind").AddComponent<WindVolume>(); w.transform.SetParent(_world, false); w.transform.position = new Vector3(0, 0, 303); w.Kind = WindKind.Waterfall; w.Radius = 9.8f; w.Length = 61; w.Force = 24; SceneBuilder.Loop3D("FallSound", _world, new Vector3(0, 8, 300), "loop_waterfall", 14, 190, .95f); SceneBuilder.Loop3D("RiverSound", _world, new Vector3(86, 2, 110), "loop_river", 10, 80, .5f); SceneBuilder.Loop3D("RiverSound2", _world, new Vector3(56, 2, 0), "loop_river", 10, 80, .5f);
            var c = Put("CaveRoof", _world, new Vector3(0, 13.5f, 321), Quaternion.identity); MeshCol(c, L("Default")); Block(new Vector3(0, 0, 300), 26); for (int i = 0; i < 9; i++) { float x = -8 + i % 3 * 8, z = 311 + i / 3 * 7; if (Hit2(x, z, 9f, out var h)) _acorns.Add(h.point); }
        }
        static bool Hit2(float x, float z, float from, out RaycastHit h) => Physics.Raycast(new Vector3(x, from, z), Vector3.down, out h, 40f, TerrainMask);
        static void Water() { var o = Put("Water", _world, Vector3.zero, Quaternion.identity); Layer(o, L("Water")); foreach (var r in o.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true; } }

        static void Trees()
        {
            var g = Group("Trees"); var used = new List<Vector3>(); string[] green = { "TreeA", "TreeB", "TreeC" }, autumn = { "TreeAutumnA", "TreeAutumnB" }; int made = 0;
            for (int i = 0; i < 6000 && made < 250; i++)
            {
                float x = R(-318, 318), z = R(-318, 318), r = Mathf.Sqrt(x * x + z * z); if (r > 345) continue; if (!Hit(x, z, out var h) || h.normal.y < .84f || h.point.y < 1.6f) continue; if (River(x, z) < 17 || Path(x, z) < 7.5f || Blocked(x, z, 7)) continue; float space = Mathf.Lerp(12, 19, Mathf.PerlinNoise(x * .012f + 9, z * .012f + 4)); if (r > 285) space = 11; bool near = false; foreach (var u in used) if ((u - h.point).sqrMagnitude < space * space) { near = true; break; } if (near) continue;
                bool au = Mathf.PerlinNoise(x * .0085f + 40, z * .0085f + 11) > .60f; string n = au ? autumn[_r.Next(2)] : green[_r.NextDouble() < .42 ? 1 : _r.NextDouble() < .6 ? 0 : 2]; Tree(g, n, h.point, R(0, 360), R(.88f, 1.16f)); used.Add(h.point); made++;
            }
        }
        static void Tree(Transform parent, string n, Vector3 p, float yaw, float s)
        {
            var o = Put(n, parent, p, Quaternion.Euler(0, yaw, 0), s); var rs = o.GetComponentsInChildren<MeshRenderer>(); var lod = o.AddComponent<LODGroup>(); var l0 = rs.Where(r => !r.name.EndsWith("_LOD1")).ToArray(); var l1 = rs.Where(r => r.name.EndsWith("_LOD1")).ToArray(); lod.SetLODs(new[] { new LOD(.26f, l0), new LOD(.012f, l1) }); lod.RecalculateBounds(); foreach (var r in l1) if (r.name.Contains("Trunk")) r.shadowCastingMode = ShadowCastingMode.Off;
            var info = _props[n]; var pts = info["pts"].Select(a => new Vector3((float)a[0], (float)a[1], (float)a[2])).ToArray(); var rad = info["rad"].Select(a => (float)a).ToArray();
            for (int i = 0; i < pts.Length - 1; i++) { var c = new GameObject("Col" + i); c.layer = L("Climbable"); c.transform.SetParent(o.transform, false); Vector3 d = pts[i + 1] - pts[i]; c.transform.localPosition = (pts[i] + pts[i + 1]) / 2; c.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d); var cc = c.AddComponent<CapsuleCollider>(); cc.radius = (rad[i] + rad[i + 1]) / 2 * 1.02f; cc.height = d.magnitude + cc.radius * 2; }
            float ht = (float)info["height"] * s; _trees.Add(new MapInfo.LaunchTree { Pos = p, Height = ht, Radius = rad[1] * s }); Block(p, 2.6f);
        }
        static void Rocks()
        {
            var g = Group("Rocks"); string[] kinds = { "RockA", "RockB", "RockC" }; int made = 0;
            for (int i = 0; i < 3000 && made < 120; i++)
            {
                float x = R(-300, 300), z = R(-300, 300); if (!Hit(x, z, out var h) || h.normal.y < .72f || h.point.y < -3f) continue; float rv = River(x, z); if (Path(x, z) < 6 || Blocked(x, z, 5) || (rv > 24 && _r.NextDouble() < .55)) continue; var o = Put(kinds[_r.Next(3)], g, h.point - Vector3.up * R(.2f, .9f), Quaternion.Euler(R(-12, 12), R(0, 360), R(-12, 12)), R(.55f, 1.5f)); MeshCol(o, L("Climbable")); Block(h.point, 4); made++;
            }
            for (int i = 0; i < 9; i++) { float a = i * 40 + R(-12, 12), d = R(120, 260); float x = Mathf.Cos(a * Mathf.Deg2Rad) * d, z = Mathf.Sin(a * Mathf.Deg2Rad) * d; if (!Hit(x, z, out var h) || h.point.y < 2 || Path(x, z) < 9 || Blocked(x, z, 6)) continue; var o = Put("RockSpire", g, h.point + Vector3.up * 5f, Quaternion.Euler(0, R(0, 360), R(-5, 5)), R(.9f, 1.35f)); MeshCol(o, L("Climbable")); Block(h.point, 7); if (Physics.Raycast(h.point + Vector3.up * 60, Vector3.down, out var top, 80, LayerMask.GetMask("Climbable")) && top.normal.y > .7f) _acorns.Add(top.point); }
            foreach (var p in _map["paths"]) { var c = p.ToArray(); foreach (int k in new[] { 12, 26 }) { if (k + 1 >= c.Length) continue; Vector3 a = new Vector3((float)c[k][0], 0, (float)c[k][1]), b = new Vector3((float)c[k + 1][0], 0, (float)c[k + 1][1]); if (!Hit(a.x, a.z, out var h) || h.point.y < 2 || Blocked(a.x, a.z, 9)) continue; var o = Put(_r.NextDouble() < .5 ? "RootArchA" : "RootArchB", g, h.point - Vector3.up * .4f, Quaternion.LookRotation(b - a)); MeshCol(o, L("Climbable")); Block(h.point, 9); if (Physics.Raycast(h.point + Vector3.up * 30, Vector3.down, out var t, 40, LayerMask.GetMask("Climbable"))) _acorns.Add(t.point); } }
            for (int i = 0, m = 0; i < 400 && m < 12; i++) { float x = R(-220, 220), z = R(-220, 220); if (!Hit(x, z, out var h) || h.normal.y < .93f || h.point.y < 2 || Path(x, z) < 11 || Blocked(x, z, 10)) continue; var o = Put("Log", g, h.point + Vector3.up * 1.0f, Quaternion.FromToRotation(Vector3.up, h.normal) * Quaternion.Euler(0, R(0, 360), 0)); MeshCol(o, L("Climbable")); Block(h.point, 9); _acorns.Add(h.point + Vector3.up * 2.4f); m++; }
        }
        static void Pond()
        {
            var g = Group("Pond"); var used = new List<Vector4>(); int big = 0;
            for (int i = 0; i < 1500 && used.Count < 62; i++)
            {
                float a = R(0, 6.28f), d = Mathf.Sqrt((float)_r.NextDouble()); float x = Mathf.Cos(a) * d * 98, z = -72 + Mathf.Sin(a) * d * 68; if (!Hit(x, z, out var h) || h.point.y > -1.4f) continue; int k = used.Count < 20 ? 0 : used.Count < 40 ? 1 : 2; float r = new[] { 5.2f, 3f, 1.7f }[k]; bool near = false; foreach (var u in used) if (new Vector2(u.x - x, u.z - z).magnitude < u.w + r + .5f) near = true; if (near || Physics.CheckSphere(new Vector3(x, .5f, z), r, SolidMask)) continue; used.Add(new Vector4(x, 0, z, r));
                bool tall = k == 1 && used.Count % 3 == 0; if (tall) { var t = Put("TallPad", g, new Vector3(x, R(-3.5f, -1f), z), Quaternion.Euler(0, R(0, 360), 0)); MeshCol(t, L("Bounce"), "TallPad_Leaf"); foreach (var mc in t.GetComponentsInChildren<MeshCollider>()) { var bp = mc.gameObject.AddComponent<BouncePad>(); bp.Power = 26; bp.Visual = t.transform; } continue; }
                var o = Put(new[] { "LilyPadL", "LilyPadM", "LilyPadS" }[k], g, new Vector3(x, .10f, z), Quaternion.Euler(0, R(0, 360), 0)); if (k < 2) MeshCol(o, L("Default")); if (k == 0 && big++ % 2 == 0) _acorns.Add(new Vector3(x, .3f, z));
            }
        }
        static void Mushrooms()
        {
            var g = Group("Mushrooms"); int m = 0; for (int i = 0; i < 3000 && m < 34; i++) { float x = R(-280, 280), z = R(-280, 280); if (!Hit(x, z, out var h) || h.normal.y < .88f || h.point.y < 1.5f || Blocked(x, z, 5) || Path(x, z) > 26) continue; float s = R(.95f, 1.7f); var o = Put("Mushroom", g, h.point, Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, h.normal, .5f)) * Quaternion.Euler(0, R(0, 360), 0), s); MeshCol(o, L("Bounce"), "Mushroom_Cap"); foreach (var mc in o.GetComponentsInChildren<MeshCollider>()) { mc.convex = true; var bp = mc.gameObject.AddComponent<BouncePad>(); bp.Power = 21 + s * 4; bp.Visual = o.transform; } Block(h.point, 4.5f); m++; }
        }
        static void Vines()
        {
            var g = Group("Vines"); int m = 0;
            // 揺れるツタ: 背の高い木の枝先から道の近くへ垂らす
            foreach (var t in _trees.OrderBy(t => Path(t.Pos.x, t.Pos.z)).Where(t => t.Height > 24)) { if (m >= 22) break; Vector3 d = Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward; Vector3 a = t.Pos + d * 6.2f + Vector3.up * t.Height * .80f; if (!Hit(a.x, a.z, out var h) || a.y - h.point.y < 13) continue; float len = Mathf.Min(17, a.y - h.point.y - 3.2f); var v = new GameObject("Vine" + m).AddComponent<VineRope>(); v.transform.SetParent(g, false); v.transform.position = a; v.Length = len; var vis = new GameObject("Visual").transform; vis.SetParent(v.transform, false); v.Visual = vis; var o = Put("VineRope", vis, a, Quaternion.Euler(0, R(0, 360), 0)); o.transform.localScale = new Vector3(1.5f, len, 1.5f); m++; }
            // 巨木から垂れるカーテン
            var c = Group("Curtains"); foreach (var b in _props["GiantTree"]["branches"].Skip(1)) for (int i = 0; i < 2; i++) { Vector3 p = _info.GiantTree + new Vector3((float)b[0] + R(-6, 6), (float)b[1] - R(4, 8), (float)b[2] + R(-6, 6)); var o = Put("VineCurtain", c, p, Quaternion.Euler(0, R(0, 360), 0), R(1.3f, 2.4f)); foreach (var r in o.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off; }
            int k = 0; for (int i = 0; i < 9000 && k < 90; i++) { float x = R(-330, 330), z = R(-330, 330); if (!Hit(x, z, out var h) || h.normal.y < .9f || h.point.y < 14) continue; Vector3 d = Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward; Vector3 q = h.point + d * 3f; if (!Hit(q.x, q.z, out var lo) || h.point.y - lo.point.y < 6) continue; if (!Physics.Raycast(h.point + d * 5f - Vector3.up * 1f, -d, out var wall, 7f, TerrainMask)) continue; Put("VineCurtain", c, wall.point + wall.normal * .35f + Vector3.up * 1.0f, Quaternion.LookRotation(wall.normal), R(.8f, 1.6f)); k++; }
        }
        static void Winds()
        {
            var g = Group("Wind"); void Up(float x, float z, float r, float len, float f) { if (!Hit(x, z, out var h)) return; var w = new GameObject("Updraft").AddComponent<WindVolume>(); w.transform.SetParent(g, false); w.transform.position = new Vector3(x, Mathf.Max(h.point.y, 0), z); w.Kind = WindKind.Updraft; w.Radius = r; w.Length = len; w.Force = f; SceneBuilder.WindFx(w); }
            Up(-46, -60, 9, 62, 19); Up(52, -92, 9, 62, 19); Up(-118, 44, 10, 70, 19); Up(126, 6, 10, 66, 19); Up(-40, 196, 9, 60, 18); Up(134, 170, 9, 60, 18); Up(-140, -120, 9, 56, 18); Up(60, -210, 9, 56, 18); Up(26, 262, 9, 74, 20); Up(38, 60, 7, 70, 19);
            void Stream(Vector3 a, Vector3 b, float r, float f) { var w = new GameObject("Stream").AddComponent<WindVolume>(); w.transform.SetParent(g, false); w.transform.position = a; w.transform.rotation = Quaternion.LookRotation(b - a); w.Kind = WindKind.Stream; w.Radius = r; w.Length = (b - a).magnitude; w.Force = f; SceneBuilder.WindFx(w); }
            // 中央の巨木から四隅の巣へ向かう追い風。帰り道の近道になる
            foreach (var n in _info.Nests) { Vector3 d = (n - _info.GiantTree); d.y = 0; d.Normalize(); Stream(_info.GiantTree + d * 46 + Vector3.up * 44, n - d * 58 + Vector3.up * 26, 9, 15); }
            Stream(new Vector3(8, 34, 286), new Vector3(70, 26, 180), 9, 15); Stream(new Vector3(-150, 60, 60), new Vector3(-70, 52, -40), 9, 14); Stream(new Vector3(160, 52, 20), new Vector3(80, 46, -80), 9, 14);
        }
        static void Grass()
        {
            var f = new GameObject("Grass").AddComponent<GrassField>(); f.transform.SetParent(_world, false); Mesh M(string n) => Model(n).GetComponentInChildren<MeshFilter>().sharedMesh; string[] names = { "GrassTuft", "Fern", "Taro", "FlowerA", "FlowerB", "Reeds", "Bush" };
            f.Kinds = names.Select(n => new GrassField.Kind { Name = n, Mesh = M(n), Material = AssetSetup.Mat(n switch { "GrassTuft" or "Reeds" => "Grass", "Bush" => "Bush", _ => "Plants" }), Range = n is "GrassTuft" ? 62 : n is "Bush" ? 170 : 78, Shadows = n is "Bush" }).ToArray();
            var cells = new Dictionary<(int, int, int), List<GrassField.Item>>(); void Add(int k, RaycastHit h, float s) { var key = (k, Mathf.FloorToInt(h.point.x / 24), Mathf.FloorToInt(h.point.z / 24)); if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<GrassField.Item>(); l.Add(new GrassField.Item { P = h.point - Vector3.up * .04f, Yaw = R(0, 360), Scale = s, N = h.normal }); }
            for (float x = -318; x < 318; x += 1.55f) for (float z = -318; z < 318; z += 1.55f)
                {
                    float px = x + R(-.75f, .75f), pz = z + R(-.75f, .75f); float n = Mathf.PerlinNoise(px * .045f + 7, pz * .045f + 3); if (n < .22f && _r.NextDouble() < .8) continue; if (!Physics.Raycast(new Vector3(px, 230, pz), Vector3.down, out var h, 300, SolidMask) || h.collider.gameObject.layer != L("Terrain") || h.normal.y < .80f || h.point.y < .5f) continue; float pd = Path(px, pz); float open = 1e9f; foreach (var ns in _info.Nests) open = Mathf.Min(open, (new Vector2(ns.x - px, ns.z - pz)).magnitude); open = Mathf.Min(open, new Vector2(_info.StageCenter.x - px, _info.StageCenter.z - pz).magnitude); if (open < 15f) { if (_r.NextDouble() < .45) Add(0, h, R(.34f, .5f)); continue; } if (pd < 2.6f || (pd < 5 && _r.NextDouble() < .6)) continue;
                    if (h.point.y < 1.3f && _r.NextDouble() < .16) { Add(5, h, R(.42f, .68f)); continue; } double q = _r.NextDouble(); float fl = Mathf.PerlinNoise(px * .03f + 50, pz * .03f + 90), sh = Mathf.PerlinNoise(px * .025f + 20, pz * .025f + 70); if (q < .045 && sh > .5f) Add(1, h, R(.8f, 1.6f)); else if (q < .065 && sh > .55f) Add(2, h, R(.8f, 1.6f)); else if (q < .16 && fl > .60f) Add(_r.NextDouble() < .6 ? 3 : 4, h, R(.7f, 1.2f)); else if (q < .163 && pd > 7 && sh > .45f) Add(6, h, R(.32f, .62f)); else if (q < .80) Add(0, h, R(.75f, 1.35f) * Mathf.Lerp(.75f, 1.2f, n));
                }
            // 水辺の葦
            for (int i = 0; i < 9000; i++) { float x = R(-130, 130), z = R(-160, 320); if (!Hit(x, z, out var h) || h.point.y > .7f || h.point.y < -.9f) continue; Add(5, h, R(.6f, 1.05f)); }
            foreach (var kv in cells) { var c = new GrassField.Cell { Kind = kv.Key.Item1, Items = kv.Value.OrderBy(_ => _r.Next()).ToArray() }; var b = new Bounds(kv.Value[0].P, Vector3.zero); foreach (var it in kv.Value) b.Encapsulate(it.P); b.Expand(3f); c.Bounds = b; f.Cells.Add(c); } Debug.Log($"[Musasabi] 草={f.Cells.Sum(c => c.Items.Length)} 区画={f.Cells.Count}");
        }
        static void Acorns()
        {
            // 台地の上に多め、道沿いと森に散らばる分を足す
            bool Try(float x, float z, float gap, bool high) { if (!Physics.Raycast(new Vector3(x, 230, z), Vector3.down, out var h, 300, SolidMask) || h.collider.gameObject.layer != L("Terrain") || h.normal.y < .8f || h.point.y < .8f) return false; foreach (var n in _info.Nests) if ((n - h.point).magnitude < 34) return false; foreach (var a in _acorns) if ((a - h.point).sqrMagnitude < gap * gap) return false; _acorns.Add(h.point); return true; }
            foreach (var m in _map["mesas"]) { int k = 0; for (int i = 0; i < 80 && k < 7; i++) { float a = R(0, 6.28f), d = R(0, (float)m[3] * .42f); if (Try((float)m[0] + Mathf.Cos(a) * d, (float)m[1] + Mathf.Sin(a) * d, 4.5f, true)) k++; } }
            foreach (var p in _map["paths"]) { var c = p.ToArray(); for (int i = 5; i < c.Length - 5; i += 7) Try((float)c[i][0] + R(-4, 4), (float)c[i][1] + R(-4, 4), 9, false); }
            for (int i = 0, k = 0; i < 1500 && k < 70; i++) { float x = R(-270, 270), z = R(-270, 270); if (Try(x, z, 17, false)) k++; }
        }
    }
}
