using UnityEngine;

namespace LunarEscape
{
    // NASA JANNAF 2024飞行后报告：Max-Q 71秒、助推器约130秒、MECO 481秒、芯级分离493秒。
    // https://ntrs.nasa.gov/citations/20240003963
    // 7秒清塔、196秒抛塔来自官方发射参考时间线；高度中间点来自概览图，不宣称完整实测轨迹。
    public static class ArtemisAscentSchedule
    {
        public const float Compression = 6;
        public const float TowerClearSeconds = 7, MaxQSeconds = 71, BoosterSeparationSeconds = 130;
        public const float EscapeTowerSeconds = 196, MainEngineCutoffSeconds = 481, CoreSeparationSeconds = 493;
        public const float InsertionAltitudeKm = 161.7f;
        // 云层是本关选定的高空天气，不是NASA任务的固定事件。
        public const float CloudBaseKm = 6, CloudDenseKm = 9, CloudFadeKm = 11, CloudTopKm = 14.5f;
        private static readonly float[] Time = { 0, TowerClearSeconds, MaxQSeconds, BoosterSeparationSeconds, MainEngineCutoffSeconds, CoreSeparationSeconds };
        private static readonly float[] Height = { 0, .1716f, 12.971f, 48.158f, InsertionAltitudeKm, InsertionAltitudeKm };

        public static float GameSeconds(float missionSeconds) => missionSeconds / Compression;
        public static float MissionSeconds(float gameSeconds) => Mathf.Clamp(gameSeconds * Compression, 0, CoreSeparationSeconds);

        public static float AltitudeKm(float missionSeconds)
        {
            if (missionSeconds <= 0) return 0;
            if (missionSeconds >= MainEngineCutoffSeconds) return InsertionAltitudeKm;
            int segment = 0;
            while (segment < Time.Length - 2 && missionSeconds > Time[segment + 1]) segment++;
            float duration = Time[segment + 1] - Time[segment];
            float t = Mathf.Clamp01((missionSeconds - Time[segment]) / duration);
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * Height[segment]
                + (t3 - 2 * t2 + t) * duration * Slope(segment)
                + (-2 * t3 + 3 * t2) * Height[segment + 1]
                + (t3 - t2) * duration * Slope(segment + 1);
        }

        private static float Slope(int index)
        {
            if (index == 0 || index == Time.Length - 1) return 0;
            float before = (Height[index] - Height[index - 1]) / (Time[index] - Time[index - 1]);
            float after = (Height[index + 1] - Height[index]) / (Time[index + 1] - Time[index]);
            if (before <= 0 || after <= 0) return 0;
            float left = Time[index] - Time[index - 1], right = Time[index + 1] - Time[index];
            // 单调Hermite插值保留高度和速度连续，不在每个里程碑重新起步。
            float first = 2 * right + left, second = right + 2 * left;
            return (first + second) / (first / before + second / after);
        }

        public static float MissionSecondsAtAltitude(float altitudeKm)
        {
            float low = 0, high = MainEngineCutoffSeconds;
            for (int i = 0; i < 32; i++)
            {
                float middle = (low + high) * .5f;
                if (AltitudeKm(middle) < altitudeKm) low = middle; else high = middle;
            }
            return (low + high) * .5f;
        }

        public static float CloudDensity(float altitudeKm)
            => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CloudBaseKm, CloudDenseKm, altitudeKm))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CloudFadeKm, CloudTopKm, altitudeKm)));
    }
}
