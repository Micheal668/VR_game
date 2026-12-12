using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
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
            var story = session.GetComponent<StationExpansionMission>();
            Equation(story.Laboratory);
            MountModules(story.Laboratory);
            MountModules(story.Circuit);
            var prep=Object.FindAnyObjectByType<StationPreparation>(FindObjectsInactive.Include);
            foreach (var panel in prep.Panels) MountPanelLamp(panel);
            var gun=prep.Blower;
            var old=gun.transform.Find("Charge display");
            if(old!=null)Object.DestroyImmediate(old.gameObject);
            var face=Frame(gun.transform,"Charge display",new Vector3(.044f,.017f,-.025f),Quaternion.Euler(0,90,0));
            Prim(face,"Enclosure",PrimitiveType.Cube,Vector3.zero,new Vector3(.104f,.047f,.008f),"Station Graphite");
            var bars=new Renderer[5];
            for(int i=0;i<5;i++) bars[i]=Prim(face,"Cell "+i,PrimitiveType.Cube,new Vector3((i-2)*.017f,0,.006f),new Vector3(.013f,.025f,.004f),"Guide Teal").GetComponent<Renderer>();
            var gauge=gun.transform.Find("Tank Gauge");if(gauge!=null)gauge.gameObject.SetActive(false);
            RefillEquipment(gun, bars, terrain);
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
            foreach (var holster in ground.GetComponentsInChildren<ToolHolster>(true))
                holster.Socket.showInteractableHoverMeshes = false;
        }

        static void MountPanelLamp(DustyPanel panel)
        {
            var frame = panel.transform.Find("Panel Surface");
            var lamp = panel.GetComponentInChildren<CockpitLamp>(true).transform;
            var mount = frame.Find("Indicator housing") ?? Frame(frame, "Indicator housing", Vector3.zero);
            // 压在面板前缘上，支座、金属圈和灯罩随同一倾角移动。
            mount.localPosition = new Vector3(1.65f, -2.175f, .018f);
            if (mount.Find("Clamp") == null)
            {
                Prim(mount, "Clamp", PrimitiveType.Cube, Vector3.zero, new(.17f,.17f,.055f), "EX_Trim");
                Prim(mount, "Lens rim", PrimitiveType.Cylinder, new(0,0,.03f), new(.126f,.015f,.126f),
                    "Station Graphite", Quaternion.Euler(90,0,0));
            }
            lamp.SetParent(mount, false);
            lamp.localPosition = new Vector3(0,0,.043f);
            lamp.localScale = new Vector3(.093f,.093f,.055f);
        }

        static void MountModules(StationPatchPuzzle puzzle)
        {
            foreach (var module in puzzle.Modules)
            {
                var body = module.GetComponent<Rigidbody>();
                body.useGravity = false;
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var grab = module.GetComponent<XRGrabInteractable>();
                grab.throwOnDetach = false;
                grab.useDynamicAttach = false;
                EditorUtility.SetDirty(body);
                EditorUtility.SetDirty(grab);
            }
            foreach (var port in puzzle.Sockets)
            {
                var trigger = port.GetComponent<SphereCollider>();
                trigger.center = port.Socket.attachTransform.localPosition;
                trigger.radius = .15f;
                port.Socket.showInteractableHoverMeshes = false;
                EditorUtility.SetDirty(trigger);
            }
            if (!puzzle.IsEquation)
            {
                foreach (var module in puzzle.Modules)
                {
                    var anchor = puzzle.transform.Find("Cable Terminal " + module.Identity);
                    if (anchor == null || anchor.Find("Cable gland") != null) continue;
                    Prim(anchor, "Cable gland", PrimitiveType.Cylinder, new(0,0,-.02f),
                        new(.066f,.032f,.066f), "Station Graphite", Quaternion.Euler(90,0,0));
                }
            }
            if (puzzle.transform.Find("Module rail") != null) return;
            // 一排有实体承托的停靠位，松手未命中时回到各自起点。
            float front = puzzle.IsEquation ? .65f : .36f;
            float height = puzzle.IsEquation ? -.58f : -.444f;
            var rail = Frame(puzzle.transform, "Module rail", new Vector3(0, height, 0));
            Prim(rail, "Shelf", PrimitiveType.Cube, new(0,0,front), new(1.56f,.03f,.20f), "EX_Trim");
            foreach (float x in new[] { -.65f, .65f })
                Prim(rail, "Support", PrimitiveType.Cube, new(x,-.018f,front*.5f), new(.05f,.04f,front), "EX_Trim");
        }

        static void RefillEquipment(NitrogenBlower gun, Renderer[] bars, MeshCollider terrain)
        {
            var holster = Object.FindObjectsByType<ToolHolster>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single(h => h.Tool == gun);
            var rack = holster.transform.parent;
            var field = gun.GetComponentInParent<StationPreparation>().Panels[0].transform.parent;
            var old = field.Find("Solar nitrogen station");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            old = rack.Find("N2 dock display");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            holster.GetComponent<SphereCollider>().radius = .205f;
            var face = Quaternion.Euler(0,180,0);
            var dock = Frame(rack, "N2 dock display", new(-.266f,1.395f,.032f));
            Prim(dock, "Dock fascia", PrimitiveType.Cube, Vector3.zero, new(.49f,.142f,.048f), "Station Graphite");
            var dockLamp = Lamp(dock, "Fill lamp", new(.204f,0,.03f), .04f);
            var dockText = Text(dock, "Dock reading", new(-.02f,0,.028f), face, new(.388f,.104f), .35f, Color.white);
            dockText.enableAutoSizing = true; dockText.fontSizeMin = .09f; dockText.fontSizeMax = .34f;
            dockText.text = "N2   100%";
            if (!GuidedSurfaceRover.Floor(terrain, new(-17.68f,-2.82f), out var floor))
                throw new System.InvalidOperationException("氮气补给点下方缺少月面。");
            var pump = Frame(field, "Solar nitrogen station", Vector3.zero);
            pump.SetPositionAndRotation(floor.point, Quaternion.Euler(0, -55, 0));
            Prim(pump,"Foot",PrimitiveType.Cube,new(0,.01f,0),new(.67f,.14f,.46f),"Station Graphite",collider:true);
            Prim(pump,"Column",PrimitiveType.Cube,new(0,.75f,-.06f),new(.23f,1.42f,.18f),"EX_Trim",collider:true);
            foreach (float x in new[] {-.205f,.205f})
            {
                Prim(pump,"N2 cylinder",PrimitiveType.Cylinder,new(x,.525f,0),new(.18f,.45f,.18f),"Panel White");
                foreach (float y in new[] {.21f,.82f})
                    Prim(pump,"Cylinder band",PrimitiveType.Cylinder,new(x,y,0),new(.19f,.032f,.19f),"Guide Teal");
                Prim(pump,"Valve",PrimitiveType.Cylinder,new(x,1f,0),new(.08f,.042f,.08f),"EX_Trim");
            }
            Prim(pump,"Fill manifold",PrimitiveType.Cube,new(0,1.065f,0),new(.51f,.09f,.16f),"Station Graphite");
            var axis = Quaternion.Euler(90,0,0);
            Prim(pump,"Collar",PrimitiveType.Cylinder,new(0,1.065f,.12f),new(.185f,.08f,.185f),"Safety Amber",axis);
            Prim(pump,"Inlet",PrimitiveType.Cylinder,new(0,1.065f,.2f),new(.117f,.009f,.117f),"Station Graphite",axis);
            var port = Frame(pump,"N2 coupling",new(0,1.065f,.212f));
            Prim(pump,"Service display",PrimitiveType.Cube,new(0,1.365f,0),new(.84f,.30f,.11f),"Station Graphite",collider:true);
            var light = Lamp(pump,"Fill lamp",new(.36f,1.365f,.061f),.055f);
            var label = Text(pump,"Pump reading",new(-.032f,1.365f,.061f),face,new(.684f,.23f),.44f,new(.65f,1f,.88f));
            label.enableAutoSizing = true; label.fontSizeMin = .12f; label.fontSizeMax = .58f;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.text = "N2";
            gun.ConfigureDisplay(bars,holster,port,light,dockLamp,label,dockText);
            EditorUtility.SetDirty(gun);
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
