using System;
using System.Collections.Generic;

namespace LunarEscape
{
    public enum MissionScoreCategory
    {
        CrewSurvival, FlightOperations, StationOperations, ScientificRecovery, EmergencyResponse, ResourceManagement
    }

    public readonly struct MissionScoreLine
    {
        public MissionScoreCategory Category { get; }
        public int Points { get; }
        public int Maximum { get; }
        internal MissionScoreLine(MissionScoreCategory category, int points, int maximum)
        { Category = category; Points = points; Maximum = maximum; }
    }

    // 分项、总分和事实快照一起冻结；界面可反复读取，不能再次累加。
    public sealed class MissionScoreResult
    {
        public MissionScoreSnapshot Snapshot { get; }
        public int Total { get; }
        public int DayPoints { get; }
        public int RescuePoints { get; }
        public bool Campaign { get; }
        public bool ArchiveDelivered { get; }
        public string ReturnEndingKey => !Campaign ? "return.complete" : Snapshot.SurvivorCount < 3 ? "shift.ending.loss"
            : DayPoints >= 1200 && ArchiveDelivered ? "shift.ending.science" : DayPoints < 450 ? "shift.ending.evac" : "shift.ending.crew";
        public int Maximum => MissionScoreEvaluator.Maximum+(Campaign?ShiftRecord.DayMaximum+ShiftRecord.RescueMaximum:0);
        public int CrewScore { get; }
        public int FlightScore { get; }
        public int StationScore { get; }
        public int ScienceScore { get; }
        public int EmergencyScore { get; }
        public int ResourceScore { get; }
        public IReadOnlyList<MissionScoreLine> Lines { get; }

        internal MissionScoreResult(MissionScoreSnapshot snapshot, int crew, int flight, int station,
            int science, int emergency, int resources,int shift=0,int rescue=0,bool campaign=false,bool archiveDelivered=false)
        {
            Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            CrewScore = crew; FlightScore = flight; StationScore = station;
            ScienceScore = science; EmergencyScore = emergency; ResourceScore = resources;
            DayPoints=shift; RescuePoints=rescue; Campaign=campaign; ArchiveDelivered=archiveDelivered;
            Total = crew + flight + station + science + emergency + resources+shift+rescue;
            Lines = Array.AsReadOnly(new[]
            {
                new MissionScoreLine(MissionScoreCategory.CrewSurvival, crew, MissionScoreEvaluator.CrewMaximum),
                new MissionScoreLine(MissionScoreCategory.FlightOperations, flight, MissionScoreEvaluator.FlightMaximum),
                new MissionScoreLine(MissionScoreCategory.StationOperations, station, MissionScoreEvaluator.StationMaximum),
                new MissionScoreLine(MissionScoreCategory.ScientificRecovery, science, MissionScoreEvaluator.ScienceMaximum),
                new MissionScoreLine(MissionScoreCategory.EmergencyResponse, emergency, MissionScoreEvaluator.EmergencyMaximum),
                new MissionScoreLine(MissionScoreCategory.ResourceManagement, resources, MissionScoreEvaluator.ResourceMaximum)
            });
        }
    }
}
