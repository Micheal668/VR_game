using UnityEngine;
namespace LunarEscape
{
    // 值在入睡时冻结；事故重试回到同一班次记录，直接载入事故场景没有虚构的成绩。
    public static class ShiftRecord
    {
        public const int DayMaximum=1900, ContactBonus=100, RescueMaximum=600+ContactBonus;
        private static int pending;
        private static bool carried;
        public static int DayPoints { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() { pending=DayPoints=0; carried=false; }
        public static void Enter(bool routine)
        { DayPoints=!routine && carried ? pending : 0; carried=false; if(routine) pending=0; }
        private static int Part(int n,int max,int points) => max<=0 ? 0 : Mathf.RoundToInt(Mathf.Clamp01((float)n/max)*points);
        public static int Count(DayOneMission day,StationPreparation prep)
        {
            if(day==null || prep==null || !prep.Initialized) return 0;
            var science=Object.FindAnyObjectByType<LunarFieldScience>();
            var hoop=Object.FindAnyObjectByType<CrewHoop>();
            return Part(day.PanelsClean,day.PanelCount,250)+Part(day.CoresDrilled,day.CoreCount,200)
                +Part(day.CoresDelivered,day.CoreCount,100)+Part(prep.ChargedCount(CargoKind.Oxygen),prep.AvailableCount(CargoKind.Oxygen),175)
                +Part(prep.ChargedCount(CargoKind.Battery),prep.AvailableCount(CargoKind.Battery),175)
                +(science!=null && science.SignalRepaired?200:0)+(science!=null ? Part(science.RockCollectedCount,science.RockTargetCount,250):0)
                +(science!=null && science.Archive.RecordedSamples>0?250:0)+(hoop!=null && hoop.Score>0?50:0)
                +(Object.FindAnyObjectByType<GuidedSurfaceRover>() is { SurveyCompleted: true } ? 100 : 0)
                +(prep.Research!=null ? Part(prep.Research.Completed,day.CoreCount,150):0);
        }
        public static void Save(DayOneMission day,StationPreparation prep) { pending=Count(day,prep); carried=true; }
    }
}
