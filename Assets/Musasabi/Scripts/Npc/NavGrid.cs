using System.Collections.Generic;
using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// NPC 用の道しるべ。地形の高さを 5m 格子で読み、「目的地までの本当の遠さ」を全マスに書き込む。
    /// 崖は登れるので通れない扱いにはせず、時間がかかるぶん遠いと数える。ホストだけが使う。
    /// </summary>
    public sealed class NavGrid
    {
        const float Cell = 5f; const int N = 108; const int Far = ushort.MaxValue;
        static NavGrid _i; static MapInfo _for;
        public static NavGrid Get() { if (_i == null || _for != MapInfo.Instance) { _for = MapInfo.Instance; _i = new NavGrid(); } return _i; }

        readonly float[] _h = new float[N * N]; readonly bool[] _block = new bool[N * N]; readonly Field[] _nests = new Field[4];
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 }, DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
        readonly List<int>[] _bucket = new List<int>[1024];

        NavGrid()
        {
            for (int i = 0; i < _bucket.Length; i++) _bucket[i] = new List<int>(16); int solid = LayerMask.GetMask("Default", "Climbable");
            for (int i = 0; i < _h.Length; i++) { Vector3 p = Center(i); if (!MapInfo.Ground(p, out var g)) { _h[i] = 90f; _block[i] = true; continue; } _h[i] = g.point.y; p.y = Mathf.Max(g.point.y, 0f); _block[i] = Physics.CheckCapsule(p + Vector3.up * 1.4f, p + Vector3.up * 2.6f, 1.1f, solid, QueryTriggerInteraction.Ignore); }
        }

        static int Id(Vector3 p) => Mathf.Clamp((int)(p.x / Cell + N * 0.5f), 0, N - 1) + N * Mathf.Clamp((int)(p.z / Cell + N * 0.5f), 0, N - 1);
        static Vector3 Center(int i) => new Vector3((i % N - N * 0.5f + 0.5f) * Cell, 0, (i / N - N * 0.5f + 0.5f) * Cell);
        public float Height(Vector3 p) => _h[Id(p)];
        public static bool Inside(Vector3 p) => Mathf.Abs(p.x) < N * Cell * 0.5f - Cell && Mathf.Abs(p.z) < N * Cell * 0.5f - Cell;

        /// <summary>隣のマスへ行く手間。平地1mを1と数える</summary>
        int Step(int a, int b, bool diagonal)
        {
            float len = diagonal ? 7f : 5f, dh = _h[b] - _h[a], c = len; if (dh > 0f) c += dh > len * 0.85f ? 4f + dh * 2.4f : dh * 0.8f; if (_h[b] < -0.3f) c += len * 1.4f; if (_block[b]) c += 11f; return Mathf.Clamp((int)c, 1, 1000);
        }

        /// <summary>目的地までの遠さの地図</summary>
        public sealed class Field
        {
            internal ushort[] D; internal NavGrid G; public Vector3 Target;
            public float Cost(Vector3 p) => D[Id(p)];
            /// <summary>探索が届いている場所か(滑空で外れたら引き直す)</summary>
            public bool Known(Vector3 p) => D[Id(p)] != Far;
            /// <summary>この先の通り道。見通せて段差も小さい範囲で、なるべく先を返す</summary>
            public Vector3 Ahead(Vector3 pos, int steps)
            {
                int i = Id(pos), start = i; Vector3 last = Target; bool any = false;
                for (int s = 0; s < steps; s++)
                {
                    if (D[i] == 0) return Target; int best = -1, bd = D[i], x = i % N, z = i / N; for (int k = 0; k < 8; k++) { int nx = x + DX[k], nz = z + DZ[k]; if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue; int j = nx + nz * N; if (D[j] < bd) { bd = D[j]; best = j; } }
                    if (best < 0) break; if (any && (G._block[best] || Mathf.Abs(G._h[best] - G._h[start]) > 4f)) break; i = best; last = Center(i); last.y = G._h[i]; any = true;
                }
                return last;
            }
        }

        public Field Nest(int slot) => _nests[slot & 3] ??= To(MapInfo.Instance.Nests[slot & 3], null);

        /// <summary>target から逆向きに広げる(バケット式ダイクストラ)。from に届いたら少し先で打ち切る</summary>
        public Field To(Vector3 target, Vector3? from)
        {
            var d = new ushort[N * N]; for (int i = 0; i < d.Length; i++) d[i] = Far; int t = Id(target), stop = from.HasValue ? Id(from.Value) : -1, limit = 60000, left = 1, m = _bucket.Length - 1; foreach (var b in _bucket) b.Clear(); d[t] = 0; _bucket[0].Add(t);
            for (int c = 0; left > 0 && c < limit; c++)
            {
                var q = _bucket[c & m]; for (int k = 0; k < q.Count; k++)
                {
                    int b = q[k]; left--; if (d[b] != c) continue; if (b == stop) limit = Mathf.Min(limit, c + 70); int x = b % N, z = b / N;
                    for (int e = 0; e < 8; e++) { int nx = x + DX[e], nz = z + DZ[e]; if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue; int a = nx + nz * N, nd = c + Step(a, b, e > 3); if (nd < d[a]) { d[a] = (ushort)nd; _bucket[nd & m].Add(a); left++; } }
                }
                q.Clear();
            }
            return new Field { D = d, G = this, Target = target };
        }

        /// <summary>その場から方位 yaw へ滑空したときの着地点と、そこから目的地までを含めた手間</summary>
        public float GlideCost(Vector3 from, float yaw, Field f, out float reach)
        {
            Vector3 dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward; float best = 1e9f; reach = 0f; float goal = (new Vector2(f.Target.x - from.x, f.Target.z - from.z)).magnitude; Vector3 g = MapInfo.Instance.GiantTree; float g0 = Flat(from - g);
            for (float s = 5f; s < 220f; s += 5f) { Vector3 p = from + dir * s; if (!Inside(p)) break; float y = from.y - s * 0.30f; reach = s; float gd = Flat(p - g); if (gd < 13f && gd < g0) { best = 60f + f.Cost(p); break; }   // 巨木の幹は飛び越せない
                best = s * 0.55f + f.Cost(p) + Mathf.Max(0f, y - Height(p)) * 0.1f; if (Height(p) > y - 1f) { if (Height(p) > y + 3f) best += 14f; break; } if (Mathf.Abs(s - goal) < 4f && f.Cost(p) < 9f) break; }
            return best;
        }
        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);
        /// <summary>いちばん得な滑空の向き</summary>
        public float BestGlide(Vector3 from, Field f, out float yaw)
        {
            float to = Mathf.Atan2(f.Target.x - from.x, f.Target.z - from.z) * Mathf.Rad2Deg; Vector3 a = f.Ahead(from, 9); float path = Mathf.Atan2(a.x - from.x, a.z - from.z) * Mathf.Rad2Deg; float best = 1e9f; yaw = to;
            for (int i = 0; i < 8; i++) { float y = i == 0 ? to : i == 1 ? path : to + ((i & 1) == 0 ? 1 : -1) * (i / 2) * 24f; float c = GlideCost(from, y, f, out _); if (c < best) { best = c; yaw = y; } }
            return best;
        }
    }
}
