using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musasabi
{
    /// <summary>
    /// 草や花の大量描画。区画ごとに行列を焼いておき、カメラの近くの区画だけを GPU インスタンシングで描く。
    /// 遠い草はシェーダー側で縮めて消すので、境目が目立たない。
    /// </summary>
    [ExecuteAlways]
    public sealed class GrassField : MonoBehaviour
    {
        [Serializable] public sealed class Kind { public string Name; public Mesh Mesh; public Material Material; public float Range = 60f; public bool Shadows; }
        [Serializable] public struct Item { public Vector3 P; public float Yaw, Scale; public Vector3 N; }
        [Serializable] public sealed class Cell { public int Kind; public Bounds Bounds; public Item[] Items; [NonSerialized] public Matrix4x4[] M; }
        public Kind[] Kinds; public List<Cell> Cells = new List<Cell>();
        readonly Plane[] _planes = new Plane[6]; readonly Matrix4x4[] _buf = new Matrix4x4[1023]; public static float Density = 1f; public int LastDrawn { get; private set; }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;
        static readonly int Push = Shader.PropertyToID("_MsPush"); readonly Vector4[] _push = new Vector4[4];
        void LateUpdate() { if (!Application.isPlaying) return; for (int i = 0; i < 4; i++) _push[i] = i < Squirrel.All.Count ? new Vector4(Squirrel.All[i].transform.position.x, Squirrel.All[i].transform.position.y - 0.5f, Squirrel.All[i].transform.position.z, 1.7f) : new Vector4(0, -999, 0, 0.01f); Shader.SetGlobalVectorArray(Push, _push); }

        void Draw(ScriptableRenderContext ctx, Camera cam)
        {
            if (Kinds == null || cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return; GeometryUtility.CalculateFrustumPlanes(cam, _planes); Vector3 c = cam.transform.position; LastDrawn = 0;
            for (int k = 0; k < Kinds.Length; k++)
            {
                var kd = Kinds[k]; if (!kd.Mesh || !kd.Material) continue; int n = 0; var rp = new RenderParams(kd.Material) { camera = cam, shadowCastingMode = kd.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = new Bounds(c, Vector3.one * kd.Range * 2.4f) };
                foreach (var cell in Cells)
                {
                    if (cell.Kind != k) continue; float d = cell.Bounds.SqrDistance(c); if (d > kd.Range * kd.Range || !GeometryUtility.TestPlanesAABB(_planes, cell.Bounds)) continue;
                    if (cell.M == null || cell.M.Length != cell.Items.Length) { cell.M = new Matrix4x4[cell.Items.Length]; for (int i = 0; i < cell.M.Length; i++) { var it = cell.Items[i]; cell.M[i] = Matrix4x4.TRS(it.P, Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, it.N, 0.6f)) * Quaternion.Euler(0, it.Yaw, 0), Vector3.one * it.Scale); } }
                    int count = Mathf.RoundToInt(cell.M.Length * Mathf.Clamp01(Density) * (d > kd.Range * kd.Range * 0.30f ? 0.6f : 1f));
                    for (int i = 0; i < count; i++) { _buf[n++] = cell.M[i]; if (n == 1023) { Graphics.RenderMeshInstanced(rp, kd.Mesh, 0, _buf, n); LastDrawn += n; n = 0; } }
                }
                if (n > 0) { Graphics.RenderMeshInstanced(rp, kd.Mesh, 0, _buf, n); LastDrawn += n; }
            }
        }
    }
}
