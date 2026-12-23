using System.Collections.Generic;
using UnityEngine;

namespace Musasabi
{
    public enum PoseMode { Play, Stand, Cheer, Sad }

    /// <summary>
    /// 手続きアニメーション。スティックの向きがそのまま左右の腕の向きになる。
    /// 尾・耳・スカーフは遅れて付いてきて、着地や蹴りでは体が伸び縮みする。
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class SquirrelVisual : MonoBehaviour
    {
        public SkinnedMeshRenderer Skin;
        public Transform Model;                 // FBX のルート
        public Transform[] CarrySlots;          // 背中のどんぐり
        public PoseMode Mode;
        public Transform LookAt;

        sealed class Bone { public Transform T; public Quaternion Rot; public Vector3 Pos, Local; }
        readonly Dictionary<string, Bone> _b = new Dictionary<string, Bone>();
        public static Vector3 StandHead = new Vector3(0, 0.19f, 0.09f); Vector3? _headBind;
        Squirrel _s; Material _fur, _face, _scarf; bool _ready;

        ArmInput _arm; float _openL, _openR, _phase, _squash, _squashV, _throw = 9f, _flash, _happy, _blink = 2f, _tilt, _lean, _upright, _yawRate, _lastYaw, _run, _hop, _carryPop; Vector3 _lastVel, _accel;
        readonly Vector3[] _tail = new Vector3[4]; Vector3 _scarfDir = Vector3.down, _earLag; Vector2 _handLiftL, _handLiftR;
        static readonly int Flash = Shader.PropertyToID("_Flash"), Eye = Shader.PropertyToID("_Eye"), Mouth = Shader.PropertyToID("_Mouth"), Flutter = Shader.PropertyToID("_Flutter"), Billow = Shader.PropertyToID("_Billow");

        public void Setup(Squirrel s)
        {
            _s = s; if (!_ready) Bind();
            int i = s.Slot & 3; _fur.SetColor("_Color", Palette.Fur[i]); _fur.SetColor("_DarkColor", Palette.FurDark[i]); _fur.SetColor("_BellyColor", Palette.FurCream[i]);
            _scarf.SetColor("_Color", Palette.Team[i]);
            if (s.IsOwner)
            {
                var m = s.Motor; m.Kicked -= OnKick; m.Landed -= OnLand; m.Leapt -= OnLeap; m.Launched -= OnLaunch; m.Splashed -= OnSplash; m.Bounced -= OnBounce; m.Bumped -= OnBump; m.WingsOpened -= OnOpen; m.WingsClosed -= OnClose; m.Grabbed -= OnGrab;
                m.Kicked += OnKick; m.Landed += OnLand; m.Leapt += OnLeap; m.Launched += OnLaunch; m.Splashed += OnSplash; m.Bounced += OnBounce; m.Bumped += OnBump; m.WingsOpened += OnOpen; m.WingsClosed += OnClose; m.Grabbed += OnGrab;
            }
            s.CarryChanged -= OnCarry; s.CarryChanged += OnCarry; ShowCarry(s.Carry);
        }

        void Bind()
        {
            _ready = true;
            foreach (var t in Model.GetComponentsInChildren<Transform>()) if (!_b.ContainsKey(t.name)) _b[t.name] = new Bone { T = t, Rot = Quaternion.Inverse(Model.rotation) * t.rotation, Pos = Model.InverseTransformPoint(t.position), Local = t.localPosition };
            var ms = Skin.materials; foreach (var m in ms) { if (m.name.StartsWith("Sq_Fur")) _fur = m; else if (m.name.StartsWith("Sq_Face")) _face = m; else _scarf = m; }
            for (int i = 0; i < 4; i++) _tail[i] = -transform.forward;
        }
        void OnDestroy() { if (_ready) { Destroy(_fur); Destroy(_face); Destroy(_scarf); } }

        // ------------------------------------------------------------ 出来事 → 見た目・音・振動
        bool Mine => _s == Squirrel.Local;
        void OnKick(Vector3 p, float power, bool left) { Squash(-1.6f * power); _hop = 0.12f; SquirrelFx.Kick(_s, p, power, left); }
        void OnLand(float v) { Squash(-Mathf.Clamp(v * 0.42f, 1.5f, 9f)); SquirrelFx.Land(_s, v); }
        void OnLeap() { Squash(4.5f); SquirrelFx.Leap(_s); }
        void OnLaunch() { Squash(5.5f); SquirrelFx.Launch(_s); }
        void OnSplash(float v) => SquirrelFx.Splash(_s, v);
        void OnBounce() { Squash(7f); SquirrelFx.Bounce(_s); }
        void OnBump(float v) { Squash(-3f); SquirrelFx.Bump(_s, v); }
        void OnOpen() { Squash(2f); SquirrelFx.Wings(_s, true); }
        void OnClose() { Squash(-1.5f); SquirrelFx.Wings(_s, false); }
        void OnGrab() { Squash(-2.5f); SquirrelFx.Grab(_s); }
        /// <summary>他の端末のムササビは、同期された状態の変化から演出を起こす</summary>
        public void RemoteState(MoveState from, MoveState to, Vector3 vel)
        {
            if (to == MoveState.Air && from == MoveState.Ground) OnLeap(); else if (to == MoveState.Air && from != MoveState.Stun) OnLaunch();
            else if (to == MoveState.Ground && from == MoveState.Air) OnLand(Mathf.Max(6f, -vel.y)); else if (to == MoveState.Swim) OnSplash(vel.magnitude); else if (to == MoveState.Climb || to == MoveState.Vine) OnGrab();
        }
        void OnCarry(int a, int b) { ShowCarry(b); if (b > a) { _happy = 0.55f; _carryPop = 1f; Squash(2.2f); } }
        void ShowCarry(int n) { if (CarrySlots != null) for (int i = 0; i < CarrySlots.Length; i++) if (CarrySlots[i]) CarrySlots[i].gameObject.SetActive(i < n); }
        public void PlayThrow(Vector3 vel) { _throw = 0f; Squash(2.5f); SquirrelFx.Throw(_s, vel); }
        public void HitFlash() { _flash = 1f; Squash(-7f); }
        void Squash(float v) => _squashV += v;

        // ------------------------------------------------------------ 骨の操作 (すべてモデル空間の回転で指定する)
        void Turn(string n, Quaternion delta) { var b = _b[n]; b.T.rotation = Model.rotation * delta * b.Rot; }
        void Aim(string n, string child, Vector3 dirModel, float stretch)
        {
            Bone b = _b[n], c = _b[child]; Vector3 bind = (c.Pos - b.Pos).normalized;
            b.T.rotation = Model.rotation * Quaternion.FromToRotation(bind, dirModel.normalized) * b.Rot; c.T.localPosition = c.Local * stretch;
        }
        /// <summary>二つの骨で target(モデル空間)へ手足を届かせる。足りない分は伸び、余る分は肘・膝を曲げる。</summary>
        void Limb(string up, string lo, string end, Vector3 target, Vector3 pole, Quaternion endDelta)
        {
            Bone A = _b[up], B = _b[lo], C = _b[end]; Vector3 a = Model.InverseTransformPoint(A.T.position); Vector3 d = target - a; float D = Mathf.Max(d.magnitude, 0.02f);
            float u = (B.Pos - A.Pos).magnitude, l = (C.Pos - B.Pos).magnitude, L = u + l, st = 1f; if (D > L * 0.97f) st = Mathf.Min(D / (L * 0.97f), 2.6f); else if (D < L * 0.62f) st = Mathf.Max(D / (L * 0.62f), 0.45f);
            u *= st; l *= st; D = Mathf.Min(D, (u + l) * 0.999f); Vector3 dir = d.normalized; float ca = Mathf.Clamp((u * u + D * D - l * l) / (2f * u * D), -1f, 1f), sa = Mathf.Sqrt(1f - ca * ca);
            Vector3 side = Vector3.ProjectOnPlane(pole, dir).normalized, elbow = a + (dir * ca + side * sa) * u; Aim(up, lo, elbow - a, st); Aim(lo, end, a + dir * D - elbow, st); Turn(end, endDelta);
        }

        void LateUpdate()
        {
            if (!_s || !_ready) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
            float t = Time.time; var state = Mode == PoseMode.Play ? _s.State : MoveState.Ground; Vector3 vel = Mode == PoseMode.Play ? _s.Velocity : Vector3.zero; float speed = vel.magnitude; bool air = state == MoveState.Air; bool stun = state == MoveState.Stun;
            _accel = Vector3.Lerp(_accel, (vel - _lastVel) / dt, Ease.Damp(8f, dt)); _lastVel = vel; float yaw = transform.eulerAngles.y; _yawRate = Mathf.Lerp(_yawRate, Mathf.DeltaAngle(_lastYaw, yaw) / dt, Ease.Damp(9f, dt)); _lastYaw = yaw;
            _arm = ArmInput.Lerp(_arm, Mode == PoseMode.Play ? _s.Arms : default, Ease.Damp(24f, dt));

            // 伸び縮み(ばね)
            _squashV += (-_squash * 260f - _squashV * 15f) * dt; _squash += _squashV * dt; float sq = Mathf.Clamp(_squash, -0.36f, 0.36f);
            Model.localScale = new Vector3(1f - sq * 0.5f, 1f + (air ? -sq * 0.3f : sq), 1f + (air ? sq : -sq * 0.5f)); _hop = Mathf.MoveTowards(_hop, 0f, dt * 0.8f);

            _upright = Mathf.Lerp(_upright, Mode == PoseMode.Play ? 0f : 1f, Ease.Damp(7f, dt)); float run = Mathf.InverseLerp(2f, 16f, speed) * (state == MoveState.Ground || state == MoveState.Climb || state == MoveState.Swim ? 1f : 0f); _run = Mathf.Lerp(_run, run, Ease.Damp(8f, dt)); _phase += (4f + speed * 0.95f) * dt * (0.15f + _run);
            float breath = Mathf.Sin(t * 2.6f + _s.Slot) * 0.012f, gallop = Mathf.Sin(_phase * 2f) * 0.055f * _run;
            float cheer = Mode == PoseMode.Cheer ? Mathf.Abs(Mathf.Sin(t * 7f + _s.Slot)) : 0f;
            _tilt = Mathf.Lerp(_tilt, air ? Mathf.Clamp((_openL - _openR) * 10f, -12f, 12f) : Mathf.Clamp(-_yawRate * 0.05f, -14f, 14f), Ease.Damp(8f, dt)); _lean = Mathf.Lerp(_lean, Mathf.Sin(_phase * 2f + 1f) * 9f * _run, Ease.Damp(16f, dt));

            // 胴
            Quaternion up = Quaternion.Euler(-60f * _upright, 0, 0); Bone hips = _b["Hips"]; hips.T.position = Model.TransformPoint(hips.Pos + new Vector3(0, breath + gallop + _hop * 0.5f + 0.05f * _upright + cheer * 0.22f, 0.02f * _upright));
            Turn("Hips", up * Quaternion.Euler(_lean, _tilt * 0.4f, _tilt * 0.5f)); Turn("Spine", up * Quaternion.Euler(0, 0, _tilt * 0.2f)); Turn("Chest", up * Quaternion.Euler(-_lean, -_tilt * 0.4f, -_tilt * 0.2f));
            // 頭: 進む先を見る。滑空中は水平線へ顔を向ける
            float pitch = Mathf.DeltaAngle(0, transform.eulerAngles.x); Quaternion head = Quaternion.Euler((air ? -pitch * 0.55f : 0f) + _lean * 0.5f + (Mode == PoseMode.Sad ? 24f : 0f), Mathf.Clamp(_yawRate * 0.10f, -24f, 24f), air ? -_s.BankAngle * 0.35f : Mathf.Sin(t * 0.7f + _s.Slot * 2f) * 3f * (1f - _run) + (Mode == PoseMode.Cheer ? Mathf.Sin(t * 7f) * 6f : 0f));
            if (LookAt) { Vector3 l = Model.InverseTransformDirection(LookAt.position - _b["Head"].T.position); float ay = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, -55f, 55f), ax = Mathf.Clamp(-Mathf.Atan2(l.y, new Vector2(l.x, l.z).magnitude) * Mathf.Rad2Deg, -30f, 25f); head = Quaternion.Euler(ax, ay, 0) * head; }
            if (stun) head = Quaternion.Euler(Mathf.Sin(t * 9f) * 14f, Mathf.Sin(t * 6f) * 20f, Mathf.Cos(t * 9f) * 16f); Turn("Head", head);
            // 立ち姿では胴だけ起き上がるので、顎がスカーフに埋もれないよう頭を持ち上げる
            { Transform h = _b["Head"].T; _headBind ??= h.localPosition; h.localPosition = _headBind.Value; h.position += Model.TransformVector(StandHead * _upright); }
            _earLag = Vector3.Lerp(_earLag, new Vector3(Mathf.Clamp(speed * 1.1f, 0f, 42f) + (Mode == PoseMode.Sad ? 34f : 0f), 0, 0), Ease.Damp(7f, dt)); float tw = Mathf.PerlinNoise(t * 1.7f, _s.Slot * 9f) > 0.72f ? Mathf.Sin(t * 40f) * 8f : 0f;
            Turn("Ear.L", head * Quaternion.Euler(-_earLag.x, 0, _earLag.x * 0.3f + tw)); Turn("Ear.R", head * Quaternion.Euler(-_earLag.x, 0, -_earLag.x * 0.3f));

            // 腕と脚。左 = -X
            _throw += dt; _openL = Arm(-1, _arm.Left, _openL, "L", state, dt, t, cheer); _openR = Arm(1, _arm.Right, _openR, "R", state, dt, t, cheer);

            // 尾: 向きのばねで遅れて付いてくる
            Vector4 deg = air ? new Vector4(-6, -12, -6, 6) : Mode != PoseMode.Play ? new Vector4(48, 82, 104, 78) : Vector4.Lerp(new Vector4(62, 82, 96, 70), new Vector4(26, 22, 18, 26), _run); if (stun) deg = new Vector4(0, -8, -8, -4); if (state == MoveState.Vine) deg = new Vector4(-55, -60, -50, -30);
            for (int i = 0; i < 4; i++)
            {
                float a = deg[i] * Mathf.Deg2Rad; Vector3 want = transform.rotation * new Vector3(Mathf.Sin(t * 2.1f + _s.Slot + i * 0.6f) * 0.10f * (1f - _run) + Mathf.Clamp(_yawRate * 0.0022f, -0.4f, 0.4f) * (i + 1) * 0.5f, Mathf.Sin(a), -Mathf.Cos(a));
                want += -_accel * 0.006f * (i + 1) * 0.5f + (air ? new Vector3(0, Mathf.Sin(t * 13f - i * 1.1f) * 0.05f * Mathf.InverseLerp(10f, 45f, speed), 0) : Vector3.zero);
                _tail[i] = Vector3.Slerp(_tail[i], want.normalized, Ease.Damp(17f - i * 3.2f, dt)); if (i < 3) Aim($"Tail{i + 1}", $"Tail{i + 2}", Model.InverseTransformDirection(_tail[i]), 1f); else { var b = _b["Tail4"]; Vector3 bind = (b.Pos - _b["Tail3"].Pos).normalized; b.T.rotation = Model.rotation * Quaternion.FromToRotation(bind, Model.InverseTransformDirection(_tail[3]).normalized) * b.Rot; }
            }
            // スカーフの端: 風を受けて左後ろへなびく
            Vector3 rel = transform.InverseTransformDirection(vel - WindField.Global * 1.5f); Vector3 sd = new Vector3(-Mathf.Clamp(rel.z * 0.07f, 0f, 1.6f) + Mathf.Sin(t * (5f + speed * 0.25f)) * 0.14f, -0.8f + Mathf.Clamp(-rel.y * 0.04f, -0.4f, 1.1f), -Mathf.Clamp(rel.z * 0.03f, -0.2f, 0.5f) + Mathf.Sin(t * 7f) * 0.05f).normalized; _scarfDir = Vector3.Slerp(_scarfDir, sd, Ease.Damp(12f, dt));
            Aim("Scarf1", "Scarf2", up * _scarfDir, 1f); { var b = _b["Scarf2"]; Vector3 bind = (b.Pos - _b["Scarf1"].Pos).normalized; b.T.rotation = Model.rotation * Quaternion.FromToRotation(bind, up * Quaternion.Euler(0, 0, Mathf.Sin(t * (8f + speed * 0.2f)) * 16f) * _scarfDir) * b.Rot; }

            // 背中のどんぐり
            _carryPop = Mathf.MoveTowards(_carryPop, 0f, dt * 3f); if (CarrySlots != null) for (int i = 0; i < CarrySlots.Length; i++) if (CarrySlots[i] && CarrySlots[i].gameObject.activeSelf) { float pop = i == _s.Carry - 1 ? 1f + 0.8f * _carryPop * Mathf.Sin(_carryPop * 9f) : 1f; CarrySlots[i].localScale = Vector3.one * (0.30f * pop); CarrySlots[i].localRotation = Quaternion.Euler(Mathf.Sin(t * 9f + i) * 10f * _run - 14f, i * 77f, 0); }

            // 表情と膜
            _blink -= dt; if (_blink < -0.11f) _blink = Random.Range(1.4f, 4.6f); _happy -= dt; _flash = Mathf.MoveTowards(_flash, 0f, dt * 5f); float eye = stun ? 2 : _happy > 0f || Mode == PoseMode.Cheer ? 1 : _blink < 0f ? 3 : 0, mouth = stun || Mode == PoseMode.Sad ? 3 : _happy > 0f || Mode == PoseMode.Cheer || (air && speed > 27f) ? 2 : _run > 0.5f ? 1 : 0;
            _face.SetFloat(Eye, eye); _face.SetFloat(Mouth, mouth); _fur.SetFloat(Flash, _flash); float open = air ? (_openL + _openR) * 0.5f : 0f; _fur.SetFloat(Flutter, air ? Mathf.Lerp(0.01f, 0.055f, Mathf.InverseLerp(8f, 45f, speed)) * open : 0f); _fur.SetVector(Billow, transform.up * (0.13f * open * Mathf.InverseLerp(4f, 24f, speed)));
        }

        float Arm(int side, Vector2 stick, float open, string L, MoveState state, float dt, float t, float cheer)
        {
            float outward = stick.x * side, y = stick.y; string S = "." + L; Vector3 o = new Vector3(side, 0, 0); Vector3 hand, foot; Vector3 pole, legPole; Quaternion hr, fr; bool air = state == MoveState.Air || state == MoveState.Vine;
            float want = state == MoveState.Air ? Mathf.Clamp01(Mathf.Max(Mathf.InverseLerp(0.1f, 0.8f, outward), Mathf.Abs(_arm.Left.y - _arm.Right.y) * 0.46f)) : 0f; if (outward < -0.25f) want = 0f; open = Mathf.Lerp(open, want, Ease.Damp(15f, dt));
            Vector3 sh = Model.InverseTransformPoint(_b["ArmU" + S].T.position), hp = Model.InverseTransformPoint(_b["LegU" + S].T.position);
            float speed = _s.Velocity.magnitude, shake = Mathf.Sin(t * 31f + side) * 0.012f * Mathf.InverseLerp(22f, 50f, speed);
            if (state == MoveState.Air)
            {
                float f = y > 0f ? Mathf.Lerp(-0.62f, 1f, y) : Mathf.Lerp(-0.62f, -1f, -y);
                Vector3 closed = (o * 0.24f + new Vector3(0, -0.10f, f)).normalized * 0.40f, spread = (o + new Vector3(0, 0.12f - Mathf.Abs(y) * 0.06f, 0.36f + y * 0.80f)).normalized * Mathf.Lerp(0.74f, 0.78f, Mathf.Abs(y));
                hand = sh + Vector3.Lerp(closed, spread, open) + new Vector3(0, shake, 0);
                foot = hp + Vector3.Lerp((o * 0.20f + new Vector3(0, -0.02f, -1f)).normalized * 0.40f, (o + new Vector3(0, 0.03f, -0.44f + y * 0.26f)).normalized * 0.68f, open) + new Vector3(0, -shake, 0);
                pole = new Vector3(side * 0.3f, 0.6f, -0.2f); legPole = new Vector3(side * 0.3f, 0.6f, 0.3f); Vector3 hd = hand - sh, fd = foot - hp; hr = Quaternion.FromToRotation((_b["Hand" + S].Pos - _b["ArmL" + S].Pos).normalized, hd.normalized); fr = Quaternion.FromToRotation((_b["Foot" + S].Pos - _b["LegL" + S].Pos).normalized, fd.normalized);
            }
            else if (state == MoveState.Vine)
            {
                hand = sh + new Vector3(-side * 0.07f, 0.55f + side * 0.05f, 0.06f); foot = hp + new Vector3(side * 0.02f, -0.24f, -0.06f + Mathf.Sin(t * 3f + side) * 0.10f + _arm.Pitch * 0.2f); pole = new Vector3(side, 0, 0.2f); legPole = new Vector3(side, 0, 1f); hr = Quaternion.Euler(-80, 0, 0) * Yaw(side, 0); fr = Yaw(side, 0);
            }
            else if (state == MoveState.Stun)
            {
                hand = sh + o * 0.30f + new Vector3(0, Mathf.Sin(t * 17f + side * 2f) * 0.16f, 0.14f); foot = hp + o * 0.24f + new Vector3(0, Mathf.Sin(t * 15f - side) * 0.14f, -0.16f); pole = legPole = Vector3.up; hr = Quaternion.identity; fr = Quaternion.identity;
            }
            else
            {
                // 立ち・走り: スティックを倒した方へ手を伸ばす。前へ戻すときは手を浮かせる
                float lift = Mathf.Max(0f, y + 0.15f) * 0.18f + Mathf.Max(0f, Mathf.Sin(_phase * 2f + (side > 0 ? 0.5f : 0f))) * 0.16f * _run; float stride = Mathf.Cos(_phase * 2f + (side > 0 ? 0.5f : 0f)) * 0.20f * _run;
                hand = new Vector3(side * 0.165f + stick.x * 0.26f, 0.055f + lift, 0.235f + y * 0.34f + stride * 0.6f); foot = new Vector3(side * 0.24f - stick.x * 0.04f, 0.045f + Mathf.Max(0f, -Mathf.Sin(_phase * 2f + 0.9f)) * 0.14f * _run, -0.20f - stride - y * 0.08f);
                if (_upright > 0.01f) { Vector3 uh = Mode == PoseMode.Cheer ? sh + new Vector3(side * (0.22f + 0.05f * Mathf.Sin(t * 14f)), 0.36f + cheer * 0.10f, 0.10f) : sh + new Vector3(-side * 0.045f, Mode == PoseMode.Sad ? -0.26f : -0.07f + Mathf.Sin(t * 2.6f) * 0.01f, 0.20f); hand = Vector3.Lerp(hand, uh, _upright); foot = Vector3.Lerp(foot, new Vector3(side * 0.20f, 0.045f + cheer * 0.10f, -0.10f), _upright); }
                pole = new Vector3(side * 0.5f, 0.1f, -1f); legPole = new Vector3(side * 0.6f, 0.2f, 1f); hr = Quaternion.Euler(_upright > 0.5f ? -30f : lift * 120f, 0, 0) * Yaw(side, 8f); fr = Yaw(side, 16f);
            }
            if (side > 0 && _throw < 0.30f) { float k = _throw / 0.30f; float a = Mathf.Lerp(150f, -20f, Ease.OutCubic(k)) * Mathf.Deg2Rad; hand = Vector3.Lerp(sh + new Vector3(0.20f, Mathf.Sin(a) * 0.45f + 0.05f, Mathf.Cos(a) * 0.45f), hand, Ease.InCubic(k)); }
            Limb("ArmU" + S, "ArmL" + S, "Hand" + S, hand, pole, hr); Limb("LegU" + S, "LegL" + S, "Foot" + S, foot, legPole, fr); return open;
        }
        /// <summary>掌を下に向けたまま、横向きの手先を前へ向ける</summary>
        static Quaternion Yaw(int side, float splay) => Quaternion.Euler(-14f, side * (splay - 66f), 0);
    }
}
