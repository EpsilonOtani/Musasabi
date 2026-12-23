using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musasabi
{
    /// <summary>被写界深度・ブルーム・ビネット・色収差を、カメラと空の状態に合わせて動かす。</summary>
    [DefaultExecutionOrder(80)]
    public sealed class PostDriver : MonoBehaviour
    {
        public Volume Volume; DepthOfField _dof; Bloom _bloom; Vignette _vig; ChromaticAberration _ca; ColorAdjustments _col; float _hurt;
        void Start() { var p = Volume.profile; p.TryGet(out _dof); p.TryGet(out _bloom); p.TryGet(out _vig); p.TryGet(out _ca); p.TryGet(out _col); }
        void LateUpdate()
        {
            var c = ChaseCamera.Instance; var sky = SkyDirector.Instance; if (!c || !sky || !_dof) return; bool cine = c.CineWeight > 0.6f; float sp = cine ? 0f : c.SpeedFx;
            if (cine)
            {
                // 演出カメラは玉ボケで主役を浮かせる
                _dof.mode.value = DepthOfFieldMode.Bokeh; _dof.focusDistance.value = Mathf.Max(0.5f, c.FocusDistance); _dof.focalLength.value = Mathf.Clamp(60f + c.FocusDistance * 1.6f, 60f, 150f); _dof.aperture.value = c.FocusDistance > 40f ? 11f : 4.2f;
            }
            else
            {
                // 操作中は遠景だけを柔らかくぼかす。速いほど手前からぼけて、流れていく感じを強める
                _dof.mode.value = DepthOfFieldMode.Gaussian; _dof.gaussianStart.value = Mathf.Lerp(95f, 48f, sp); _dof.gaussianEnd.value = Mathf.Lerp(330f, 190f, sp); _dof.gaussianMaxRadius.value = Mathf.Lerp(0.85f, 1.3f, sp);
            }
            _bloom.intensity.value = 0.55f + sky.Night * 0.45f; _vig.intensity.value = 0.17f + sp * 0.13f + c.Impact * 0.2f + sky.Night * 0.05f; _ca.intensity.value = Mathf.Clamp01(sp * sp * 0.30f + c.Impact * 0.8f);
            var me = Squirrel.Local; bool stun = me && c.Target == me && me.State == MoveState.Stun && !cine; _hurt = Mathf.Lerp(_hurt, stun ? 1f : 0f, Ease.Damp(5f, Time.deltaTime)); _col.saturation.value = Mathf.Lerp(12f, -45f, _hurt); _col.contrast.value = 9f; _col.postExposure.value = 0.06f + sky.Night * 0.32f;
        }
    }
}
