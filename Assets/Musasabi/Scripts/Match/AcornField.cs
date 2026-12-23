using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// どんぐりの管理。1個ずつを NetworkObject にはせず、決まった出現場所の有無をビット列で同期し、
    /// 投げた・落とした分は番号付きの RPC で伝えて各端末が同じ放物線を描く。判定はサーバーだけが行う。
    /// </summary>
    public sealed class AcornField : NetworkBehaviour
    {
        public static AcornField Instance { get; private set; }
        public const float Gravity = 13f, PickRadius = 2.3f, NestRadius = 5.2f;

        public GameObject AcornPrefab;
        public int ActiveTarget = 90;

        readonly NetworkList<uint> _bits = new NetworkList<uint>();
        Vector3[] _points; Transform[] _views; float[] _pop; readonly List<float> _respawn = new List<float>();

        sealed class Loose { public int Id; public Vector3 From, To; public float T, Dur, Born; public Transform View; public int Owner; }
        sealed class Flying { public int Id; public Squirrel Owner; public Vector3 Pos, Vel; public float T; public Transform View; }
        readonly Dictionary<int, Loose> _loose = new Dictionary<int, Loose>(); readonly Dictionary<int, Flying> _fly = new Dictionary<int, Flying>(); readonly List<int> _tmp = new List<int>();
        readonly Stack<Transform> _pool = new Stack<Transform>(); int _nextId; float _chain; int _chainN;

        public IEnumerable<Vector3> Available()
        {
            for (int i = 0; i < Count; i++) if (Has(i)) yield return _points[i];
            foreach (var l in _loose.Values) if (l.T >= l.Dur) yield return l.To;
        }
        /// <summary>どんぐり日和の最中か(NPC が中央へ集まる合図)</summary>
        public bool Raining => Time.time < _rainUntil;
        float _rainUntil;
        /// <summary>巨木から遠い場所は半分の確率で見送り、全体を少し中央寄りにする。取り合いを増やすため</summary>
        static bool Remote(Vector3 p, float roll) => roll < 0.5f && (p - MapInfo.Instance.GiantTree).sqrMagnitude > 150f * 150f;
        public int Count => _points?.Length ?? 0;
        public bool Has(int i) => (i >> 5) < _bits.Count && (_bits[i >> 5] & (1u << (i & 31))) != 0;
        void SetBit(int i, bool on) { uint w = _bits[i >> 5], m = 1u << (i & 31); _bits[i >> 5] = on ? w | m : w & ~m; }

        void Awake() => Instance = this;
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            _points = MapInfo.Instance.AcornPoints; _views = new Transform[_points.Length]; _pop = new float[_points.Length];
            if (IsServer) for (int i = 0; i <= (_points.Length - 1) >> 5; i++) _bits.Add(0);
        }
        public override void OnNetworkDespawn() { ClearLocal(); if (_views != null) foreach (var v in _views) if (v) Destroy(v.gameObject); _views = null; }

        Transform Take(Vector3 p) { Transform t = _pool.Count > 0 ? _pool.Pop() : Instantiate(AcornPrefab, transform).transform; t.gameObject.SetActive(true); t.position = p; t.localScale = Vector3.one; return t; }
        void Give(Transform t) { if (!t) return; t.gameObject.SetActive(false); _pool.Push(t); }
        void ClearLocal() { foreach (var l in _loose.Values) Give(l.View); _loose.Clear(); foreach (var f in _fly.Values) Give(f.View); _fly.Clear(); }

        // ------------------------------------------------------------ サーバー

        public void ServerSetup(int seed)
        {
            var rng = new System.Random(seed); _respawn.Clear(); ClearRpc();
            for (int i = 0; i < _bits.Count; i++) _bits[i] = 0;
            int left = Mathf.Min(ActiveTarget, Count); var order = new List<int>(); for (int i = 0; i < Count; i++) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            for (int i = 0; i < order.Count && left > 0; i++) if (!Remote(_points[order[i]], (float)rng.NextDouble())) { SetBit(order[i], true); left--; }
            _rainUntil = 0f;
        }

        public void ServerThrow(Squirrel who, Vector3 from, Vector3 vel) => ThrownRpc(++_nextId, new NetworkBehaviourReference(who), from, vel);

        /// <summary>空から降ってくる「どんぐり日和」。中盤と残り1分の山場を作る。</summary>
        public void ServerShower(int n, Vector3 center, float radius)
        {
            _rainUntil = Time.time + 34f;
            for (int i = 0; i < n; i++)
            {
                Vector2 c = Random.insideUnitCircle * radius; Vector3 p = center + new Vector3(c.x, 0, c.y); if (!MapInfo.Ground(p, out var h) || h.point.y < 0.3f || h.normal.y < 0.75f) continue;
                DropRpc(++_nextId, h.point + Vector3.up * Random.Range(55f, 80f), h.point + Vector3.up * 0.45f, Random.Range(2.2f, 5.5f), -1);
            }
        }

        void ServerScatter(Vector3 from, int n, int owner)
        {
            for (int i = 0; i < n; i++)
            {
                float a = (i + Random.value * 0.6f) / n * Mathf.PI * 2f; Vector3 p = from + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(2.6f, 5f);
                Vector3 to = Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var h, 200f, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore) ? h.point : new Vector3(p.x, 0, p.z); if (to.y < 0f) to.y = 0f;
                DropRpc(++_nextId, from, to + Vector3.up * 0.45f, 0.75f + Mathf.Sqrt(Mathf.Max(0f, from.y - to.y) / Gravity) * 1.2f, owner);
            }
        }

        void ServerTick(float dt)
        {
            foreach (var s in Squirrel.All)
            {
                bool can = s.State != MoveState.Stun; Vector3 p = s.transform.position;
                if (can && s.Carry < Squirrel.MaxCarry)
                {
                    for (int i = 0; i < Count && s.Carry < Squirrel.MaxCarry; i++)
                        if (Has(i) && (_points[i] - p).sqrMagnitude < PickRadius * PickRadius && s.ServerPickup()) { SetBit(i, false); _respawn.Add(Time.time + Random.Range(14f, 30f)); PickedRpc(new NetworkBehaviourReference(s), _points[i], -1); }
                    _tmp.Clear(); foreach (var l in _loose.Values) if (l.T > l.Dur * 0.8f && (l.Owner != s.Slot || l.T > l.Dur + 0.9f) && (l.To - p).sqrMagnitude < PickRadius * PickRadius) _tmp.Add(l.Id);
                    foreach (int id in _tmp) if (s.ServerPickup()) PickedRpc(new NetworkBehaviourReference(s), _loose[id].To, id);
                }
                // 自分の巣に着いたら1個ずつ納める
                bool home = (s.NestPos + Vector3.up * 1.2f - p).sqrMagnitude < NestRadius * NestRadius;
                if (home && can && s.Carry > 0) { if (Time.time >= s.DepositAt) { s.DepositAt = Time.time + Mathf.Lerp(0.20f, 0.10f, s.DepositChain / 8f); s.DepositChain++; s.ServerDeposit(); DepositRpc(new NetworkBehaviourReference(s), s.DepositChain, s.Carry == 0); } }
                else if (s.Carry == 0 || !home) s.DepositChain = 0;
            }
            for (int i = _respawn.Count - 1; i >= 0; i--)
            {
                if (Time.time < _respawn[i]) continue; _respawn.RemoveAt(i);
                for (int k = 0; k < 20; k++) { int j = Random.Range(0, Count); if (Has(j) || Remote(_points[j], Random.value)) continue; bool near = false; foreach (var s in Squirrel.All) near |= (s.transform.position - _points[j]).sqrMagnitude < 900f; if (near) continue; SetBit(j, true); break; }
            }
            // 古い落とし物は消す
            _tmp.Clear(); foreach (var l in _loose.Values) if (l.T > 45f) _tmp.Add(l.Id); foreach (int id in _tmp) RemoveRpc(id);
            _tmp.Clear(); _tmp.AddRange(_fly.Keys); foreach (int id in _tmp) ServerFly(_fly[id], dt);
        }

        void ServerFly(Flying f, float dt)
        {
            Vector3 step = f.Vel * dt; float d = step.magnitude; if (d < 1e-4f) return;
            Squirrel hit = null; float best = 1e9f;
            foreach (var s in Squirrel.All)
            {
                if (s == f.Owner || s.State == MoveState.Stun || Time.time < s.SafeUntil) continue;
                Vector3 c = s.transform.position + Vector3.up * 0.25f; float t = Mathf.Clamp01(Vector3.Dot(c - f.Pos, step) / (d * d)); float q = (f.Pos + step * t - c).sqrMagnitude; if (q < 1.45f * 1.45f && t < best) { best = t; hit = s; }
            }
            bool wall = Physics.SphereCast(f.Pos, 0.18f, step / d, out var h, d, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore);
            if (hit && (!wall || best * d <= h.distance + 0.5f))
            {
                int drop = Mathf.Min(3, hit.Carry); hit.ServerDrop(drop); hit.SafeUntil = Time.time + hit.Motor.Tuning.StunTime + 1.8f; hit.StatStunned++; if (f.Owner) f.Owner.StatHits++;
                Vector3 k = Vector3.ClampMagnitude(f.Vel, 40f) * 0.16f + Vector3.up * 7f; hit.StunRpc(k); HitRpc(f.Id, new NetworkBehaviourReference(hit), f.Owner ? f.Owner.Slot : 0, f.Pos + step * best); ServerScatter(hit.transform.position + Vector3.up * 0.6f, drop + 1, hit.Slot); return;
            }
            if (wall || f.Pos.y < -1f || f.T > 6f) { Vector3 at = wall ? h.point + h.normal * 0.3f : f.Pos; LandRpc(f.Id, at, wall ? h.normal : Vector3.up); if (f.T < 6f) ServerScatter(at, 1, -1); return; }
        }

        // ------------------------------------------------------------ 全員へ

        [Rpc(SendTo.ClientsAndHost)] void ClearRpc() => ClearLocal();
        [Rpc(SendTo.ClientsAndHost)]
        void ThrownRpc(int id, NetworkBehaviourReference who, Vector3 from, Vector3 vel) { who.TryGet(out Squirrel s); _fly[id] = new Flying { Id = id, Owner = s, Pos = from, Vel = vel, View = Take(from) }; if (s && !s.IsOwner) s.Visual.PlayThrow(vel); FxHub.Trail(_fly[id].View, s ? s.TeamColor : Color.white); }
        [Rpc(SendTo.ClientsAndHost)] void DropRpc(int id, Vector3 from, Vector3 to, float dur, int owner) => _loose[id] = new Loose { Id = id, From = from, To = to, Dur = dur, Owner = owner, View = Take(from) };
        [Rpc(SendTo.ClientsAndHost)] void RemoveRpc(int id) { if (_loose.TryGetValue(id, out var l)) { Give(l.View); _loose.Remove(id); } }
        [Rpc(SendTo.ClientsAndHost)] void LandRpc(int id, Vector3 at, Vector3 n) { if (_fly.TryGetValue(id, out var f)) { FxHub.Untrail(f.View); Give(f.View); _fly.Remove(id); } FxHub.Play(Fx.Dust, at, n, 0.6f); AudioDirector.Play(Sfx.AcornHitWall, at, 0.7f); }
        [Rpc(SendTo.ClientsAndHost)]
        void HitRpc(int id, NetworkBehaviourReference who, int by, Vector3 at)
        {
            if (_fly.TryGetValue(id, out var f)) { FxHub.Untrail(f.View); Give(f.View); _fly.Remove(id); }
            if (who.TryGet(out Squirrel s)) { s.Visual.HitFlash(); SquirrelFx.Hit(s, by, at); MatchManager.Instance.RaiseHit(by, s.Slot); }
        }
        [Rpc(SendTo.ClientsAndHost)]
        void PickedRpc(NetworkBehaviourReference who, Vector3 at, int loose)
        {
            if (loose >= 0 && _loose.TryGetValue(loose, out var l)) { Give(l.View); _loose.Remove(loose); }
            if (who.TryGet(out Squirrel s)) SquirrelFx.Pickup(s, at);
        }
        [Rpc(SendTo.ClientsAndHost)] void DepositRpc(NetworkBehaviourReference who, int chain, bool last) { if (who.TryGet(out Squirrel s)) SquirrelFx.Deposit(s, chain, last); }

        // ------------------------------------------------------------ 更新

        void Update()
        {
            if (!IsSpawned || _views == null) return;
            float dt = Time.deltaTime; if (dt <= 0f) return;
            if (IsServer && MatchManager.IsPlaying) ServerTick(dt);
            float t = Time.time; Vector3 cam = ChaseCamera.Instance ? ChaseCamera.Instance.transform.position : Vector3.zero;
            for (int i = 0; i < _views.Length; i++)
            {
                bool on = Has(i); if (!on) { if (_views[i]) { Give(_views[i]); _views[i] = null; } continue; }
                float dist = (_points[i] - cam).sqrMagnitude; bool near = dist < 190f * 190f; if (!near) { if (_views[i]) { Give(_views[i]); _views[i] = null; } continue; }
                if (!_views[i]) { _views[i] = Take(_points[i]); _pop[i] = 0f; }
                _pop[i] = Mathf.Min(1f, _pop[i] + dt * 2f); Pose(_views[i], _points[i], t, i, Ease.OutBack(_pop[i]));
            }
            foreach (var l in _loose.Values)
            {
                l.T += dt; float k = Mathf.Clamp01(l.T / l.Dur); if (k < 1f) { Vector3 p = Vector3.Lerp(l.From, l.To, k); if (l.Owner >= 0 || l.Dur < 1.6f) p.y += Mathf.Sin(k * Mathf.PI) * 2.6f; else p.y = Mathf.Lerp(l.From.y, l.To.y, k * k); l.View.position = p; l.View.Rotate(380f * dt, 260f * dt, 0); } else { if (l.T - dt < l.Dur) { FxHub.Play(Fx.Dust, l.To, Vector3.up, 0.4f); AudioDirector.Play(Sfx.AcornDrop, l.To, 0.5f); } Pose(l.View, l.To, t, l.Id, l.T > 40f ? 0.7f + 0.3f * Mathf.Sin(t * 14f) : 1f); }
            }
            foreach (var f in _fly.Values) { f.T += dt; f.Pos += f.Vel * dt; f.Vel += Vector3.down * (Gravity * dt); f.View.position = f.Pos; f.View.Rotate(900f * dt, 0, 300f * dt, Space.Self); }
        }
        static void Pose(Transform v, Vector3 p, float t, int i, float s) { v.SetPositionAndRotation(p + Vector3.up * (0.55f + Mathf.Sin(t * 2.2f + i * 1.3f) * 0.16f), Quaternion.Euler(12f, t * 80f + i * 50f, 0)); v.localScale = Vector3.one * s; }
    }
}
