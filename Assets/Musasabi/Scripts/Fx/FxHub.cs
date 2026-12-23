using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace Musasabi
{
    /// <summary>単発の VFX。並び順は FxHub.Bursts とワールド構築スクリプトの一覧に対応する。</summary>
    public enum Fx { Dust, Kick, Land, Splash, Pickup, Hit, Stun, Deposit, Confetti, Leaf, Wing, Bounce, Trail, WingTip }

    /// <summary>VFX Graph の窓口。種類ごとに1つの VisualEffect を常駐させ、イベント属性(位置・向き・大きさ・色)付きで発火する。</summary>
    [DefaultExecutionOrder(60)]
    public sealed class FxHub : MonoBehaviour
    {
        static FxHub _i;
        public VisualEffect[] Bursts;
        [Header("カメラに付いて回る常駐エフェクト")] public VisualEffect Rain, SpeedStreaks, Leaves, Fireflies;
        /// <summary>層ごとの粒の数。層 n はイベント "Bn" で出る(VfxBuilder の層の並びと対応)。</summary>
        static readonly int[][] Counts = { new[] { 5 }, new[] { 4, 2 }, new[] { 10, 1, 5 }, new[] { 3, 15, 2 }, new[] { 8, 1 }, new[] { 1, 6, 9, 1 }, new[] { 1 }, new[] { 9, 1 }, new[] { 90, 16 }, new[] { 8, 2 }, new[] { 5, 1 }, new[] { 8, 2, 6 }, new[] { 1 }, new[] { 1 } };
        static readonly int[] Ev = { Shader.PropertyToID("B0"), Shader.PropertyToID("B1"), Shader.PropertyToID("B2"), Shader.PropertyToID("B3"), Shader.PropertyToID("B4") };
        static readonly int SpawnCount = Shader.PropertyToID("spawnCount"), Position = Shader.PropertyToID("position"), Velocity = Shader.PropertyToID("velocity"), Size = Shader.PropertyToID("size"), ColorId = Shader.PropertyToID("color"), Rate = Shader.PropertyToID("Rate"), Wind = Shader.PropertyToID("Wind"), Tint = Shader.PropertyToID("Tint");
        VFXEventAttribute[] _attr; readonly List<(Transform t, Color c)> _trails = new List<(Transform, Color)>(); float _trailT, _tipT, _stunT;

        void Awake() { _i = this; _attr = new VFXEventAttribute[Bursts.Length]; for (int i = 0; i < Bursts.Length; i++) if (Bursts[i]) _attr[i] = Bursts[i].CreateVFXEventAttribute(); }
        void OnDestroy() { if (_i == this) _i = null; }

        public static void Play(Fx f, Vector3 pos, Vector3 dir, float size = 1f) => Play(f, pos, dir, size, Color.white);
        public static void Play(Fx f, Vector3 pos, Vector3 dir, float size, Color c)
        {
            if (!_i) return; int k = (int)f; if (k >= _i.Bursts.Length || !_i.Bursts[k]) return;
            var a = _i._attr[k]; a.SetVector3(Position, pos); a.SetVector3(Velocity, dir); a.SetFloat(Size, size); Color l = c.linear; if (c == Color.white && SkyDirector.Instance) l *= Mathf.Lerp(1f, .5f, SkyDirector.Instance.Night); a.SetVector3(ColorId, new Vector3(l.r, l.g, l.b)); var n = Counts[k]; for (int i = 0; i < n.Length; i++) { a.SetFloat(SpawnCount, n[i]); _i.Bursts[k].SendEvent(Ev[i], a); }
        }
        public static void Trail(Transform t, Color c) { if (_i) _i._trails.Add((t, c)); }
        public static void Untrail(Transform t) { if (_i) _i._trails.RemoveAll(x => x.t == t); }

        void LateUpdate()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return; var cam = ChaseCamera.Instance; if (!cam) return; var sky = SkyDirector.Instance;
            if ((_trailT += dt) > 0.016f) { _trailT = 0f; foreach (var (t, c) in _trails) if (t) Play(Fx.Trail, t.position, Vector3.zero, 1f, c); }
            // 翼端の筋: 速いほど濃い
            if ((_tipT += dt) > 0.02f)
            {
                _tipT = 0f; foreach (var s in Squirrel.All) { if (s.State != MoveState.Air || s.Arms.Spread < 0.4f) continue; float k = Mathf.InverseLerp(17f, 40f, s.Velocity.magnitude); if (k <= 0f || (s.transform.position - cam.transform.position).sqrMagnitude > 6400f) continue; Vector3 r = s.transform.right * 1.05f, f = s.transform.forward * 0.35f; Play(Fx.WingTip, s.transform.position + r + f, s.Velocity, k); Play(Fx.WingTip, s.transform.position - r + f, s.Velocity, k); }
            }
            if ((_stunT += dt) > 0.16f) { _stunT = 0f; foreach (var s in Squirrel.All) if (s.State == MoveState.Stun) { float a = Time.time * 7f; Play(Fx.Stun, s.transform.position + s.transform.up * 1.35f + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.75f, Vector3.up, 1f); } }
            Vector3 p = cam.transform.position; Vector3 wind = WindField.Global;
            if (sky)
            {
                bool cave = Physics.Raycast(p, Vector3.up, 30f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore);
                Drive(Rain, p + Vector3.up * 14f + cam.transform.forward * 10f, sky.Rain > 0.05f && !cave ? sky.Rain * 2600f : 0f, wind * 2f); Drive(Leaves, p + cam.transform.forward * 14f, 5f + sky.WindPower * 16f, wind * 1.6f); Drive(Fireflies, p + cam.transform.forward * 12f, sky.Night > 0.4f && sky.Rain < 0.2f ? 34f : sky.Rain < 0.1f ? 14f : 0f, wind * 0.2f);
                if (Leaves) { float d = Mathf.Lerp(1f, .45f, sky.Night); Leaves.SetVector4(Tint, new Vector4(d, d, d, 1f)); } if (Fireflies) Fireflies.SetVector4(Tint, sky.Night > 0.4f ? new Vector4(1.9f, 2.6f, 0.7f, 1f) : new Vector4(1.1f, 1.05f, 0.8f, 0.6f));
            }
            var me = cam.Target; if (SpeedStreaks && me) { SpeedStreaks.transform.rotation = me.Velocity.sqrMagnitude > 4f ? Quaternion.LookRotation(me.Velocity) : Quaternion.identity; Drive(SpeedStreaks, p + me.Velocity * 0.35f, cam.CineWeight > 0.5f ? 0f : cam.SpeedFx * 90f, Vector3.zero); }
        }
        static void Drive(VisualEffect v, Vector3 pos, float rate, Vector3 wind) { if (!v) return; v.transform.position = pos; v.SetFloat(Rate, rate); if (v.HasVector3(Wind)) v.SetVector3(Wind, wind); }
    }
}
