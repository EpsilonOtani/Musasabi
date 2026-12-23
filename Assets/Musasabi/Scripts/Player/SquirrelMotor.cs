using System;
using UnityEngine;

namespace Musasabi
{
    public enum MoveState : byte { Ground, Air, Climb, Vine, Swim, Stun }

    /// <summary>
    /// ムササビの移動。球の掃引で当たりを取るキネマティック制御なので、地面・幹・枝のどの向きでも同じ処理で動く。
    /// 入力は IArmInputSource から受け取るだけで、人間も NPC もまったく同じ物理に従う。
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class SquirrelMotor : MonoBehaviour
    {
        public MotorTuning Tuning;
        public IArmInputSource Input;

        public MoveState State { get; private set; } = MoveState.Ground;
        public Vector3 Velocity;
        public ArmInput Arms { get; private set; }
        public Vector3 SurfaceNormal { get; private set; } = Vector3.up;
        public float Yaw { get; private set; }
        public float BankAngle { get; private set; }
        public float Speed => Velocity.magnitude;
        public float StateTime { get; private set; }
        public float Wetness { get; private set; }
        public float WindStrength { get; private set; }
        public Vector3 WindVector { get; private set; }
        public float RunRhythm { get; private set; }
        public bool Frozen;                 // 開始演出やリザルト中
        public int CarryCount;              // 所持数。重いほど少し沈みやすい
        public VineRope Vine { get; private set; }
        public float VineT { get; private set; }

        public event Action<Vector3, float, bool> Kicked;   // 位置, 強さ, 左腕か
        public event Action<float> Landed;                  // 衝突の速さ
        public event Action Leapt, Launched, Grabbed, WingsOpened, WingsClosed;
        public event Action<float> Splashed;
        public event Action Bounced;
        public event Action<float> Bumped;

        public static int SolidMask, ClimbMask, WaterLayer;
        readonly FlickDetector _fl = new FlickDetector(), _fr = new FlickDetector();
        float _lastKickL = -9f, _lastKickR = -9f, _leapLock, _climbLock, _vineLock, _stun, _coyote;
        Vector2 _dirL, _dirR;
        bool _wasOpen;
        Vector3 _climbPoint;
        float _time; int _terrainMask;
        readonly RaycastHit[] _hits = new RaycastHit[12];
        readonly Collider[] _cols = new Collider[16];

        void Awake()
        {
            SolidMask = LayerMask.GetMask("Default", "Terrain", "Climbable", "Bounce");
            ClimbMask = LayerMask.GetMask("Climbable", "Terrain");   // 急な崖も登れる
            WaterLayer = LayerMask.NameToLayer("Water"); _terrainMask = LayerMask.GetMask("Terrain");
        }

        public void Teleport(Vector3 pos, float yaw)
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            Velocity = Vector3.zero; Yaw = yaw; BankAngle = 0; Wetness = 0; _stun = 0; Vine = null;
            SetState(MoveState.Ground); _fl.Reset(); _fr.Reset();
        }

        void SetState(MoveState s)
        {
            if (State == s) return;
            State = s; StateTime = 0f;
        }

        public void Stun(Vector3 knock)
        {
            Vine = null;
            _stun = Tuning.StunTime;
            Velocity = knock;
            SetState(MoveState.Stun);
        }
        public bool IsStunned => State == MoveState.Stun;

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 1f / 25f);
            if (Input == null || dt <= 0f) return;
            _time += dt; StateTime += dt;
            Arms = Frozen ? default : Input.Read(dt);
            _leapLock -= dt; _climbLock -= dt; _vineLock -= dt; _coyote -= dt;
            Wetness = Mathf.MoveTowards(Wetness, 0f, dt / 6f);
            RunRhythm = Mathf.MoveTowards(RunRhythm, 0f, dt * 0.45f);

            // 処理落ちしても細い枝をすり抜けないよう分割する
            int steps = Mathf.Clamp(Mathf.CeilToInt(Speed * dt / (Tuning.Radius * 0.9f)), 1, 5);
            ReadFlicks(dt);
            for (int i = 0; i < steps; i++) Simulate(dt / steps);
        }

        // ------------------------------------------------------------ 蹴り

        void ReadFlicks(float dt)
        {
            if (Frozen) return;
            if (_fl.Step(Arms.Left, dt, out var dl, out float pl)) OnFlick(true, dl, pl);
            if (_fr.Step(Arms.Right, dt, out var dr, out float pr)) OnFlick(false, dr, pr);
        }

        void OnFlick(bool left, Vector2 dir, float power)
        {
            float other = left ? _lastKickR : _lastKickL;
            Vector2 otherDir = left ? _dirR : _dirL;
            if (left) { _lastKickL = _time; _dirL = dir; } else { _lastKickR = _time; _dirR = dir; }
            float gap = _time - other;
            bool both = gap <= Tuning.LeapWindow;

            switch (State)
            {
                case MoveState.Ground:
                case MoveState.Swim:
                    if (both && _leapLock <= 0f && dir.y < -0.3f && otherDir.y < -0.3f) { Leap((dir + otherDir) * 0.5f); return; }
                    KickGround(left, dir, power, gap);
                    break;
                case MoveState.Air:
                    if (both && _coyote > 0f && dir.y < -0.3f && otherDir.y < -0.3f) Leap((dir + otherDir) * 0.5f);
                    break;
                case MoveState.Climb:
                    if (both && dir.y < -0.3f && otherDir.y < -0.3f) { ClimbLeap(); return; }
                    if (both && IsOpening(left ? dir : otherDir, left ? otherDir : dir)) { LaunchFromSurface(); return; }
                    KickClimb(left, dir, power);
                    break;
            }
        }

        static bool IsOpening(Vector2 l, Vector2 r) => l.x < -0.45f && r.x > 0.45f;

        /// <summary>倒した向きの反対へ進む。真後ろへ倒せば前進、左後ろへ倒せば右前へ。</summary>
        void KickGround(bool left, Vector2 dir, float power, float gap)
        {
            // 両腕を左右へ開く動作は「滑空の構え」なので、互いに打ち消す蹴りにはしない
            Vector3 push = Quaternion.Euler(0, Input.ViewYaw, 0) * new Vector3(-dir.x, 0, -dir.y);
            push = Vector3.ProjectOnPlane(push, SurfaceNormal).normalized;
            bool rhythm = gap > 0.09f && gap < 0.46f;
            RunRhythm = rhythm ? Mathf.Min(1f, RunRhythm + 0.3f) : RunRhythm * 0.6f;

            float max = State == MoveState.Swim ? Tuning.SwimMax : Tuning.RunMax * Mathf.Lerp(1f, Tuning.RhythmBoost, RunRhythm);
            Vector3 planar = Vector3.ProjectOnPlane(Velocity, SurfaceNormal);
            // 逆向きに蹴ったら素早く切り返す
            float along = Vector3.Dot(planar, push);
            if (along < 0f) planar -= push * along * 0.75f;
            planar -= Vector3.ProjectOnPlane(planar, push) * 0.35f;
            planar += push * (Tuning.KickSpeed * power * (State == MoveState.Swim ? 0.75f : 1f));
            planar = Vector3.ClampMagnitude(planar, Mathf.Max(max, Mathf.Min(planar.magnitude, Speed)));
            Velocity = planar + SurfaceNormal * (State == MoveState.Ground ? 1.4f : 0f);
            Kicked?.Invoke(transform.position - SurfaceNormal * Tuning.Radius, power, left);
        }

        void Leap(Vector2 dir)
        {
            Vector3 f = Quaternion.Euler(0, Input.ViewYaw, 0) * new Vector3(-dir.x, 0, -dir.y).normalized;
            float run = Mathf.Max(0f, Vector3.Dot(Velocity, f));
            Velocity = f * Mathf.Max(run * 1.05f, Tuning.LeapForward) + Vector3.up * (Tuning.LeapUp * (State == MoveState.Swim ? 0.8f : 1f));
            _leapLock = 0.35f; _coyote = 0f;
            SetState(MoveState.Air);
            Leapt?.Invoke();
        }

        // ------------------------------------------------------------ 更新

        void Simulate(float dt)
        {
            SampleWind();
            switch (State)
            {
                case MoveState.Ground: Ground(dt); break;
                case MoveState.Air: Air(dt); break;
                case MoveState.Climb: Climb(dt); break;
                case MoveState.Vine: Swing(dt); break;
                case MoveState.Swim: Swim(dt); break;
                case MoveState.Stun: Stunned(dt); break;
            }
            if (transform.position.y < -40f) Teleport(MapInfo.SafePoint(transform.position), Yaw);
        }

        void SampleWind()
        {
            WindVector = WindField.Sample(transform.position, out float wet, out float strength);
            WindStrength = strength;
            if (wet > 0f) Wetness = Mathf.Max(Wetness, wet);
        }

        void Ground(float dt)
        {
            Velocity += Vector3.down * Tuning.Gravity * dt;
            // 両スティックを前に倒し続けると踏ん張って止まる
            bool brake = Arms.Left.y > 0.6f && Arms.Right.y > 0.6f;
            Vector3 v = Velocity; float vy = v.y; v.y = 0;
            v *= Mathf.Exp(-(brake ? Tuning.BrakeFriction : Tuning.GroundFriction) * dt);
            v += WindVector * (0.12f * dt);
            // 止まっているあいだは斜面や風で少しずつ滑らないように、その場に踏みとどまる
            bool rest = Frozen || (v.sqrMagnitude < 0.12f && _coyote > 0f && StateTime > 0.15f && SurfaceNormal.y > 0.72f && WindVector.sqrMagnitude < 90f);
            if (rest) v = Vector3.zero;
            Vector3 hold = transform.position; Velocity = new Vector3(v.x, vy, v.z);
            Move(dt, out bool grounded, out var wall);
            if (rest) { transform.position = new Vector3(hold.x, transform.position.y, hold.z); Velocity = new Vector3(0f, Velocity.y, 0f); wall = default; }
            if (v.sqrMagnitude > 0.6f) Yaw = Mathf.MoveTowardsAngle(Yaw, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 620f * dt);

            if (grounded) _coyote = 0.14f;
            else if (_coyote <= 0f) { SetState(MoveState.Air); return; }
            if (wall.collider && TryClimb(wall)) return;
            if (CheckWater()) return;
            BankAngle = Mathf.Lerp(BankAngle, 0f, Ease.Damp(10f, dt));
            Orient(SurfaceNormal, dt, 14f);
        }

        void Air(float dt)
        {
            float spread = Arms.Spread, bank = Arms.Bank, pitch = Arms.Pitch;
            if (StateTime < 0.12f) spread *= StateTime / 0.12f;
            bool open = spread > 0.45f;
            if (open != _wasOpen) { _wasOpen = open; if (open) WingsOpened?.Invoke(); else WingsClosed?.Invoke(); }

            float g = Tuning.Gravity, speed = Mathf.Max(Speed, 0.01f);
            float heavy = 1f + CarryCount * 0.012f + Wetness * 0.28f;
            Vector3 fwd = Velocity / speed;
            Vector3 flat = Flat(fwd, Quaternion.Euler(0, Yaw, 0) * Vector3.forward);

            // 旋回: 体の傾きに合わせて進行方向を回す。速いほど大回りになる
            float targetBank = -bank * Tuning.MaxBank * Mathf.Clamp01(spread + 0.25f);
            BankAngle = Mathf.Lerp(BankAngle, targetBank, Ease.Damp(6.5f, dt));
            float turn = -BankAngle / Tuning.MaxBank * Tuning.TurnRate * Mathf.Lerp(1.12f, 0.74f, Mathf.InverseLerp(12f, 45f, speed));
            Quaternion rot = Quaternion.AngleAxis(turn * dt, Vector3.up);
            Velocity = rot * Velocity; fwd = rot * fwd; flat = rot * flat;
            Yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;

            // 揚力: 進行方向に垂直な上向き。腕を閉じると消え、速度があるほど強い
            Vector3 right = Vector3.Cross(Vector3.up, flat);
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            float aoa = 1f - pitch * 0.55f;                                  // 両腕を後ろ=頭を起こす
            float lift = Mathf.Min(Tuning.Lift * spread * aoa * speed * speed, g * Tuning.MaxLiftG * Mathf.Lerp(1f, 1.15f, -pitch));
            // 水平付近では重力を超えた分だけ緩やかに機首が上がるように抑える
            if (fwd.y > 0.15f) lift *= Mathf.Lerp(1f, 0.35f, Mathf.InverseLerp(0.15f, 0.65f, fwd.y));
            float drag = Mathf.Lerp(Tuning.DragClosed, Tuning.DragOpen, spread) + Tuning.DragFlare * spread * Mathf.Max(0f, -pitch);

            Vector3 acc = Vector3.down * (g * heavy) + up * lift - fwd * (drag * speed * speed);
            acc += flat * (Tuning.GlideThrust * spread * Mathf.Clamp01(1f - speed / Tuning.GlideCruise));
            // 腕を閉じる=加速。前下方へ体を投げ出す
            float closed = 1f - spread;
            acc += (flat * 0.75f + Vector3.down * 0.35f) * (Tuning.DiveThrust * closed * Mathf.Clamp01(StateTime * 1.5f - 0.35f));
            // 風: 膜を広げているほど強く受ける
            acc += WindVector * (Tuning.WindGrip * (0.15f + 0.85f * spread));

            Velocity += acc * dt;
            // 横滑りを抑えて体の向きへ揃える
            Vector3 side = Vector3.Project(Velocity, right);
            Velocity -= side * Mathf.Min(1f, Tuning.SideGrip * dt);
            Velocity = Vector3.ClampMagnitude(Velocity, Tuning.MaxAirSpeed);

            float fall = -Velocity.y;
            Move(dt, out bool grounded, out var wall);
            if (wall.collider && _climbLock <= 0f && TryClimb(wall)) return;
            if (TryGrabVine(spread)) return;
            if (CheckWater()) return;
            if (grounded && _leapLock <= 0.2f)
            {
                SetState(MoveState.Ground); _coyote = 0.14f;
                Landed?.Invoke(Mathf.Max(fall, 0f));
                float keep = Mathf.Lerp(0.95f, 0.6f, Mathf.InverseLerp(10f, 40f, fall));
                Velocity = Vector3.ProjectOnPlane(Velocity, SurfaceNormal) * keep;
                return;
            }
            float pitchDeg = -Mathf.Asin(Mathf.Clamp(Velocity.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            pitchDeg = Mathf.Clamp(pitchDeg + pitch * 14f - 6f * spread, -50f, 78f);
            Quaternion target = Quaternion.Euler(pitchDeg, Yaw, BankAngle);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Ease.Damp(9f, dt));
        }

        // ------------------------------------------------------------ 木登り

        bool TryClimb(RaycastHit wall)
        {
            if (_climbLock > 0f || ((1 << wall.collider.gameObject.layer) & ClimbMask) == 0) return false;
            if (wall.normal.y > 0.55f || wall.normal.y < -0.6f) return false;
            // 丸太の中のように天井が低い場所では登らない。走り抜けられるようにする
            if (Physics.Raycast(transform.position, Vector3.up, 3.4f, SolidMask, QueryTriggerInteraction.Ignore)) return false;
            float into = Mathf.Max(0f, -Vector3.Dot(Velocity, wall.normal));
            SurfaceNormal = wall.normal; _climbPoint = wall.point;
            // 勢いを登る力に変える
            Velocity = Vector3.up * Mathf.Min(into * 0.45f + Mathf.Max(0f, Velocity.y) * 0.5f, 10f);
            SetState(MoveState.Climb); _climbLock = 0.12f;
            Grabbed?.Invoke();
            return true;
        }

        void KickClimb(bool left, Vector2 dir, float power)
        {
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, SurfaceNormal).normalized;
            Vector3 right = Vector3.Cross(SurfaceNormal, up);           // 幹に向かって見た右
            right = -right;
            Vector3 push = (up * -dir.y + right * -dir.x).normalized;
            float along = Vector3.Dot(Velocity, push);
            if (along < 0f) Velocity -= push * along;
            Velocity = Vector3.ClampMagnitude(Velocity * 0.8f + push * (Tuning.ClimbKick * power), 13f);
            Kicked?.Invoke(_climbPoint, power, left);
        }

        void ClimbLeap()
        {
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, SurfaceNormal).normalized;
            Velocity = up * Tuning.ClimbLeap;
            Leapt?.Invoke();
        }

        /// <summary>腕を左右へ開いて幹を蹴り、そのまま滑空へ移る</summary>
        public void LaunchFromSurface()
        {
            Vector3 n = Flat(SurfaceNormal, transform.forward);
            Velocity = n * Tuning.ClimbLaunchOut + Vector3.up * Tuning.ClimbLaunchUp;
            Yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
            transform.position += n * 0.35f;
            transform.rotation = Quaternion.Euler(-15f, Yaw, 0f);
            _climbLock = 0.55f; _leapLock = 0.35f;
            SetState(MoveState.Air);
            Launched?.Invoke();
        }

        void Climb(float dt)
        {
            Velocity *= Mathf.Exp(-Tuning.ClimbFriction * dt);
            Velocity += Vector3.down * (Tuning.ClimbSlide * (1f + Wetness * 4f) * dt);
            Vector3 pos = transform.position + Velocity * dt;
            float r = Tuning.Radius;
            // 進んだ先で幹を探し直して張り付く
            Vector3 n = SurfaceNormal;
            if (Physics.SphereCast(pos + n * 1.1f, r * 0.5f, -n, out var hit, 3.2f, ClimbMask, QueryTriggerInteraction.Ignore))
            {
                SurfaceNormal = Vector3.Slerp(n, hit.normal, Ease.Damp(18f, dt)).normalized;
                _climbPoint = hit.point;
                pos = hit.point + hit.normal * (r * 0.82f);
                Velocity = Vector3.ProjectOnPlane(Velocity, SurfaceNormal);
                if (hit.normal.y > 0.72f) { transform.position = pos; SetState(MoveState.Ground); _coyote = 0.2f; Velocity += Vector3.up; return; }
                // 進行方向に別の障害物(枝や地面)
                float d = Velocity.magnitude * dt + 0.05f;
                if (Physics.SphereCast(transform.position, r * 0.6f, Velocity.normalized, out var ob, d + 0.15f, SolidMask, QueryTriggerInteraction.Ignore) && Vector3.Dot(ob.normal, Velocity) < -0.1f)
                {
                    if (ob.normal.y > 0.6f) { SetState(MoveState.Ground); SurfaceNormal = ob.normal; _climbLock = 0.4f; _coyote = 0.2f; return; }
                    if (((1 << ob.collider.gameObject.layer) & ClimbMask) != 0 && ob.normal.y > -0.6f) SurfaceNormal = ob.normal;
                    else { Velocity = Vector3.ProjectOnPlane(Velocity, ob.normal) * 0.6f; pos = transform.position; }
                }
                transform.position = pos;
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, SurfaceNormal).normalized;
                Yaw = Mathf.Atan2(-SurfaceNormal.x, -SurfaceNormal.z) * Mathf.Rad2Deg;
                BankAngle = 0f;
                if (up.sqrMagnitude > 0.1f)
                {
                    // 横へ回り込むときは体もその向きへ傾ける
                    Vector3 look = (up * 6f + Vector3.ProjectOnPlane(Velocity, SurfaceNormal)).normalized;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look, SurfaceNormal), Ease.Damp(14f, dt));
                }
                return;
            }
            // 頂上を越えた: 前へ乗り上がる
            Vector3 over = -Flat(n, transform.up);
            Velocity = over * 5.5f + Vector3.up * Mathf.Max(6.5f, Velocity.y);
            _climbLock = 0.3f; _leapLock = 0.1f;
            SetState(MoveState.Air);
        }

        // ------------------------------------------------------------ ツタ

        bool TryGrabVine(float spread)
        {
            if (spread > 0.35f || _vineLock > 0f || StateTime < 0.15f) return false;
            var v = VineRope.FindNear(transform.position, Tuning.VineGrabRadius, out float t);
            if (!v) return false;
            Vine = v; VineT = Mathf.Clamp(t, 0.35f, 0.96f);
            v.Attach(this);
            SetState(MoveState.Vine);
            Grabbed?.Invoke();
            return true;
        }

        void Swing(float dt)
        {
            if (!Vine) { SetState(MoveState.Air); return; }
            Vector3 anchor = Vine.Anchor; float len = Vine.Length * VineT;
            Vector3 rope = transform.position - anchor;
            Vector3 dir = rope.normalized;
            // 両腕を前後に振って漕ぐ
            Vector3 f = Quaternion.Euler(0, Input.ViewYaw, 0) * Vector3.forward, r = Quaternion.Euler(0, Input.ViewYaw, 0) * Vector3.right;
            Vector3 pump = f * Arms.Pitch + r * (Arms.Bank * 0.7f);
            Vector3 acc = Vector3.down * (Tuning.Gravity * 1.15f) + pump * Tuning.VinePump + WindVector * 0.4f;
            Velocity += acc * dt;
            Velocity = Vector3.ProjectOnPlane(Velocity, dir) * Mathf.Exp(-0.10f * dt);
            Velocity = Vector3.ClampMagnitude(Velocity, 30f);
            Vector3 pos = anchor + (rope + Velocity * dt).normalized * len;
            Vector3 step = pos - transform.position;
            if (step.sqrMagnitude > 1e-6f && Physics.SphereCast(transform.position, Tuning.Radius * 0.7f, step.normalized, out var hit, step.magnitude + 0.05f, SolidMask, QueryTriggerInteraction.Ignore))
            { Velocity = Vector3.Reflect(Velocity, hit.normal) * 0.4f; pos = transform.position; }
            transform.position = pos;
            Vector3 flat = Flat(Velocity, transform.forward);
            if (Velocity.sqrMagnitude > 4f) Yaw = Mathf.MoveTowardsAngle(Yaw, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 200f * dt);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(Quaternion.Euler(0, Yaw, 0) * Vector3.forward, -dir).normalized, -dir), Ease.Damp(12f, dt));
            Vine.Bend(transform.position, VineT);

            // 腕を大きく広げたら手を離して飛び出す
            if (StateTime > 0.25f && Arms.Spread > 0.6f)
            {
                Velocity = Velocity * Tuning.VineLaunch + Vector3.up * 4.5f;
                Vine.Release(); Vine = null; _vineLock = 0.9f; _leapLock = 0.3f;
                SetState(MoveState.Air);
                Launched?.Invoke();
            }
        }

        // ------------------------------------------------------------ 水・気絶

        bool CheckWater()
        {
            float level = MapInfo.WaterLevel(transform.position);
            if (transform.position.y - Tuning.Radius * 0.35f > level) return false;
            if (State != MoveState.Swim)
            {
                float hit = Speed;
                Velocity = new Vector3(Velocity.x * 0.45f, 0f, Velocity.z * 0.45f);
                SurfaceNormal = Vector3.up;
                SetState(MoveState.Swim);
                Splashed?.Invoke(hit);
            }
            return true;
        }

        void Swim(float dt)
        {
            Wetness = 1f;
            float level = MapInfo.WaterLevel(transform.position);
            Vector3 v = Velocity; v.y = 0; v *= Mathf.Exp(-1.6f * dt);
            v += MapInfo.WaterFlow(transform.position) * dt;
            float target = level + Tuning.Radius * 0.18f + Mathf.Sin(_time * 3f) * 0.05f;
            Velocity = new Vector3(v.x, Mathf.Clamp((target - transform.position.y) * 7f, -6f, 6f), v.z);
            if (v.sqrMagnitude > 0.3f) Yaw = Mathf.MoveTowardsAngle(Yaw, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 360f * dt);
            Move(dt, out bool grounded, out var wall);
            if (wall.collider && TryClimb(wall)) return;
            if (grounded && transform.position.y - Tuning.Radius * 0.6f > level - 0.1f) { SetState(MoveState.Ground); _coyote = 0.14f; return; }
            if (transform.position.y - Tuning.Radius * 0.6f > level + 0.25f) { SetState(MoveState.Air); return; }
            Orient(Vector3.up, dt, 8f);
        }

        void Stunned(float dt)
        {
            _stun -= dt;
            float level = MapInfo.WaterLevel(transform.position);
            bool inWater = transform.position.y < level;
            Velocity += Vector3.down * ((inWater ? -8f : Tuning.Gravity) * dt);
            Move(dt, out bool grounded, out _);
            float f = grounded || inWater ? 3.5f : 0.25f;
            Velocity = new Vector3(Velocity.x * Mathf.Exp(-f * dt), inWater ? Velocity.y * Mathf.Exp(-3f * dt) : Velocity.y, Velocity.z * Mathf.Exp(-f * dt));
            if (!grounded && !inWater) transform.Rotate(new Vector3(260f, 90f, 0f) * dt, Space.Self);
            else Orient(Vector3.up, dt, 8f);
            if (_stun <= 0f)
            {
                _fl.Reset(); _fr.Reset();
                SetState(inWater ? MoveState.Swim : grounded ? MoveState.Ground : MoveState.Air);
                _coyote = 0.14f; SurfaceNormal = Vector3.up;
            }
        }

        // ------------------------------------------------------------ 当たり

        void Move(float dt, out bool grounded, out RaycastHit wall)
        {
            grounded = false; wall = default;
            float r = Tuning.Radius;
            Vector3 pos = transform.position, rest = Velocity * dt;
            for (int i = 0; i < 4 && rest.sqrMagnitude > 1e-8f; i++)
            {
                float d = rest.magnitude; Vector3 dir = rest / d;
                if (!Physics.SphereCast(pos, r * 0.96f, dir, out var hit, d + 0.03f, SolidMask, QueryTriggerInteraction.Ignore)) { pos += rest; rest = Vector3.zero; break; }
                float go = Mathf.Max(0f, hit.distance - 0.03f);
                pos += dir * go;
                if (hit.collider.TryGetComponent<BouncePad>(out var pad) && hit.normal.y > 0.35f && Velocity.y < 1f)
                {
                    Velocity = pad.Bounce(Velocity); SetState(MoveState.Air); _leapLock = 0.35f; Bounced?.Invoke();
                    break;
                }
                if (hit.normal.y > 0.62f) { grounded = true; SurfaceNormal = hit.normal; }
                else if (!wall.collider || ((1 << hit.collider.gameObject.layer) & ClimbMask) != 0) wall = hit;
                float into = -Vector3.Dot(Velocity, hit.normal);
                if (into > 9f && hit.normal.y <= 0.62f && ((1 << hit.collider.gameObject.layer) & ClimbMask) == 0) Bumped?.Invoke(into);
                Velocity = Vector3.ProjectOnPlane(Velocity, hit.normal);
                rest = Vector3.ProjectOnPlane(rest - dir * go, hit.normal);
            }
            // めり込みを押し戻す
            int c = Physics.OverlapSphereNonAlloc(pos, r * 0.9f, _cols, SolidMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < c; i++)
            {
                var col = _cols[i];
                if (col is MeshCollider m && !m.convex) { if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var h, 3f + r, SolidMask, QueryTriggerInteraction.Ignore) && h.collider == col && h.normal.y > 0.5f) { float need = h.point.y + r * 0.92f - pos.y; if (need > 0f && need < 2.5f) { pos.y += need; if (h.normal.y > 0.62f) { grounded = true; SurfaceNormal = h.normal; } } } continue; }
                Vector3 p = col.ClosestPoint(pos), away = pos - p; float dist = away.magnitude;
                if (dist > 1e-4f && dist < r * 0.9f) pos += away / dist * (r * 0.9f - dist);
                else if (dist <= 1e-4f) pos += Vector3.up * 0.2f;
            }
            // 走行中は小さな凹凸に吸い付く
            if (!grounded && State == MoveState.Ground && Velocity.y < 2.2f &&
                Physics.SphereCast(pos, r * 0.96f, Vector3.down, out var g, 0.55f, SolidMask, QueryTriggerInteraction.Ignore) && g.normal.y > 0.62f)
            { pos += Vector3.down * Mathf.Max(0f, g.distance - 0.03f); grounded = true; SurfaceNormal = g.normal; if (Velocity.y > 0f) Velocity.y = 0f; }
            // 接地中は面にめり込む向きの速度を残さない(溜まると突き抜ける)
            if (grounded) { float d = Vector3.Dot(Velocity, SurfaceNormal); if (d < 0f) Velocity -= SurfaceNormal * d; }
            // 地形は高さマップなので、下に潜っていたら必ず間違い。地表へ戻す
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 160f, pos.z), Vector3.down, out var top, 160f, _terrainMask, QueryTriggerInteraction.Ignore) && top.point.y > pos.y + 0.1f && top.normal.y > 0.3f) { pos.y = top.point.y + r; if (Velocity.y < 0f) Velocity.y = 0f; }
            transform.position = pos;
        }

        void Orient(Vector3 up, float dt, float rate)
        {
            Vector3 f = Vector3.ProjectOnPlane(Quaternion.Euler(0, Yaw, 0) * Vector3.forward, up).normalized;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f, up), Ease.Damp(rate, dt));
        }

        static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            if (v.sqrMagnitude < 1e-4f) { v = fallback; v.y = 0f; }
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }
    }
}
