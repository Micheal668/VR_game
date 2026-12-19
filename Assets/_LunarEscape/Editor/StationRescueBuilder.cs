using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using static LunarEscape.Editor.LunarToolBuilder;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    internal static class StationRescueBuilder
    {
        private static readonly Quaternion Back = Quaternion.Euler(0,180,0);
        private static GameObject Box(Transform p,string name,Vector3 position,Vector3 size,string mat,bool collider=false)
            => Prim(p,name,PrimitiveType.Cube,position,size,mat,collider:collider);

        private static void Remove(Transform ground, string name)
        {
            var part = ground.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            if (part != null) Object.DestroyImmediate(part.gameObject);
        }

        public static void Install(Transform ground, StationExpansionMission incident)
        {
            Remove(ground, "Laboratory Module Terminal");
            Remove(ground, "Earth link station");
            Remove(ground, "Lobby rescue tools");
            Remove(ground, "Commander mattress support");
            Box(ground,"Commander mattress support",new(-5.57f,.770f,6.544f),new(1.235f,.086f,.307f),"EX_Fabric");
            // 将蓄电池说明牌固定在充电台正面，避免遮住窗外受损的板。
            var bench=ground.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Battery Charging Bench");
            if (bench!=null) InstallStationPreparation.FitBatterySign(bench);
            Oxygen(ground,incident);
            Terminal(ground);
            MastReturnControl(ground);
            var bank = Object.FindAnyObjectByType<MissionVoice>(FindObjectsInactive.Include);
            if (bank != null)
            {
                bank.ReplaceBank(InstallVoiceAndDecompression.ReadStationBank());
                EditorUtility.SetDirty(bank);
            }
            var hammer = Hammer(ground);
            if (incident == null) return;

            var door = incident.BedroomDoor;
            Remove(ground, "Jammed bedroom seal");
            Remove(door, "Progressive door damage");
            var seal = Frame(door.parent, "Jammed bedroom seal", door.localPosition).gameObject.AddComponent<BoxCollider>();
            seal.size = new Vector3(1.65f,2.60f,.18f);
            seal.enabled = false;
            var damage = Frame(door, "Progressive door damage", Vector3.zero);
            var cracks = new GameObject[StationExpansionMission.RequiredHits];
            for (int i=0; i<cracks.Length; i++)
            {
                cracks[i] = FractureBuilder.Overlay(damage, "Strike "+(i+1), FractureBuilder.HammerMark(i),
                    new(0,0,-.145f), Quaternion.Euler(0,0,i*71));
                cracks[i].SetActive(false);
            }
            incident.ConfigureRescue(hammer,seal,cracks);
            EditorUtility.SetDirty(incident);

            // 旧中控仅显示状态。清掉旧场景里按钮上序列化的开门事件，禁用触控。
            var button = incident.ControlPoint.GetComponentInChildren<Button>(true);
            button.onClick = new Button.ButtonClickedEvent();
            button.interactable = false;
            var label = button.GetComponentInChildren<LocalizedText>(true);
            label.SetKey("expansion.control.open");
            EditorUtility.SetDirty(label);
            EditorUtility.SetDirty(button);
            var pose = ground.GetComponentsInChildren<Transform>(true).First(t => t.name == "Commander Sleeping Pose");
            pose.SetPositionAndRotation(new(-5.57f,.870f,5.194f),
                Quaternion.AngleAxis(-3.05f,Vector3.right)*Quaternion.LookRotation(Vector3.up, Vector3.forward));
            EditorUtility.SetDirty(pose);
            var medical = incident.GetComponent<GroundCrewController>().MedicalPort;
            if (medical != null)
                foreach (var r in medical.GetComponentsInChildren<Renderer>(true))
                { r.enabled=false; EditorUtility.SetDirty(r); }
        }

        private static void Oxygen(Transform ground, StationExpansionMission incident)
        {
            Remove(ground,"Oxygen output housing");
            Remove(ground,"Generator Label");
            var housing = Frame(ground,"Oxygen output housing",new(-13.1f,2.13f,.19f),Back);
            Box(housing,"Gauge frame",Vector3.zero,new(1.94f,.425f,.145f),"EX_Trim");
            Box(housing,"Oxygen display",new(0,0,-.071f),new(1.86f,.36f,.023f),"Station Graphite");
            var labels = ground.GetComponentsInChildren<TMP_Text>(true);
            var gauge = labels.First(t => t.name=="Oxygen Generator Repair Readout");
            gauge.transform.SetPositionAndRotation(housing.TransformPoint(0,0,-.088f),Back);
            gauge.rectTransform.sizeDelta = new Vector2(1.8f,.34f);
            gauge.enableAutoSizing=true; gauge.fontSizeMin=.38f; gauge.fontSizeMax=.88f;
            EditorUtility.SetDirty(gauge);
            Remove(ground,"Power load housing");
            var monitor = Frame(ground,"Power load housing",new(-13.55f,2.24f,3.98f));
            Box(monitor,"Load frame",Vector3.zero,new(2.04f,.294f,.19f),"EX_Trim");
            Box(monitor,"Load display",new(0,0,-.091f),new(1.98f,.257f,.027f),"Station Graphite");
            var supply = labels.First(t=>t.name=="Shared Base Power Readout");
            supply.transform.SetPositionAndRotation(monitor.TransformPoint(0,0,-.111f),Quaternion.identity);
            supply.rectTransform.sizeDelta = new Vector2(1.91f,.24f);
            supply.enableAutoSizing=true; supply.fontSizeMin=.36f; supply.fontSizeMax=.70f;
            EditorUtility.SetDirty(supply);
            if (incident==null) return;
            var readout = incident.GetComponent<StationMissionSession>().Mission.RepairTask.GetComponent<RepairPresenter>();
            readout.SetStatusPrefix("flow.adjust.");
            EditorUtility.SetDirty(readout);
            var target = labels.FirstOrDefault(t=>t.name=="Repair Point Label");
            if (target!=null)
            {
                var tag = target.GetComponent<LocalizedText>();
                if (tag!=null) { tag.SetKey("flow.regulator"); EditorUtility.SetDirty(tag); }
                target.fontSize=.50f;
                EditorUtility.SetDirty(target);
            }
            InstallStationExpansion.ConfigureReserves(incident.GetComponent<LifeSupportMission>().Config);
        }

        private static RescueHammer Hammer(Transform ground)
        {
            var rack = Frame(ground,"Lobby rescue tools",new(-.46f,1.52f,-3.63f), Back);
            Box(rack,"Emergency tool back",Vector3.zero,new(.50f,.76f,.055f),"Station Graphite",true);
            Box(rack,"Safety recess",new(0,0,-.031f),new(.45f,.68f,.016f),"EX_Blue");
            Box(rack,"Rescue rack shelf",new(0,-.32f,-.137f),new(.48f,.041f,.27f),"EX_Trim",true);
            for (int side=-1;side<=1;side+=2)
            {
                Box(rack,"Rescue stripe",new(.212f*side,0,-.052f),new(.018f,.66f,.02f),"Safety Amber");
                Box(rack,"Head hanger",new(.067f*side,.107f,-.119f),new(.041f,.024f,.19f),"EX_Trim",true);
                Box(rack,"Hanger cap",new(.067f*side,.107f,-.208f),new(.043f,.024f,.02f),"EX_Copper");
            }
            Text(rack,"Rescue label",new(0,.29f,-.053f),Quaternion.identity,new(.38f,.085f),.29f,Color.white).text="МОЛОТОК";
            var tool = Frame(rack,"Rescue hammer",new(0,-.059f,-.133f));
            var handle = Prim(tool,"Ribbed grip",PrimitiveType.Cylinder,new(0,-.095f,0),new(.050f,.114f,.050f),"Station Graphite");
            var grip = tool.gameObject.AddComponent<CapsuleCollider>();
            grip.center=new(0,-.02f,0); grip.height=.39f; grip.radius=.027f;
            for (int k=0;k<6;k++)
                Prim(handle.transform,"Grip ring",PrimitiveType.Cylinder,new(0,-.88f+.33f*k,0),new(1.055f,.025f,1.055f),"EX_Trim");
            Prim(tool,"Reinforced shaft",PrimitiveType.Cylinder,new(0,.105f,0),new(.04f,.092f,.04f),"Safety Amber");
            var head = Box(tool,"Striking head",new(0,.228f,0),new(.218f,.088f,.081f),"EX_Trim",true).transform;
            Box(tool,"Painted head",new(0,.228f,0),new(.135f,.098f,.091f),"Safety Amber");
            foreach (float x in new[]{-.103f,.103f})
                Prim(tool,"Hardened face",PrimitiveType.Cylinder,new(x,.228f,0),new(.102f,.011f,.102f),
                    "Station Graphite",Quaternion.Euler(0,0,90));
            var rb = tool.gameObject.AddComponent<Rigidbody>(); rb.mass=.82f;
            var grab = tool.gameObject.AddComponent<XRGrabInteractable>();
            grab.colliders.AddRange(tool.GetComponentsInChildren<Collider>());
            grab.attachTransform = Frame(tool,"Hammer grip",new(0,-.083f,0), Quaternion.Euler(0,90,0));
            InstallGrabComfort.ConfigurePhysicalGrab(grab); grab.useDynamicAttach=false;
            tool.gameObject.AddComponent<ReturnFallenTool>().ConfigureFloorRecovery(-.14f);
            var hammer = tool.gameObject.AddComponent<RescueHammer>();
            hammer.Configure(head);
            return hammer;
        }

        private static void MastReturnControl(Transform ground)
        {
            var field = ground.GetComponentInChildren<LunarFieldScience>(true);
            if (field == null) return;
            var mast = field.SignalTarget.parent;
            Remove(mast,"Return to habitat");
            // 独立于复位键，避免接头复位时直接结束舱外活动。
            var key = Frame(mast,"Return to habitat",new(-.066f,.978f,.222f));
            var face = Box(key,"Return pad",Vector3.zero,new(.446f,.099f,.034f),"EX_Blue",true);
            var button = key.gameObject.AddComponent<XRSimpleInteractable>();
            button.colliders.Clear();
            button.colliders.Add(face.GetComponent<Collider>());
            var label = Text(key,"Return label",new(0,0,.019f),Back,new(.418f,.082f),.31f,Color.white);
            label.enableAutoSizing=true; label.fontSizeMin=.22f; label.fontSizeMax=.31f;
            field.ConfigureReturn(button,label);
            key.gameObject.SetActive(false);
            EditorUtility.SetDirty(field);
        }

        private static void Terminal(Transform ground)
        {
            var mount = Frame(ground,"Earth link station", new(-5.075f,1.80f,-1.55f),Quaternion.Euler(0,90,0));
            Box(mount,"Transceiver",Vector3.zero,new(1.65f,.92f,.124f),"EX_Trim",true);
            Box(mount,"Recessed display",new(0,0,-.066f),new(1.56f,.835f,.025f),"Station Graphite");
            Box(mount,"Signal separator",new(0,.147f,-.083f),new(1.39f,.007f,.004f),"EX_Blue");
            var channel = Text(mount,"Ground channel",new(-.038f,.263f,-.086f),Quaternion.identity,new(1.36f,.165f),.62f,Color.white);
            var message = Text(mount,"Ground traffic",new(0,-.11f,-.086f),Quaternion.identity,new(1.37f,.424f),.52f,Color.white);
            message.textWrappingMode = TextWrappingModes.Normal;
            message.enableAutoSizing=true;message.fontSizeMin=.25f; message.fontSizeMax=.52f;
            var lamp = Lamp(mount,"Uplink",new(.654f,.26f,-.099f),.06f);
            var key = Frame(mount,"Transmit key",new(0,-.504f,-.605f), Quaternion.Euler(42,0,0));
            Box(mount,"Transmitter housing",new(0,-.542f,-.561f),new(.94f,.095f,.30f),"EX_Trim",true);
            var button = Box(key,"Send message",new(0,0,-.033f),new(.82f,.163f,.046f),"EX_Copper",true);
            var input = key.gameObject.AddComponent<XRSimpleInteractable>();
            input.colliders.Clear(); input.colliders.Add(button.GetComponent<Collider>());
            var action = Text(key,"Transmit label",new(0,0,-.062f),Quaternion.identity,new(.76f,.132f),.43f,Color.white);
            channel.enableAutoSizing=true; channel.fontSizeMin=.44f; channel.fontSizeMax=.62f;
            action.enableAutoSizing=true; action.fontSizeMin=.30f; action.fontSizeMax=.43f;
            mount.gameObject.AddComponent<EarthLinkTerminal>().Configure(input,channel,message,action,lamp);
        }
    }
}
