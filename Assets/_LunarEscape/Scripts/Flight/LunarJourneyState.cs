using UnityEngine;

namespace LunarEscape
{
    // 场景间只传递着陆结果，不持有已经卸载的场景对象。
    public static class LunarJourneyState
    {
        public static readonly Vector3 LandingSiteOrigin = new(48, 0, 1.7f);
        public static bool HasLanding { get; private set; }
        public static Vector3 LandedPosition { get; private set; }
        public static Quaternion LandedRotation { get; private set; }
        public static float DescentFuelPercent { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void BeginLaunch() { HasLanding = false; DescentFuelPercent = 0; }
        public static void RecordLanding(ArtemisLanding flight)
        {
            if (flight == null || flight.Phase != LandingPhase.Landed) return;
            LandedPosition = LandingSiteOrigin + flight.Craft.position;
            // 着陆操纵以 +Z 为前，基地原始模型以 -Z 为前。
            LandedRotation = flight.Craft.rotation * Quaternion.Euler(0, 180, 0);
            DescentFuelPercent = flight.FuelPercent;
            HasLanding = true;
        }
    }
}
