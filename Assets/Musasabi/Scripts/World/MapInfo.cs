using System;
using UnityEngine;

namespace Musasabi
{
    /// <summary>地図の情報。Blender で作った map.json / props.json をワールド構築時に焼き込んだもの。</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class MapInfo : MonoBehaviour
    {
        [Serializable] public struct LaunchTree { public Vector3 Pos; public float Height, Radius; }

        public static MapInfo Instance { get; private set; }

        public Vector2[] River;
        public Vector3[] Nests;                 // 巣の中心(地面の高さ)
        public Vector3 GiantTree = new Vector3(0, 15, 42);
        public LaunchTree[] Trees;              // NPC が滑空の発射台に使う木
        public Vector3[] AcornPoints;
        public Vector3 StageCenter;             // 結果発表の舞台
        public float StageYaw;
        public float HalfSize = 330f;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>水面はどこでも y=0。水のない場所では地形がそれより高い。</summary>
        public static float WaterLevel(Vector3 p) => 0f;

        public static Vector3 WaterFlow(Vector3 p)
        {
            var m = Instance;
            if (!m || m.River == null || m.River.Length < 2) return Vector3.zero;
            var q = new Vector2(p.x, p.z); float best = 1e9f; Vector2 dir = Vector2.zero;
            for (int i = 0; i < m.River.Length - 1; i++)
            {
                Vector2 a = m.River[i], ab = m.River[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                float d = (q - a - ab * t).sqrMagnitude;
                if (d < best) { best = d; dir = ab.normalized; }
            }
            float k = 1f - Mathf.Clamp01((Mathf.Sqrt(best) - 9f) / 9f);
            return new Vector3(dir.x, 0, dir.y) * (7.5f * k);
        }

        public static bool Ground(Vector3 p, out RaycastHit hit, float from = 220f)
        {
            return Physics.Raycast(new Vector3(p.x, from, p.z), Vector3.down, out hit, from + 60f, LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);
        }

        public static Vector3 SafePoint(Vector3 p)
        {
            float lim = Instance ? Instance.HalfSize * 0.8f : 200f;
            p.x = Mathf.Clamp(p.x, -lim, lim); p.z = Mathf.Clamp(p.z, -lim, lim);
            return Ground(p, out var h) ? h.point + Vector3.up * 1.5f : new Vector3(0, 60, 0);
        }
    }
}
