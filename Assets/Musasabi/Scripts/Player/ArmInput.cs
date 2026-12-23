using UnityEngine;

namespace Musasabi
{
    /// <summary>左右の腕(スティック)の状態。x=外側/内側ではなく画面右が+、y=前が+。</summary>
    public struct ArmInput
    {
        public Vector2 Left;
        public Vector2 Right;
        public bool Throw;

        /// <summary>腕の広げ具合 0..1。外へ倒すほど1、前後へ互い違いに倒した旋回姿勢でも膜は張ったままにする。</summary>
        public float Spread
        {
            get
            {
                float l = ArmSpread(-Left.x, Left.y), r = ArmSpread(Right.x, Right.y);
                float opposed = Mathf.Clamp01(Mathf.Abs(Left.y - Right.y) * 0.5f);
                return Mathf.Clamp01(Mathf.Max((l + r) * 0.5f, opposed * 0.92f));
            }
        }

        /// <summary>左を前・右を後ろ = +1 (右旋回)。右を前・左を後ろ = -1 (左旋回)。</summary>
        public float Bank => Mathf.Clamp((Left.y - Right.y) * 0.5f, -1f, 1f);

        /// <summary>両腕を前 = +1 (頭を下げる)、両腕を後ろ = -1 (頭を起こす)。</summary>
        public float Pitch => Mathf.Clamp((Left.y + Right.y) * 0.5f, -1f, 1f);

        static float ArmSpread(float outward, float y)
        {
            if (outward < -0.25f) return 0f;                       // 内側へ倒す = 閉じる
            return Mathf.Clamp01(Mathf.InverseLerp(0.12f, 0.80f, outward));
        }

        public static ArmInput Lerp(ArmInput a, ArmInput b, float t) => new ArmInput
        {
            Left = Vector2.Lerp(a.Left, b.Left, t),
            Right = Vector2.Lerp(a.Right, b.Right, t),
            Throw = b.Throw
        };
    }

    public interface IArmInputSource
    {
        ArmInput Read(float dt);
        /// <summary>スティックの「前」が指すワールドのヨー角</summary>
        float ViewYaw { get; }
    }

    /// <summary>1本のスティックから「勢いよく倒した」瞬間を取り出す。</summary>
    public sealed class FlickDetector
    {
        const int N = 12;
        readonly Vector2[] _pos = new Vector2[N];
        readonly float[] _time = new float[N];
        int _head;
        float _now;
        bool _armed = true;

        public const float Window = 0.13f;     // この時間内に
        public const float RestRadius = 0.42f; // ここより内側から
        public const float FireRadius = 0.72f; // ここまで倒せば「蹴り」

        /// <summary>蹴りが成立したら true。dir は倒した向き、power は 0.55..1。</summary>
        public bool Step(Vector2 stick, float dt, out Vector2 dir, out float power)
        {
            _now += dt;
            _head = (_head + 1) % N;
            _pos[_head] = stick; _time[_head] = _now;
            dir = Vector2.zero; power = 0f;

            float mag = stick.magnitude;
            if (mag < RestRadius) { _armed = true; return false; }
            if (mag < FireRadius) return false;

            // 倒し切ったまま反対側へ素早く振り直した場合も蹴りと認める
            if (!_armed)
            {
                for (int i = 1; i < N; i++)
                {
                    int k = (_head - i + N) % N;
                    if (_now - _time[k] > Window) break;
                    if (_pos[k].magnitude > 0.5f && Vector2.Dot(_pos[k].normalized, stick.normalized) < -0.2f) { _armed = true; break; }
                }
                if (!_armed) return false;
            }

            for (int i = 1; i < N; i++)
            {
                int k = (_head - i + N) % N;
                float age = _now - _time[k];
                if (age > Window) break;
                bool rest = _pos[k].magnitude < RestRadius;
                bool swung = Vector2.Dot(_pos[k], stick) < 0f;
                if (!rest && !swung) continue;
                dir = stick.normalized;
                power = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(0.025f, Window, age));
                _armed = false;
                return true;
            }
            _armed = false; // ゆっくり倒した: 蹴りにはならない
            return false;
        }

        public void Reset() { _armed = false; _now += 1f; }
    }
}
