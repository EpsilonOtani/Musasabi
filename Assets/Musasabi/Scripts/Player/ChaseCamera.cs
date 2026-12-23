using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// 追従カメラ。速度・傾き・着地などプレイヤーの動きをそのまま画面に伝える役。
    /// 画角・距離・ロール・揺れと、SpeedFx に渡す「速さの量」をここで一元管理する。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class ChaseCamera : MonoBehaviour
    {
        public static ChaseCamera Instance { get; private set; }

        public Camera Cam;
        public float Distance = 6.2f, Height = 2.1f, BaseFov = 58f;

        /// <summary>地上でスティックの「前」が指す向き</summary>
        public float InputYaw { get; private set; }
        /// <summary>演出中はここに指定した姿勢を使う(重み1で完全に演出カメラ)</summary>
        public float CineWeight; public Vector3 CinePos; public Quaternion CineRot = Quaternion.identity; public float CineFov = 45f;
        /// <summary>設定画面の「カメラの揺れ」</summary>
        public static float ShakeScale = 1f;
        public Squirrel Target { get; private set; }
        public float SpeedFx { get; private set; }
        public float FocusDistance { get; private set; } = 7f;
        public float Impact { get; private set; }

        float _yaw, _pitch = 12f, _fov = 58f, _dist = 6f, _roll, _trauma, _accel, _lastSpeed, _kick, _clip = 1f, _time;
        Vector3 _pivot, _shakePos;
        readonly RaycastHit[] _hits = new RaycastHit[8];

        void Awake() { Instance = this; if (!Cam) Cam = GetComponent<Camera>(); }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Follow(Squirrel s, bool snap)
        {
            Target = s;
            if (s && snap) { _yaw = InputYaw = s.Yaw; _pivot = s.transform.position + Vector3.up; _pitch = 12f; _dist = Distance; _lastSpeed = 0f; }
        }

        /// <summary>揺れ。amount 0..1、power は二乗で効く</summary>
        public void Shake(float amount) => _trauma = Mathf.Clamp01(_trauma + amount);
        /// <summary>画角を瞬間的に蹴る(+で広がる)</summary>
        public void Kick(float fov) => _kick = Mathf.Clamp(_kick + fov, -14f, 20f);
        public void Hit(float amount) => Impact = Mathf.Max(Impact, amount);

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f); _time += Time.unscaledDeltaTime;
            if (Target && dt > 0f) Track(dt);
            _trauma = Mathf.MoveTowards(_trauma, 0f, Time.unscaledDeltaTime * 1.5f); Impact = Mathf.MoveTowards(Impact, 0f, Time.unscaledDeltaTime * 2.6f); _kick = Mathf.Lerp(_kick, 0f, Ease.Damp(5f, Time.unscaledDeltaTime));

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, _roll); Vector3 pos = _pivot - rot * Vector3.forward * (_dist * _clip) + Vector3.up * 0.25f;
            float fov = _fov + _kick;
            if (CineWeight > 0f) { float w = Ease.InOut(CineWeight); pos = Vector3.Lerp(pos, CinePos, w); rot = Quaternion.Slerp(rot, CineRot, w); fov = Mathf.Lerp(fov, CineFov, w); }
            float s = _trauma * _trauma * ShakeScale; float N(float k) => Mathf.PerlinNoise(k * 7.3f, _time * 24f) * 2f - 1f;
            pos += rot * new Vector3(N(1), N(2), 0) * (s * 0.55f); rot *= Quaternion.Euler(N(3) * s * 3.2f, N(4) * s * 3.2f, N(5) * s * 4.5f);
            // 高速時の細かい震え: 空気抵抗を伝える
            float buzz = SpeedFx * SpeedFx * 0.06f * (1f - CineWeight) * ShakeScale; pos += rot * new Vector3(N(8), N(9), 0) * buzz;
            float min = 0.6f; if (pos.y < min) pos.y = min;     // 水面下には潜らない
            transform.SetPositionAndRotation(pos, rot);
            if (Cam) Cam.fieldOfView = Mathf.Clamp(fov, 20f, 105f);
            if (CineWeight < 0.5f && Target) FocusDistance = Mathf.Lerp(FocusDistance, Vector3.Distance(pos, Target.transform.position), Ease.Damp(8f, dt));
        }
        public void SetFocus(float d) => FocusDistance = d;

        void Track(float dt)
        {
            var t = Target; float speed = t.Velocity.magnitude; bool air = t.State == MoveState.Air || t.State == MoveState.Vine;
            _accel = Mathf.Lerp(_accel, (speed - _lastSpeed) / dt, Ease.Damp(6f, dt)); _lastSpeed = speed;

            // 速さの量: 空中は飛び始めから、地上は全力疾走でうっすら
            float k = air ? Mathf.InverseLerp(17f, 46f, speed) : Mathf.InverseLerp(15f, 30f, speed) * 0.55f;
            k += Mathf.Clamp01(_accel / 30f) * 0.22f * Mathf.Clamp01(speed / 18f);
            SpeedFx = Mathf.Lerp(SpeedFx, Mathf.Clamp01(k), Ease.Damp(k > SpeedFx ? 5f : 3f, dt));

            float yawRate = air ? 5.2f : t.State == MoveState.Climb ? 2.8f : Mathf.Lerp(0.15f, 1.7f, Mathf.InverseLerp(1.5f, 12f, speed));
            float want = t.Yaw, delta = Mathf.DeltaAngle(_yaw, want);
            // 地上で手前へ走るときは回り込まず、操作の向きが急に変わらないようにする
            if (t.State == MoveState.Ground && Mathf.Abs(delta) > 125f) yawRate *= 0.25f;
            _yaw += delta * Ease.Damp(yawRate, dt); InputYaw = _yaw;

            float vy = speed > 1f ? t.Velocity.y / speed : 0f;
            float wantPitch = t.State switch { MoveState.Air => Mathf.Clamp(11f - vy * 34f, -16f, 48f), MoveState.Climb => -20f, MoveState.Vine => 8f, _ => 13f - t.Slope * 0.35f };
            _pitch = Mathf.Lerp(_pitch, wantPitch, Ease.Damp(air ? 3.4f : 2.6f, dt));
            _roll = Mathf.Lerp(_roll, air ? t.BankAngle * 0.34f : 0f, Ease.Damp(5f, dt));

            float wantDist = Distance * (air ? Mathf.Lerp(1.08f, 0.98f, SpeedFx) : 1f) + (t.State == MoveState.Climb ? 1.6f : 0f) + Mathf.Clamp(_accel * 0.035f, -0.8f, 1.6f);
            _dist = Mathf.Lerp(_dist, wantDist, Ease.Damp(3.5f, dt));
            float wantFov = BaseFov + (air ? Mathf.Lerp(3f, 27f, Mathf.InverseLerp(12f, 52f, speed)) : Mathf.Lerp(0f, 9f, Mathf.InverseLerp(8f, 22f, speed)));
            _fov = Mathf.Lerp(_fov, wantFov, Ease.Damp(wantFov > _fov ? 4.2f : 2.4f, dt));

            // 体は少し遅れて付いてくる(縦は速め)
            Vector3 aim = t.transform.position + Vector3.up * Height * 0.62f + t.Velocity * 0.035f;
            Vector3 d = aim - _pivot; float follow = air ? 20f : 13f; _pivot += new Vector3(d.x * Ease.Damp(follow, dt), d.y * Ease.Damp(follow * 0.62f, dt), d.z * Ease.Damp(follow, dt));
            if (d.sqrMagnitude > 400f) _pivot = aim;

            // 地形や幹にめり込まない
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0); Vector3 back = rot * Vector3.back; float clip = 1f;
            int n = Physics.SphereCastNonAlloc(_pivot, 0.35f, back, _hits, _dist, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (_hits[i].distance > 0.05f) clip = Mathf.Min(clip, Mathf.Max(0.22f, (_hits[i].distance - 0.1f) / _dist));
            _clip = clip < _clip ? Mathf.Lerp(_clip, clip, Ease.Damp(22f, dt)) : Mathf.Lerp(_clip, clip, Ease.Damp(3f, dt));
        }
    }
}
