using System.Collections.Generic;
using UnityEngine;

namespace Musasabi
{
    /// <summary>天候の風と、上昇気流・風の道・滝を合わせた流れ場。</summary>
    public static class WindField
    {
        public static readonly List<WindVolume> Volumes = new List<WindVolume>();
        /// <summary>天候による全体の風(加速度)。SkyDirector が書き込む。</summary>
        public static Vector3 Global;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Volumes.Clear(); Global = Vector3.zero; }

        public static Vector3 Sample(Vector3 p, out float wet, out float strength)
        {
            Vector3 w = Global * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(4f, 45f, p.y));
            wet = 0f; strength = 0f;
            for (int i = 0; i < Volumes.Count; i++)
            {
                float k = Volumes[i].Evaluate(p, out var push);
                if (k <= 0f) continue;
                w += push * k; strength = Mathf.Max(strength, k);
                if (Volumes[i].Kind == WindKind.Waterfall) wet = Mathf.Max(wet, k);
            }
            return w;
        }
    }
}
