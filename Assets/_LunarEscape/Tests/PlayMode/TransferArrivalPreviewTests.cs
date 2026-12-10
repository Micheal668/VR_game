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
    public sealed class TransferArrivalPreviewTests
    {
#if UNITY_EDITOR
        [UnityTest, Category("PreviewCapture"), Timeout(300000)]
        public IEnumerator CaptureLaunchClearanceAndLunarSeparation()
        {
            const int width = 1280, height = 720, fps = 30;
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / fps;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            string folder = Path.GetFullPath("Logs/TransferArrivalRevision");
            Directory.CreateDirectory(folder);
            var track = new VideoTrackAttributes { width = width, height = height, frameRate = new MediaRational(fps), includeAlpha = false };
            try
            {
                yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName); yield return null;
                var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
                prologue.Timeline.enabled = false; prologue.SelectView(false);
                using (var video = new MediaEncoder(Path.Combine(folder, "launch-clearance.mp4"), track))
                {
                    for (int frame = 0; frame < 18 * fps; frame++)
                    {
                        prologue.Timeline.Evaluate(22 + frame / (float)fps); yield return null;
                        Read(prologue.Eye, target, pixels); Assert.That(video.AddFrame(pixels), Is.True);
                        if (frame == 7 * fps || frame == 12 * fps)
                            PreviewEvidence.Write(Path.Combine(folder, "launch-clearance-" + frame + ".png"), pixels.EncodeToPNG());
                    }
                }
                yield return SceneManager.LoadSceneAsync(ArtemisLanding.SceneName); yield return null;
                var flight = Object.FindAnyObjectByType<ArtemisLanding>();
                var pilot = Object.FindAnyObjectByType<ArtemisLandingPilot>();
                pilot.SetCockpit(false);
                var camera = Camera.main;
                using (var video = new MediaEncoder(Path.Combine(folder, "smooth-lunar-separation.mp4"), track))
                {
                    for (int frame = 0; frame < 10 * fps; frame++)
                    {
                        if (frame == fps) flight.SeparateOrRetry();
                        if (frame == 8 * fps) flight.ToggleEngine();
                        yield return null;
                        Read(camera, target, pixels); Assert.That(video.AddFrame(pixels), Is.True);
                        if (frame == fps || frame == 2 * fps || frame == 5 * fps || frame == 7 * fps)
                            PreviewEvidence.Write(Path.Combine(folder, "lunar-separation-" + frame + ".png"), pixels.EncodeToPNG());
                    }
                }
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels);
            }
        }

        private static void Read(Camera camera, RenderTexture target, Texture2D pixels)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
            }
            finally { RenderTexture.active = previous; }
        }
#endif
    }
}
