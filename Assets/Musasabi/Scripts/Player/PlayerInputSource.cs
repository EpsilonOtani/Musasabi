using UnityEngine;
using UnityEngine.InputSystem;

namespace Musasabi
{
    /// <summary>
    /// 実プレイヤーの入力。操作は左右スティックと ZR(右トリガー)だけ。
    /// コントローラーがない環境の確認用に、キーボード(左腕=WASD / 右腕=IJKL または矢印 / 投げる=Space)も受け付ける。
    /// </summary>
    public sealed class PlayerInputSource : IArmInputSource
    {
        Vector2 _keyL, _keyR;
        bool _throwHeld;
        // 自動操縦のときは、カメラではなく頭脳が向いている方位を基準に蹴る
        public float ViewYaw => Override != null && AutoPilot.Brain != null ? AutoPilot.Brain.ViewYaw : ChaseCamera.Instance ? ChaseCamera.Instance.InputYaw : 0f;

        /// <summary>検証やオートプレイから入力を差し込むための口。null なら実機入力。</summary>
        public static System.Func<ArmInput> Override;

        public ArmInput Read(float dt)
        {
            if (Override != null) return Override();
            var a = new ArmInput();
            bool held = false;
            var pad = Gamepad.current;
            if (pad != null)
            {
                a.Left = Shape(pad.leftStick.ReadUnprocessedValue());
                a.Right = Shape(pad.rightStick.ReadUnprocessedValue());
                held = pad.rightTrigger.ReadValue() > 0.35f;
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 l = Axis(kb.aKey.isPressed, kb.dKey.isPressed, kb.sKey.isPressed, kb.wKey.isPressed);
                Vector2 r = Axis(kb.jKey.isPressed || kb.leftArrowKey.isPressed, kb.lKey.isPressed || kb.rightArrowKey.isPressed,
                                 kb.kKey.isPressed || kb.downArrowKey.isPressed, kb.iKey.isPressed || kb.upArrowKey.isPressed);
                _keyL = Vector2.MoveTowards(_keyL, l, dt * 16f);
                _keyR = Vector2.MoveTowards(_keyR, r, dt * 16f);
                if (a.Left.sqrMagnitude < 0.02f) a.Left = _keyL;
                if (a.Right.sqrMagnitude < 0.02f) a.Right = _keyR;
                held |= kb.spaceKey.isPressed;
            }
            a.Throw = held && !_throwHeld;
            _throwHeld = held;
            return a;
        }

        static Vector2 Axis(bool nx, bool px, bool ny, bool py)
        {
            var v = new Vector2((px ? 1 : 0) - (nx ? 1 : 0), (py ? 1 : 0) - (ny ? 1 : 0));
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }

        /// <summary>遊びを除き、外周を 1 に揃える</summary>
        static Vector2 Shape(Vector2 v)
        {
            float m = v.magnitude;
            if (m < 0.12f) return Vector2.zero;
            return v / m * Mathf.Clamp01(Mathf.InverseLerp(0.12f, 0.92f, m));
        }
    }
}
