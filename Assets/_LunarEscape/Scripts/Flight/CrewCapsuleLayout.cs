using UnityEngine;

namespace LunarEscape
{
    // 发射和返程使用同一套三人舱坐标，仪表内容随航段变化。
    public static class CrewCapsuleLayout
    {
        public static readonly Vector3 PlayerStation = new(0, -.20f, -.86f);
        // Keep the eye box clear of the reclined back and headrest when turning behind the seat.
        // The extra depth accommodates 10 cm of lean, both eyes, and the camera near plane.
        public static readonly Vector3 PlayerEye = PlayerStation + new Vector3(0, 1.60f, .26f);
        public static readonly Vector3 CommanderSeat = new(-.96f, 0, -.45f);
        public static readonly Vector3 PilotSeat = new(.96f, 0, -.45f);
        public static readonly Vector3 PlayerSuitSeat = new(0, 0, -.45f);
        public static readonly Vector3 DashboardPosition = new(0, 2.20f, .815f);
        public static readonly Quaternion DashboardRotation = Quaternion.Euler(-25, 0, 0);
        public static readonly Vector3 MonitorPosition = new(1.38f, 1.45f, .40f);
        public static readonly Quaternion MonitorRotation = Quaternion.Euler(0, 42, 0);
        public static readonly Vector3 HatchOutside = new(2.55f, .03f, .97f);
        public static readonly Vector3 HatchInside = new(.75f, .03f, .97f);
        public static readonly Vector3 OpenHatchOffset = new(1.0f, 0, -2.0f);
        public const float AisleForward = 1.3f;
    }
}
