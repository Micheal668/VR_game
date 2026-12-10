using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine.Rendering;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class LaunchPresentationTests
    {
        [UnityTest] public IEnumerator ClosedHatchCountsTenSpokenSecondsBeforeIgnitionAndStopsAudioOnDisable()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var presenter = Object.FindAnyObjectByType<ArtemisPrologue>();
            var film = presenter.Timeline; film.enabled = false;
            float start = 0;
            for (; start < film.Duration; start += .05f)
            { film.Evaluate(start); if (film.CountdownNumber == 10) break; }
            Assert.That(start, Is.LessThan(film.Duration), "必须有独立十秒倒计时");
            var padPosition = film.Rocket.transform.position;
            for (int second = 0; second < 10; second++)
            {
                film.Evaluate(start + second + .1f);
                yield return null;
                Assert.That(film.Rocket.HatchDoor.activeSelf, Is.True);
                Assert.That(film.Actors.All(actor => actor.Boarded), Is.True);
                Assert.That(film.EngineLevel, Is.Zero, "倒计时完成前不能点火");
                Assert.That(Vector3.Distance(film.Rocket.transform.position, padPosition), Is.LessThan(.001f));
                Assert.That(presenter.LastCountdownNumber, Is.EqualTo(10 - second));
                Assert.That(presenter.CountdownCuesPlayed, Is.EqualTo(second + 1), "每个数字对应一段实际语音资源");
            }
            film.Evaluate(start + 10.5f); yield return null;
            Assert.That(film.EngineLevel, Is.GreaterThan(0));
            presenter.enabled = false; yield return null;
            Assert.That(presenter.GetComponentsInChildren<AudioSource>().Any(source => source.isPlaying), Is.False);
        }

        [UnityTest] public IEnumerator LaunchClearsThePadThenPassesThroughCloudsWithoutAnEarlySceneChange()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var presenter = Object.FindAnyObjectByType<ArtemisPrologue>();
            presenter.enabled = false;
            var film = presenter.Timeline; film.enabled = false;
            film.Evaluate(LaunchCinematic.IgnitionTime);
            var start = film.Rocket.transform.position;
            var facing = film.Rocket.transform.rotation;
            var up = film.Rocket.transform.up;
            var cloud = film.transform.Find("Passing through launch clouds").GetComponent<Renderer>();
            float previousHeight = 0;
            foreach (float age in new[] { .2f, .5f, .8f, 1f, ArtemisAscentSchedule.TowerClearSeconds / ArtemisAscentSchedule.Compression })
            {
                film.Evaluate(LaunchCinematic.IgnitionTime + age);
                var offset = film.Rocket.transform.position - start;
                float height = Vector3.Dot(offset, up);
                Assert.That(height, Is.GreaterThan(previousHeight), "点火后持续上升");
                Assert.That(Vector3.ProjectOnPlane(offset, up).magnitude, Is.LessThan(.001f), "参考清塔时刻前保持垂直轨迹");
                Assert.That(Quaternion.Angle(facing, film.Rocket.transform.rotation), Is.LessThan(.001f));
                Assert.That(cloud.enabled, Is.False, "刚离地时不被云层遮挡");
                Assert.That(cloud.sharedMaterial.GetFloat("_Density"), Is.Zero);
                previousHeight = height;
            }
            CaptureLaunch(film, "vertical-tower-clear");
            float turn = LaunchCinematic.PitchOverTime;
            film.Evaluate(turn - .005f); var before = film.Rocket.transform.position;
            film.Evaluate(turn); var at = film.Rocket.transform.position;
            film.Evaluate(turn + .005f); var after = film.Rocket.transform.position;
            Assert.That(Vector3.Distance((at - before) / .005f, (after - at) / .005f), Is.LessThan(.2f), "转弯前后速度连续");
            Assert.That(Quaternion.Angle(facing, film.Rocket.transform.rotation), Is.LessThan(.01f));
            film.Evaluate(turn + 8);
            Assert.That(Vector3.Distance(up, film.Rocket.transform.up), Is.GreaterThan(.001f), "开始俯仰；避免 Quaternion.Angle 的小角度近似归零");
            Assert.That(Vector3.ProjectOnPlane(film.Rocket.transform.position - start, up).magnitude, Is.GreaterThan(.05f));
            CaptureLaunch(film, "pitch-over-before-clouds");
            film.Evaluate(LaunchCinematic.IgnitionTime + 7);
            Assert.That(cloud.enabled, Is.False, "起飞前7秒保持清晰，不能沿用旧第8秒穿云时序");
            film.Evaluate(LaunchCinematic.IgnitionTime + 10);
            Assert.That(cloud.enabled, Is.True, "转弯后仍穿越云层");
            CaptureLaunch(film, "clouds-10-seconds");
        }

        [UnityTest] public IEnumerator TexturedGroundRemainsVisibleThenRestoresWhenRewindingFromOrbit()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var presenter = Object.FindAnyObjectByType<ArtemisPrologue>();
            presenter.enabled = false;
            var film = presenter.Timeline; film.enabled = false;
            film.Evaluate(0);
            var coastline = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Single(renderer => renderer.name == "Cape Canaveral coastline");
            var surfaces = coastline.sharedMaterials;
            var coast = surfaces.Single(material => material.name.StartsWith("Coast"));
            var texture = coast.GetTexture("_BaseMap");
            Assert.That(texture, Is.Not.Null);
            Assert.That(coastline.enabled, Is.True);
            Assert.That(surfaces.All(material => material.GetInt("_ZWrite") == 1), Is.True,
                "同一网格内海面不能覆盖更靠近观察者的陆地");
            float alpha = coast.GetColor("_BaseColor").a;
            CaptureLaunch(film, "ground-opening");
            film.Evaluate(LaunchCinematic.IgnitionTime - 1);
            Assert.That(coastline.enabled, Is.True);
            Assert.That(coast.GetColor("_BaseColor").a, Is.EqualTo(alpha));
            film.Evaluate(LaunchCinematic.OrbitStartTime + 2);
            Assert.That(coastline.enabled, Is.False, "地面淡出后不能继续遮挡地球");
            CaptureLaunch(film, "earth-orbit");
            film.Evaluate(0);
            Assert.That(coastline.enabled, Is.True);
            Assert.That(coast.GetTexture("_BaseMap"), Is.SameAs(texture));
            Assert.That(coast.GetColor("_BaseColor").a, Is.EqualTo(alpha));
            Assert.That(RenderSettings.skybox.GetFloat("_AtmosphereBlend"), Is.EqualTo(1));
            CaptureLaunch(film, "ground-rewind");
        }

        private static void CaptureLaunch(LaunchCinematic film, string name)
        {
            var owner = new GameObject("Launch presentation inspection");
            var eye = owner.AddComponent<Camera>();
            eye.CopyFrom(Camera.main); eye.enabled = false;
            eye.stereoTargetEye = StereoTargetEyeMask.None;
            eye.cullingMask &= ~LayerMask.GetMask("UI", "Cockpit Interior");
            eye.transform.SetPositionAndRotation(film.RocketView.position, film.RocketView.rotation);
            var image = RenderTexture.GetTemporary(1440, 900, 24);
            var pixels = new Texture2D(image.width, image.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(eye, new RenderPipeline.StandardRequest { destination = image });
                RenderTexture.active = image;
                pixels.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); pixels.Apply();
                Directory.CreateDirectory("Logs/LaunchFixPreviews");
                File.WriteAllBytes("Logs/LaunchFixPreviews/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; RenderTexture.ReleaseTemporary(image);
                Object.Destroy(pixels); Object.Destroy(owner);
            }
        }

        [UnityTest] public IEnumerator CargoPercentagesAndSuitRackDigitsReadLeftToRightFromThePlayerSide()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.DayOneScene);
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var rack = Object.FindAnyObjectByType<DayOneMission>().Suit.Handle.transform.parent;
            var text = rack.Find("Suit Service Console/Suit State").GetComponent<TMP_Text>();
            var view = new GameObject("Numeric label inspection").AddComponent<Camera>();
            view.enabled = false;
            try
            {
                view.transform.position = new Vector3(1.8f, text.transform.position.y, text.transform.position.z);
                view.transform.LookAt(text.transform.position);
                text.text = "12 90 100%"; text.ForceMeshUpdate();
                Assert.That(Vector3.Dot(text.transform.forward, (text.transform.position - view.transform.position).normalized), Is.GreaterThan(.8f));
                float previous = float.NegativeInfinity;
                foreach (var character in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible))
                {
                    var center = text.transform.TransformPoint((character.bottomLeft + character.topRight) * .5f);
                    float x = view.WorldToViewportPoint(center).x;
                    Assert.That(x, Is.GreaterThan(previous), "非对称数字必须保持屏幕从左到右的顺序");
                    previous = x;
                }
                var cargo = Object.FindObjectsByType<PreparedCargo>(FindObjectsSortMode.None).First(c => c.NeedsCharging);
                // 这里只检查标签排版；隔离插槽抓取和刚体插值对测试旋转的后续覆盖。
                var grab = cargo.Item.Grab;
                PreparationTestSteps.Disconnect(grab);
                grab.enabled = false;
                var body = cargo.Item.Body;
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                var label = cargo.Readout;
                Assert.That(label.transform.parent.name, Is.EqualTo("Identification plate"));
                var localRotation=Quaternion.Inverse(cargo.transform.rotation)*label.transform.rotation;
                foreach (float angle in new[] { 0f, 90f, 180f, 270f })
                {
                    var rotation = Quaternion.Euler(40, angle, 20);
                    body.rotation = rotation;
                    cargo.transform.rotation = rotation;
                    Physics.SyncTransforms();
                    yield return null;
                    yield return null;
                    Assert.That(Quaternion.Angle(cargo.transform.rotation, rotation), Is.LessThan(.01f), "测试姿态不能再由物理或抓取改写");
                    Assert.That(Quaternion.Angle(Quaternion.Inverse(rotation)*label.transform.rotation,localRotation), Is.LessThan(.03f));
                    var observer=label.transform.position-cargo.transform.forward*.45f;
                    view.transform.SetPositionAndRotation(observer,Quaternion.LookRotation(label.transform.position-observer,cargo.transform.up));
                    label.ForceMeshUpdate();
                    var chars=label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(c=>c.isVisible).ToArray();
                    Assert.That(chars.Length,Is.GreaterThan(1));
                    foreach(var c in chars)
                        Assert.That(view.WorldToViewportPoint(label.transform.TransformPoint(c.bottomRight)).x,
                            Is.GreaterThan(view.WorldToViewportPoint(label.transform.TransformPoint(c.bottomLeft)).x));
                }
            }
            finally { Object.Destroy(view.gameObject); }
        }
    }
}
