using System;
using UnityEditor;
using UnityEngine;

namespace LunarEscape.Editor
{
    // 手动着陆允许在标记范围内偏心着陆。给舱梯、乘员与绕行路径保留一致的地形。
    internal static class StationLandingZone
    {
        private const float LevelRadius = 20.25f, BlendEnd = LevelRadius + 6f;
        private const string Foundation = ImportStationExpansion.Root + "/Meshes/Expanded Foundation Terrain.asset";

        private static float Distance(Vector3 p) => Vector3.ProjectOnPlane(
            p - LunarJourneyState.LandingSiteOrigin, Vector3.up).magnitude;

        internal static void Apply(Transform ground, LunarTerrainLayout layout)
        {
            var surface = layout.WalkableSurface;
            var mesh = surface.sharedMesh;
            if (AssetDatabase.GetAssetPath(mesh) != Foundation)
                throw new InvalidOperationException("着陆区需要使用扩建地基，不能覆盖旧教学场景的月面。");
            var vertices = mesh.vertices;
            bool changed = false;
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = surface.transform.TransformPoint(vertices[i]);
                float d = Distance(point);
                if (d >= BlendEnd) continue;
                // 从原始地形函数取值。重复执行建造器时，坡面不能再压低一遍。
                float y = d <= LevelRadius ? 0 : LunarSurfaceProfile.Height(point.x, point.z) *
                    Mathf.SmoothStep(0, 1, Mathf.InverseLerp(LevelRadius, BlendEnd, d));
                if (Mathf.Abs(y - point.y) < .00001f) continue;
                point.y = y;
                vertices[i] = surface.transform.InverseTransformPoint(point);
                changed = true;
            }
            if (changed)
            {
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                surface.sharedMesh = null;
                surface.sharedMesh = mesh;
            }

            // 窗外的月面和地面碰撞使用同一份地形，两个视角下的石块也保持一致。
            var flight = layout.FlightVisual;
            if (flight != null)
                foreach (var filter in flight.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.name == surface.name) { filter.sharedMesh = mesh; EditorUtility.SetDirty(filter); }
            var rocks = ground.Find(BuildRealisticLunarSurface.GroundRocksName);
            var view = layout.GetComponent<LunarViewLayout>();
            var flightRocks = view != null ? view.OutsideWorld.Find(BuildRealisticLunarSurface.FlightRocksName) : null;
            Physics.SyncTransforms();
            foreach (Transform rock in rocks)
            {
                float d = Distance(rock.position);
                if (d > BlendEnd + 2f) continue;
                if (d <= LevelRadius + 1f) rock.gameObject.SetActive(false);
                else GroundSolarFieldRocks.SeatRock(rock, surface, surface.bounds.max.y + 1, surface.bounds.size.y + 2);
                var other = flightRocks != null ? flightRocks.Find(rock.name) : null;
                if (other == null) continue;
                other.localPosition = rock.localPosition;
                other.gameObject.SetActive(rock.gameObject.activeSelf);
                EditorUtility.SetDirty(other);
            }
            Physics.SyncTransforms();
        }
    }
}
