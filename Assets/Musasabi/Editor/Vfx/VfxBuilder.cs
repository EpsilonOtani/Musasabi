using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.VFX;
using UnityEditor.VFX.Block;
using UnityEngine;
using UnityEngine.VFX;

namespace Musasabi.EditorTools
{
    /// <summary>
    /// VFX Graph のアセットを組み立てる。セル調の絵(ふきだし煙・葉・星・しぶき)を、輪郭線なしで動かす。
    /// できあがりは通常の .vfx なので、VFX Graph の画面で自由に編集できる。
    /// アセンブリ名は、VFX Graph の内部APIに触れるためにテスト用の名前を借りている。
    /// </summary>
    public static class VfxBuilder
    {
        const string Dir = "Assets/Musasabi/VFX/";
        enum Tex { Puff, Leaf, Spark, Splash } enum Face { Camera, Velocity, Flat }
        sealed class L
        {
            public Tex T; public int Frame = -1; public bool Add; public int Cap = 256; public Vector2 Life = new Vector2(.4f, .7f), Speed = Vector2.zero, Size = Vector2.one; public Vector3 Spread, Pos, Offset; public float Gravity, Drag = 1f, Spin; public Color A = Color.white, B = Color.white; public bool Src = true; public Face F = Face.Camera; public Vector2 Scale = Vector2.one; public AnimationCurve SizeK = Shrink, Alpha; public float Turb; public bool Angle = true; public int[] Palette;
            // 連続して出すとき
            public float Rate = -1; public bool RateParam, WindParam, TintParam, LengthParam; public Vector3 Vel, VelSpread; public float WindDrag = 1.5f;
        }
        static AnimationCurve K(params float[] v) { var k = new Keyframe[v.Length / 2]; for (int i = 0; i < k.Length; i++) k[i] = new Keyframe(v[i * 2], v[i * 2 + 1]); var c = new AnimationCurve(k); for (int i = 0; i < k.Length; i++) { AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto); AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto); } return c; }
        static AnimationCurve Shrink => K(0, .55f, .14f, 1f, .55f, .82f, 1, 0); static AnimationCurve Grow => K(0, .1f, .3f, .72f, 1, 1); static AnimationCurve Flat => K(0, 1, 1, 1); static AnimationCurve FadeOut => K(0, 1, .45f, .9f, 1, 0); static AnimationCurve InOut => K(0, 0, .18f, 1, .75f, 1, 1, 0);
        static Color C(int rgb, float k = 1f, float a = 1f) { var c = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f).linear * k; c.a = a; return c; }

        [MenuItem("Musasabi/3. VFX を作成")]
        public static string BuildAll()
        {
            Directory.CreateDirectory(Dir); Color dustA = C(0xE8D2A8), dustB = C(0xFFF2D6), leafA = C(0x7FB23C), leafB = C(0xF2A23A), white = Color.white, foam = C(0xDFF6F4);
            L Puffs(int cap, float s0, float s1, float spread, float life) => new L { T = Tex.Puff, Cap = cap, Size = new Vector2(s0, s1), Spread = new Vector3(spread, spread * .5f, spread), Life = new Vector2(life * .7f, life * 1.2f), Drag = 3.2f, A = dustA, B = dustB, Pos = Vector3.one * .12f, Spin = 60 };
            L Leaves(int cap, float spread, float s0, float s1) => new L { T = Tex.Leaf, Cap = cap, Size = new Vector2(s0, s1), Spread = Vector3.one * spread, Life = new Vector2(.6f, 1.3f), Drag = 1.8f, Gravity = -5.5f, A = leafA, B = leafB, Spin = 420, Pos = Vector3.one * .3f, Turb = 2f };
            L Ring(float size, float life, Color c, Face f) => new L { T = Tex.Spark, Frame = 3, Cap = 64, Size = new Vector2(size, size), Life = new Vector2(life, life), A = c, B = c, F = f, SizeK = Grow, Alpha = FadeOut, Drag = 0, Angle = false };
            L Stars(int cap, int frame, float s0, float s1, float spread, float g, Color a, Color b) => new L { T = Tex.Spark, Frame = frame, Cap = cap, Size = new Vector2(s0, s1), Spread = Vector3.one * spread, Life = new Vector2(.4f, .8f), Gravity = g, Drag = 1.6f, A = a, B = b, Spin = 260 };

            Burst("Dust", Puffs(256, .3f, .65f, 2.2f, .5f)); { var k = Puffs(512, .28f, .62f, 1.4f, .45f); k.Speed = new Vector2(2, 4.5f); var v = Leaves(256, 1.8f, .16f, .32f); v.Speed = new Vector2(2, 5); Burst("Kick", k, v); }
            { var p = Puffs(384, .5f, 1.05f, 5.5f, .62f); p.Spread.y = .8f; p.Speed = new Vector2(.4f, 1.4f); p.Offset = new Vector3(0, .15f, 0); var r = Ring(4.2f, .38f, C(0xFFF6DC, 1, .8f), Face.Flat); r.Offset = new Vector3(0, .12f, 0); var v = Leaves(256, 3.2f, .18f, .36f); v.Speed = new Vector2(1, 5); Burst("Land", p, r, v); }
            { var s = new L { T = Tex.Splash, Frame = -2, Cap = 96, Size = new Vector2(1.7f, 2.9f), Life = new Vector2(.34f, .52f), A = white, B = foam, Offset = new Vector3(0, .75f, 0), Pos = new Vector3(.5f, .1f, .5f), Drag = 0, SizeK = K(0, .3f, .2f, 1, .7f, 1.05f, 1, .8f), Alpha = K(0, 1, .7f, 1, 1, 0), Angle = false }; var d = new L { T = Tex.Puff, Cap = 512, Size = new Vector2(.12f, .34f), Speed = new Vector2(5, 10), Spread = new Vector3(4.2f, 1.5f, 4.2f), Gravity = -19, Drag = .3f, Life = new Vector2(.5f, .95f), A = white, B = foam }; var r = Ring(5.2f, .7f, C(0xFFFFFF, 1, .85f), Face.Flat); r.Offset = new Vector3(0, .06f, 0); Burst("Splash", s, d, r); }
            Burst("Pickup", Stars(512, 0, .30f, .62f, 4.6f, -3, C(0xFFD35A, 1.7f), C(0xFFF6C8, 1.8f)), Ring(2.6f, .30f, C(0xFFE38A, 1.5f, .9f), Face.Camera));
            { var b = Stars(48, 2, 3.4f, 3.8f, 0, 0, C(0xFFF3B8, 2f), C(0xFFFFFF, 2f)); b.Life = new Vector2(.16f, .20f); b.SizeK = K(0, .4f, .35f, 1.1f, 1, .75f); var p = Puffs(256, .5f, 1.0f, 5f, .5f); p.A = p.B = white; var st = Stars(256, 1, .30f, .60f, 8f, -13, C(0xFFC22E, 1.4f), C(0xFFE88A, 1.4f)); st.Life = new Vector2(.6f, 1.0f); Burst("Hit", b, p, st, Ring(5f, .32f, C(0xFFFFFF, 1.5f, .95f), Face.Camera)); }
            { var s = Stars(128, 1, .24f, .34f, .2f, 0, C(0xFFD23E, 1.4f), C(0xFFE98A, 1.4f)); s.Life = new Vector2(.42f, .5f); Burst("Stun", s); }
            { var s = Stars(512, 0, .35f, .75f, 3.4f, -4, white * 1.6f, white * 2f); s.Speed = new Vector2(3, 7); s.Life = new Vector2(.5f, .9f); s.Pos = new Vector3(1.4f, .2f, 1.4f); Burst("Deposit", s, Ring(5.4f, .42f, C(0xFFFFFF, 1.5f, .8f), Face.Flat)); }
            { var f = new L { T = Tex.Leaf, Cap = 1024, Size = new Vector2(.50f, .90f), Pos = new Vector3(4.5f, .6f, 2.2f), Speed = new Vector2(2, 7), Spread = new Vector3(5, 2, 3), Gravity = -3.4f, Drag = 1.4f, Turb = 3.2f, Life = new Vector2(2.2f, 3.8f), Src = false, Spin = 500, Palette = new[] { 0xF25C3B, 0x2F9BE0, 0xF2B21D, 0x7FC241, 0xE86AA0 }, SizeK = K(0, .4f, .08f, 1, .85f, 1, 1, 0) }; var s = Stars(256, 1, .25f, .5f, 5f, -4, C(0xFFE27A, 1.6f), C(0xFFFFFF, 1.7f)); s.Life = new Vector2(1.2f, 2.2f); s.Pos = new Vector3(3, .5f, 1.5f); Burst("Confetti", f, s); }
            { var v = Leaves(512, 3.4f, .20f, .42f); v.Speed = new Vector2(1, 5); Burst("Leaf", v, Puffs(128, .3f, .6f, 2f, .4f)); }
            { var p = Puffs(256, .22f, .5f, 3.2f, .34f); p.A = p.B = C(0xFFFFFF, 1, .75f); p.Speed = new Vector2(3, 9); p.Pos = new Vector3(1.1f, .2f, 1.1f); Burst("Wing", p, Ring(3.8f, .26f, C(0xFFFFFF, 1, .55f), Face.Camera)); }
            { var p = Puffs(256, .4f, .85f, 5f, .5f); p.A = C(0xFFC9A0); Burst("Bounce", p, Ring(5.4f, .36f, C(0xFFE0A8, 1.2f, .9f), Face.Flat), Stars(128, 0, .3f, .6f, 5f, -5, C(0xFFE9A8, 1.6f), white * 1.6f)); }
            { var p = new L { T = Tex.Puff, Cap = 1024, Size = new Vector2(.30f, .42f), Life = new Vector2(.28f, .38f), A = white * 1.1f, B = white * 1.2f, Drag = 0, SizeK = K(0, 1, 1, 0), Alpha = FadeOut }; Burst("Trail", p); }
            { var p = new L { T = Tex.Puff, Frame = 0, Cap = 3072, Size = new Vector2(1f, 1f), Scale = new Vector2(.045f, 1.35f), Life = new Vector2(.20f, .26f), A = C(0xFFFFFF, 1, .5f), B = C(0xFFFFFF, 1, .7f), Speed = new Vector2(.02f, .02f), Drag = 0, F = Face.Velocity, SizeK = K(0, 1, 1, .25f), Alpha = FadeOut, Angle = false }; Burst("WingTip", p); }

            Loop("Amb_Rain", new L { T = Tex.Puff, Frame = 0, RateParam = true, WindParam = true, WindDrag = 5f, Cap = 6000, Pos = new Vector3(27, 7, 27), Vel = new Vector3(0, -38, 0), VelSpread = new Vector3(.8f, 4, .8f), Life = new Vector2(.75f, 1.0f), Size = new Vector2(.7f, 1.25f), Scale = new Vector2(.022f, 1.1f), A = C(0xD6E8F2, 1, .30f), B = C(0xF2FAFF, 1, .5f), F = Face.Velocity, SizeK = Flat, Drag = 0, Angle = false });
            Loop("Amb_Speed", new L { T = Tex.Puff, Frame = 0, RateParam = true, Cap = 256, Pos = new Vector3(9, 6, 9), Vel = new Vector3(0, 0, -5), Life = new Vector2(.18f, .34f), Size = new Vector2(1.2f, 2.6f), Scale = new Vector2(.014f, 1.5f), A = C(0xFFFFFF, 1, .35f), B = C(0xFFFFFF, 1, .6f), F = Face.Velocity, SizeK = Flat, Alpha = InOut, Drag = 0, Angle = false });
            Loop("Amb_Leaves", new L { T = Tex.Leaf, RateParam = true, WindParam = true, TintParam = true, Cap = 512, Pos = new Vector3(26, 12, 26), Offset = new Vector3(0, 4, 0), Vel = new Vector3(0, -1.1f, 0), VelSpread = new Vector3(1.6f, .6f, 1.6f), Life = new Vector2(5, 8), Size = new Vector2(.20f, .42f), A = C(0x8FBF44), B = C(0xF29A3A), Turb = 1.7f, Spin = 190, SizeK = K(0, 0, .1f, 1, .85f, 1, 1, 0), WindDrag = .9f });
            Loop("Amb_Fireflies", new L { T = Tex.Spark, Frame = 0, Add = true, RateParam = true, WindParam = true, TintParam = true, Cap = 512, Pos = new Vector3(24, 8, 24), VelSpread = Vector3.one * .5f, Life = new Vector2(3, 6), Size = new Vector2(.16f, .34f), A = Color.white, B = Color.white, Turb = 1.1f, Spin = 40, Alpha = K(0, 0, .15f, 1, .35f, .25f, .55f, 1, .78f, .3f, 1, 0), SizeK = Flat, WindDrag = .5f });
            Loop("Env_Updraft", new L { T = Tex.Leaf, Rate = 24, Cap = 256, Pos = new Vector3(6, 1, 6), Offset = new Vector3(0, 1, 0), Vel = new Vector3(0, 14, 0), VelSpread = new Vector3(1.5f, 3, 1.5f), Life = new Vector2(2.4f, 3.6f), Size = new Vector2(.55f, 1.0f), A = C(0x9CCB4E), B = C(0xF7B24A), Turb = 4, Spin = 420, SizeK = K(0, 0, .08f, 1, .85f, 1, 1, 0) }, new L { T = Tex.Puff, Frame = 0, Rate = 46, Cap = 256, Pos = new Vector3(6.4f, 14, 6.4f), Offset = new Vector3(0, 17, 0), Vel = new Vector3(0, 24, 0), VelSpread = new Vector3(.4f, 5, .4f), Life = new Vector2(.7f, 1.2f), Size = new Vector2(4, 8), Scale = new Vector2(.030f, 1.4f), A = C(0xFFFFFF, 1.1f, .55f), B = C(0xE6FFF0, 1.1f, .85f), F = Face.Velocity, SizeK = K(0, .2f, .5f, 1, 1, .3f), Alpha = InOut, Angle = false });
            Loop("Env_Stream", new L { T = Tex.Puff, Frame = 0, Rate = 84, LengthParam = true, Cap = 384, Pos = new Vector3(6, 6, 0), Vel = new Vector3(0, 0, 30), VelSpread = new Vector3(.5f, .5f, 5), Life = new Vector2(.8f, 1.5f), Size = new Vector2(5, 10), Scale = new Vector2(.026f, 1.5f), A = C(0xFFFFFF, 1.1f, .50f), B = C(0xE6F8FF, 1.1f, .85f), F = Face.Velocity, SizeK = K(0, .2f, .5f, 1, 1, .3f), Alpha = InOut, Angle = false }, new L { T = Tex.Leaf, Rate = 30, LengthParam = true, Cap = 192, Pos = new Vector3(5, 5, 0), Vel = new Vector3(0, 0, 24), VelSpread = Vector3.one * 2, Life = new Vector2(1.6f, 3), Size = new Vector2(.5f, .9f), A = C(0x9CCB4E), B = C(0xF7B24A), Turb = 3, Spin = 420, SizeK = K(0, 0, .1f, 1, .85f, 1, 1, 0) });
            Loop("Env_WaterfallMist", new L { T = Tex.Puff, Rate = 26, Cap = 256, Pos = new Vector3(10, .6f, 3), Offset = new Vector3(0, .5f, -4), Vel = new Vector3(0, 3.4f, -3.2f), VelSpread = new Vector3(2.4f, 1.6f, 2), Life = new Vector2(1.2f, 2.2f), Size = new Vector2(1.8f, 4.2f), A = C(0xF2FFFF, 1, .55f), B = C(0xFFFFFF, 1, .85f), SizeK = K(0, .3f, .3f, 1, 1, .1f), Drag = .5f, Spin = 25 }, new L { T = Tex.Splash, Frame = -2, Rate = 12, Cap = 96, Pos = new Vector3(9.5f, .1f, 2.4f), Offset = new Vector3(0, 1.1f, -5), Life = new Vector2(.35f, .6f), Size = new Vector2(2.4f, 4.4f), A = Color.white, B = Color.white, SizeK = K(0, .3f, .25f, 1, .7f, 1.05f, 1, .8f), Alpha = K(0, 1, .7f, 1, 1, 0), Angle = false }, new L { T = Tex.Puff, Rate = 60, Cap = 256, Pos = new Vector3(9.5f, .1f, 2), Offset = new Vector3(0, .4f, -4), Vel = new Vector3(0, 8, -4), VelSpread = new Vector3(3, 3, 2.5f), Gravity = -15, Life = new Vector2(.7f, 1.2f), Size = new Vector2(.12f, .32f), A = Color.white, B = Color.white, Drag = .2f });
            AssetDatabase.SaveAssets(); return "ok " + Directory.GetFiles(Dir, "*.vfx").Length;
        }

        // ------------------------------------------------------------ 組み立て
        static VFXGraph New(string name, out VisualEffectResource res) { string p = Dir + name + ".vfx"; if (File.Exists(p)) AssetDatabase.DeleteAsset(p); var a = VisualEffectAssetEditorUtility.CreateNewAsset(p); res = a.GetResource(); var g = res.GetGraph(); g.RemoveAllChildren(); return g; }
        static void Finish(VFXGraph g, VisualEffectResource res, bool always) { res.cullingFlags = always ? VFXCullingFlags.CullNone : VFXCullingFlags.CullDefault; g.SetExpressionGraphDirty(); EditorUtility.SetDirty(g); res.WriteAsset(); AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(res)); }
        static T Ctx<T>(VFXGraph g, Vector2 pos) where T : VFXContext { var c = ScriptableObject.CreateInstance<T>(); c.position = pos; g.AddChild(c); return c; }
        static T Blk<T>(VFXContext c, params (string, object)[] s) where T : VFXBlock { var b = ScriptableObject.CreateInstance<T>(); foreach (var (k, v) in s) b.SetSettingValue(k, v); c.AddChild(b); return b; }
        static SetAttribute Set(VFXContext c, string attr, AttributeCompositionMode m, RandomMode r, params object[] v) { var b = Blk<SetAttribute>(c, ("attribute", attr), ("Composition", m), ("Random", r)); for (int i = 0; i < v.Length; i++) Val(b.inputSlots[i], v[i]); return b; }
        static void Inherit(VFXContext c, string attr) => Blk<SetAttribute>(c, ("attribute", attr), ("Source", SetAttribute.ValueSource.Source));
        static void Val(VFXSlot s, object v) { var t = s.property.type; if (v is Vector3 x) { if (t == typeof(Position)) v = new Position { position = x }; else if (t == typeof(Vector)) v = new Vector { vector = x }; else if (t == typeof(DirectionType)) v = new DirectionType { direction = x }; } s.value = v; }
        static void Space(VFXBlock b, VFXSpace sp) { foreach (var s in b.inputSlots) if (s.spaceable) s.space = sp; }
        static VFXSlot Slot(IVFXSlotContainer c, string n) { var s = c.inputSlots.FirstOrDefault(x => x.name == n); if (s == null) throw new Exception($"{c} に {n} が無い: " + string.Join(",", c.inputSlots.Select(x => x.name))); return s; }
        static VFXParameter Param(VFXGraph g, string name, object v, Vector2 pos) { var p = ScriptableObject.CreateInstance<VFXParameter>(); p.Init(v.GetType()); p.SetSettingValue("m_ExposedName", name); p.SetSettingValue("m_Exposed", true); p.position = pos; p.value = v; g.AddChild(p); return p; }

        static void Burst(string name, params L[] layers)
        {
            var g = New("Fx_" + name, out var res); for (int i = 0; i < layers.Length; i++)
            {
                var ev = Ctx<VFXBasicEvent>(g, new Vector2(i * 460, 0)); ev.SetSettingValue("eventName", "B" + i); var init = Init(g, layers[i], i, 220); ev.LinkTo(init); var l = layers[i];
                Inherit(init, "position"); if (l.Offset != Vector3.zero) Space(Set(init, "position", AttributeCompositionMode.Add, RandomMode.Off, l.Offset), VFXSpace.World); if (l.Pos != Vector3.zero) Space(Set(init, "position", AttributeCompositionMode.Add, RandomMode.PerComponent, -l.Pos, l.Pos), VFXSpace.World);
                Inherit(init, "velocity"); Set(init, "velocity", AttributeCompositionMode.Multiply, RandomMode.Uniform, Vector3.one * l.Speed.x, Vector3.one * l.Speed.y); if (l.Spread != Vector3.zero) Space(Set(init, "velocity", AttributeCompositionMode.Add, RandomMode.PerComponent, -l.Spread, l.Spread), VFXSpace.World);
                Inherit(init, "size"); Set(init, "size", AttributeCompositionMode.Multiply, RandomMode.Uniform, l.Size.x, l.Size.y); if (l.Src) { Inherit(init, "color"); Set(init, "color", AttributeCompositionMode.Multiply, RandomMode.Uniform, V(l.A), V(l.B)); } else Set(init, "color", AttributeCompositionMode.Overwrite, RandomMode.Uniform, V(l.A), V(l.B));
                Rest(g, init, l, i, null, 620);
            }
            Finish(g, res, true);
        }
        static Vector3 V(Color c) => new Vector3(c.r, c.g, c.b);

        static void Loop(string name, params L[] layers)
        {
            var g = New(name, out var res); VFXParameter rate = null, wind = null, tint = null, len = null; if (layers.Any(l => l.RateParam)) rate = Param(g, "Rate", 0f, new Vector2(-420, 40)); if (layers.Any(l => l.WindParam)) wind = Param(g, "Wind", Vector3.zero, new Vector2(-420, 700)); if (layers.Any(l => l.TintParam)) tint = Param(g, "Tint", new Vector4(1, 1, 1, 1), new Vector2(-420, 420)); if (layers.Any(l => l.LengthParam)) len = Param(g, "Length", 100f, new Vector2(-420, 300));
            for (int i = 0; i < layers.Length; i++)
            {
                var l = layers[i]; var sp = Ctx<VFXBasicSpawner>(g, new Vector2(i * 460, 0)); var cr = Blk<VFXSpawnerConstantRate>(sp); if (l.RateParam) rate.outputSlots[0].Link(cr.inputSlots[0]); else cr.inputSlots[0].value = l.Rate; var init = Init(g, l, i, 260); sp.LinkTo(init);
                var pb = Set(init, "position", AttributeCompositionMode.Overwrite, RandomMode.PerComponent, l.Offset - l.Pos, l.Offset + l.Pos); Space(pb, VFXSpace.Local); if (l.LengthParam) { var z = pb.inputSlots[1]; while (z.children.Count() == 1) z = z[0]; len.outputSlots[0].Link(z[2]); }
                Space(Set(init, "velocity", AttributeCompositionMode.Overwrite, RandomMode.PerComponent, l.Vel - l.VelSpread, l.Vel + l.VelSpread), VFXSpace.Local); Set(init, "size", AttributeCompositionMode.Overwrite, RandomMode.Uniform, l.Size.x, l.Size.y); Set(init, "color", AttributeCompositionMode.Overwrite, RandomMode.Uniform, V(l.A), V(l.B));
                if (l.TintParam) { var tb = Set(init, "color", AttributeCompositionMode.Multiply, RandomMode.Off, Vector3.one); for (int k = 0; k < 3; k++) tint.outputSlots[0][k].Link(tb.inputSlots[0][k]); }
                Rest(g, init, l, i, l.WindParam ? wind : null, 700);
            }
            Finish(g, res, name.StartsWith("Amb"));
        }

        static VFXBasicInitialize Init(VFXGraph g, L l, int i, float y)
        {
            var c = Ctx<VFXBasicInitialize>(g, new Vector2(i * 460, y)); c.SetSettingValue("capacity", (uint)l.Cap); c.space = VFXSpace.World; c.SetSettingValue("boundsMode", BoundsSettingMode.Manual); var b = c.inputSlots.FirstOrDefault(s => s.name == "bounds"); if (b != null) { if (b.spaceable) b.space = VFXSpace.Local; b[0].value = new Vector3(0, 25, 0); b[1].value = new Vector3(60, 90, 60); if (l.LengthParam) { b[0].value = new Vector3(0, 0, 80); b[1].value = new Vector3(40, 40, 220); } } return c;
        }
        static void Rest(VFXGraph g, VFXBasicInitialize init, L l, int i, VFXParameter wind, float y)
        {
            if (l.Palette != null) { var gr = new Gradient { mode = GradientMode.Fixed }; gr.SetKeys(l.Palette.Select((c, n) => new GradientColorKey(C(c, 1.15f), (n + 1f) / l.Palette.Length)).ToArray(), new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) }); var b = Blk<AttributeFromCurve>(init, ("attribute", "color"), ("SampleMode", AttributeFromCurve.CurveSampleMode.RandomConstantPerParticle), ("ColorMode", AttributeFromCurve.ColorApplicationMode.Color)); foreach (var s in b.inputSlots) if (s.property.type == typeof(Gradient)) s.value = gr; }
            Set(init, "lifetime", AttributeCompositionMode.Overwrite, RandomMode.Uniform, l.Life.x, l.Life.y); if (l.A.a < 1 || l.B.a < 1) Set(init, "alpha", AttributeCompositionMode.Overwrite, RandomMode.Uniform, l.A.a, l.B.a); if (l.Scale != Vector2.one) Set(init, "scale", AttributeCompositionMode.Overwrite, RandomMode.Off, new Vector3(l.Scale.x, l.Scale.y, 1));
            if (l.F == Face.Flat) Set(init, "angle", AttributeCompositionMode.Overwrite, RandomMode.PerComponent, new Vector3(90, 0, 0), new Vector3(90, 360, 0)); else if (l.Angle) Set(init, "angle", AttributeCompositionMode.Overwrite, RandomMode.PerComponent, new Vector3(0, 0, -180), new Vector3(0, 0, 180)); if (l.Spin != 0) Set(init, "angularVelocity", AttributeCompositionMode.Overwrite, RandomMode.PerComponent, new Vector3(0, 0, -l.Spin), new Vector3(0, 0, l.Spin));
            if (l.Frame >= 0) Set(init, "texIndex", AttributeCompositionMode.Overwrite, RandomMode.Off, (float)l.Frame); else Set(init, "texIndex", AttributeCompositionMode.Overwrite, RandomMode.Uniform, 0f, l.Frame == -2 ? 1.99f : 3.99f);
            var up = Ctx<VFXBasicUpdate>(g, new Vector2(i * 460, y + 460)); init.LinkTo(up); if (l.Gravity != 0) { var b = Blk<Gravity>(up); Val(b.inputSlots[0], new Vector3(0, l.Gravity, 0)); } if (l.Drag > 0 && wind == null) { var b = Blk<Drag>(up); b.inputSlots[0].value = l.Drag; }
            if (wind != null) { var b = Blk<Force>(up, ("Mode", UnityEditor.VFX.Block.ForceMode.Relative)); if (b.inputSlots[0].spaceable) b.inputSlots[0].space = VFXSpace.World; var s = b.inputSlots[0]; while (s.children.Count() == 1) s = s[0]; if (l.Vel != Vector3.zero) { var add = ScriptableObject.CreateInstance<UnityEditor.VFX.Operator.Add>(); add.position = new Vector2(-200, y + 460); g.AddChild(add); add.SetOperandType(0, typeof(Vector3)); add.SetOperandType(1, typeof(Vector3)); wind.outputSlots[0].Link(add.inputSlots[0]); add.inputSlots[1].value = l.Vel; add.outputSlots[0].Link(s); } else wind.outputSlots[0].Link(s); b.inputSlots[1].value = l.WindDrag; }
            if (l.Turb > 0) { var b = Blk<Turbulence>(up); foreach (var s in b.inputSlots) { if (s.name == "Intensity") s.value = l.Turb * 2f; else if (s.name == "Drag") s.value = 1.2f; else if (s.name == "frequency") s.value = .35f; } }
            var o = Ctx<VFXPlanarPrimitiveOutput>(g, new Vector2(i * 460, y + 860)); up.LinkTo(o); o.SetSettingValue("blendMode", l.Add ? VFXAbstractRenderedOutput.BlendMode.Additive : VFXAbstractRenderedOutput.BlendMode.Alpha); o.SetSettingValue("uvMode", VFXAbstractParticleOutput.UVMode.Flipbook); if (l.Size.y > 1.6f && l.F == Face.Camera && l.T != Tex.Spark) o.SetSettingValue("useSoftParticle", true);
            var tx = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Musasabi/Textures/fx_" + l.T.ToString().ToLower() + ".png"); Slot(o, "mainTexture").value = tx; var fb = Slot(o, "flipBookSize"); if (fb.property.type == typeof(FlipBook)) fb.value = new FlipBook { x = 2, y = 2 }; else fb.value = new Vector2(2, 2); var sd = o.inputSlots.FirstOrDefault(s => s.name == "softParticleFadeDistance"); if (sd != null) sd.value = .6f;
            if (l.F == Face.Camera) Blk<Orient>(o, ("mode", Orient.Mode.FaceCameraPlane)); else if (l.F == Face.Velocity) Blk<Orient>(o, ("mode", Orient.Mode.AlongVelocity)); { var b = Blk<AttributeFromCurve>(o, ("attribute", "size"), ("Composition", AttributeCompositionMode.Multiply)); b.inputSlots[0].value = l.SizeK; } if (l.Alpha != null) { var b = Blk<AttributeFromCurve>(o, ("attribute", "alpha"), ("Composition", AttributeCompositionMode.Multiply)); b.inputSlots[0].value = l.Alpha; }
        }
    }
}
