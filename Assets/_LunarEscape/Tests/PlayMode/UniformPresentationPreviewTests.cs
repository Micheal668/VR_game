using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace LunarEscape.Tests
{
    // 临时验收镜头：使用已保存的场景和真实卧室解锁路线，不替换模型或伪造行走。
    public sealed class UniformPresentationPreviewTests
    {
        [UnityTest]
        public IEnumerator CaptureUniformIdleAndStoryWalk()
        {
            float previousDelta = Time.captureDeltaTime;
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
                var motion = Object.FindAnyObjectByType<CrewWalkMotion>();
                var actor = motion.transform;
                var uniform = actor.GetComponentsInChildren<CrewSuitRig>(true).Single(r => r.name.Contains("Uniform"));
                Assert.That(uniform.Body.enabled && uniform.Helmet.enabled, Is.True);
                var standingPosition = actor.position;
                camera = NewCamera(Camera.main);
                Aim(camera, actor.position + Vector3.up * 1.05f,
                    actor.position + actor.forward * 2.7f + actor.right * .45f + Vector3.up * 1.35f, 45);
                Capture(camera, "uniform-standing", 1050, 1350);
                Aim(camera, actor.position + Vector3.up * 1.39f,
                    actor.position + actor.forward * 1.72f + actor.right * .20f + Vector3.up * 1.47f, 38);
                for (int frame = 0; frame < 300; frame++)
                {
                    yield return null;
                    if (frame % 3 == 0) Capture(camera, "idle-" + (frame / 3).ToString("000"), 600, 760);
                }
                Assert.That(Vector3.Distance(actor.position, standingPosition), Is.LessThan(.001f));
                Aim(camera, actor.position + Vector3.up * 1.625f,
                    actor.position + actor.forward * .85f + actor.right * .27f + Vector3.up * 1.68f, 31);
                Capture(camera, "uniform-face", 1100, 1250);
                Object.Destroy(camera.gameObject);
                camera = null;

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
                uniform = actor.GetComponentsInChildren<CrewSuitRig>(true).Single(r => r.name.Contains("Uniform"));
                camera = NewCamera(session.Player.Camera);
                int captured = 0;
                float traveled = 0;
                for (int frame = 0; frame < 650 && captured < 60 && !story.CommanderSuited; frame++)
                {
                    var previous = actor.position;
                    session.Advance(1f / 30);
                    yield return null;
                    traveled += Vector3.Distance(actor.position, previous);
                    if (actor.position.x < -6.2f || actor.position.x > .7f || frame % 2 != 0) continue;
                    Assert.That(uniform.Body.enabled && uniform.Helmet.enabled, Is.True);
                    Aim(camera, actor.position + Vector3.up * .98f,
                        actor.position + actor.forward * 2.05f + actor.right * .38f + Vector3.up * 1.22f, 51);
                    Capture(camera, "walk-" + captured.ToString("000"), 640, 800);
                    captured++;
                }
                Assert.That(captured, Is.EqualTo(60), $"站服路线未完整录制：位置 {actor.position}，已穿服 {story.CommanderSuited}");
                Assert.That(traveled, Is.GreaterThan(5));
#if UNITY_EDITOR
                EncodeSequence("idle", "eric-idle", 100, 10, 600, 760);
                EncodeSequence("walk", "eric-walk", 60, 15, 640, 800);
#endif
                Debug.Log("UNIFORM_PRESENTATION_CAPTURED idle=100 walk=60");
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                if (camera != null) Object.Destroy(camera.gameObject);
            }
        }

        private static Camera NewCamera(Camera source)
        {
            var camera = new GameObject("Uniform presentation camera").AddComponent<Camera>();
            camera.CopyFrom(source);
            camera.enabled = false;
            return camera;
        }

        private static string OutputFolder
        {
            get
            {
                string requested = System.Environment.GetEnvironmentVariable("UNIFORM_PRESENTATION_OUTPUT_DIR");
                string folder = Path.GetFullPath(string.IsNullOrWhiteSpace(requested) ? "Logs/UniformNpcPresentation" : requested);
                string logs = Path.GetFullPath("Logs") + Path.DirectorySeparatorChar;
                Assert.That(folder.StartsWith(logs, System.StringComparison.OrdinalIgnoreCase), Is.True,
                    "人物验收图片应保存在当前项目 Logs 目录下。");
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        internal static Renderer[] TrackedAvatarRenderers()
            => Object.FindObjectsByType<TrackedCrewSuit>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(tracked => tracked.Suit != null).SelectMany(tracked => tracked.Suit.Renderers
                    .Concat(tracked.LeftGrip != null ? tracked.LeftGrip.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>())
                    .Concat(tracked.RightGrip != null ? tracked.RightGrip.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>()))
                .Where(renderer => renderer != null).Distinct().ToArray();

        internal static System.IDisposable SuppressTrackedAvatarsForCapture() => new AvatarCaptureScope();

        private sealed class AvatarCaptureScope : System.IDisposable
        {
            private readonly Renderer[] renderers = TrackedAvatarRenderers();
            private readonly bool[] previous;
            public AvatarCaptureScope()
            {
                previous = renderers.Select(renderer => renderer.forceRenderingOff).ToArray();
                foreach (var renderer in renderers) renderer.forceRenderingOff = true;
            }
            public void Dispose()
            {
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].forceRenderingOff = previous[i];
            }
        }

#if UNITY_EDITOR
        private static void EncodeSequence(string prefix,string movie,int count,int fps,int width,int height)
        {
            string folder = OutputFolder;
            var track = new VideoTrackAttributes { width = (uint)width, height = (uint)height,
                frameRate = new MediaRational(fps), includeAlpha = false };
            var pixels = new Texture2D(width,height,TextureFormat.RGBA32,false);
            var loaded = new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                using (var encoder = new MediaEncoder(Path.Combine(folder,movie + ".mp4"),track))
                {
                    // 本次完整捕获成功后才编码，并严格使用明确的帧编号，不扫描残留预览文件。
                    for (int frame = 0; frame < count; frame++)
                    {
                        string path = Path.Combine(folder,prefix + "-" + frame.ToString("000") + ".png");
                        Assert.That(ImageConversion.LoadImage(loaded,File.ReadAllBytes(path)),Is.True,path);
                        Assert.That(loaded.width,Is.EqualTo(width)); Assert.That(loaded.height,Is.EqualTo(height));
                        pixels.SetPixels32(loaded.GetPixels32()); pixels.Apply();
                        Assert.That(encoder.AddFrame(pixels),Is.True,movie + " frame " + frame);
                    }
                }
            }
            finally { Object.Destroy(pixels); Object.Destroy(loaded); }
        }
#endif

        private static void Aim(Camera camera, Vector3 target, Vector3 eye, float fov)
        {
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            camera.fieldOfView = fov;
        }

        private static void Capture(Camera camera, string name, int width, int height)
        {
            string folder = OutputFolder;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            using var hiddenPlayers = SuppressTrackedAvatarsForCapture();
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                PreviewEvidence.Write(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(texture);
            }
        }
    }
}
