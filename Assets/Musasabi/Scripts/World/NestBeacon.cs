using UnityEngine;

namespace Musasabi
{
    /// <summary>巣の場所を遠くから示す光の柱。自分の巣だけ明るく、荷物を持っていると強く光る。</summary>
    public sealed class NestBeacon : MonoBehaviour
    {
        public int Slot; public MeshRenderer Pillar; static readonly int C = Shader.PropertyToID("_Color"); MaterialPropertyBlock _b; float _k;
        void LateUpdate()
        {
            if (!Pillar) return; var me = Squirrel.Local; bool mine = me && me.Slot == Slot; float want = !MatchManager.IsPlaying ? 0f : mine ? 0.30f + 0.09f * me.Carry : 0.05f; if (mine && (me.transform.position - transform.position).sqrMagnitude < 400f) want *= 0.35f; _k = Mathf.Lerp(_k, want, Ease.Damp(3f, Time.deltaTime));
            _b ??= new MaterialPropertyBlock(); _b.SetColor(C, Palette.Team[Slot] * new Color(1, 1, 1, _k)); Pillar.SetPropertyBlock(_b); Pillar.enabled = _k > 0.01f;
        }
    }
}
