using UnityEngine;

namespace Musasabi
{
    public enum WindKind { Updraft, Stream, Waterfall }

    /// <summary>
    /// 風のギミック。Updraft=足元から上へ吹く円柱、Stream=前方へ運ぶ筒、Waterfall=叩き落とす水の壁。
    /// 原点は Updraft では底、Stream では入口、Waterfall では水面の中央。
    /// </summary>
    public sealed class WindVolume : MonoBehaviour
    {
        public WindKind Kind;
        public float Radius = 9f;
        public float Length = 60f;
        public float Force = 16f;
        [Tooltip("脈動の速さ。0 なら一定")] public float Pulse = 0f;

        void OnEnable() => WindField.Volumes.Add(this);
        void OnDisable() => WindField.Volumes.Remove(this);

        public float Evaluate(Vector3 world, out Vector3 push)
        {
            push = Vector3.zero;
            Vector3 l = transform.InverseTransformPoint(world);
            float k;
            switch (Kind)
            {
                case WindKind.Updraft:
                    if (l.y < -2f || l.y > Length) return 0f;
                    k = 1f - Mathf.Clamp01(new Vector2(l.x, l.z).magnitude / Radius);
                    k = Ease.InOut(Mathf.Clamp01(k * 1.9f)) * (1f - Mathf.InverseLerp(Length * 0.72f, Length, l.y));
                    push = transform.up * Force;
                    // 中心へ軽く引き寄せて、流れに乗り続けやすくする
                    push -= transform.TransformDirection(new Vector3(l.x, 0, l.z)) * (Force * 0.022f);
                    break;
                case WindKind.Stream:
                    if (l.z < -4f || l.z > Length) return 0f;
                    k = 1f - Mathf.Clamp01(new Vector2(l.x, l.y).magnitude / Radius);
                    k = Ease.InOut(Mathf.Clamp01(k * 1.9f)) * (1f - Mathf.InverseLerp(Length * 0.85f, Length, l.z));
                    push = transform.forward * Force + Vector3.up * (Force * 0.30f);
                    push -= transform.TransformDirection(new Vector3(l.x, l.y, 0)) * (Force * 0.03f);
                    break;
                default:
                    if (l.y < -3f || l.y > Length || Mathf.Abs(l.x) > Radius || Mathf.Abs(l.z) > 3.2f) return 0f;
                    k = Mathf.Clamp01((3.2f - Mathf.Abs(l.z)) * 0.9f) * Mathf.Clamp01((Radius - Mathf.Abs(l.x)) * 0.8f);
                    push = Vector3.down * Force;
                    break;
            }
            if (Pulse > 0f) k *= 0.62f + 0.38f * Mathf.Sin(Time.time * Pulse + transform.position.x);
            return k;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix; Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.5f);
            if (Kind == WindKind.Updraft) Gizmos.DrawWireCube(Vector3.up * Length * 0.5f, new Vector3(Radius * 2, Length, Radius * 2));
            else if (Kind == WindKind.Stream) Gizmos.DrawWireCube(Vector3.forward * Length * 0.5f, new Vector3(Radius * 2, Radius * 2, Length));
            else Gizmos.DrawWireCube(Vector3.up * Length * 0.5f, new Vector3(Radius * 2, Length, 6.4f));
        }
    }
}
