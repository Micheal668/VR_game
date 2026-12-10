using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class StationSolarGroundingTests
    {
        [UnityTest]
        public IEnumerator DayOneSolarFieldRocksRestOnTheSavedWalkableSurface()
            => CheckScene("12_LunarStation_DayOne");

        [UnityTest]
        public IEnumerator DayTwoSolarFieldRocksRestOnTheSavedWalkableSurface()
            => CheckScene("11_LunarStation_LifeSupport");

        private static IEnumerator CheckScene(string sceneName)
        {
            yield return SceneManager.LoadSceneAsync(sceneName);
            PreparationTestSteps.DisableSimulator();
            yield return null;
            // 普通班次会移除事故会话及其地形注册组件，实际月面保留在场景中。
            var terrain = GameObject.Find("Walkable crater terrain").GetComponent<MeshCollider>();
            Assert.That(terrain.enabled && terrain.gameObject.activeInHierarchy, Is.True);
            Assert.That(terrain.sharedMesh, Is.SameAs(terrain.GetComponent<MeshFilter>().sharedMesh),
                "地基显示面和可行走碰撞面必须使用同一个网格。");
            var rocks = GameObject.Find("Realistic Lunar Rocks").transform;
            Assert.That(rocks, Is.Not.Null);
            var solarRocks = rocks.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy &&
                t.position.x >= -27f && t.position.x <= -17f && t.position.z >= -5.3f && t.position.z <= 8.4f).ToArray();
            Assert.That(solarRocks, Is.Not.Empty, "不能靠删掉太阳能区全部石块绕过落地检查。");
            Physics.SyncTransforms();

            foreach (var rock in solarRocks)
            {
                var meshes = rock.GetComponentsInChildren<MeshFilter>(true);
                Assert.That(meshes.Length, Is.GreaterThanOrEqualTo(2), rock.name + " 必须检查两档 LOD。");
                foreach (var mesh in meshes)
                {
                    float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
                    foreach (var vertex in mesh.sharedMesh.vertices)
                    {
                        var point = mesh.transform.TransformPoint(vertex);
                        Assert.That(terrain.Raycast(new Ray(new Vector3(point.x, 50f, point.z), Vector3.down), out var hit, 100f),
                            Is.True, rock.name + " 下方必须有真实月面碰撞。");
                        float clearance = point.y - hit.point.y;
                        bottom = Mathf.Min(bottom, clearance);
                        top = Mathf.Max(top, clearance);
                    }
                    Assert.That(bottom, Is.InRange(-.08f, .003f),
                        sceneName + "/" + rock.name + "/" + mesh.name + " 应接地，不能漂浮或深埋。");
                    Assert.That(top, Is.GreaterThan(.01f), rock.name + " 不能整体埋入地形。");
                }
            }
        }
    }
}
