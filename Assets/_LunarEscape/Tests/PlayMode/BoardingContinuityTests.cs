using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class BoardingContinuityTests
    {
        [UnityTest] public IEnumerator VisibleSuitBendsContinuouslyAndMatchesTheSeatedMeshAtHandoff()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var film = Object.FindAnyObjectByType<LaunchCinematic>();
            film.enabled = false;
            var baked = new Mesh();
            try
            {
                foreach (var actor in film.Actors)
                {
                    var rig = actor.GetComponent<CrewSuitRig>();
                    var place = actor.Seated;
                    foreach (float fraction in new[] { .15f, .4f, .7f, .9999f })
                    {
                        actor.Place(place.position, place.rotation, 0, 0, fraction, false);
                        Assert.That(actor.Boarded, Is.False);
                        Assert.That(rig.Body.enabled && rig.Helmet.enabled, Is.True, "坐下结束前保持同一身体和头盔可见");
                        Assert.That(place.gameObject.activeSelf, Is.False, "不能在门口提前换成舱内静态模型");
                    }
                    AssertPoseMatches(rig.Body, place.Find("Suit Body").GetComponent<MeshFilter>(), baked);
                    AssertPoseMatches(rig.Helmet, place.Find("Helmet").GetComponent<MeshFilter>(), baked);
                    actor.Place(place.position, place.rotation, 0, 0, 1f, false);
                    Assert.That(actor.Boarded, Is.True);
                    Assert.That(rig.Body.enabled || rig.Helmet.enabled, Is.False);
                    Assert.That(place.gameObject.activeSelf, Is.True);
                    actor.Place(place.position, place.rotation, 1, 1, 0f, false);
                    Assert.That(actor.Boarded, Is.False, "时间轴回放时必须能恢复站立与步行");
                }
            }
            finally { Object.Destroy(baked); }
        }

        private static void AssertPoseMatches(SkinnedMeshRenderer moving, MeshFilter seated, Mesh baked)
        {
            moving.BakeMesh(baked);
            var before = baked.vertices; var after = seated.sharedMesh.vertices;
            Assert.That(before.Length, Is.EqualTo(after.Length));
            int stride = Mathf.Max(1, before.Length / 257);
            for (int i = 0; i < before.Length; i += stride)
                Assert.That(Vector3.Distance(moving.transform.TransformPoint(before[i]), seated.transform.TransformPoint(after[i])),
                    Is.LessThan(.003f), moving.name + " 坐姿交接顶点 " + i + " 不能发生可见跳动");
        }
    }
}
