using System.Collections;
using System.IO;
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
    public sealed class LaunchTransitPreviewTests
    {
#if UNITY_EDITOR
        [UnityTest, Category("PreviewCapture"), Timeout(300000)]
        public IEnumerator CaptureDistantMoonTransferFromTheMainCamera()
        {
            const int width = 1280, height = 720, fps = 30;
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / fps;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
                yield return null;
                var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
                var timeline = prologue.Timeline;
                // 时间线由测试时钟推进，主相机与淡入淡出仍由真实序幕控制器刷新。
                timeline.enabled = false;
                timeline.Evaluate(LaunchCinematic.UpperReleaseTime);
                prologue.SelectView(false);
                target = RenderTexture.GetTemporary(width, height, 24);
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                string folder = Path.GetFullPath("Logs/TransitPreview");
                Directory.CreateDirectory(folder);
                var track = new VideoTrackAttributes { width = width, height = height,
                    frameRate = new MediaRational(fps), includeAlpha = false };
                string movie = Path.Combine(folder, "earth-moon-outbound.mp4");
                using (var encoder = new MediaEncoder(movie, track))
                {
                    int blackFrames = 0;
                    for (int frame = 0; frame < 12 * fps && timeline.Elapsed < timeline.Duration; frame++)
                    {
                        if (frame > 0) timeline.Advance(1f / fps);
                        if (timeline.Narrating) ++blackFrames;
                        yield return null;
                        Read(prologue.Eye, target, pixels);
                        Assert.That(encoder.AddFrame(pixels), Is.True);
                        if (frame == 0 || frame == 35 || frame == 8 * fps)
                        {
                            string name = frame == 0 ? "outbound-far-start" : frame == 35 ? "outbound-far-end" : "outbound-arrival";
                            PreviewEvidence.Write(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
                            var optics = Object.FindAnyObjectByType<LaunchCabinInstruments>().Optics;
                            Read(optics, target, pixels);
                            var shown = pixels.GetPixels32();
                            var renderer = (timeline.InArrivalShot ? timeline.ArrivalShot.Destination : timeline.Moon).GetComponent<Renderer>();
                            bool enabled = renderer.enabled;
                            try { renderer.enabled = false; Read(optics, target, pixels); }
                            finally { renderer.enabled = enabled; }
                            var hidden = pixels.GetPixels32();
                            int changed = 0;
                            for (int p = 0; p < shown.Length; p++)
                                if (Mathf.Abs(shown[p].r - hidden[p].r) + Mathf.Abs(shown[p].g - hidden[p].g)
                                    + Mathf.Abs(shown[p].b - hidden[p].b) > 12) changed++;
                            Assert.That(changed, Is.GreaterThan(20), name + ": 月球必须在舱内监视器中实际可见");
                        }
                    }
                    Assert.That(timeline.Elapsed, Is.EqualTo(timeline.Duration));
                    Assert.That(blackFrames, Is.EqualTo(5 * fps));
                }
                Assert.That(new FileInfo(movie).Length, Is.GreaterThan(100000));
                timeline.Evaluate(24);
                prologue.SelectView(true);
                yield return null;
                Read(prologue.Eye, target, pixels);
                PreviewEvidence.Write(Path.Combine(folder, "launch-shared-cabin.png"), pixels.EncodeToPNG());
                Debug.Log("OUTBOUND_MAIN_CAMERA_VIDEO " + movie);
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (pixels != null) Object.Destroy(pixels);
            }
        }

        private static void Read(Camera camera, RenderTexture target, Texture2D pixels)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
            }
            finally { RenderTexture.active = previous; }
        }
#endif
    }
}
