using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class EricHandPresentationTests
    {
        private static readonly string[] Fingers = { "index", "middle", "ring", "pinky" };
        private static CrewSuitRig Uniform(Transform actor) => actor.GetComponentsInChildren<CrewSuitRig>(true)
            .Single(rig => rig.name.Contains("Uniform"));
        private static Transform Bone(CrewSuitRig rig, string name) => rig.GetComponentsInChildren<Transform>(true)
            .Single(bone => bone.name == name);
        private static Vector3 WorldPoint(CrewSuitRig rig, Vector3 baked)
            => rig.Body.transform.position + rig.Body.transform.rotation * baked;

        [UnityTest] public IEnumerator BothSavedDaysUseRelaxedFingerChainsAndAlignedWrists()
        {
            foreach (string scene in new[] { "12_LunarStation_DayOne", "11_LunarStation_LifeSupport" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                PreparationTestSteps.DisableSimulator();
                yield return null;
                var motion = Object.FindAnyObjectByType<CrewWalkMotion>();
                motion.enabled = false;
                var rig = Uniform(motion.transform);
                Assert.That(rig.ImportedSkeleton, Is.True);
                foreach (string side in new[] { "l", "r" })
                {
                    var wrist = Bone(rig, "hand_" + side);
                    var elbow = Bone(rig, "lowerarm_" + side);
                    var knuckle = Bone(rig, "middle_01_" + side);
                    Assert.That(Vector3.Angle(wrist.position - elbow.position, knuckle.position - wrist.position),
                        Is.LessThan(45), scene + " 手腕不能折成直角。");
                    foreach (string finger in Fingers)
                    {
                        var chain = new[] { Bone(rig, finger + "_01_" + side), Bone(rig, finger + "_02_" + side),
                            Bone(rig, finger + "_03_" + side), Bone(rig, finger + "_end_" + side) };
                        var a = chain[1].position - chain[0].position;
                        var b = chain[2].position - chain[1].position;
                        var c = chain[3].position - chain[2].position;
                        float reach = Vector3.Distance(chain[0].position, chain[3].position) / (a.magnitude + b.magnitude + c.magnitude);
                        Assert.That(Vector3.Angle(a, b), Is.InRange(8, 65), scene + " " + finger + side + " 中指节应自然弯曲。");
                        Assert.That(Vector3.Angle(b, c), Is.InRange(4, 45), scene + " " + finger + side + " 末指节应自然弯曲。");
                        Assert.That(reach, Is.InRange(.60f, .985f), "不能保留笔直手指，也不能攥成紧拳。");
                    }
                }
            }
        }

        [UnityTest] public IEnumerator IdleAndWalkingMoveTheRealFingerSkinAndRestoreTheRelaxedPose()
        {
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30;
            GameObject clone = null, floor = null;
            var baked = new Mesh();
            try
            {
                yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
                PreparationTestSteps.DisableSimulator();
                yield return null;
                var original = Object.FindAnyObjectByType<CrewWalkMotion>();
                clone = Object.Instantiate(original.gameObject, new Vector3(600, 0, 600), Quaternion.identity);
                var motion = clone.GetComponent<CrewWalkMotion>();
                var rig = Uniform(clone.transform);
                floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetPositionAndRotation(new Vector3(600, -.06f, 600), Quaternion.identity);
                floor.transform.localScale = new Vector3(20, .12f, 20);
                Physics.SyncTransforms();
                motion.enabled = false;
                var wrists = new[] { Bone(rig, "hand_l"), Bone(rig, "hand_r") };
                var fingers = rig.GetComponentsInChildren<Transform>(true)
                    .Where(bone => (Fingers.Any(name => bone.name.StartsWith(name + "_")) || bone.name.StartsWith("thumb_"))
                        && !bone.name.Contains("_end_")).ToArray();
                Assert.That(fingers.Length, Is.EqualTo(30));
                var rests = fingers.Select(bone => bone.localRotation).ToArray();
                var wristRests = wrists.Select(bone => bone.localRotation).ToArray();
                var indices = new[] { FingerVertices(rig, "l"), FingerVertices(rig, "r") };
                foreach (var selection in indices) Assert.That(selection.Length, Is.GreaterThan(12));
                rig.Body.BakeMesh(baked, useScale: false);
                var initial = baked.vertices;
                var baseline = new Vector3[2][];
                for (int side = 0; side < 2; side++) baseline[side] = indices[side]
                    .Select(index => HandPoint(rig, wrists[side], initial[index])).ToArray();
                motion.enabled = true;
                foreach (bool walking in new[] { false, true })
                {
                    var skinMovement = new float[2];
                    var wristMovement = new float[2];
                    for (int frame = 0; frame < 120; frame++)
                    {
                        if (walking) clone.transform.position += Vector3.forward * (1.2f / 30);
                        yield return null;
                        if (frame % 4 != 0) continue;
                        rig.Body.BakeMesh(baked, useScale: false);
                        var current = baked.vertices;
                        for (int side = 0; side < 2; side++)
                        {
                            wristMovement[side] = Mathf.Max(wristMovement[side], Quaternion.Angle(wristRests[side], wrists[side].localRotation));
                            for (int v = 0; v < indices[side].Length; v++)
                                skinMovement[side] = Mathf.Max(skinMovement[side], Vector3.Distance(baseline[side][v],
                                    HandPoint(rig, wrists[side], current[indices[side][v]])));
                        }
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        Assert.That(wristMovement[side], Is.InRange(.3f, 8), "手腕应小幅活动，不能僵直或大幅摆动。");
                        Assert.That(skinMovement[side], Is.InRange(.00025f, .02f),
                            (walking ? "行走" : "待机") + "时实际手指蒙皮应相对手掌缓慢活动。");
                    }
                }
                motion.enabled = false;
                for (int i = 0; i < fingers.Length; i++)
                    Assert.That(Quaternion.Angle(fingers[i].localRotation, rests[i]), Is.LessThan(.01f), "禁用后恢复放松手型，不能累加弯曲。");
                for (int i = 0; i < wrists.Length; i++)
                    Assert.That(Quaternion.Angle(wrists[i].localRotation, wristRests[i]), Is.LessThan(.01f));
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                Object.Destroy(baked);
                if (clone != null) Object.Destroy(clone);
                if (floor != null) Object.Destroy(floor);
            }
        }

        [UnityTest, Category("PreviewCapture"), Timeout(180000)]
        public IEnumerator CaptureBothHandsAndTheActualStoryWalkWithoutTheTrackedPlayerAvatar()
        {
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30;
            Camera camera = null;
            try
            {
                yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
                PreparationTestSteps.DisableSimulator();
                yield return null;
                var day = Object.FindAnyObjectByType<DayOneMission>();
                day.Player.enabled = false;
                day.Player.transform.position = new Vector3(-7, 0, 1.7f);
                day.Player.enabled = true;
                Physics.SyncTransforms();
                var fade = Object.FindAnyObjectByType<ScreenFade>();
                for (int frame = 0; frame < 300 && fade != null && fade.CoverAlpha > .001f; frame++) yield return null;
                var actor = Object.FindAnyObjectByType<CrewWalkMotion>().transform;
                var rig = Uniform(actor);
                var playerRenderers = UniformPresentationPreviewTests.TrackedAvatarRenderers();
                Assert.That(playerRenderers.Length, Is.GreaterThan(0), "验收镜头必须处理实际玩家化身。");
                var previousForce = playerRenderers.Select(renderer => renderer.forceRenderingOff).ToArray();
                var previousEnabled = playerRenderers.Select(renderer => renderer.enabled).ToArray();
                using (UniformPresentationPreviewTests.SuppressTrackedAvatarsForCapture())
                {
                    Assert.That(playerRenderers.All(renderer => renderer.forceRenderingOff), Is.True);
                    Assert.That(rig.Body.forceRenderingOff, Is.False, "只隐藏玩家，不能隐藏 Eric。");
                    for (int i = 0; i < playerRenderers.Length; i++) Assert.That(playerRenderers[i].enabled, Is.EqualTo(previousEnabled[i]));
                }
                for (int i = 0; i < playerRenderers.Length; i++) Assert.That(playerRenderers[i].forceRenderingOff, Is.EqualTo(previousForce[i]));
                camera = new GameObject("Eric hand presentation camera").AddComponent<Camera>();
                camera.CopyFrom(Camera.main); camera.enabled = false;
                Aim(camera, actor.position + Vector3.up * 1.05f,
                    actor.position + actor.forward * 3.4f + actor.right * .65f + Vector3.up * 1.45f, 49);
                Capture(camera, "station-npc-front", 1280, 960);
                Aim(camera, actor.position + Vector3.up * 1.05f,
                    actor.position - actor.forward * 2.7f + actor.right * .55f + Vector3.up * 1.45f, 58);
                Capture(camera, "station-behind-npc", 1280, 960);
                CaptureHands(camera, actor, "idle");
                Object.Destroy(camera.gameObject); camera = null;

                yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
                PreparationTestSteps.DisableSimulator();
                var session = Object.FindAnyObjectByType<StationMissionSession>();
                session.enabled = false;
                yield return ExpansionTestSteps.Wake(session);
                var story = session.GetComponent<StationExpansionMission>();
                ExpansionTestSteps.Move(session, new Vector3(-7.5f, 0, 1.7f));
                session.Advance(2.01f);
                yield return ExpansionTestSteps.Power(session);
                yield return ExpansionTestSteps.Solve(story.Laboratory);
                ExpansionTestSteps.Move(session, story.ControlPoint.position + Vector3.right * .6f);
                Assert.That(story.TryUnlockBedroom(), Is.True);
                actor = session.GetComponent<CrewMission>().Commander;
                camera = new GameObject("Eric walking hand camera").AddComponent<Camera>();
                camera.CopyFrom(session.Player.Camera); camera.enabled = false;
                int captures = 0;
                for (int frame = 0; frame < 650 && captures < 3 && !story.CommanderSuited; frame++)
                {
                    session.Advance(1f / 30);
                    yield return null;
                    if (actor.position.x < -6.2f || actor.position.x > .7f || frame % 18 != 0) continue;
                    Assert.That(actor.GetComponent<CrewWalkMotion>().Speed, Is.GreaterThan(.1f));
                    CaptureHands(camera, actor, "walk-" + captures);
                    Aim(camera, actor.position + Vector3.up,
                        actor.position + actor.forward * 2.3f + actor.right * .45f + Vector3.up * 1.35f, 52);
                    Capture(camera, "walking-body-" + captures, 900, 1200);
                    captures++;
                }
                Assert.That(captures, Is.EqualTo(3), "必须捕获真实剧情路线中的手部运动。");
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                if (camera != null) Object.Destroy(camera.gameObject);
            }
        }

        private static int[] FingerVertices(CrewSuitRig rig, string side)
        {
            var fingerBones = rig.Body.bones.Select((bone, index) => (bone, index))
                .Where(item => item.bone.name.EndsWith("_" + side)
                    && (Fingers.Any(name => item.bone.name.StartsWith(name + "_")) || item.bone.name.StartsWith("thumb_")))
                .Select(item => item.index).ToHashSet();
            return rig.Body.sharedMesh.boneWeights.Select((weight, index) => (weight, index)).Where(item =>
                (fingerBones.Contains(item.weight.boneIndex0) ? item.weight.weight0 : 0)
                + (fingerBones.Contains(item.weight.boneIndex1) ? item.weight.weight1 : 0)
                + (fingerBones.Contains(item.weight.boneIndex2) ? item.weight.weight2 : 0)
                + (fingerBones.Contains(item.weight.boneIndex3) ? item.weight.weight3 : 0) > .5f).Select(item => item.index).ToArray();
        }
        private static Vector3 HandPoint(CrewSuitRig rig, Transform hand, Vector3 baked)
            => Quaternion.Inverse(hand.rotation) * (WorldPoint(rig, baked) - hand.position);
        private static void CaptureHands(Camera camera, Transform actor, string label)
        {
            var rig = Uniform(actor);
            foreach (string side in new[] { "l", "r" })
            {
                var at = (Bone(rig, "hand_" + side).position + Bone(rig, "middle_02_" + side).position) * .5f;
                var eye = at + actor.forward * .34f + actor.right * (side == "l" ? -.38f : .38f) + Vector3.up * .04f;
                Aim(camera, at, eye, 37);
                Capture(camera, label + "-hand-" + side, 900, 1100);
            }
        }
        private static void Aim(Camera camera, Vector3 target, Vector3 eye, float fov)
        { camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye)); camera.fieldOfView = fov; }
        private static void Capture(Camera camera, string name, int width, int height)
        {
            const string folder = "Logs/EricHandRevision";
            Directory.CreateDirectory(folder);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            using var hiddenPlayers = UniformPresentationPreviewTests.SuppressTrackedAvatarsForCapture();
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                PreviewEvidence.Write(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels); }
        }
    }
}
