using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Musasabi
{
    public enum Phase : byte { Lobby, Intro, Countdown, Playing, Finish, Result }

    /// <summary>試合の進行。サーバーが段階と時計を持ち、演出は各端末の MatchDirector が段階の変化を見て行う。</summary>
    public sealed class MatchManager : NetworkBehaviour
    {
        public static MatchManager Instance { get; private set; }
        public static bool IsPlaying => Instance && Instance.Current == Phase.Playing;

        public GameObject SquirrelPrefab;
        /// <summary>1プレイの長さ(秒)。検証時だけ短くできる。</summary>
        public static float MatchLength = 300f;
        public const float IntroLength = 11.5f, CountdownLength = 3.3f, FinishLength = 3.6f;
        public static bool SkipIntro;

        readonly NetworkVariable<byte> _phase = new NetworkVariable<byte>(); readonly NetworkVariable<float> _clock = new NetworkVariable<float>(); readonly NetworkVariable<int> _seed = new NetworkVariable<int>(); readonly NetworkVariable<float> _length = new NetworkVariable<float>(300f);
        float _local, _sync; int _showers;

        public Phase Current => IsSpawned ? (Phase)_phase.Value : Phase.Lobby;
        public float PhaseTime => _local;
        public float TimeLeft => Current == Phase.Playing ? Mathf.Max(0f, _length.Value - _local) : Current < Phase.Playing ? _length.Value : 0f;
        public int Seed => _seed.Value;

        public event Action<Phase> PhaseChanged;
        public event Action<int, int> HitHappened;
        /// <summary>どんぐり日和。引数は最後の1回(残り1分)かどうか</summary>
        public event Action<bool> ShowerStarted;
        public void RaiseHit(int by, int victim) => HitHappened?.Invoke(by, victim);

        static readonly string[] NpcNames = { "モモ", "クルミ", "カエデ", "ハク" };

        void Awake() => Instance = this;
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        public override void OnNetworkSpawn() { _phase.OnValueChanged += OnPhase; _clock.OnValueChanged += OnClock; _local = _clock.Value; }
        public override void OnNetworkDespawn() { _phase.OnValueChanged -= OnPhase; _clock.OnValueChanged -= OnClock; }
        void OnPhase(byte a, byte b) { _local = 0f; PhaseChanged?.Invoke((Phase)b); }
        void OnClock(float a, float b) { if (!IsServer && Mathf.Abs(b - _local) > 0.15f) _local = b; }

        // ------------------------------------------------------------ サーバー

        /// <summary>参加者を揃えて試合を始める。足りない枠は NPC が入る。</summary>
        public void ServerStart()
        {
            if (!IsServer) return;
            var used = new HashSet<int>(); var have = new HashSet<ulong>();
            foreach (var s in Squirrel.All) { used.Add(s.Slot); if (!s.IsNpc) have.Add(s.OwnerClientId); }
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                if (have.Contains(id)) continue; int slot = FreeSlot(used); if (slot < 0) break;
                string n = Session.Instance.PlayerName(id); Spawn(slot, id, false, string.IsNullOrEmpty(n) ? "プレイヤー" + (slot + 1) : n); used.Add(slot);
            }
            for (int slot; (slot = FreeSlot(used)) >= 0;) { Spawn(slot, NetworkManager.ServerClientId, true, NpcNames[slot]); used.Add(slot); }
            Begin();
        }
        static int FreeSlot(HashSet<int> used) { for (int i = 0; i < 4; i++) if (!used.Contains(i)) return i; return -1; }

        void Spawn(int slot, ulong owner, bool npc, string name)
        {
            Vector3 p = StartPoint(slot, out float yaw); var go = Instantiate(SquirrelPrefab, p, Quaternion.Euler(0, yaw, 0)); var s = go.GetComponent<Squirrel>(); s.InitSlot = (byte)slot; s.InitNpc = npc; s.InitName = name;
            go.GetComponent<NetworkObject>().SpawnWithOwnership(owner, true);
        }

        /// <summary>巣の前。巨木のほうを向く</summary>
        public static Vector3 StartPoint(int slot, out float yaw)
        {
            var m = MapInfo.Instance; Vector3 n = m.Nests[slot], d = m.GiantTree - n; d.y = 0; d.Normalize(); yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            Vector3 p = n + d * 6.5f; return MapInfo.Ground(p, out var h) ? h.point + Vector3.up * 0.7f : p + Vector3.up;
        }

        public void Begin()
        {
            _seed.Value = Environment.TickCount & 0xFFFFFF; _length.Value = MatchLength; _showers = 0;
            foreach (var s in Squirrel.All) { s.ServerReset(); Vector3 p = StartPoint(s.Slot, out float yaw); s.PlaceRpc(p, yaw, true); }
            AcornField.Instance.ServerSetup(_seed.Value); Go(SkipIntro ? Phase.Countdown : Phase.Intro);
        }
        void Go(Phase p) { _clock.Value = 0f; _local = 0f; _phase.Value = (byte)p; }

        void Update()
        {
            if (!IsSpawned) return;
            _local += Time.deltaTime; if (!IsServer) return;
            if ((_sync += Time.deltaTime) > 0.5f) { _sync = 0f; _clock.Value = _local; }
            switch (Current)
            {
                case Phase.Intro: if (_local >= IntroLength) Go(Phase.Countdown); break;
                case Phase.Countdown: if (_local >= CountdownLength) { foreach (var s in Squirrel.All) s.FreezeRpc(false); Go(Phase.Playing); } break;
                case Phase.Playing:
                    // 中盤と残り1分の2回、巨木のまわりに全員を呼び寄せる
                    bool final = TimeLeft < 60f; if (_showers < 2 && _length.Value >= 120f && (final || _showers < 1 && _length.Value >= 240f && TimeLeft < _length.Value * 0.55f)) { _showers = final ? 2 : 1; AcornField.Instance.ServerShower(final ? 34 : 24, MapInfo.Instance.GiantTree, 62f); ShowerRpc(final); }
                    if (TimeLeft <= 0f) { foreach (var s in Squirrel.All) s.FreezeRpc(true); Go(Phase.Finish); }
                    break;
                case Phase.Finish: if (_local >= FinishLength) { StageResult(); Go(Phase.Result); } break;
            }
            // 開始演出とカウントダウンの間に人が抜けたら NPC が引き継ぐのではなく、その枠はそのまま残す
        }

        void StageResult()
        {
            var order = Ranking(); var m = MapInfo.Instance; Quaternion q = Quaternion.Euler(0, m.StageYaw, 0);
            for (int i = 0; i < order.Count; i++) { Vector3 p = m.StageCenter + q * new Vector3((order[i].Slot - 1.5f) * 3.1f, 1.45f, -.9f);   /* 表彰台の上 */ order[i].PlaceRpc(p + Vector3.up * 0.56f, m.StageYaw, true); }
        }

        /// <summary>納めた数 → 所持数 → 枠番 の順で並べる</summary>
        public static List<Squirrel> Ranking()
        {
            var l = new List<Squirrel>(Squirrel.All);
            l.Sort((a, b) => a.Banked != b.Banked ? b.Banked.CompareTo(a.Banked) : a.Carry != b.Carry ? b.Carry.CompareTo(a.Carry) : a.Slot.CompareTo(b.Slot)); return l;
        }

        [Rpc(SendTo.ClientsAndHost)] void ShowerRpc(bool final) => ShowerStarted?.Invoke(final);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)] public void SkipIntroRpc(RpcParams p = default) { if (Current == Phase.Intro && _local > 0.8f && p.Receive.SenderClientId == NetworkManager.ServerClientId) Go(Phase.Countdown); }
        public void Restart() { if (IsServer && Current == Phase.Result) ServerStart(); }
    }
}
