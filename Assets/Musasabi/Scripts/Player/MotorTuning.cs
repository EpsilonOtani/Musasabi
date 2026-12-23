using UnityEngine;

namespace Musasabi
{
    [CreateAssetMenu(menuName = "Musasabi/Motor Tuning")]
    public sealed class MotorTuning : ScriptableObject
    {
        [Header("体")]
        public float Radius = 0.55f;
        public float Gravity = 17f;

        [Header("地上: スティックで地面を蹴る")]
        public float KickSpeed = 7.2f;
        public float RunMax = 17f;
        public float GroundFriction = 1.25f;
        public float BrakeFriction = 5f;
        [Tooltip("左右交互にテンポよく蹴ると伸びる最高速の倍率")] public float RhythmBoost = 1.3f;
        public float LeapUp = 11.5f;
        public float LeapForward = 9f;
        [Tooltip("両腕の蹴りを同時とみなす猶予(秒)")] public float LeapWindow = 0.10f;

        [Header("木登り")]
        public float ClimbKick = 7.5f;
        public float ClimbFriction = 2.6f;
        public float ClimbLeap = 13f;
        public float ClimbLaunchOut = 13f;
        public float ClimbLaunchUp = 7.5f;
        public float ClimbSlide = 0.6f;

        [Header("滑空")]
        [Tooltip("腕を広げたときの揚力係数。大きいほど沈みにくい")] public float Lift = 0.058f;
        public float MaxLiftG = 2.1f;
        public float DragClosed = 0.0035f;
        public float DragOpen = 0.0125f;
        public float DragFlare = 0.030f;
        [Tooltip("腕を閉じたときの前方加速")] public float DiveThrust = 7.5f;
        [Tooltip("腕を広げている間の弱い推進。水平飛行の失速を遅らせる")] public float GlideThrust = 2.4f;
        public float GlideCruise = 21f;
        public float TurnRate = 82f;
        public float MaxBank = 62f;
        public float MinAirSpeed = 6f;
        public float MaxAirSpeed = 58f;
        public float SideGrip = 2.6f;
        public float WindGrip = 1.5f;

        [Header("ツタ")]
        public float VineGrabRadius = 2.1f;
        public float VinePump = 13f;
        public float VineLaunch = 1.35f;

        [Header("水・気絶")]
        public float SwimMax = 9f;
        [Header("NPC"), Range(0f, 1f), Tooltip("NPC の強さ。1 で休みなく全力、0 でのんびり")] public float NpcSkill = 0.7f;
        public float StunTime = 2.2f;
    }
}
