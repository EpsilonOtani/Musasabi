using UnityEngine;

namespace Musasabi
{
    /// <summary>乗ると跳ね上がるキノコや大きな葉。</summary>
    public sealed class BouncePad : MonoBehaviour
    {
        public float Power = 24f;
        public Transform Visual;
        float _t = 9f;
        Vector3 _scale;

        void Awake() { if (!Visual) Visual = transform; _scale = Visual.localScale; enabled = false; }

        public Vector3 Bounce(Vector3 v)
        {
            _t = 0f; enabled = true;
            Vector3 flat = new Vector3(v.x, 0, v.z);
            // 高く落ちるほど少しだけ余計に跳ねる
            return flat * 1.02f + Vector3.up * Mathf.Max(Power, Mathf.Min(-v.y * 0.95f, Power * 1.5f));
        }

        void Update()
        {
            _t += Time.deltaTime;
            float k = Mathf.Exp(-_t * 4.5f) * Mathf.Cos(_t * 22f);
            Visual.localScale = Vector3.Scale(_scale, new Vector3(1f + k * 0.16f, 1f - k * 0.34f, 1f + k * 0.16f));
            if (_t > 1.4f) { Visual.localScale = _scale; enabled = false; }
        }
    }
}
