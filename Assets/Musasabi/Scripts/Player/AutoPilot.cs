using UnityEngine;

namespace Musasabi
{
    /// <summary>検証用の自動操縦。人間と同じくスティックの値だけで、走る・登る・飛ぶ・旋回するを行う。</summary>
    public static class AutoPilot
    {
        public static NpcBrain Brain; public static bool On => PlayerInputSource.Override != null;
        /// <summary>自分のムササビに NPC と同じ頭脳をつなぐ</summary>
        public static string Enable() { var s = Squirrel.Local; if (!s) return "no local"; Brain = new NpcBrain(s); PlayerInputSource.Override = () => Brain.Read(Time.deltaTime); return "auto"; }
        public static void Hold(Vector2 l, Vector2 r, bool t = false) { Brain = null; PlayerInputSource.Override = () => new ArmInput { Left = l, Right = r, Throw = t }; }
        public static void Off() { Brain = null; PlayerInputSource.Override = null; }
        /// <summary>空中に置いて滑空を見る</summary>
        public static string Drop(Vector3 p, float yaw, float speed) { var s = Squirrel.Local; s.Motor.Teleport(p, yaw); s.Motor.Velocity = Quaternion.Euler(0, yaw, 0) * Vector3.forward * speed; return p.ToString(); }
    }
}
