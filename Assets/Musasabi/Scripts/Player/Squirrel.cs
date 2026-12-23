using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Musasabi
{
    /// <summary>腕の向き・状態・速度。動かしている本人だけが書き、他の端末では見た目の再現に使う。</summary>
    public struct ArmState : INetworkSerializeByMemcpy, IEquatable<ArmState>
    {
        public sbyte LX, LY, RX, RY, Bank; public byte State; public short VX, VY, VZ;
        public bool Equals(ArmState o) => LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY && Bank == o.Bank && State == o.State && VX == o.VX && VY == o.VY && VZ == o.VZ;
    }

    /// <summary>
    /// 試合に参加する1匹。人間も NPC も同じ部品で、違うのは入力の出どころだけ。
    /// 権限: 移動=所有者、どんぐり・得点・気絶の判定=サーバー。
    /// </summary>
    [RequireComponent(typeof(SquirrelMotor))]
    public sealed class Squirrel : NetworkBehaviour
    {
        public const int MaxCarry = 8;
        public static readonly List<Squirrel> All = new List<Squirrel>();
        public static Squirrel Local { get; private set; }

        public SquirrelMotor Motor;
        public SquirrelVisual Visual;

        readonly NetworkVariable<byte> _slot = new NetworkVariable<byte>();
        readonly NetworkVariable<bool> _npc = new NetworkVariable<bool>();
        readonly NetworkVariable<byte> _carry = new NetworkVariable<byte>();
        readonly NetworkVariable<short> _banked = new NetworkVariable<short>();
        readonly NetworkVariable<FixedString32Bytes> _name = new NetworkVariable<FixedString32Bytes>();
        readonly NetworkVariable<ArmState> _arm = new NetworkVariable<ArmState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // サーバーが Spawn の前に入れておく初期値
        [NonSerialized] public byte InitSlot; [NonSerialized] public bool InitNpc; [NonSerialized] public string InitName = "";
        // サーバーだけが使う
        /// <summary>NPC の頭脳(人が操作するムササビでは null)</summary>
        [NonSerialized] public NpcBrain Brain;
        [NonSerialized] public float SafeUntil, NextThrow, DepositAt; [NonSerialized] public int DepositChain; [NonSerialized] public int StatThrown, StatHits, StatStunned;

        /// <summary>自分が投げた回数(操作ヒントを消すためだけに使う)</summary>
        [NonSerialized] public int StatHint;
        public int Slot => _slot.Value;
        public bool IsNpc => _npc.Value;
        public int Carry => _carry.Value;
        public int Banked => _banked.Value;
        public string DisplayName => _name.Value.ToString();
        public Color TeamColor => Palette.Team[Slot & 3];
        public Vector3 NestPos => MapInfo.Instance ? MapInfo.Instance.Nests[Slot & 3] : Vector3.zero;

        public ArmInput Arms { get; private set; }
        public MoveState State { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float BankAngle { get; private set; }
        public float Yaw => IsOwner ? Motor.Yaw : transform.eulerAngles.y;
        public float Slope { get { Vector3 f = Velocity; f.y = 0; return Vector3.Angle(transform.up, Vector3.up) * -Mathf.Sign(Vector3.Dot(transform.up, f) + 1e-4f); } }
        public bool Simulated => IsOwner;

        public event Action<int, int> CarryChanged, BankedChanged;
        float _sendAt;
        MoveState _seen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); Local = null; }

        void Awake() { if (!Motor) Motor = GetComponent<SquirrelMotor>(); if (!Visual) Visual = GetComponentInChildren<SquirrelVisual>(); Motor.enabled = false; }

        public override void OnNetworkSpawn()
        {
            if (IsServer) { _slot.Value = InitSlot; _npc.Value = InitNpc; _name.Value = InitName; }
            All.Add(this); All.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            _carry.OnValueChanged += OnCarry; _banked.OnValueChanged += OnBank; _slot.OnValueChanged += OnSlot;
            Motor.enabled = IsOwner;
            if (IsOwner)
            {
                bool npc = IsServer ? InitNpc : _npc.Value;
                Motor.Input = npc ? new NpcBrain(this) : new PlayerInputSource(); Brain = Motor.Input as NpcBrain;
                if (!npc) { Local = this; ChaseCamera.Instance?.Follow(this, true); }
            }
            Visual.Setup(this);
        }
        public override void OnNetworkDespawn()
        {
            All.Remove(this); if (Local == this) Local = null;
            _carry.OnValueChanged -= OnCarry; _banked.OnValueChanged -= OnBank; _slot.OnValueChanged -= OnSlot;
        }
        void OnCarry(byte a, byte b) => CarryChanged?.Invoke(a, b);
        void OnBank(short a, short b) => BankedChanged?.Invoke(a, b);
        void OnSlot(byte a, byte b) => Visual.Setup(this);

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner)
            {
                Arms = Motor.Arms; State = Motor.State; Velocity = Motor.Velocity; BankAngle = Motor.BankAngle; Motor.CarryCount = Carry;
                if (Arms.Throw && Carry > 0 && State != MoveState.Stun && MatchManager.IsPlaying) ThrowNow();
                if (Time.unscaledTime >= _sendAt)
                {
                    _sendAt = Time.unscaledTime + 1f / 30f;
                    sbyte Q(float v) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 127f); short W(float v) => (short)Mathf.Clamp(v * 100f, short.MinValue, short.MaxValue);
                    var s = new ArmState { LX = Q(Arms.Left.x), LY = Q(Arms.Left.y), RX = Q(Arms.Right.x), RY = Q(Arms.Right.y), Bank = Q(BankAngle / 90f), State = (byte)State, VX = W(Velocity.x), VY = W(Velocity.y), VZ = W(Velocity.z) };
                    if (!s.Equals(_arm.Value)) _arm.Value = s;
                }
            }
            else
            {
                var s = _arm.Value; float k = Ease.Damp(18f, Time.deltaTime);
                var want = new ArmInput { Left = new Vector2(s.LX, s.LY) / 127f, Right = new Vector2(s.RX, s.RY) / 127f };
                Arms = ArmInput.Lerp(Arms, want, k); Velocity = Vector3.Lerp(Velocity, new Vector3(s.VX, s.VY, s.VZ) * 0.01f, k); BankAngle = Mathf.Lerp(BankAngle, s.Bank / 127f * 90f, k); State = (MoveState)s.State;
                if (State != _seen) { Visual.RemoteState(_seen, State, Velocity); _seen = State; }
            }
        }

        // ------------------------------------------------------------ 投げる

        void ThrowNow()
        {
            if (Time.time < NextThrow) return;
            NextThrow = Time.time + 0.32f;
            Vector3 dir; Vector3 from = transform.position + transform.up * 0.75f + transform.forward * 0.5f;
            if (IsNpc) dir = transform.forward; else { var c = ChaseCamera.Instance; dir = c ? Quaternion.Euler(-4f, c.InputYaw, 0) * Vector3.forward : transform.forward; if (State == MoveState.Air && Velocity.sqrMagnitude > 1f) dir = Vector3.Slerp(dir, Velocity.normalized, 0.65f); }
            var target = AimAssist(from, dir, IsNpc ? 40f : 30f, 62f);
            const float power = 44f; Vector3 vel;
            if (target)
            {
                // 着弾までの時間を見越して先を狙い、落下分を持ち上げる
                Vector3 p = target.transform.position + Vector3.up * 0.3f; float t = Vector3.Distance(from, p) / power;
                for (int i = 0; i < 3; i++) t = Vector3.Distance(from, p + target.Velocity * t * 0.9f) / power;
                Vector3 a = p + target.Velocity * (t * 0.9f); vel = (a - from) / Mathf.Max(t, 0.05f) + Vector3.up * (AcornField.Gravity * t * 0.5f);
            }
            else vel = dir * power + Vector3.up * 5f + Velocity * 0.4f;
            StatHint++; Visual.PlayThrow(vel); ThrowRpc(from, vel);
        }

        public Squirrel AimAssist(Vector3 from, Vector3 dir, float cone, float range)
        {
            Squirrel best = null; float score = 1e9f;
            foreach (var s in All)
            {
                if (s == this || s.State == MoveState.Stun) continue;
                Vector3 d = s.transform.position - from; float m = d.magnitude; if (m > range || m < 0.5f) continue;
                float ang = Vector3.Angle(dir, d); if (ang > cone + 14f * Mathf.InverseLerp(20f, 4f, m)) continue;
                float sc = ang + m * 0.4f; if (sc >= score) continue;
                if (Physics.Linecast(from, s.transform.position, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                score = sc; best = s;
            }
            return best;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ThrowRpc(Vector3 from, Vector3 vel)
        {
            // 自己申告をそのまま信じない: 所持数・位置・速さを確かめる
            if (Carry <= 0 || !MatchManager.IsPlaying || (from - transform.position).sqrMagnitude > 64f) return;
            _carry.Value--; StatThrown++;
            AcornField.Instance.ServerThrow(this, from, Vector3.ClampMagnitude(vel, 90f));
        }

        // ------------------------------------------------------------ サーバーからの指示

        public void ServerReset() { _carry.Value = 0; _banked.Value = 0; SafeUntil = 0f; DepositChain = 0; StatThrown = StatHits = StatStunned = 0; }
        public bool ServerPickup() { if (Carry >= MaxCarry) return false; _carry.Value++; return true; }
        public void ServerDeposit() { _carry.Value--; _banked.Value++; }
        public void ServerDrop(int n) => _carry.Value = (byte)Mathf.Max(0, Carry - n);

        [Rpc(SendTo.Owner)] public void StunRpc(Vector3 knock) => Motor.Stun(knock);
        [Rpc(SendTo.Owner)]
        public void PlaceRpc(Vector3 pos, float yaw, bool frozen)
        {
            Motor.Teleport(pos, yaw); Motor.Frozen = frozen;
            if (TryGetComponent<NetworkTransform>(out var nt)) nt.Teleport(pos, Quaternion.Euler(0, yaw, 0), transform.localScale);
            if (this == Local) ChaseCamera.Instance?.Follow(this, true);
        }
        [Rpc(SendTo.Owner)] public void FreezeRpc(bool frozen) => Motor.Frozen = frozen;
    }
}
