using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Musasabi
{
    /// <summary>加速ブラー・集中線・濡れたレンズ・気絶の揺らぎ。ChaseCamera の値を読み、効果がないときは描画自体を省く。</summary>
    public sealed class SpeedFxFeature : ScriptableRendererFeature
    {
        public Shader Shader;
        [Range(0, 2)] public float Blur = 1f, Lines = 1f;
        Material _mat; SpeedPass _pass;
        static readonly int A = UnityEngine.Shader.PropertyToID("_FxA"), B = UnityEngine.Shader.PropertyToID("_FxB"), Line = UnityEngine.Shader.PropertyToID("_FxLine");

        public override void Create() { if (Shader) _mat = CoreUtils.CreateEngineMaterial(Shader); _pass = new SpeedPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing }; }
        protected override void Dispose(bool disposing) { CoreUtils.Destroy(_mat); _mat = null; }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (!_mat || data.cameraData.cameraType != CameraType.Game || data.cameraData.renderType != CameraRenderType.Base || !Application.isPlaying) return; var cam = ChaseCamera.Instance; if (!cam || data.cameraData.camera != cam.Cam) return;
            var t = cam.Target; float speed = cam.CineWeight > 0.5f ? 0f : cam.SpeedFx, wet = 0f, stun = 0f, open = 0f; Vector2 centre = new Vector2(0.5f, 0.5f);
            if (t && cam.CineWeight < 0.5f)
            {
                if (t.IsOwner) { wet = Mathf.Clamp01(t.Motor.Wetness * 1.1f - 0.1f); open = t.State == MoveState.Air ? t.Arms.Spread : 0f; } stun = t.State == MoveState.Stun ? 1f : 0f;
                // 消失点は進む先。旋回すると集中線も流れる
                if (t.Velocity.sqrMagnitude > 25f) { Vector3 v = cam.Cam.WorldToViewportPoint(cam.transform.position + t.Velocity.normalized * 50f); if (v.z > 0f) centre = Vector2.Lerp(centre, new Vector2(Mathf.Clamp(v.x, 0.25f, 0.75f), Mathf.Clamp(v.y, 0.25f, 0.75f)), 0.8f); }
            }
            float rain = SkyDirector.Instance && cam.CineWeight < 0.5f ? SkyDirector.Instance.Rain * 0.35f : 0f; wet = Mathf.Max(wet, rain);
            // 腕を閉じた急加速では線を濃く、広げた滑空ではブラー中心の柔らかい表現にする
            float blur = speed * Mathf.Lerp(1f, 0.72f, open) * Blur, lines = Mathf.InverseLerp(0.34f, 1f, speed) * Mathf.Lerp(1f, 0.62f, open) * Lines; if (blur < 0.01f && wet < 0.01f && stun < 0.01f && cam.Impact < 0.01f) return;
            _mat.SetVector(A, new Vector4(blur, lines, wet, stun)); _mat.SetVector(B, new Vector4(centre.x, centre.y, 1f, cam.Impact)); float n = SkyDirector.Instance ? SkyDirector.Instance.Night : 0f; _mat.SetColor(Line, new Color(1f, 0.99f, 0.95f, Mathf.Lerp(0.62f, 0.34f, n)));
            _pass.Mat = _mat; renderer.EnqueuePass(_pass);
        }

        sealed class SpeedPass : ScriptableRenderPass
        {
            public Material Mat;
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>(); if (res.isActiveTargetBackBuffer) return; var src = res.activeColorTexture; var desc = graph.GetTextureDesc(src); desc.name = "_MusasabiSpeedFx"; desc.clearBuffer = false; desc.depthBufferBits = 0; desc.msaaSamples = MSAASamples.None;
                var dst = graph.CreateTexture(desc); graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(src, dst, Mat, 0), "Musasabi Speed FX"); res.cameraColor = dst;
            }
        }
    }
}
