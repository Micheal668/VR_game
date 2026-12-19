using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LunarEscape.Editor
{
    // 扩建时太阳能场下方的地形会降低，原有石块必须跟随最终碰撞面重新落地。
    public static class GroundSolarFieldRocks
    {
        [MenuItem("Lunar Escape/Repair Solar Field Rock Grounding (Both Days)")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            var session = UnityEngine.Object.FindAnyObjectByType<StationMissionSession>();
            Apply(session.GetComponent<FlightScenePresenter>().GroundRoot.transform,
                session.GetComponent<LunarTerrainLayout>().WalkableSurface);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            BuildDayOneScene.Build();
            Debug.Log("SOLAR_FIELD_ROCKS_GROUNDED");
        }

        public static void Apply(Transform ground, MeshCollider terrain)
        {
            var rocks = ground.Find(BuildRealisticLunarSurface.GroundRocksName);
            if (rocks == null || terrain == null)
                throw new InvalidOperationException("太阳能场落石需要真实月面石块和可行走地形。");
            Physics.SyncTransforms();
            float rayTop = terrain.bounds.max.y + 1f;
            float rayLength = terrain.bounds.size.y + 2f;
            foreach (Transform rock in rocks)
            {
                var position = rock.position;
                // 只处理扩建地基西侧的太阳能区；基地内已隐藏的石块和远处地貌不动。
                if (!rock.gameObject.activeSelf || position.x < -27f || position.x > -17f ||
                    position.z < -5.3f || position.z > 8.4f) continue;
                SeatRock(rock, terrain, rayTop, rayLength);
            }
            Physics.SyncTransforms();
        }

        internal static void SeatRock(Transform rock, MeshCollider terrain, float rayTop, float rayLength)
        {
            var position = rock.position;
            float highestLodClearance = float.NegativeInfinity;
            foreach (var filter in rock.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                float clearance = float.PositiveInfinity;
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = filter.transform.TransformPoint(vertex);
                    var ray = new Ray(new Vector3(point.x, rayTop, point.z), Vector3.down);
                    // 直接投向地形碰撞体，不能把较高的太阳能板当成地面。
                    if (!terrain.Raycast(ray, out var hit, rayLength))
                        throw new InvalidOperationException("石块下方缺少月面：" + rock.name);
                    clearance = Mathf.Min(clearance, point.y - hit.point.y);
                }
                highestLodClearance = Mathf.Max(highestLodClearance, clearance);
            }
            if (!float.IsFinite(highestLodClearance))
                throw new InvalidOperationException("石块缺少可读取的显示网格：" + rock.name);
            // 两档 LOD 都略埋入土里，切换远近模型时不会重新出现悬空缝隙。
            position.y -= highestLodClearance + .01f;
            rock.position = position;
            EditorUtility.SetDirty(rock);
        }
    }
}
