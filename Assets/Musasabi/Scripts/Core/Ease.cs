using System;
using System.Collections;
using UnityEngine;

namespace Musasabi
{
    public static class Ease
    {
        public static float OutCubic(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }
        public static float InCubic(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        public static float InOut(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        public static float OutBack(float t) { t = Mathf.Clamp01(t) - 1f; const float c = 1.70158f; return 1f + (c + 1f) * t * t * t + c * t * t; }
        public static float OutElastic(float t)
        {
            t = Mathf.Clamp01(t);
            return t <= 0f ? 0f : t >= 1f ? 1f : Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
        }

        /// <summary>フレームレートに依存しない減衰の割合</summary>
        public static float Damp(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

        public static IEnumerator Tween(float duration, Action<float> apply, Func<float, float> ease, bool unscaled = true)
        {
            for (float t = 0f; t < 1f; t += (unscaled ? Time.unscaledDeltaTime : Time.deltaTime) / duration)
            {
                apply(ease(t));
                yield return null;
            }
            apply(1f);
        }
    }
}
