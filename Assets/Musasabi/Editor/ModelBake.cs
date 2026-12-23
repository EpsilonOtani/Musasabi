using UnityEditor;
using UnityEngine;

namespace Musasabi.EditorTools
{
    /// <summary>
    /// Blender 由来の FBX はノードに90度の回転が残る。単体メッシュだと配置時の回転で上書きされてしまうため、
    /// 取り込みの時点で回転と拡縮を頂点へ焼き込み、ノードを素の状態に戻しておく。(骨のある Squirrel は対象外)
    /// </summary>
    public sealed class ModelBake : AssetPostprocessor
    {
        public override uint GetVersion() => 3;
        bool Mine => assetPath.StartsWith("Assets/Musasabi/Models/") && !assetPath.EndsWith("Squirrel.fbx");
        void OnPostprocessModel(GameObject root)
        {
            if (!Mine) return; var all = root.GetComponentsInChildren<MeshFilter>(true); var mats = new Matrix4x4[all.Length]; for (int i = 0; i < all.Length; i++) mats[i] = all[i].transform.localToWorldMatrix;
            for (int i = 0; i < all.Length; i++)
            {
                var m = all[i].sharedMesh; var k = mats[i]; var v = m.vertices; var n = m.normals; var t = m.tangents; for (int j = 0; j < v.Length; j++) v[j] = k.MultiplyPoint3x4(v[j]); for (int j = 0; j < n.Length; j++) n[j] = k.MultiplyVector(n[j]).normalized; for (int j = 0; j < t.Length; j++) { Vector3 d = k.MultiplyVector(t[j]).normalized; t[j] = new Vector4(d.x, d.y, d.z, t[j].w); }
                m.vertices = v; m.normals = n; if (t.Length > 0) m.tangents = t; m.RecalculateBounds();
            }
            foreach (var x in root.GetComponentsInChildren<Transform>(true)) { x.localPosition = Vector3.zero; x.localRotation = Quaternion.identity; x.localScale = Vector3.one; }
        }
    }
}
