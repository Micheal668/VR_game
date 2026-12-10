using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Editor
{
    // 抓取手感：官方 Near-Far 交互器默认“远距离抓取后物体停在射线命中处”（Far），
    // 玩家看到的是东西悬在半空、跟着射线晃，而不是落到手里。改为 Near：远距离抓取时物体被吸到手上。
    // 手持物体由刚体追踪手柄，墙壁能挡住物体；不能用瞬时 Transform 跟随绕过碰撞。
    public static class InstallGrabComfort
    {
        private const string SceneFolder = "Assets/_LunarEscape/Scenes/";
        private static readonly string[] SceneNames =
        {
            "05_LunarStation_Repair", "06_LunarStation_Evacuation", "07_LunarStation_CargoBoarding",
            "08_LunarStation_Ascent", "09_LunarStation_Orbit", "10_LunarStation_Docking", "11_LunarStation_LifeSupport",
            "12_LunarStation_DayOne"
        };

        [MenuItem("Lunar Escape/Install Grab Comfort: Items Snap To Hand (All Scenes)")]
        public static void InstallAll()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var name in SceneNames)
            {
                string path = SceneFolder + name + ".unity";
                if (!File.Exists(path)) continue;
                EditorSceneManager.OpenScene(path);
                ApplyToCurrentScene();
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            }
            EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            Debug.Log("GRAB_COMFORT_INSTALLED");
        }

        [MenuItem("Lunar Escape/Fix Airlock Tool Mounts and Held Item Collision")]
        public static void InstallAirlockToolSafety()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            InstallAll();
            // 只整理现有枪架，保留已调整过的钢梁、舱门及任务引用。
            InstallDayTwoCutter.ArrangeCuttersInCurrentScene();
            InstallDayTwoCutter.ArrangeCuttersInCurrentScene();
            ApplyToCurrentScene();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            BuildDayOneScene.Build();
            AssetDatabase.SaveAssets();
            Debug.Log("AIRLOCK_TOOL_SAFETY_INSTALLED");
        }

        public static void ApplyToCurrentScene()
        {
            foreach (var grab in Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(g => g.gameObject.scene.IsValid()))
                ConfigurePhysicalGrab(grab);
            foreach (var interactor in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(i => i.gameObject.scene.IsValid()))
            {
                interactor.farAttachMode = InteractorFarAttachMode.Near;
                EditorUtility.SetDirty(interactor);
                if (PrefabUtility.IsPartOfPrefabInstance(interactor)) PrefabUtility.RecordPrefabInstancePropertyModifications(interactor);
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        public static void ConfigurePhysicalGrab(XRGrabInteractable grab)
        {
            var body = grab.GetComponent<Rigidbody>();
            if (body == null) return;
            // 旧场景的碰撞盒漏掉了握把和钻机横把，升级时覆盖实际工具外形。
            if (grab.TryGetComponent<BoxCollider>(out var box))
            {
                if (grab.GetComponent<LaserCutter>() != null)
                { box.center = new Vector3(0f, -.025f, .07f); box.size = new Vector3(.07f, .19f, .3f); }
                else if (grab.GetComponent<NitrogenBlower>() != null)
                { box.center = new Vector3(0f, -.025f, .09f); box.size = new Vector3(.07f, .19f, .36f); }
                else if (grab.TryGetComponent<CoreDrill>(out var drill))
                {
                    float length = -grab.transform.InverseTransformPoint(drill.Muzzle.position).y;
                    box.center = new Vector3(0f, -length * .5f + .01f, 0f);
                    box.size = new Vector3(.24f, length + .05f, .1f);
                }
                EditorUtility.SetDirty(box);
                if (PrefabUtility.IsPartOfPrefabInstance(box)) PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            }
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            // 限制追赶速度，避免控制器穿过墙后持续向墙内施加极大速度。
            grab.velocityDamping = 1f;
            grab.angularVelocityDamping = 1f;
            grab.limitLinearVelocity = true;
            grab.maxLinearVelocityDelta = 6f;
            grab.limitAngularVelocity = true;
            grab.maxAngularVelocityDelta = 12f;
            // 预测显示会让模型走到手上而刚体留在墙前，画面必须跟随实际碰撞体。
            grab.predictedVisualsTransform = null;
            // 预测式连续检测同时覆盖平移与转动，长工具贴墙转腕时也不能扫进薄墙。
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.solverIterations = Mathf.Max(body.solverIterations, 12);
            body.solverVelocityIterations = Mathf.Max(body.solverVelocityIterations, 4);
            EditorUtility.SetDirty(grab);
            EditorUtility.SetDirty(body);
            if (PrefabUtility.IsPartOfPrefabInstance(grab)) PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
            if (PrefabUtility.IsPartOfPrefabInstance(body)) PrefabUtility.RecordPrefabInstancePropertyModifications(body);
        }
    }
}
