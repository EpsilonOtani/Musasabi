using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

namespace Musasabi
{
    /// <summary>
    /// コントローラーの振動。低周波=体で受ける風圧、高周波=膜のはためきや手応え、と役割を分ける。
    /// 通常のゲームパッドは Input System の SetMotorSpeeds、Switch Pro コントローラーは HID の出力レポートで鳴らす。
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class Rumble : MonoBehaviour
    {
        static Rumble _i; public static float Strength = 1f;
        float _lo, _hi, _until, _dur, _sentLo, _sentHi, _nextHid; byte _packet;
        public static Vector2 Current { get; private set; }

        void Awake() => _i = this;
        void OnDisable() => Send(0, 0, true);
        void OnApplicationFocus(bool f) { if (!f) Send(0, 0, true); }

        public static void Pulse(float low, float high, float seconds) { if (!_i) return; float left = Mathf.Clamp01((_i._until - Time.unscaledTime) / Mathf.Max(_i._dur, 0.01f)); _i._lo = Mathf.Max(low, _i._lo * left); _i._hi = Mathf.Max(high, _i._hi * left); _i._dur = seconds; _i._until = Time.unscaledTime + seconds; }

        void LateUpdate()
        {
            float k = Mathf.Clamp01((_until - Time.unscaledTime) / Mathf.Max(_dur, 0.01f)); float lo = _lo * k, hi = _hi * k; var s = Squirrel.Local;
            if (s && Time.timeScale > 0f && MatchManager.IsPlaying)
            {
                float v = s.Velocity.magnitude, t = Time.time;
                if (s.State == MoveState.Air)
                {
                    // 広げた膜が受ける風の重さ + 細かいはためき。閉じて急降下すると鋭い高周波に変わる
                    float open = s.Arms.Spread, q = Mathf.InverseLerp(9f, 46f, v); lo += open * q * 0.34f * (0.72f + 0.28f * Mathf.PerlinNoise(t * 6f, 0)); hi += open * q * 0.16f * (0.5f + 0.5f * Mathf.Sin(t * 70f)) + (1f - open) * q * q * 0.36f; lo += Mathf.Abs(s.Arms.Bank) * open * q * 0.16f; if (s.IsOwner) lo += s.Motor.WindStrength * 0.32f * open;
                }
                else if (s.State == MoveState.Vine) lo += Mathf.InverseLerp(6f, 26f, v) * 0.22f; else if (s.State == MoveState.Swim) lo += 0.05f;
            }
            Send(Mathf.Clamp01(lo) * Strength, Mathf.Clamp01(hi) * Strength, false);
        }

        void Send(float lo, float hi, bool force)
        {
            Current = new Vector2(lo, hi); if (!force && Mathf.Abs(lo - _sentLo) < 0.012f && Mathf.Abs(hi - _sentHi) < 0.012f) return; var pad = Gamepad.current; if (pad == null) return;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            if (pad is UnityEngine.InputSystem.Switch.SwitchProControllerHID) { if (!force && Time.unscaledTime < _nextHid) return; _nextHid = Time.unscaledTime + 0.03f; var r = SwitchRumble.Create(lo, hi, _packet = (byte)((_packet + 1) & 15)); pad.ExecuteCommand(ref r); _sentLo = lo; _sentHi = hi; return; }
#endif
            pad.SetMotorSpeeds(lo, hi); _sentLo = lo; _sentHi = hi;
        }

        /// <summary>Switch Pro コントローラーの振動専用レポート(0x10)。周波数は低160Hz/高320Hzに固定し、振幅だけを変える。</summary>
        [StructLayout(LayoutKind.Explicit, Size = kSize)]
        unsafe struct SwitchRumble : IInputDeviceCommandInfo
        {
            const int kReport = 49; const int kSize = 8 + kReport; [FieldOffset(0)] public InputDeviceCommand baseCommand; [FieldOffset(8)] public fixed byte Data[kReport]; public FourCC typeStatic => new FourCC('H', 'I', 'D', 'O');
            public static SwitchRumble Create(float lo, float hi, byte packet)
            {
                var c = new SwitchRumble { baseCommand = new InputDeviceCommand(new FourCC('H', 'I', 'D', 'O'), kSize) }; c.Data[0] = 0x10; c.Data[1] = packet;
                int h = Mathf.RoundToInt(Mathf.Clamp01(hi) * 0x64) * 2, l = Mathf.RoundToInt(Mathf.Clamp01(lo) * 0x64); byte lh = (byte)((l & 1) != 0 ? 0x80 : 0), la = (byte)(0x40 + l / 2);
                for (int side = 0; side < 2; side++) { int o = 2 + side * 4; c.Data[o] = 0x00; c.Data[o + 1] = (byte)(0x01 | Mathf.Min(h, 0xC8) & 0xFE); c.Data[o + 2] = (byte)(0x40 | lh); c.Data[o + 3] = la; }
                return c;
            }
        }
    }
}
