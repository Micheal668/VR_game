using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static partial class InstallStationExpansion
    {
        private static readonly Vector3 BedroomControlPosition = new(-9.09f, 1.63f, 2.785f);

        [MenuItem("Lunar Escape/Fix Expanded Station Interactions")]
        public static void FixInteractions()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory("Logs/LayoutRevisionBackup");
            string backup = "Logs/LayoutRevisionBackup/11-before-expansion-interaction-fixes.unity";
            if (!File.Exists(backup)) File.Copy(BuildLifeSupportScene.ScenePath, backup);
            EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            session = Object.FindAnyObjectByType<StationMissionSession>(); life = session.GetComponent<LifeSupportMission>();
            ground = session.GetComponent<FlightScenePresenter>().GroundRoot.transform;
            root = ground.Find("Expanded Station Story");
            materials = ImportStationExpansion.Read().materials.ToDictionary(m => m.name,
                m => AssetDatabase.LoadAssetAtPath<Material>(Art + "/Materials/" + m.name + ".mat"));
            RestoreBaseDoor();
            PlaceBedroomControl(root.Find("Bedroom Central Control"));
            FlattenFoundation();
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(session.gameObject.scene);
            EditorSceneManager.SaveScene(session.gameObject.scene); AssetDatabase.SaveAssets();
            Debug.Log("STATION_EXPANSION_INTERACTION_FIXES_INSTALLED");
        }

        private static void RestoreBaseDoor()
        {
            var door = session.GetComponent<MissionEnvironment>().Door;
            // LunarViewLayout.Door is the lander's hatch. This is the base pressure
            // door whose skin, bolts and colliders follow LifeSupport.DoorOpen.
            foreach (var renderer in door.GetComponentsInChildren<Renderer>(true))
            { renderer.enabled = renderer.gameObject != door; EditorUtility.SetDirty(renderer); }
            foreach (var collider in door.GetComponentsInChildren<Collider>(true))
            { collider.enabled = true; EditorUtility.SetDirty(collider); }
            door.SetActive(true); EditorUtility.SetDirty(door);
        }

        private static void PlaceBedroomControl(Transform panel)
        {
            panel.SetPositionAndRotation(BedroomControlPosition, Quaternion.identity);
            // World-space canvases serialize their XY position through the
            // RectTransform anchor. Update it explicitly so reload keeps the move.
            ((RectTransform)panel).anchoredPosition3D = panel.parent.InverseTransformPoint(BedroomControlPosition);
            panel.localScale = Vector3.one * .00098f;
            var old = root.Find("Bedroom Control Backplate"); if (old != null) Object.DestroyImmediate(old.gameObject);
            Primitive(root, "Bedroom Control Backplate", PrimitiveType.Cube,
                BedroomControlPosition + Vector3.forward * .033f, new Vector3(1.04f, .75f, .055f), "EX_Trim");
            EditorUtility.SetDirty(panel);
        }

    }
}
