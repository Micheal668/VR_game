using UnityEngine;
using UnityEngine.UI;
using System.Linq;
namespace LunarEscape
{
    public sealed class ShiftWorkboard : MonoBehaviour
    {
        [SerializeField] private DayOneMission day;
        [SerializeField] private Button[] buttons;
        public void Configure(DayOneMission owner,Button[] choices){day=owner;buttons=choices;}
        private int last=-99;
        private void Update() {
            if(day==null||buttons==null||last==day.SelectedTask)return;
            last=day.SelectedTask;
            for(int i=0;i<buttons.Length;i++)buttons[i].image.color=i==last?new Color(.12f,.58f,.49f):new Color(.08f,.20f,.27f);
        }
        public static bool TryGuide(DayOneMission day,StationPreparation prep,int task,out (string,Transform) choice) {
            choice=default;
            Transform target=null;
            string key="shift.task."+task;
            switch(task) {
                case 1: target=day.Blower.IsHeld ? day.Panels.FirstOrDefault(p=>!p.IsClean)?.transform : day.Blower.transform;break;
                case 2: target=day.Drill.IsHeld ? day.Sites.FirstOrDefault(p=>!p.Completed)?.transform : day.Drill.transform;break;
                case 3: case 4:
                    var kind=task==3?CargoKind.Oxygen:CargoKind.Battery;
                    if(prep!=null) target=prep.Docks.FirstOrDefault(d=>d.Kind==kind)?.transform;break;
                case 5: case 6: case 7:
                    var field=prep!=null && prep.Research!=null ? prep.Research.Chamber : null;
                    if(field!=null) {
                        target=task==5?field.SignalTarget:task==6?field.RockTarget:field.AnalyzerTarget;
                        if(task==6 && field.RockCollectedCount<field.RockTargetCount && !field.Hammer.IsHeld)
                        {target=field.Hammer.transform;key="shift.hammer";}
                    }
                    break;
                case 10:target=day.Rover?.Controls.transform;break;
                case 11:target=day.Rack.transform;break;
                case 8:target=day.Hoop?.Ball.transform;break;
            }
            if(target==null)return false;
            choice=(key,target);return true;
        }
    }
}
