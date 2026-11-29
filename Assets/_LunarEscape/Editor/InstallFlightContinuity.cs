using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LunarEscape.Editor
{
    // 统一重建出发、着陆和基地衔接；基地第一班仍由源场景生成。
    public static class InstallFlightContinuity
    {
        [MenuItem("Lunar Escape/Install Continuous Earth to Moon Journey")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildArtemisPrologue.Build();
            var station = EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            BuildArtemisLanding.InstallStationPlacement();
            EditorSceneManager.SaveScene(station);
            BuildDayOneScene.Build();
            BuildArtemisPrologue.PutPrologueFirst();
            AssetDatabase.SaveAssets();
            Debug.Log("FLIGHT_CONTINUITY_INSTALLED");
        }
    }
}
