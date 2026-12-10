using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class BasketballRealismTests
    {
        private float previousCapture, previousFixed;
        private GameObject floor;

        [SetUp] public void Timing()
        {
            previousCapture = Time.captureDeltaTime; previousFixed = Time.fixedDeltaTime;
            Time.captureDeltaTime = Time.fixedDeltaTime = .02f;
        }

        [TearDown] public void Cleanup()
        {
            Time.captureDeltaTime = previousCapture; Time.fixedDeltaTime = previousFixed;
            if (floor != null) Object.Destroy(floor);
        }

        [UnityTest] public IEnumerator BothDaysKeepATexturedRoundBallWithRecessedGrooves()
        {
            foreach (string scene in new[] { "12_LunarStation_DayOne", "11_LunarStation_LifeSupport" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                PreparationTestSteps.DisableSimulator();
                yield return null;
                var hoop = Object.FindAnyObjectByType<CrewHoop>();
                var ball = hoop.Ball;
                var mesh = ball.GetComponentInChildren<MeshFilter>().sharedMesh;
                var surface = ball.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                var collider = ball.GetComponent<SphereCollider>();
                Assert.That(ball.GetComponent<BasketballMotion>(), Is.Not.Null, "普通班次也必须保留篮球物理组件。");
                Assert.That(ball.GetComponentsInChildren<LineRenderer>(), Is.Empty, "接缝不能是浮在球外的线条。");
                Assert.That(mesh.vertexCount, Is.GreaterThan(3000));
                var radii = mesh.vertices.Select(point => point.magnitude).ToArray();
                Assert.That(radii.Max(), Is.EqualTo(collider.radius).Within(.0001f));
                Assert.That(radii.Max() - radii.Min(), Is.InRange(.0006f, .0012f), "深色接缝应略低于皮面。");
                Assert.That(surface.GetTexture("_BaseMap").width, Is.GreaterThanOrEqualTo(1024));
                Assert.That(surface.GetTexture("_BumpMap"), Is.Not.Null);
                Assert.That(surface.IsKeywordEnabled("_NORMALMAP"), Is.True);
                Assert.That(ball.GetComponent<Rigidbody>().mass, Is.InRange(.55f, .65f));
                Assert.That(ball.throwVelocityScale, Is.InRange(1.5f,2f), "较慢的手部投掷也应能到达篮筐。");
                Assert.That(hoop.BasketVoice, Is.Not.Null);
                Assert.That(ball.throwAngularVelocityScale, Is.EqualTo(1));
                Assert.That(hoop.transform.Find("BMSTU Backboard Artwork"), Is.Not.Null, "保留原来的校徽篮板。");
            }
        }

        [UnityTest] public IEnumerator HandHeightLunarDropReboundsThenRestsWithoutJitter()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var body = PrepareDrop(1f, out float restingHeight);
            var motion = body.GetComponent<BasketballMotion>();
            float threshold = Physics.bounceThreshold;
            Assert.That(Physics.gravity.y, Is.EqualTo(-1.62f).Within(.001f));
            float fastest = 0, peak = restingHeight;
            bool bounced = false;
            for (int step = 0; step < 240; step++)
            {
                yield return new WaitForFixedUpdate();
                if (!bounced) fastest = Mathf.Max(fastest, -body.linearVelocity.y);
                if (body.linearVelocity.y > .1f) bounced = true;
                if (!bounced) continue;
                peak = Mathf.Max(peak, body.position.y);
                if (body.linearVelocity.y < -.02f) break;
            }
            TestContext.WriteLine($"手高落球：最快下落={fastest:F3}, 接触入射={motion.LastImpactSpeed:F3}, 补弹次数={motion.CorrectedBounceCount}, 回弹高度={peak - restingHeight:F3}, 组件启用={motion.isActiveAndEnabled}");
            Assert.That(fastest, Is.LessThan(threshold), "这个普通手高落球应覆盖全局阈值原本吞掉的回弹。");
            Assert.That(bounced, Is.True, "低速篮球落地后应有一次可测量的向上回弹。");
            Assert.That(motion.CorrectedBounceCount, Is.EqualTo(1));
            Assert.That(peak - restingHeight, Is.InRange(.35f, .72f), "回弹不应超过落球能量。");
            Assert.That(Physics.bounceThreshold, Is.EqualTo(threshold), "篮球不能更改其他物体的全局物理阈值。");
            body.position = new Vector3(200, restingHeight + .001f, 200);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            int previousBounces = motion.CorrectedBounceCount;
            Physics.SyncTransforms();
            float min = body.position.y, max = body.position.y;
            for (int step = 0; step < 100; step++)
            {
                yield return new WaitForFixedUpdate();
                min = Mathf.Min(min, body.position.y); max = Mathf.Max(max, body.position.y);
            }
            Assert.That(max - min, Is.LessThan(.012f), "静置轻微接触不能不断补弹造成抖动。");
            Assert.That(body.linearVelocity.magnitude, Is.LessThan(.05f));
            Assert.That(motion.CorrectedBounceCount, Is.EqualTo(previousBounces), "静置过程不应触发补弹。");
        }

        [UnityTest] public IEnumerator FastImpactUsesOneRestitutionInsteadOfDoubleBoosting()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var body = PrepareDrop(2.5f, out float restingHeight);
            var motion = body.GetComponent<BasketballMotion>();
            float fastest = 0, peak = restingHeight;
            bool bounced = false;
            for (int step = 0; step < 300; step++)
            {
                yield return new WaitForFixedUpdate();
                if (!bounced) fastest = Mathf.Max(fastest, -body.linearVelocity.y);
                if (body.linearVelocity.y > .1f) bounced = true;
                if (!bounced) continue;
                peak = Mathf.Max(peak, body.position.y);
                if (body.linearVelocity.y < -.02f) break;
            }
            TestContext.WriteLine($"高速落球：最快下落={fastest:F3}, 接触入射={motion.LastImpactSpeed:F3}, 补弹次数={motion.CorrectedBounceCount}, 回弹高度={peak - restingHeight:F3}");
            Assert.That(fastest, Is.GreaterThan(Physics.bounceThreshold));
            Assert.That(bounced, Is.True);
            Assert.That(peak - restingHeight, Is.InRange(1.05f, 1.65f));
            Assert.That(motion.CorrectedBounceCount, Is.Zero, "已经由引擎反弹的高速撞击不叠加补偿。");
        }

        private Rigidbody PrepareDrop(float height, out float restingHeight)
        {
            var hoop = Object.FindAnyObjectByType<CrewHoop>();
            hoop.enabled = false;
            floor = new GameObject("Basketball restitution test floor");
            floor.transform.position = new Vector3(200, 10, 200);
            floor.AddComponent<BoxCollider>().size = new Vector3(8, .2f, 8);
            var ball = hoop.Ball;
            var body = ball.GetComponent<Rigidbody>();
            restingHeight = 10.1f + ball.GetComponent<SphereCollider>().radius;
            body.position = new Vector3(200, restingHeight + height, 200);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
            Physics.SyncTransforms();
            return body;
        }
    }
}
