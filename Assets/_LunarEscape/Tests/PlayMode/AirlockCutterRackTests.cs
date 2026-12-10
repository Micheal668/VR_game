using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    public sealed class AirlockCutterRackTests
    {
        private float previousDelta;
        private ToolHand hand;

        [SetUp] public void Timing()
        {
            previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60;
        }

        [TearDown] public void Cleanup()
        {
            hand?.Dispose();
            Time.captureDeltaTime = previousDelta;
        }

        [UnityTest] public IEnumerator BothDaysHaveFourSeparateWallMountedCutters()
        {
            foreach (var scene in new[] { "11_LunarStation_LifeSupport", "12_LunarStation_DayOne" })
            {
                yield return Load(scene);
                var cutters = Cutters();
                var mounts = Mounts();
                Assert.That(cutters.Length, Is.EqualTo(4), scene + ": 四把原工具都应保留。");
                Assert.That(mounts.Length, Is.EqualTo(4), scene + ": 每把工具各有独立挂点。");
                Assert.That(mounts.Select(m => m.Tool).Distinct().Count(), Is.EqualTo(4));
                var southWall = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                    .Single(c => c.name == "Exit airlock south");
                var blockade = Object.FindAnyObjectByType<BeamBlockade>();
                if (blockade != null) CollectionAssert.AreEquivalent(cutters, blockade.Cutters);
                for (int index = 0; index < cutters.Length; index++)
                {
                    var cutter = cutters[index];
                    var mount = mounts.Single(m => m.Tool == cutter);
                    Assert.That(mount.HasTool, Is.True, cutter.name + " 开局固定在自己的挂架上。");
                    Assert.That(mount.Socket.IsSelecting(cutter.Grab), Is.True);
                    Assert.That(Vector3.Distance(cutter.Grab.attachTransform.position, mount.Socket.attachTransform.position),
                        Is.LessThan(.015f));
                    Assert.That(mount.transform.position.x, Is.InRange(4.4f, 7.3f));
                    Assert.That(mount.transform.position.z - southWall.bounds.max.z, Is.InRange(.13f, .20f),
                        "挂点应位于走向出口时右侧墙的舱内一面。");
                    var model = ModelBounds(cutter);
                    Assert.That(model.min.z, Is.GreaterThan(southWall.bounds.max.z + .08f),
                        cutter.name + " 的可见模型必须完全位于墙前。");
                    foreach (var other in cutters.Where(c => c != cutter))
                    {
                        var otherMount = mounts.Single(m => m.Tool == other);
                        Assert.That(Vector3.Distance(mount.transform.position, otherMount.transform.position),
                            Is.GreaterThan(.5f), "抓取和吸附范围应相互分开。");
                        Assert.That(model.Intersects(ModelBounds(other)), Is.False, "四把枪的可见模型不能重叠。");
                        Assert.That(mount.Process((IXRSelectInteractor)mount.Socket, (IXRSelectInteractable)other.Grab),
                            Is.False, "每个卡槽只接受对应编号的切割器。");
                    }
                    foreach (var collider in cutter.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger))
                    {
                        Assert.That(Physics.ComputePenetration(collider, collider.transform.position, collider.transform.rotation,
                            southWall, southWall.transform.position, southWall.transform.rotation, out _, out _), Is.False);
                        foreach (var shelf in mount.transform.parent.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger))
                            Assert.That(Physics.ComputePenetration(collider, collider.transform.position, collider.transform.rotation,
                                shelf, shelf.transform.position, shelf.transform.rotation, out _, out _), Is.False,
                                cutter.name + " 不能穿入自己的托板。");
                    }
                }
                var chamberPanel = Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
                    .Single(panel => panel.name == "Airlock Panel Chamber");
                Assert.That(chamberPanel.position.y, Is.InRange(1.85f, 1.95f), "气闸状态牌不能遮住第三把枪的标签。");
                CaptureRack(mounts, scene == "11_LunarStation_LifeSupport" ? "airlock-four-cutters" : "airlock-four-cutters-day-one");
            }
        }

        [UnityTest] public IEnumerator EveryCutterCanBeTakenUsedAndReturnedToItsOwnMount()
        {
            yield return Load("11_LunarStation_LifeSupport");
            var cutters = Cutters();
            var mounts = Mounts();
            var blockade = Object.FindAnyObjectByType<BeamBlockade>();
            Assert.That(cutters.Length, Is.EqualTo(4));
            hand = new ToolHand();
            for (int index = 0; index < cutters.Length; index++)
            {
                var cutter = cutters[index];
                var mount = mounts.Single(m => m.Tool == cutter);
                hand.Hand.transform.SetPositionAndRotation(cutter.Grab.attachTransform.position, cutter.Grab.attachTransform.rotation);
                hand.Grab(cutter);
                for (int frame = 0; frame < 5; frame++) yield return null;
                Assert.That(cutter.IsHeld && blockade.HasHeldCutter, Is.True, cutter.name + " 可独立拿取。");
                Assert.That(mount.HasTool, Is.False);
                yield return MoveHand(mount.Socket.attachTransform.position + Vector3.forward * .45f,
                    mount.Socket.attachTransform.rotation);
                var beam = blockade.Beams[index / 2];
                var line = beam.Cuts[index % 2];
                var aimPoint = Vector3.Lerp(line.WorldFrom, line.WorldTo, .5f) + beam.transform.forward * .25f;
                hand.Aim(cutter, aimPoint, -beam.transform.forward, Vector3.up);
                var usePosition = hand.Hand.transform.position;
                var useRotation = hand.Hand.transform.rotation;
                // 先沿舱内空地移动，再对准钢梁，保留真实工具刚体的跟手与墙面碰撞。
                hand.Hand.transform.SetPositionAndRotation(mount.Socket.attachTransform.position + Vector3.forward * .45f,
                    mount.Socket.attachTransform.rotation);
                yield return MoveHand(usePosition, useRotation);
                float initialProgress = line.Progress;
                hand.Trigger(.70f);
                for (int frame = 0; frame < 150 && line.Progress < initialProgress + .03f; frame++) yield return null;
                hand.Trigger(0);
                Assert.That(line.Progress, Is.GreaterThan(initialProgress + .02f), cutter.name + " 必须实际切到钢梁。");
                yield return MoveHand(mount.Socket.attachTransform.position + Vector3.forward * .45f,
                    mount.Socket.attachTransform.rotation);
                yield return MoveHand(mount.Socket.attachTransform.position, mount.Socket.attachTransform.rotation);
                hand.Release(cutter);
                hand.Hand.transform.position += Vector3.forward * .5f;
                for (int frame = 0; frame < 90 && !mount.HasTool; frame++) yield return null;
                Assert.That(mount.Socket.IsSelecting(cutter.Grab), Is.True, cutter.name + " 应吸附回自己的卡槽。");
                Assert.That(cutter.IsHeld, Is.False);
                for (int frame = 0; frame < 15; frame++) yield return null;
                Assert.That(Vector3.Distance(cutter.Grab.attachTransform.position, mount.Socket.attachTransform.position),
                    Is.LessThan(.015f));
                Assert.That(mounts.All(m => m.HasTool), Is.True, "拿取一把不能干扰另外三把。");
            }
        }

        private IEnumerator MoveHand(Vector3 target, Quaternion rotation)
        {
            var origin = hand.Hand.transform.position;
            var startRotation = hand.Hand.transform.rotation;
            int frames = Mathf.Max(20, Mathf.CeilToInt(Vector3.Distance(origin, target) / .02f));
            for (int frame = 1; frame <= frames; frame++)
            {
                float t = frame / (float)frames;
                hand.Hand.transform.SetPositionAndRotation(Vector3.Lerp(origin, target, t),
                    Quaternion.Slerp(startRotation, rotation, t));
                yield return null;
            }
            for (int frame = 0; frame < 15; frame++) yield return null;
        }

        private static IEnumerator Load(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            PreparationTestSteps.DisableSimulator();
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            if (session != null) session.enabled = false;
            for (int frame = 0; frame < 20; frame++) yield return null;
        }

        private static LaserCutter[] Cutters() => Object.FindObjectsByType<LaserCutter>(FindObjectsSortMode.None)
            .OrderBy(c => c.name).ToArray();
        private static ToolHolster[] Mounts() => Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None)
            .Where(m => m.Tool is LaserCutter).OrderBy(m => m.name).ToArray();
        private static Bounds ModelBounds(LaserCutter cutter)
        {
            var renderers = cutter.GetComponentsInChildren<MeshRenderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static void CaptureRack(ToolHolster[] mounts, string fileName)
        {
            var camera = new GameObject("Airlock four cutter preview camera").AddComponent<Camera>();
            camera.CopyFrom(Camera.main);
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = .87f;
            camera.nearClipPlane = .03f;
            var center = mounts.Aggregate(Vector3.zero, (sum, mount) => sum + mount.transform.position) / mounts.Length;
            center += Vector3.right * .07f + Vector3.up * .025f;
            var eye = center + Vector3.forward * 1.35f + Vector3.up * .09f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye));
            var target = RenderTexture.GetTemporary(1600, 900, 24);
            var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                texture.Apply();
                Directory.CreateDirectory("Logs/AirlockToolPreview");
                File.WriteAllBytes("Logs/AirlockToolPreview/" + fileName + ".png", texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(texture);
                Object.Destroy(camera.gameObject);
            }
        }
    }
}
