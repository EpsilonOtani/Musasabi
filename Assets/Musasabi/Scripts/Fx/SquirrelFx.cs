using UnityEngine;

namespace Musasabi
{
    /// <summary>ムササビの出来事を、VFX・音・振動・カメラへまとめて流す場所。手触りの調整はここだけを見ればよい。</summary>
    public static class SquirrelFx
    {
        static bool Mine(Squirrel s) => s == Squirrel.Local;
        static ChaseCamera Cam => ChaseCamera.Instance;
        static Vector3 Feet(Squirrel s) => s.transform.position - s.transform.up * 0.5f;

        public static void Kick(Squirrel s, Vector3 p, float power, bool left)
        {
            bool water = s.State == MoveState.Swim, climb = s.State == MoveState.Climb; Vector3 back = -s.Velocity.normalized;
            if (water) FxHub.Play(Fx.Splash, p + Vector3.up * 0.4f, Vector3.up, 0.45f * power); else FxHub.Play(climb ? Fx.Leaf : Fx.Kick, p, (back + s.transform.up).normalized, power);
            AudioDirector.Play(water ? Sfx.Paddle : climb ? Sfx.Claw : Sfx.Kick, p, Mine(s) ? 0.55f + power * 0.3f : 0.35f, (left ? 0.96f : 1.06f) + s.Motor.RunRhythm * 0.12f);
            if (Mine(s)) { Rumble.Pulse(left ? 0.30f * power : 0.10f, left ? 0.08f : 0.38f * power, 0.07f); Cam.Kick(0.9f * power); }
        }
        public static void Land(Squirrel s, float v)
        {
            float k = Mathf.InverseLerp(4f, 32f, v); FxHub.Play(Fx.Land, Feet(s), Vector3.up, 0.6f + k * 1.3f); AudioDirector.Play(k > 0.55f ? Sfx.LandHeavy : Sfx.Land, s.transform.position, 0.4f + k * 0.6f);
            if (Mine(s)) { Cam.Shake(k * 0.55f); Cam.Kick(-5f * k); Rumble.Pulse(0.25f + k * 0.7f, 0.15f + k * 0.4f, 0.10f + k * 0.16f); }
        }
        public static void Leap(Squirrel s) { FxHub.Play(Fx.Land, Feet(s), Vector3.up, 0.8f); AudioDirector.Play(Sfx.Leap, s.transform.position, 0.8f); if (Mine(s)) { Cam.Kick(5f); Rumble.Pulse(0.5f, 0.5f, 0.12f); } }
        public static void Launch(Squirrel s) { FxHub.Play(Fx.Leaf, s.transform.position, s.transform.forward, 2.2f); AudioDirector.Play(Sfx.Launch, s.transform.position, 0.9f); if (Mine(s)) { Cam.Kick(9f); Rumble.Pulse(0.65f, 0.6f, 0.18f); } }
        public static void Wings(Squirrel s, bool open)
        {
            AudioDirector.Play(open ? Sfx.WingOpen : Sfx.WingClose, s.transform.position, Mine(s) ? 0.75f : 0.35f, 1f + Random.Range(-0.05f, 0.05f));
            if (open) FxHub.Play(Fx.Wing, s.transform.position, -s.Velocity.normalized, Mathf.InverseLerp(5f, 35f, s.Velocity.magnitude) + 0.4f);
            if (Mine(s)) { float k = Mathf.InverseLerp(8f, 45f, s.Velocity.magnitude); if (open) { Rumble.Pulse(0.35f + k * 0.55f, 0.2f, 0.14f); Cam.Kick(-4f * k); Cam.Shake(k * 0.22f); } else { Rumble.Pulse(0.05f, 0.35f, 0.08f); Cam.Kick(4f); } }
        }
        public static void Grab(Squirrel s) { FxHub.Play(Fx.Leaf, s.transform.position, Vector3.up, 1f); AudioDirector.Play(Sfx.Grab, s.transform.position, 0.8f); if (Mine(s)) { Rumble.Pulse(0.4f, 0.5f, 0.10f); Cam.Shake(0.12f); } }
        public static void Splash(Squirrel s, float v) { float k = Mathf.InverseLerp(3f, 35f, v); FxHub.Play(Fx.Splash, new Vector3(s.transform.position.x, 0.1f, s.transform.position.z), Vector3.up, 0.8f + k * 1.6f); AudioDirector.Play(Sfx.Splash, s.transform.position, 0.5f + k * 0.5f); if (Mine(s)) { Cam.Shake(0.15f + k * 0.35f); Rumble.Pulse(0.7f, 0.3f, 0.25f); } }
        public static void Bounce(Squirrel s) { FxHub.Play(Fx.Bounce, Feet(s), Vector3.up, 1.2f); AudioDirector.Play(Sfx.Bounce, s.transform.position, 0.9f); if (Mine(s)) { Cam.Kick(8f); Rumble.Pulse(0.7f, 0.3f, 0.16f); } }
        public static void Bump(Squirrel s, float v) { FxHub.Play(Fx.Dust, s.transform.position, -s.Velocity.normalized, 1f); AudioDirector.Play(Sfx.Bump, s.transform.position, 0.8f); if (Mine(s)) { Cam.Shake(0.35f); Rumble.Pulse(0.8f, 0.6f, 0.16f); } }
        public static void Throw(Squirrel s, Vector3 vel) { AudioDirector.Play(Sfx.Throw, s.transform.position, 0.8f); if (Mine(s)) { Rumble.Pulse(0.1f, 0.6f, 0.08f); Cam.Kick(-2.5f); } }

        public static void Pickup(Squirrel s, Vector3 at)
        {
            FxHub.Play(Fx.Pickup, at + Vector3.up * 0.5f, Vector3.up, 1f, Palette.Accent);
            // 持っている数が増えるほど音が上がる
            float pitch = Mathf.Pow(2f, Scale(s.Carry - 1) / 12f); AudioDirector.Play(Sfx.Pickup, at, Mine(s) ? 0.8f : 0.25f, pitch); if (Mine(s)) { Rumble.Pulse(0.05f, 0.45f, 0.06f); if (s.Carry >= Squirrel.MaxCarry) AudioDirector.Play2D(Sfx.Full, 0.8f); }
        }
        public static void Deposit(Squirrel s, int chain, bool last)
        {
            FxHub.Play(Fx.Deposit, s.NestPos + Vector3.up * 1.4f, Vector3.up, last ? 1.6f : 0.8f, s.TeamColor); float pitch = Mathf.Pow(2f, Scale(chain - 1) / 12f); AudioDirector.Play(Sfx.Deposit, s.NestPos, Mine(s) ? 0.9f : 0.3f, pitch);
            if (Mine(s)) { Rumble.Pulse(0.15f, 0.35f, 0.05f); if (last && chain >= 3) { AudioDirector.Play2D(Sfx.DepositDone, 0.8f); Cam.Kick(3f); } }
        }
        public static void Hit(Squirrel victim, int by, Vector3 at)
        {
            FxHub.Play(Fx.Hit, at, Vector3.up, 1.4f); AudioDirector.Play(Sfx.Hit, at, 1f); AudioDirector.Play(Sfx.Stun, at, 0.7f);
            var me = Squirrel.Local; if (!me) return;
            if (victim == me) { Cam.Shake(0.85f); Cam.Hit(1f); Rumble.Pulse(1f, 1f, 0.42f); } else if (me.Slot == by) { Cam.Shake(0.22f); Rumble.Pulse(0.3f, 0.8f, 0.14f); AudioDirector.Play2D(Sfx.HitConfirm, 0.9f); }
        }
        static int Scale(int i) { int[] s = { 0, 2, 4, 7, 9, 12, 14, 16 }; i = Mathf.Max(0, i); return s[i % 8] + (i / 8) * 12; }
    }
}
