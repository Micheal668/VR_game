using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;
using static LunarEscape.Editor.LunarToolBuilder;

namespace LunarEscape.Editor
{
    internal static class ShiftUpgrade
    {
        public static void Apply(Transform ground)
        {
            var session=Object.FindAnyObjectByType<StationMissionSession>(FindObjectsInactive.Include);
            var terrain=session.GetComponent<LunarTerrainLayout>().WalkableSurface;
            GroundSolarFieldRocks.Apply(ground,terrain);
            Equation(session.GetComponent<StationExpansionMission>().Laboratory);
            var prep=Object.FindAnyObjectByType<StationPreparation>(FindObjectsInactive.Include);
            var gun=prep.Blower;
            var old=gun.transform.Find("Charge display");
            if(old!=null)Object.DestroyImmediate(old.gameObject);
            var face=Frame(gun.transform,"Charge display",new Vector3(.044f,.017f,-.025f),Quaternion.Euler(0,90,0));
            Prim(face,"Enclosure",PrimitiveType.Cube,Vector3.zero,new Vector3(.104f,.047f,.008f),"Station Graphite");
            var bars=new Renderer[5];
            for(int i=0;i<5;i++) bars[i]=Prim(face,"Cell "+i,PrimitiveType.Cube,new Vector3((i-2)*.017f,0,.006f),new Vector3(.013f,.025f,.004f),"Guide Teal").GetComponent<Renderer>();
            var gauge=gun.transform.Find("Tank Gauge");if(gauge!=null)gauge.gameObject.SetActive(false);
            gun.ConfigureDisplay(bars);EditorUtility.SetDirty(gun);
            var route=session.GetComponent<GroundCrewController>();
            var serialized=new SerializedObject(route);serialized.FindProperty("evacuationSpeed").floatValue=3.45f;serialized.ApplyModifiedPropertiesWithoutUndo();
            var score=session.GetComponent<MissionScorePresenter>();
            if(score!=null && score.RetryButton!=null) {var rect=(RectTransform)score.RetryButton.transform;rect.sizeDelta=new Vector2(980,145);EditorUtility.SetDirty(rect);}
            if(score!=null && score.Panel!=null) {
                var debrief=score.Panel.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Stage Recovered Science");
                debrief.rectTransform.sizeDelta=new Vector2(1380,95);debrief.enableAutoSizing=true;
                debrief.fontSize=28;debrief.fontSizeMin=22;debrief.fontSizeMax=28;EditorUtility.SetDirty(debrief);
            }
            InstallDayTwoCutter.ApplyToCurrentScene();
        }
        static void Equation(StationPatchPuzzle puzzle)
        {
            var mount=puzzle.transform;
            if(puzzle.IsEquation) { EquationFace(puzzle);return; }
            var sockets=puzzle.Sockets.Take(2).ToArray();
            Object.DestroyImmediate(puzzle.Sockets[2].gameObject);
            foreach(var label in mount.Cast<Transform>().Where(t=>t.name.StartsWith("Socket Identifier")).ToArray())Object.DestroyImmediate(label.gameObject);
            for(int i=0;i<2;i++){
                sockets[i].transform.localPosition=new Vector3(i==0?.46f:-.13f,-.02f,.12f);
                foreach(var part in sockets[i].transform.Cast<Transform>().Where(t=>t.name.StartsWith("Socket " )&&t.name!="Socket Lamp").ToArray())Object.DestroyImmediate(part.gameObject);
                Prim(sockets[i].transform,"Digit recess",PrimitiveType.Cube,Vector3.zero,new Vector3(.185f,.18f,.028f),"Station Graphite");
            }
            var digits=new StationPatchModule[10];
            for(int i=0;i<10;i++){
                var m=i<3?puzzle.Modules[i]:Object.Instantiate(puzzle.Modules[0],mount);
                m.name="Digit "+i;m.Configure(puzzle,i,null,null); digits[i]=m;
                m.transform.localPosition=new Vector3((4.5f-i)*.148f,-.50f,.65f);
                m.transform.localRotation=Quaternion.identity;
                var old=m.transform.Find("Module Body");if(old!=null)Object.DestroyImmediate(old.gameObject);
                Prim(m.transform,"Module Body",PrimitiveType.Cube,Vector3.zero,new Vector3(.118f,.13f,.12f),"EX_Copper");
                m.GetComponent<BoxCollider>().size=new Vector3(.122f,.134f,.13f);
                var label=m.GetComponentInChildren<TMP_Text>();label.text=i.ToString();label.fontSize=.6f;
            }
            puzzle.ConfigureEquation(sockets,digits);EquationFace(puzzle);EditorUtility.SetDirty(puzzle);
        }
        static void EquationFace(StationPatchPuzzle puzzle)
        {
            var mount=puzzle.transform;
            if(mount.Find("Arithmetic operator")!=null)return;
            var face=Quaternion.Euler(0,180,0);
            var cyan=new Color(.55f,.94f,.99f);
            var sign=Text(mount,"Arithmetic operator",new Vector3(.17f,-.015f,.16f),face,new Vector2(.18f,.18f),.88f,cyan);
            var result=Text(mount,"Equation result",new Vector3(-.52f,-.015f,.16f),face,new Vector2(.45f,.18f),.88f,Color.white);
            sign.text="+";result.text="= ?";
            puzzle.SetEquationLabels(sign,result);
            var upper=mount.Find("Patch Status").GetComponent<TMP_Text>();upper.fontSize=.8f;
            foreach(var s in puzzle.Sockets){
                for(int i=0;i<4;i++){
                    bool vertical=i<2;
                    var pos=vertical?new Vector3(i==0?-.098f:.098f,0,.026f):new Vector3(0,i==2?-.097f:.097f,.026f);
                    Prim(s.transform,"Slot outline "+i,PrimitiveType.Cube,pos,vertical?new Vector3(.009f,.2f,.008f):new Vector3(.2f,.009f,.008f),"EX_CircuitBLUE");
                }
            }
            EditorUtility.SetDirty(puzzle);
        }
        public static void DayPanel(DayOneMission day,TMP_Text list,LocalizedPanelBuilder ui,LocalizationService language,Transform rack)
        {
            var panel=list.transform.parent;
            list.rectTransform.sizeDelta=new Vector2(760,770);list.rectTransform.anchoredPosition=new Vector2(-440,32);
            list.fontSize=33;list.enableAutoSizing=true;list.fontSizeMin=24;list.fontSizeMax=33;
            ui.Rectangle(panel,"Console separator",new Vector2(-18,35),new Vector2(3,610),new Color(.12f,.61f,.54f));
            ui.Label(panel,"Dispatch header","shift.select",new Vector2(400,338),new Vector2(745,76),39,Color.white);
            var buttons=new Button[12];
            for(int i=0;i<buttons.Length;i++){
                var b=buttons[i]=ui.Button(panel,"Select assignment "+i,"shift.task."+i,new Vector2(192+(i%2)*393,239-(i/2)*97),new Vector2(373,84),29);
                UnityEventTools.AddIntPersistentListener(b.onClick,day.SelectTask,i);
            }
            panel.gameObject.AddComponent<ShiftWorkboard>().Configure(day,buttons);
            var console=rack.Find("Suit Service Console");
            var footer=console.Find("Suit Service Footer"); if(footer!=null)footer.gameObject.SetActive(false);
            var refill=ui.Button(console,"Refill oxygen","shift.fill",new Vector2(0,-341),new Vector2(620,85),31);
            UnityEventTools.AddPersistentListener(refill.onClick,day.Suit.RefillAtRack);
        }
    }
}
