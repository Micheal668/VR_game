using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static LunarEscape.Editor.LunarToolBuilder;

namespace LunarEscape.Editor
{
    // 两天共用接线架。保留 XR 插槽、抓点和指示灯，只有第二天的线头可以移动。
    internal static class PowerWiringBuilder
    {
        private const string Steel = "EX_Trim", Rubber = "Station Graphite";
        private static readonly string[] Insulation = { "EX_CircuitRED", "EX_CircuitBLUE", "EX_CircuitYELLOW" };

        private static void Remove(Transform parent, string name)
        {
            var old = parent.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        private static void Sleeve(Transform parent, string name, float z, float diameter, float length, string material) =>
            Prim(parent, name, PrimitiveType.Cylinder, new(0,0,z), new(diameter,length/2,diameter), material,
                Quaternion.Euler(90,0,0));

        public static void Install(StationPatchPuzzle puzzle)
        {
            var panel = puzzle.transform;
            panel.position = new Vector3(-13.55f, 1.56f, 3.91f);
            Remove(panel, "Module rail");
            Remove(panel, "Cable rack");
            var frame = Frame(panel, "Cable rack", Vector3.zero);
            foreach (float x in new[] { -.745f, .745f })
            {
                Prim(frame,"Upright",PrimitiveType.Cube,new(x,-.57f,-.062f),new(.066f,1.98f,.078f),Steel);
                Prim(frame,"Anchor foot",PrimitiveType.Cube,new(x,-1.537f,0),new(.175f,.046f,.35f),Rubber);
                Prim(frame,"Wall brace",PrimitiveType.Cube,new(x,.20f,-.215f),new(.055f,.065f,.36f),Steel);
            }
            Prim(frame,"Cable entry rail",PrimitiveType.Cube,new(0,-.685f,0),new(1.55f,.13f,.106f),Steel);
            Prim(frame,"Header surround",PrimitiveType.Cube,new(0,.32f,.046f),new(1.41f,.244f,.014f),Rubber);

            foreach (var port in puzzle.Sockets)
            {
                var socket = port.transform;
                string colour = Insulation[port.Identity];
                Remove(socket, "Socket Trim");
                Remove(socket, "Socket sleeve");
                var jack = Frame(socket, "Socket sleeve", Vector3.zero);
                Sleeve(jack,"Insulator",-.042f,.206f,.086f,Rubber);
                Sleeve(jack,"Socket colour",.003f,.173f,.017f,colour);
                Sleeve(jack,"Socket bore",.012f,.120f,.008f,Rubber);
                Sleeve(jack,"Contact ring",.017f,.075f,.007f,"EX_Copper");
                Sleeve(jack,"Contact recess",.021f,.043f,.004f,Rubber);
                var legend = panel.Find("Socket Identifier " + port.Identity);
                legend.localPosition = socket.localPosition + new Vector3(-.155f, 0, .026f);
                legend.GetComponent<TMP_Text>().fontSize = .6f;
                socket.Find("Socket Lamp").localPosition = new Vector3(.131f,.012f,.022f);
            }

            foreach (var module in puzzle.Modules)
            {
                int id = module.Identity;
                var plug = module.transform;
                string colour = Insulation[id];
                float x = (id - 1) * .48f;
                var rest = new Vector3(x, -.365f, .246f);
                Remove(plug, "Module Body");
                Remove(plug, "Module Contact");
                Remove(plug, "Plug fittings");
                Sleeve(plug,"Module Body",.011f,.109f,.098f,colour);
                var fittings = Frame(plug, "Plug fittings", Vector3.zero);
                Sleeve(fittings,"Brass pin",-.086f,.041f,.058f,"EX_Copper");
                Sleeve(fittings,"Locking collar",-.047f,.118f,.023f,Rubber);
                Sleeve(fittings,"Grip ridge",.033f,.116f,.009f,Rubber);
                Sleeve(fittings,"Identification cap",.062f,.086f,.008f,Rubber);
                Prim(fittings,"Cable boot",PrimitiveType.Cylinder,new(0,-.069f,.013f),new(.047f,.034f,.047f),Rubber);
                Prim(fittings,"Crimp",PrimitiveType.Cylinder,new(0,-.088f,.013f),new(.050f,.006f,.050f),colour);
                var mark = plug.Find("Module Mark");
                mark.localPosition = new Vector3(0,0,.068f);
                mark.GetComponent<TMP_Text>().fontSize = .46f;
                plug.GetComponent<BoxCollider>().size = new Vector3(.135f,.16f,.165f);
                if (!puzzle.Online) plug.SetLocalPositionAndRotation(rest, Quaternion.identity);
                // 每根线头未接入时卡在独立的固定夹内，避免空悬或受碰撞滚走。
                var clip = Frame(frame, "Plug clip " + id, rest);
                Sleeve(clip,"Clip stem",-.143f,.084f,.126f,Steel);
                Sleeve(clip,"Clip ring",-.076f,.10f,.028f,Rubber);
                var anchor = panel.Find("Cable Terminal " + id);
                anchor.localPosition = new Vector3(x,-.685f,.145f);
                Remove(anchor, "Cable gland");
                Sleeve(anchor,"Cable gland",-.049f,.073f,.10f,Rubber);
                Sleeve(clip,"Retainer",-.064f,.075f,.01f,Steel);
                var wire = panel.Find("Colored Circuit Cable " + id).GetComponent<LineRenderer>();
                wire.startWidth = wire.endWidth = .033f;
                wire.sharedMaterial = Mat(colour);
                wire.shadowCastingMode = ShadowCastingMode.Off;
                wire.receiveShadows = false;
                module.RefreshCable();
                EditorUtility.SetDirty(wire);
            }
        }
    }
}
