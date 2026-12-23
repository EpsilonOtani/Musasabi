using System.Collections.Generic;
using UnityEngine;

namespace Musasabi
{
    /// <summary>つかまって振り子のように飛べるツタ。原点が付け根で、見た目のメッシュは長さ1(下向き)。</summary>
    public sealed class VineRope : MonoBehaviour
    {
        static readonly List<VineRope> All = new List<VineRope>();
        public float Length = 18f;
        public Transform Visual;
        public Vector3 Anchor => transform.position;

        SquirrelMotor _rider;
        Vector3 _dir = Vector3.down, _vel;
        float _seed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
        void OnEnable() { All.Add(this); _seed = transform.position.x * 1.7f + transform.position.z; }
        void OnDisable() => All.Remove(this);

        /// <summary>pos から radius 以内のツタを探す。t は付け根=0、先端=1。</summary>
        public static VineRope FindNear(Vector3 pos, float radius, out float t)
        {
            VineRope best = null; float bd = radius; t = 0f;
            for (int i = 0; i < All.Count; i++)
            {
                var v = All[i];
                if (v._rider) continue;
                Vector3 a = v.Anchor;
                if (Mathf.Abs(pos.x - a.x) > radius + 8f || Mathf.Abs(pos.z - a.z) > radius + 8f) continue;
                float s = Mathf.Clamp(Vector3.Dot(pos - a, v._dir) / v.Length, 0.2f, 1f);
                float d = Vector3.Distance(pos, a + v._dir * (v.Length * s));
                if (d < bd) { bd = d; best = v; t = s; }
            }
            return best;
        }

        public void Attach(SquirrelMotor m) => _rider = m;
        public void Release() { if (_rider) _vel = _rider.Velocity / Length; _rider = null; }
        public void Bend(Vector3 at, float t) => _dir = (at - Anchor).normalized;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (_rider && _rider.Vine != this) _rider = null;
            if (!_rider)
            {
                Vector3 rest = (Vector3.down + WindField.Global * 0.03f + new Vector3(Mathf.Sin(Time.time * 0.7f + _seed), 0, Mathf.Cos(Time.time * 0.53f + _seed)) * 0.05f).normalized;
                _vel += (rest - _dir) * (9f * dt); _vel *= Mathf.Exp(-0.8f * dt);
                _dir = (_dir + _vel * dt).normalized;
            }
            if (Visual) Visual.rotation = Quaternion.FromToRotation(Vector3.down, _dir);
        }
    }
}
