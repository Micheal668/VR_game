using System.Collections;
using System.IO;
using UnityEngine.Rendering;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class ArtemisTimelineTests
    {
        private LaunchCinematic film;

        [UnityTest] public IEnumerator ArrivalCameraStaysAboveTheMoonWhileTheShipApproachesAndRestoresTheOriginalView()
        {
            film.enabled = false;
            var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            prologue.SelectView(false);
            var camera = Object.FindAnyObjectByType<LaunchCabinInstruments>().Optics;
            var eye = prologue.Eye;
            int eyeMask = eye.cullingMask;
            float eyeFar = eye.farClipPlane;
            int mask = camera.cullingMask;
            float far = camera.farClipPlane;
            Vector3 observer = Vector3.zero;
            float previousDistance = float.PositiveInfinity;
            for (int sample = 0; sample <= 12; sample++)
            {
                film.Evaluate(Mathf.Lerp(LaunchCinematic.ArrivalShotStart + .4f, LaunchCinematic.ArrivalShotEnd - .4f, sample / 12f));
                yield return null;
                Assert.That(prologue.Mount, Is.SameAs(film.ArrivalShot.Observer));
                Assert.That(Vector3.Distance(eye.transform.position, camera.transform.position), Is.LessThan(.01f));
                Assert.That(eye.cullingMask & (1 << TransferArrivalShot.PresentationLayer), Is.Not.Zero);
                Assert.That(film.InArrivalShot, Is.True);
                if (sample == 0) observer = camera.transform.position;
                Assert.That(Vector3.Distance(camera.transform.position, observer), Is.LessThan(.001f));
                float distance = Vector3.Distance(film.ArrivalShot.Ship.position, observer);
                Assert.That(distance, Is.LessThan(previousDistance)); previousDistance = distance;
                var screen = camera.WorldToViewportPoint(film.ArrivalShot.Ship.position);
                Assert.That(screen.z, Is.GreaterThan(0));
                Assert.That(screen.x, Is.InRange(.1f, .9f)); Assert.That(screen.y, Is.InRange(.1f, .9f));
            }
            film.Evaluate(LaunchCinematic.ArrivalShotEnd + .4f); yield return null;
            Assert.That(prologue.Mount, Is.SameAs(film.RocketView));
            Assert.That(eye.cullingMask, Is.EqualTo(eyeMask)); Assert.That(eye.farClipPlane, Is.EqualTo(eyeFar));
            Assert.That(camera.cullingMask, Is.EqualTo(mask)); Assert.That(camera.farClipPlane, Is.EqualTo(far));
            film.Evaluate(LaunchCinematic.ArrivalShotStart + 2); yield return null;
            prologue.SelectView(true);
            Assert.That(prologue.Mount, Is.SameAs(film.CrewView));
            Assert.That(eye.cullingMask, Is.EqualTo(eyeMask));
            Assert.That(camera.cullingMask & (1 << TransferArrivalShot.PresentationLayer), Is.Not.Zero);
            film.Evaluate(LaunchCinematic.UpperReleaseTime); yield return null;
            Assert.That(prologue.Mount, Is.SameAs(film.CrewView)); Assert.That(camera.cullingMask, Is.EqualTo(mask));
        }

        [Test] public void FixedTowerArmsDoNotCrossTheAscentCorridor()
        {
            film.enabled = false; film.Evaluate(LaunchCinematic.IgnitionTime);
            var pad = film.transform.parent.Find("Kennedy Space Center - Launch Complex 39B");
            foreach (string name in new[] { "Mobile Launcher 1", "Mobile launcher service decks" })
            {
                var part = pad.Find(name);
                var collider = part.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                try
                {
                    for (float height = 1; height < 95; height += 1)
                        for (float z = -3; z <= 3; z += .5f)
                        {
                            var start = pad.TransformPoint(new Vector3(0, height, z));
                            Assert.That(collider.Raycast(new Ray(start, pad.right), out _, 11), Is.False,
                                name + " intersects the vehicle corridor at height " + height);
                        }
                }
                finally { Object.DestroyImmediate(collider); }
            }
        }

        [UnitySetUp] public IEnumerator LoadDeparture()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            film = Object.FindAnyObjectByType<LaunchCinematic>();
            Assert.That(film, Is.Not.Null);
        }

        [Test] public void CrewFlagsStayTwoRussianAndOneChineseAcrossBoardingAndSeating()
        {
            Assert.That(film.Actors.Length, Is.EqualTo(3));
            foreach (var actor in film.Actors)
            {
                var rig = actor.GetComponent<CrewSuitRig>();
                var seated = actor.Seated.Find("Suit Body");
                var materials = rig.Body.sharedMaterials;
                var seatedMesh = seated.GetComponent<MeshFilter>().sharedMesh;
                CollectionAssert.AreEqual(materials, seated.GetComponent<MeshRenderer>().sharedMaterials);
                Assert.That(rig.Helmet.sharedMesh.name, Is.EqualTo("Boarding Orlan helmet"));
                Assert.That(actor.Seated.Find("Helmet").GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("Seated Russian Helmet"));
                string flag = actor == film.Actors[2] ? "China Identification" : "Russia Identification";
                foreach (string marking in new[] { "Orlan Thermal Shell", "BMSTU Chest Crest", flag })
                {
                    int slot = System.Array.FindIndex(materials, material => material.name == marking);
                    Assert.That(slot, Is.GreaterThanOrEqualTo(0), marking);
                    Assert.That(rig.Body.sharedMesh.GetIndexCount(slot), Is.GreaterThan(0), marking);
                    Assert.That(seatedMesh.GetIndexCount(slot), Is.GreaterThan(0), marking);
                }
            }
            Assert.That(film.Actors.Count(actor => actor.GetComponent<CrewSuitRig>().Body.sharedMaterials.Any(m => m.name == "China Identification")), Is.EqualTo(1));
            Assert.That(film.Actors.Count(actor => actor.GetComponent<CrewSuitRig>().Body.sharedMaterials.Any(m => m.name == "Russia Identification")), Is.EqualTo(2));
            var player = film.Actors[2];
            CollectionAssert.AreEqual(player.GetComponent<CrewSuitRig>().Body.sharedMaterials,
                player.Seated.Find("First-person lap").GetComponent<MeshRenderer>().sharedMaterials);
        }

        [UnityTest] public IEnumerator PlayerFlagMatchesTheHangingSuitOnBothBaseDays()
        {
            foreach (string scene in new[] { "12_LunarStation_DayOne", "11_LunarStation_LifeSupport" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                yield return null;
                var suits = Object.FindObjectsByType<CrewSuitRig>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(r => r.Body.sharedMesh.name == "Russian Suit Body").ToArray();
                Assert.That(suits, Is.Not.Empty);
                int chinese = 0;
                foreach (var suit in suits)
                {
                    bool player = suit.GetComponent<TrackedCrewSuit>() != null || suit.name == "Hanging Emergency Suit";
                    string expected = player ? "China Identification" : "Russia Identification";
                    Assert.That(suit.Body.sharedMaterials.Any(m => m.name == expected), Is.True, scene + "/" + suit.name);
                    if (player) chinese++;
                }
                Assert.That(chinese, Is.EqualTo(2), "玩家身上与挂架上的同一套服装使用中国国旗");
            }
        }

        [UnityTest] public IEnumerator RenderNationalMarkings()
        {
            Object.FindAnyObjectByType<ArtemisPrologue>().enabled = false;
            film.enabled = false;
            film.Evaluate(7);
            foreach (int index in new[] { 0, 2 })
            {
                var actor = film.Actors[index].transform;
                CaptureMarking(actor.TransformPoint(new Vector3(.48f, 1.48f, 2.5f)),
                    actor.TransformPoint(new Vector3(0, 1.31f, .05f)), "crew-" + (index + 1), 36);
            }
            film.Evaluate(22);
            foreach (int index in new[] { 0, 2 })
            {
                var actor = film.Actors[index].Seated;
                CaptureMarking(actor.TransformPoint(new Vector3(.35f, 1.3f, 2.3f)),
                    actor.TransformPoint(new Vector3(0, .97f, -.15f)), "seated-" + (index + 1), 38);
            }
            yield return SceneManager.LoadSceneAsync(ArtemisLanding.SceneName);
            yield return null;
            var flight = Object.FindAnyObjectByType<ArtemisLanding>();
            Object.FindAnyObjectByType<ArtemisLandingPilot>().enabled = false;
            flight.SeparateOrRetry();
            flight.ToggleEngine();
            flight.Advance(4.1f, Vector2.zero, Vector2.zero);
            flight.Craft.position = flight.Target.position;
            flight.Craft.position -= Vector3.up * flight.Height;
            CaptureMarking(flight.Craft.TransformPoint(new Vector3(-10, 5.3f, 12)),
                flight.Craft.TransformPoint(new Vector3(0, 3, 0)), "lander-russian-flag", 42);
            CaptureMarking(flight.Craft.TransformPoint(new Vector3(10, 5.3f, 12)),
                flight.Craft.TransformPoint(new Vector3(0, 3, 0)), "lander-russia-nameplate", 42);
        }

        private static void CaptureMarking(Vector3 position, Vector3 target, string name, float fov)
        {
            var owner = new GameObject("National markings inspection");
            var eye = owner.AddComponent<Camera>();
            eye.CopyFrom(Camera.main);
            eye.enabled = false;
            eye.stereoTargetEye = StereoTargetEyeMask.None;
            eye.cullingMask &= ~LayerMask.GetMask("UI", "Cockpit Interior");
            eye.fieldOfView = fov;
            eye.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            var image = RenderTexture.GetTemporary(1280, 1000, 24);
            var pixels = new Texture2D(image.width, image.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(eye, new RenderPipeline.StandardRequest { destination = image });
                RenderTexture.active = image;
                pixels.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory("Logs/NationalFlagPreviews");
                File.WriteAllBytes("Logs/NationalFlagPreviews/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(image);
                Object.Destroy(pixels);
                Object.Destroy(owner);
            }
        }

        [UnityTest] public IEnumerator ThreeCrewBoardBeforeCountdownAndReleasedStagesRemainVisible()
        {
            film.enabled = false;
            film.Evaluate(1);
            Assert.That(film.Actors.All(actor => !actor.Boarded), Is.True);
            var start = film.Actors.Select(actor => actor.transform.position).ToArray();
            film.Evaluate(8);
            for(int i=0;i<3;i++) Assert.That(Vector3.Distance(start[i],film.Actors[i].transform.position),Is.GreaterThan(3));
            film.Evaluate(22);
            Assert.That(film.Actors.All(actor => actor.Boarded && actor.Seated.gameObject.activeInHierarchy),Is.True);
            Assert.That(Vector3.Distance(film.CrewView.position,film.Rocket.Seat.position),Is.LessThan(.02f));
            film.Evaluate(LaunchCinematic.BoardingEnd);
            Assert.That(film.CountdownNumber,Is.EqualTo(10));
            Assert.That(film.Rocket.HatchDoor.activeSelf,Is.True);
            film.Evaluate(LaunchCinematic.IgnitionTime+4);
            Assert.That(film.Rocket.transform.position.y,Is.GreaterThan(5));
            film.Evaluate(LaunchCinematic.BoosterReleaseTime+4);
            Assert.That(film.Rocket.LeftBooster.parent,Is.Not.SameAs(film.Rocket.transform));
            Assert.That(Vector3.Distance(film.Rocket.LeftBooster.position,film.Rocket.RightBooster.position),Is.GreaterThan(20));
            film.Evaluate(LaunchCinematic.CoreReleaseTime+15);
            Assert.That(film.Rocket.Core.parent,Is.Not.SameAs(film.Rocket.transform));
            Assert.That(film.Rocket.Core.gameObject.activeInHierarchy,Is.True,"脱落级不可按固定秒数突然消失");
            film.Evaluate(LaunchCinematic.UpperReleaseTime+15);
            Assert.That(film.Rocket.UpperStage.gameObject.activeInHierarchy,Is.True);
            Assert.That(film.Rocket.UpperStage.parent,Is.Not.SameAs(film.Rocket.transform));
            film.Evaluate(1);
            Assert.That(film.Rocket.Core.parent,Is.SameAs(film.Rocket.transform));
            for(int i=0;i<3;i++) Assert.That(Vector3.Distance(start[i],film.Actors[i].transform.position),Is.LessThan(.01f));
            yield return null;
        }

        [UnityTest] public IEnumerator VehicleModelsStayPresentAndReDockThroughTheirActualPorts()
        {
            film.enabled=false; film.Evaluate(0);
            var lander=film.Rocket.PayloadLander;
            Assert.That(lander,Is.Not.Null);
            var exterior=lander.Exterior;
            var hardware=film.Rocket.Orion.Find("Orbital service hardware");
            Assert.That(hardware.gameObject.activeInHierarchy,Is.True,"整流罩内必须已有服务舱和折叠翼");
            var wings=hardware.GetComponentsInChildren<Transform>().Where(t=>t.name=="Deployment hinge").ToArray();
            Assert.That(wings.Length,Is.EqualTo(4));
            Assert.That(wings.All(t=>Quaternion.Angle(t.localRotation,Quaternion.identity)>80),Is.True);
            foreach(var fairing in film.Rocket.PayloadFairings)
                Assert.That(fairing.GetComponent<MeshFilter>().sharedMesh.normals.All(normal=>normal.sqrMagnitude>.9f),
                    Is.True,"整流罩内外表面法线不能相互抵消");
            film.Evaluate(LaunchCinematic.InjectionTime+2);
            Assert.That(film.Rocket.PayloadFairings.All(panel=>panel.parent==film.Rocket.transform),Is.True,"转位前载荷罩维持组合体连接");
            Assert.That(wings.All(t=>Quaternion.Angle(t.localRotation,Quaternion.identity)>80),Is.True,"载荷罩释放前太阳翼保持折叠");
            foreach(float sample in new[]{LaunchCinematic.BoosterReleaseTime+2,LaunchCinematic.OrbitStartTime+12,LaunchCinematic.TranspositionStartTime+2,LaunchCinematic.TranspositionEndTime-2,LaunchCinematic.UpperReleaseTime+6,LaunchCinematic.InsertionTime+4})
            {film.Evaluate(sample); Assert.That(lander.Exterior,Is.SameAs(exterior));Assert.That(lander.Exterior.activeInHierarchy,Is.True);}
            film.Evaluate(LaunchCinematic.TranspositionEndTime);
            Assert.That(Vector3.Distance(lander.DockingPort.position,lander.OrbiterDockingPort.position),Is.LessThan(.005f));
            Assert.That(Vector3.Dot(lander.DockingPort.up,lander.OrbiterDockingPort.up),Is.LessThan(-.999f));
            Assert.That(wings.All(t=>Quaternion.Angle(t.localRotation,Quaternion.identity)<.01f),Is.True);
            yield return null;
        }

        [UnityTest] public IEnumerator CamerasAndStageContactsRemainContinuousAtEveryTransition()
        {
            film.enabled=false;
            foreach(float boundary in new[]{3.55f,22f,24f,34f,LaunchCinematic.PitchOverTime,LaunchCinematic.BoosterReleaseTime,LaunchCinematic.TowerReleaseTime,LaunchCinematic.KarmanTime,
                LaunchCinematic.MainEngineCutoffTime,LaunchCinematic.CoreReleaseTime,LaunchCinematic.OrbitStartTime,LaunchCinematic.InjectionTime,LaunchCinematic.InjectionEndTime,
                LaunchCinematic.TranspositionStartTime,LaunchCinematic.TranspositionStartTime+4,LaunchCinematic.TranspositionStartTime+9,LaunchCinematic.TranspositionEndTime,
                LaunchCinematic.UpperReleaseTime,LaunchCinematic.TransferBlackoutStart,LaunchCinematic.DepartureClearanceEnd,LaunchCinematic.TransferFullyBlackStart,
                LaunchCinematic.TransferFullyBlackEnd,LaunchCinematic.TransferBlackoutEnd,LaunchCinematic.InsertionTime})
            {
                film.Evaluate(boundary-.001f);var position=film.RocketView.position;var facing=film.RocketView.rotation;
                film.Evaluate(boundary+.001f);
                Assert.That(Vector3.Distance(film.RocketView.position,position),Is.LessThan(10),"镜头跳跃，时间="+boundary);
                Assert.That(Quaternion.Angle(film.RocketView.rotation,facing),Is.LessThan(.5f),"镜头突转，时间="+boundary);
            }
            foreach(var sample in new[]{(time:LaunchCinematic.CoreReleaseTime,part:film.Rocket.Core),
                (time:LaunchCinematic.UpperReleaseTime,part:film.Rocket.UpperStage)})
            {
                film.Evaluate(sample.time-.001f);var position=sample.part.position;var facing=sample.part.rotation;
                var home=film.Rocket.transform.InverseTransformPoint(position);
                film.Evaluate(sample.time+.001f);
                Assert.That(Vector3.Distance(position,sample.part.position),Is.LessThan(.3f));
                Assert.That(Quaternion.Angle(facing,sample.part.rotation),Is.LessThan(.1f));
                var releaseAxis=sample.part.up;
                var separationSamples = sample.time == LaunchCinematic.UpperReleaseTime
                    ? new[]{.05f,.1f,.2f,.25f,.27f,.3f,.4f,.5f,1f,2f,3f,3.25f,3.5f,4f}
                    : new[]{.05f,.1f,.25f,.5f,1f};
                foreach(float age in separationSamples)
                {
                    film.Evaluate(sample.time+age);
                    var gap=film.Rocket.transform.TransformPoint(home)-sample.part.position;
                    Assert.That(Vector3.Dot(gap,releaseAxis),Is.GreaterThan(0),sample.part.name+" 主船先沿纵轴离开脱落级，时间="+age);
                }
            }
            film.Evaluate(LaunchCinematic.InjectionTime+6);var before=film.Rocket.transform.position;
            film.Evaluate(LaunchCinematic.InjectionTime+6.01f);var velocity=(film.Rocket.transform.position-before).normalized;
            Assert.That(Vector3.Dot(film.Rocket.transform.up,velocity),Is.GreaterThan(.999f),"奔月推力沿模型纵轴");
            yield return null;
        }

        [UnityTest] public IEnumerator HeightDrivesAtmosphereThenThreeDaysPassBeforeLunarOrbit()
        {
            film.enabled=false;
            film.Evaluate(40);Assert.That(film.AltitudeKm,Is.LessThan(50));Assert.That(film.AtmosphereAmount,Is.GreaterThan(.9f));
            film.Evaluate(LaunchCinematic.KarmanTime);Assert.That(film.AltitudeKm,Is.EqualTo(100).Within(.001f));
            film.Evaluate(LaunchCinematic.CoreReleaseTime);Assert.That(film.AltitudeKm,Is.GreaterThan(100));
            Assert.That(film.AtmosphereAmount,Is.Zero);
            film.Evaluate(LaunchCinematic.OrbitStartTime+6);var earthCenter=film.Earth.position;var moonCenter=film.Moon.position;
            float earthAtStart=AngularRadius(film.Earth),moonAtStart=AngularRadius(film.Moon);
            Assert.That(moonAtStart*2,Is.InRange(.5f,.7f),"地轨上看到的月球应是远处的小圆点。");
            Assert.That(Object.FindAnyObjectByType<ArtemisPrologue>().Eye.farClipPlane,
                Is.GreaterThan(Vector3.Distance(film.CrewView.position,moonCenter)+film.Moon.lossyScale.x*.5f),
                "远裁剪面必须容纳真正放远的月球，不能靠缩小近处球体模拟远景。");
            film.Evaluate(LaunchCinematic.TransferBlackoutStart-3);Assert.That(AngularRadius(film.Earth),Is.LessThan(earthAtStart));
            Assert.That(AngularRadius(film.Moon),Is.GreaterThan(moonAtStart));
            Assert.That(AngularRadius(film.Moon)*2,Is.LessThan(1.4f));
            film.Evaluate(LaunchCinematic.TransferBlackoutStart);
            Assert.That(film.TransferFade,Is.Zero);
            Assert.That(AngularRadius(film.Moon)*2,Is.InRange(1f,1.4f),"淡黑前月球只略微变大，仍然遥远。");
            film.Evaluate((LaunchCinematic.TransferFullyBlackStart+LaunchCinematic.TransferFullyBlackEnd)*.5f);
            Assert.That(film.InArrivalShot, Is.True); Assert.That(film.TransferFade, Is.EqualTo(1));
            film.Evaluate(LaunchCinematic.TransferBlackoutEnd);
            Assert.That(Vector3.Distance(film.Rocket.transform.position,moonCenter),Is.EqualTo(1100).Within(.04f),
                "黑幕亮起时应已接上近月轨道。");
            film.Evaluate(LaunchCinematic.EndTime-5);Assert.That(film.Phase,Is.EqualTo(LaunchPhase.LunarOrbit));Assert.That(film.TransferFade,Is.Zero);
            Assert.That(film.Earth.position,Is.EqualTo(earthCenter));Assert.That(film.Moon.position,Is.EqualTo(moonCenter));
            Assert.That(Vector3.Dot(film.CrewView.forward,(moonCenter-film.CrewView.position).normalized),Is.GreaterThan(.85f));
            yield return null;
        }

        [UnityTest] public IEnumerator FarMoonTransfersToOrbitBehindTheVisibleDestinationShot()
        {
            film.enabled=false;
            film.Evaluate(LaunchCinematic.TransferBlackoutStart);
            var moonCenter=film.Moon.position;
            var earthCenter=film.Earth.position;
            var moonScale=film.Moon.localScale;
            float farRange=moonScale.x*.5f/Mathf.Sin(.6f*Mathf.Deg2Rad);
            for(int sample=0;sample<=240;sample++)
            {
                float t=Mathf.Lerp(LaunchCinematic.TransferBlackoutStart,LaunchCinematic.TransferBlackoutEnd,sample/240f);
                film.Evaluate(t);
                float distance=Vector3.Distance(film.Rocket.transform.position,moonCenter);
                Assert.That(film.Moon.localScale,Is.EqualTo(moonScale),"整个转场使用同一固定大小的月球。");
                Assert.That(film.Moon.position,Is.EqualTo(moonCenter));
                Assert.That(film.Earth.position,Is.EqualTo(earthCenter));
                if(t<LaunchCinematic.TransferFullyBlackStart)
                {
                    Assert.That(distance,Is.GreaterThanOrEqualTo(farRange-1),"淡黑尚未完成时不能提前飞到近月位置。");
                    Assert.That(AngularRadius(film.Moon)*2,Is.LessThan(1.4f));
                }
                else if(t>LaunchCinematic.TransferFullyBlackEnd)
                    Assert.That(distance,Is.EqualTo(1100).Within(.04f),"亮屏期间必须始终沿近月轨道运动。");
                if(distance<farRange-1 && Mathf.Abs(distance-1100)>.1f)
                    Assert.That(film.TransferFade, Is.EqualTo(1), "跨越压缩距离时玩家视野应完全遮挡，时间=" + t);
            }
            film.Evaluate(LaunchCinematic.TransferFullyBlackEnd);
            var revealed=film.Rocket.transform.position;
            film.Evaluate(LaunchCinematic.InsertionTime);
            Assert.That(Vector3.Distance(revealed,film.Rocket.transform.position),Is.GreaterThan(100),"揭示后继续沿月轨飞行。");
            Assert.That(Vector3.Distance(film.Rocket.transform.position,moonCenter),Is.EqualTo(1100).Within(.04f));
            film.Evaluate(LaunchCinematic.UpperReleaseTime);
            Assert.That(film.TransferFade,Is.Zero);
            Assert.That(AngularRadius(film.Moon)*2,Is.InRange(.5f,.7f),"回放或倒放评估必须恢复远景。");
            yield return null;
        }

        [UnityTest] public IEnumerator DepartureCameraAlreadyFramesTheWholeDistantMoon()
        {
            film.enabled = false;
            var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            prologue.SelectView(false);
            foreach (float seconds in new[] { LaunchCinematic.UpperReleaseTime, LaunchCinematic.DepartureClearanceEnd, LaunchCinematic.UpperReleaseTime+7, LaunchCinematic.TransferBlackoutStart-.1f })
            {
                film.Evaluate(seconds);
                yield return null;
                var eye = Object.FindAnyObjectByType<LaunchCabinInstruments>().Optics;
                var center = eye.WorldToViewportPoint(film.Moon.position);
                float radius = film.Moon.lossyScale.x * .5f;
                var right = eye.WorldToViewportPoint(film.Moon.position + eye.transform.right * radius);
                var top = eye.WorldToViewportPoint(film.Moon.position + eye.transform.up * radius);
                float halfWidth = Mathf.Abs(right.x - center.x), halfHeight = Mathf.Abs(top.y - center.y);
                Assert.That(center.z, Is.GreaterThan(0), "月球必须在实际外景监视器镜头前方，时间=" + seconds);
                Assert.That(center.x - halfWidth, Is.GreaterThan(.04f));
                Assert.That(center.x + halfWidth, Is.LessThan(.96f));
                Assert.That(center.y - halfHeight, Is.GreaterThan(.04f));
                Assert.That(center.y + halfHeight, Is.LessThan(.96f));
            }
        }
        private float AngularRadius(Transform world)
        {
            float ratio=world.localScale.x*.5f/Vector3.Distance(film.CrewView.position,world.position);
            return Mathf.Asin(Mathf.Clamp01(ratio))*Mathf.Rad2Deg;
        }
    }
}
