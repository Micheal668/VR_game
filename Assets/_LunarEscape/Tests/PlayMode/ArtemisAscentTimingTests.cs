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
    public sealed class ArtemisAscentTimingTests
    {
        private ArtemisPrologue prologue;
        private LaunchCinematic film;

        [UnitySetUp] public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            film = prologue.Timeline;
            film.enabled = false;
        }

        [Test] public void PublishedAscentMilestonesShareTheSameSixfoldClock()
        {
            Assert.That(ArtemisAscentSchedule.Compression, Is.EqualTo(6));
            Assert.That(LaunchCinematic.BoosterReleaseTime - LaunchCinematic.IgnitionTime, Is.EqualTo(130f / 6).Within(.001f));
            Assert.That(LaunchCinematic.TowerReleaseTime - LaunchCinematic.IgnitionTime, Is.EqualTo(196f / 6).Within(.001f));
            Assert.That(LaunchCinematic.MainEngineCutoffTime - LaunchCinematic.IgnitionTime, Is.EqualTo(481f / 6).Within(.001f));
            Assert.That(LaunchCinematic.CoreReleaseTime - LaunchCinematic.IgnitionTime, Is.EqualTo(493f / 6).Within(.001f));
            Assert.That(LaunchCinematic.OrbitStartTime, Is.EqualTo(LaunchCinematic.CoreReleaseTime));
            Assert.That(film.Duration, Is.EqualTo(198.1667f).Within(.001f));
            float previous = 0;
            for (float time = 0; time < 493f / 6; time += .1f)
            {
                film.Evaluate(LaunchCinematic.IgnitionTime + time);
                Assert.That(film.AltitudeKm, Is.GreaterThanOrEqualTo(previous - .0001f));
                Assert.That(film.AltitudeKm - previous, Is.LessThan(.53f), "高度不能在里程碑处跳变");
                previous = film.AltitudeKm;
            }
            film.Evaluate(LaunchCinematic.MainEngineCutoffTime);
            Assert.That(film.AltitudeKm, Is.EqualTo(161.7f).Within(.001f));
        }

        [UnityTest] public IEnumerator CloudGroundAndSpaceChangesFollowHeightInTheRightOrder()
        {
            var cloud = film.transform.Find("Passing through launch clouds").GetComponent<Renderer>();
            var coastline = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Single(r => r.name == "Cape Canaveral coastline");
            var coast = coastline.sharedMaterials.Single(m => m.name.StartsWith("Coast"));
            film.Evaluate(LaunchCinematic.IgnitionTime); float groundAlpha = coast.GetColor("_BaseColor").a;
            foreach (float age in new[] { 1f, 3f, 5f, 7f })
            {
                film.Evaluate(LaunchCinematic.IgnitionTime + age);
                Assert.That(cloud.enabled, Is.False, "低空清晰上升，不能在原第8秒时入云");
                Assert.That(coast.GetColor("_BaseColor").a, Is.EqualTo(groundAlpha).Within(.001f));
                Assert.That(film.AtmosphereAmount, Is.EqualTo(1));
            }
            film.Evaluate(LaunchCinematic.IgnitionTime + 10);
            Assert.That(cloud.enabled, Is.True);
            Assert.That(cloud.sharedMaterial.GetFloat("_Density"), Is.GreaterThan(.9f));
            Assert.That(film.AtmosphereAmount, Is.EqualTo(1), "云层尚属蓝天大气，不能同时切成太空");
            film.Evaluate(LaunchCinematic.IgnitionTime + 13.34f);
            Assert.That(cloud.enabled, Is.False);
            Assert.That(film.AtmosphereAmount, Is.EqualTo(1));
            film.Evaluate(LaunchCinematic.IgnitionTime + 33.33f);
            Assert.That(film.AtmosphereAmount, Is.InRange(.1f, .5f));
            film.Evaluate(LaunchCinematic.IgnitionTime + 46.67f);
            Assert.That(film.AtmosphereAmount, Is.Zero);
            Assert.That(coastline.enabled, Is.False);
            film.Evaluate(LaunchCinematic.IgnitionTime + 5);
            Assert.That(film.AtmosphereAmount, Is.EqualTo(1));
            Assert.That(coastline.enabled, Is.True);
            Assert.That(cloud.enabled, Is.False);
            yield return null;
        }

        [UnityTest] public IEnumerator CoreEngineStopsBeforeSeparationAndClockShowsMissionTime()
        {
            var instruments = Object.FindAnyObjectByType<LaunchCabinInstruments>();
            film.Evaluate(LaunchCinematic.IgnitionTime + 60);
            yield return null;
            StringAssert.Contains("06:00", instruments.MissionClockText.text);
            StringAssert.Contains("60×", instruments.MissionClockText.text);
            film.Evaluate(LaunchCinematic.MainEngineCutoffTime + .2f);
            yield return null;
            Assert.That(film.EngineLevel, Is.Zero);
            Assert.That(film.Phase, Is.EqualTo(LaunchPhase.MainEngineCutoff));
            Assert.That(film.Rocket.Core.parent, Is.SameAs(film.Rocket.transform));
            var coreJets = film.Rocket.Core.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "LunarEscape/Launch Exhaust").ToArray();
            Assert.That(coreJets.Length, Is.EqualTo(4), "The four core engine exhausts are independent of playback speed.");
            Assert.That(coreJets.All(r => !r.enabled), Is.True);
            film.Evaluate(LaunchCinematic.CoreReleaseTime);
            yield return null;
            StringAssert.Contains("08:13", instruments.MissionClockText.text);
            Assert.That(film.Phase, Is.EqualTo(LaunchPhase.CoreSeparation));
            Assert.That(film.Rocket.Core.parent, Is.Not.SameAs(film.Rocket.transform));
            Assert.That(film.EngineLevel, Is.Zero, "芯级分离后不能凭空添加上面级入轨点火");
            film.Evaluate(LaunchCinematic.CoreReleaseTime + .1f);
            yield return null;
            Assert.That(instruments.MissionClockText.gameObject.activeSelf, Is.False, "六倍时钟只声明发射段");
        }

        [Test] public void TheFullRocketClearsTheVisibleTowerBeforePitching()
        {
            film.Evaluate(LaunchCinematic.IgnitionTime);
            var start = film.Rocket.transform.position;
            var tower = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Single(renderer => renderer.name == "Mobile Launcher 1");
            film.Evaluate(LaunchCinematic.PitchOverTime);
            Assert.That(film.Rocket.transform.position.y - start.y, Is.GreaterThan(tower.bounds.size.y),
                "低空不能沿用轨道的公里压缩比例，否则所谓清塔时箭体仍贴在平台上");
            Vector3 previous = film.Rocket.transform.position;
            // Sample the same 0.4 mission-second interval the physical displacement bound was measured over.
            float step = ArtemisAscentSchedule.GameSeconds(.4f);
            for (float t = LaunchCinematic.PitchOverTime + step; t <= LaunchCinematic.OrbitStartTime + 1; t += step)
            {
                film.Evaluate(t);
                Vector3 offset = film.Rocket.transform.position - previous;
                Assert.That(offset.z, Is.GreaterThanOrEqualTo(-.001f), "上升到轨道期间不能倒行");
                Assert.That(offset.magnitude, Is.LessThan(15), "视觉高度压缩必须连续");
                previous = film.Rocket.transform.position;
            }
        }

#if UNITY_EDITOR
        [UnityTest, Category("PreviewCapture"), Timeout(300000)]
        public IEnumerator CaptureRetimedAscentFromTheRealMainCamera()
        {
            const int fps = 30, width = 1280, height = 720;
            float oldDelta = Time.captureDeltaTime; Time.captureDeltaTime = 1f / fps;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            string folder = Path.GetFullPath("Logs/AscentTimingPreview"); Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "artemis-launch-to-orbit-6x.mp4");
            prologue.SelectView(false);
            try
            {
                var track = new VideoTrackAttributes { width = width, height = height, frameRate = new MediaRational(fps), includeAlpha = false };
                using (var encoder = new MediaEncoder(path, track))
                {
                    int frames = Mathf.CeilToInt((LaunchCinematic.CoreReleaseTime - LaunchCinematic.IgnitionTime + 4) * fps);
                    foreach (int frame in Enumerable.Range(0, frames))
                    {
                        float age = frame / (float)fps;
                        film.Evaluate(LaunchCinematic.IgnitionTime + age);
                        yield return null;
                        Read(prologue.Eye, target, pixels);
                        Assert.That(encoder.AddFrame(pixels), Is.True);
                        if (new[] { 3, 7, 10, 13, 22, 33, 41, 80, 83 }.Any(second => frame == second * fps))
                            PreviewEvidence.Write(Path.Combine(folder, "launch-plus-" + age.ToString("F0") + "s.png"), pixels.EncodeToPNG());
                    }
                }
                film.Evaluate(LaunchCinematic.IgnitionTime + 60); prologue.SelectView(true);
                yield return null;
                Read(prologue.Eye, target, pixels);
                PreviewEvidence.Write(Path.Combine(folder, "launch-cabin-met-0600.png"), pixels.EncodeToPNG());
                Assert.That(new FileInfo(path).Length, Is.GreaterThan(500000));
                Debug.Log("ASCENT_SIXFOLD_VIDEO " + path);
            }
            finally
            {
                Time.captureDeltaTime = oldDelta; RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels);
            }
        }

        private static void Read(Camera camera, RenderTexture target, Texture2D image)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
            }
            finally { RenderTexture.active = previous; }
        }
#endif
    }
}
