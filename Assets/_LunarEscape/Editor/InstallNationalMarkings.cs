using UnityEditor;
using UnityEngine;

namespace LunarEscape.Editor
{
    public static class InstallNationalMarkings
    {
        [MenuItem("Lunar Escape/Install Russian Lander and Mixed Crew Flags")]
        public static void Install()
        {
            if (!Application.isBatchMode && !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // 读取已导出的登月舱；第一天生成器同时更新源基地的玩家服装与备用服。
            BuildApolloExterior.Import();
            BuildDayOneScene.Build();
            BuildArtemisPrologue.Build();
            AssetDatabase.SaveAssets();
            Debug.Log("NATIONAL_MARKINGS_INSTALLED: RUSSIAN_LANDER, TWO_RUSSIAN_CREW, ONE_CHINESE_PLAYER");
        }
    }
}
