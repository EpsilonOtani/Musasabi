#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System.Linq; using UnityEngine;

namespace Musasabi
{
    /// <summary>音量の調整用。最終出力の RMS とピーク、鳴っている音源を測る (製品ビルドには含まれない)。</summary>
    public sealed class LevelMeter : MonoBehaviour
    {
        readonly float[] _l = new float[1024], _r = new float[1024]; double _sum; long _n; float _peak; int _hot;
        public void Begin() { _sum = 0; _n = 0; _peak = 0; _hot = 0; }
        void Update() { AudioListener.GetOutputData(_l, 0); AudioListener.GetOutputData(_r, 1); for (int i = 0; i < _l.Length; i++) { float a = Mathf.Max(Mathf.Abs(_l[i]), Mathf.Abs(_r[i])); if (a > _peak) _peak = a; if (a >= 0.99f) _hot++; _sum += (_l[i] * _l[i] + _r[i] * _r[i]) * 0.5; _n++; } }
        public string Report() => $"rms {10 * System.Math.Log10(_sum / System.Math.Max(1, _n) + 1e-12):0.0} peak {20 * Mathf.Log10(_peak + 1e-6f):0.0} hot {_hot} | " + string.Join(" ", FindObjectsByType<AudioSource>().Where(a => a.isPlaying && a.volume > 0.01f && a.clip).Select(a => $"{a.clip.name}:{a.volume:0.00}"));
    }
}
#endif
