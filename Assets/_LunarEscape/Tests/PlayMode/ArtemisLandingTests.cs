using System.Collections;
using System.IO;
using UnityEngine.Rendering;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace LunarEscape.Tests
{
    public sealed class ArtemisLandingTests
    {
        private ArtemisLanding flight;
        private ArtemisLandingPilot pilot;
        private float originalDelta;
        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private HTCViveControllerProfile.ViveController left, right;

        [UnitySetUp] public IEnumerator LoadFlight()
        {
            LunarJourneyState.BeginLaunch();
            originalDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            yield return SceneManager.LoadSceneAsync(ArtemisLanding.SceneName);
            yield return null;
            flight = Object.FindAnyObjectByType<ArtemisLanding>();
            pilot = Object.FindAnyObjectByType<ArtemisLandingPilot>();
            Assert.That(flight, Is.Not.Null);
            Assert.That(pilot, Is.Not.Null);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Docked));
        }

        [TearDown] public void Cleanup()
        {
            LunarJourneyState.BeginLaunch();
            if (left != null && left.added) InputSystem.RemoveDevice(left);
            if (right != null && right.added) InputSystem.RemoveDevice(right);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            Time.captureDeltaTime = originalDelta;
        }

        private void Coast(float seconds) => flight.Advance(seconds, Vector2.zero, Vector2.zero);

        [Test] public void SeparationAcceleratesContinuouslyWithoutStoppingAtAnArtificialOffset()
        {
            flight.SeparateOrRetry();
            const float dt = 1f / 90;
            var position = flight.Orbiter.position;
            var velocity = Vector3.zero;
            for (int frame = 0; frame < 720; frame++)
            {
                Coast(dt);
                var nextVelocity = (flight.Orbiter.position - position) / dt;
                Assert.That((nextVelocity - velocity).magnitude / dt, Is.LessThan(6), "分离速度不能瞬跳或在固定距离被截停");
                if (frame > 180) Assert.That(nextVelocity.magnitude, Is.GreaterThan(1));
                position = flight.Orbiter.position; velocity = nextVelocity;
            }
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Separated));
            Assert.That(flight.EngineOn, Is.False);
        }

        private void Approach()
        {
            flight.SeparateOrRetry();
            flight.ToggleEngine();
            Coast(4.1f);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Physics.SyncTransforms();
        }

        // Flies the vehicle using only the pitch/roll inputs that the pilot can command.
        private void SteerAbovePad()
        {
            for (int step = 0; step < 1800; step++)
            {
                var delta = flight.OffsetToPad;
                var steering = new Vector2(delta.x * .14f - flight.Velocity.x * .32f,
                    delta.z * .14f - flight.Velocity.z * .32f);
                flight.Advance(.05f, Vector2.ClampMagnitude(steering, 1), Vector2.zero);
                if (flight.Range < 1.3f && flight.Drift < .42f && flight.Tilt < 3) break;
            }
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.Range, Is.LessThan(1.35f));
            Assert.That(flight.Drift, Is.LessThan(.45f));
        }

        [Test] public void DockAndSeparatedCoastBothWaitForThePilot()
        {
            var port = flight.Model.DockingPort;
            var mating = flight.Model.OrbiterDockingPort;
            Assert.That(Vector3.Distance(port.position, mating.position), Is.LessThan(.001f));
            Assert.That(Vector3.Angle(port.up, -mating.up), Is.LessThan(.1f));
            float dockedGap = Vector3.Distance(flight.Craft.position, flight.Orbiter.position);
            flight.ToggleEngine();
            Coast(45);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Docked));
            Assert.That(flight.EngineOn, Is.False);
            Assert.That(flight.Thrust, Is.Zero);
            Assert.That(Vector3.Distance(flight.Craft.position, flight.Orbiter.position), Is.EqualTo(dockedGap).Within(.001f));
            flight.SeparateOrRetry();
            Coast(.35f);
            var clearance = mating.position - port.position;
            Assert.That(Vector3.Dot(clearance, port.up), Is.InRange(.1f, .3f), "分离从静止缓缓推出，不应瞬间跳开一米。");
            Assert.That(Vector3.ProjectOnPlane(clearance, port.up).magnitude, Is.LessThan(.01f));
            Coast(15);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Separated));
            Assert.That(Vector3.Distance(flight.Craft.position, flight.Orbiter.position), Is.GreaterThan(dockedGap + 5));
            var before = flight.Craft.position;
            flight.ToggleEngine();
            Coast(1);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.DepartureBurn));
            Assert.That(flight.Thrust, Is.GreaterThan(.5f));
            Assert.That(Vector3.Distance(before, flight.Craft.position), Is.GreaterThan(.4f));
            Coast(3.2f);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.Height, Is.GreaterThan(20));
            Assert.That(flight.Target.gameObject.activeInHierarchy, Is.True);
            Assert.That(flight.Orbiter.gameObject.activeInHierarchy, Is.False);
        }

        [Test] public void PilotCanBankTranslateClimbDescendAndReverseHeading()
        {
            Approach();
            var start = flight.Craft.position;
            flight.Advance(2, new Vector2(.7f,.7f), Vector2.zero);
            Assert.That(flight.Craft.up.x, Is.GreaterThan(.12f));
            Assert.That(flight.Craft.up.z, Is.GreaterThan(.12f));
            Assert.That(flight.Velocity.x, Is.GreaterThan(.6f));
            Assert.That(flight.Craft.position.z, Is.GreaterThan(start.z+1));
            flight.Advance(4, new Vector2(-.7f,-.7f), Vector2.zero);
            Assert.That(flight.Velocity.x, Is.LessThan(-.6f));
            Assert.That(flight.Velocity.z, Is.LessThan(-.6f));
            Coast(1);
            Assert.That(flight.Tilt, Is.LessThan(.2f));
            flight.Advance(2, Vector2.zero, Vector2.right);
            Assert.That(Mathf.DeltaAngle(0,flight.Heading), Is.GreaterThan(40));
            flight.Advance(2, Vector2.zero, Vector2.left);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0,flight.Heading)), Is.LessThan(.2f));
            float height = flight.Height;
            flight.Advance(3, Vector2.zero, Vector2.up);
            Assert.That(flight.Height, Is.GreaterThan(height+2));
            Assert.That(flight.Velocity.y, Is.GreaterThan(1));
            flight.Advance(7, Vector2.zero, Vector2.down);
            Assert.That(flight.Velocity.y, Is.LessThan(-1));
            Assert.That(flight.Height, Is.LessThan(height+2));
        }

        [Test] public void CuttingEngineCausesFreeFallAndFaultsRestoreTheApproachCheckpoint()
        {
            Approach();
            var start = flight.Craft.position;
            var initialVelocity = flight.Velocity;
            float remainingFuel = flight.FuelPercent;
            flight.ToggleEngine();
            Assert.That(flight.Thrust, Is.Zero);
            Coast(1);
            var expectedPosition = start + initialVelocity + Vector3.down * .81f;
            Assert.That(Vector3.Distance(flight.Craft.position, expectedPosition), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(flight.Velocity, initialVelocity + Vector3.down * 1.62f), Is.LessThan(.001f));
            Assert.That(flight.FuelPercent, Is.EqualTo(remainingFuel));
            Coast(45);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Failed));
            Assert.That(flight.Fault, Is.EqualTo(LandingFault.FastDescent), "高速撞击场外地形也必须坠毁");
            Coast(30);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Failed));
            flight.SeparateOrRetry();
            Assert.That(flight.Fault, Is.EqualTo(LandingFault.None));
            Assert.That(flight.EngineOn, Is.True);
            float checkpointFuel = flight.FuelPercent;
            Assert.That(Vector3.Distance(start,flight.Craft.position), Is.LessThan(.4f));
            SteerAbovePad();
            flight.ToggleEngine();
            Coast(45);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Failed));
            Assert.That(flight.Fault, Is.EqualTo(LandingFault.FastDescent));
            Assert.That(flight.Range, Is.LessThan(ArtemisLanding.TargetRadius));
            flight.SeparateOrRetry();
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.Fault, Is.EqualTo(LandingFault.None));
            Assert.That(flight.FuelPercent, Is.EqualTo(checkpointFuel));
        }

        [UnityTest] public IEnumerator CrashShowsExplosionLocksFlightAndRetryRestoresBothViews()
        {
            Approach();
            foreach (bool cockpit in new[] { false, true })
            {
                pilot.SetCockpit(cockpit);
                SteerAbovePad();
                flight.ToggleEngine();
                Coast(2);
                Assert.That(flight.Velocity.y, Is.LessThan(-ArtemisLanding.SafeDescent));
                Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach), "空中超速本身不能判失败");
                Coast(45);
                Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Failed));
                Assert.That(flight.ImpactSpeed, Is.GreaterThan(ArtemisLanding.SafeDescent));
                var impact = flight.Craft.position;
                float fuel = flight.FuelPercent;
                flight.ToggleEngine();
                flight.Advance(10, Vector2.one, Vector2.one);
                Assert.That(flight.EngineOn, Is.False);
                Assert.That(flight.Thrust, Is.Zero);
                Assert.That(flight.Craft.position, Is.EqualTo(impact));
                Assert.That(flight.FuelPercent, Is.EqualTo(fuel));
                yield return null;
                yield return null;
                Assert.That(pilot.ExplosionVisible, Is.True);
                Assert.That(flight.Model.Exterior.activeSelf, Is.False);
                pilot.SetCockpit(!cockpit);
                Assert.That(flight.Model.Exterior.activeSelf, Is.False, "失败后切视角不能复活模型");
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(ArtemisLanding.SceneName));
                var language = Object.FindAnyObjectByType<LocalizationService>();
                foreach (var key in new[] { "landing.Failed", "landing.Failed.status", "landing.retry.keys", "landing.retry.vr" })
                    Assert.That(language.Format(key), Is.Not.EqualTo(key));
                CaptureCrash(Object.FindAnyObjectByType<ArtemisViewRig>().Eye, cockpit ? "cockpit" : "exterior");
                flight.SeparateOrRetry();
                yield return null;
                yield return null;
                Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
                Assert.That(flight.ImpactSpeed, Is.Zero);
                Assert.That(pilot.ExplosionVisible, Is.False);
                Assert.That(pilot.Cockpit, Is.EqualTo(cockpit));
                Assert.That(flight.Model.Exterior.activeSelf, Is.EqualTo(!cockpit));
                Assert.That(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.name.StartsWith("Landing wreck fragment")).All(t => !t.gameObject.activeSelf), Is.True);
            }
        }

        private static void CaptureCrash(Camera eye, string view)
        {
            var target = RenderTexture.GetTemporary(1280, 800, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(eye, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory("Logs/LandingCrashPreviews");
                File.WriteAllBytes("Logs/LandingCrashPreviews/" + view + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }

        [Test] public void PropellantIsFiniteAndIgnitionOrViewChangesCannotRefillIt()
        {
            float loaded = flight.FuelPercent;
            Assert.That(loaded, Is.InRange(60f, 80f));
            flight.SeparateOrRetry();
            Coast(3);
            Assert.That(flight.FuelPercent, Is.EqualTo(loaded));
            flight.ToggleEngine();
            Coast(4.1f);
            float approachFuel = flight.FuelPercent;
            Assert.That(approachFuel, Is.InRange(60f, 80f));
            Assert.That(approachFuel, Is.LessThan(loaded));
            flight.ToggleEngine();
            pilot.SetCockpit(true);
            flight.SeparateOrRetry();
            Coast(1);
            pilot.SetCockpit(false);
            flight.ToggleEngine();
            Assert.That(flight.FuelPercent, Is.EqualTo(approachFuel));
            Coast(1);
            Assert.That(flight.FuelPercent, Is.LessThan(approachFuel));

            // 悬停也要消耗推进剂。油箱耗尽后，即使推到最大油门也只能自由下落。
            for (int i = 0; i < 260 && flight.EngineOn; i++) Coast(1);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.EngineOn, Is.False);
            Assert.That(flight.Thrust, Is.Zero);
            Assert.That(flight.FuelPercent, Is.Zero);
            var velocity = flight.Velocity;
            flight.ToggleEngine();
            flight.Advance(1, Vector2.zero, Vector2.up);
            Assert.That(flight.EngineOn, Is.False);
            Assert.That(flight.FuelPercent, Is.Zero);
            Assert.That(Vector3.Distance(flight.Velocity, velocity + Vector3.down * 1.62f), Is.LessThan(.001f));
        }

        [Test] public void LowAltitudeCutoffCanSettleOntoThePadWithoutBurningFuel()
        {
            Approach();
            SteerAbovePad();
            for (int i = 0; i < 2500 && flight.Height > .65f && flight.Phase == LandingPhase.Approach; i++)
                flight.Advance(.05f, Vector2.zero, new Vector2(0, -.11f));

            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.Height, Is.InRange(.5f, .65f));
            Assert.That(flight.Velocity.y, Is.LessThan(0));
            float impactSpeed = Mathf.Sqrt(flight.Velocity.y * flight.Velocity.y + 2 * 1.62f * flight.Height);
            Assert.That(impactSpeed, Is.LessThan(ArtemisLanding.SafeDescent));
            float cutoffFuel = flight.FuelPercent;
            flight.ToggleEngine();
            Coast(1.5f);
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Landed), flight.Fault.ToString());
            Assert.That(flight.Fault, Is.EqualTo(LandingFault.None));
            Assert.That(flight.Height, Is.EqualTo(0).Within(.01f));
            Assert.That(flight.FeetInsidePad(), Is.True);
            Assert.That(flight.FuelPercent, Is.EqualTo(cutoffFuel));
        }

        [UnityTest] public IEnumerator ControlledSoftLandingHandsOverToDayOne()
        {
            Approach();
            SteerAbovePad();
            flight.Advance(1, Vector2.zero, Vector2.right);
            Coast(1);
            for (int i = 0; i < 2500 && flight.Phase == LandingPhase.Approach; i++)
                flight.Advance(.05f, Vector2.zero, new Vector2(0,-.11f));
            Assert.That(flight.Phase, Is.EqualTo(LandingPhase.Landed), flight.Fault.ToString());
            Assert.That(flight.FuelPercent, Is.GreaterThan(0));
            Assert.That(flight.Range, Is.LessThanOrEqualTo(ArtemisLanding.TargetRadius));
            Assert.That(flight.Height, Is.EqualTo(0).Within(.01f));
            Assert.That(flight.Model.Feet.Length, Is.EqualTo(4));
            foreach (var foot in flight.Model.Feet)
            {
                Assert.That(foot.position.y, Is.EqualTo(flight.Target.position.y).Within(.012f));
                Assert.That(Vector3.Distance(foot.position, flight.Target.position), Is.LessThan(ArtemisLanding.TargetRadius));
            }
            Assert.That(flight.EngineOn, Is.False);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(ArtemisLanding.SceneName));
            var landedPosition = LunarJourneyState.LandingSiteOrigin + flight.Craft.position;
            var landedRotation = flight.Craft.rotation * Quaternion.Euler(0, 180, 0);
            var footAnchors = flight.Model.FootAnchors.ToDictionary(t => t.name,
                t => LunarJourneyState.LandingSiteOrigin + t.position);
            float landedFuel = flight.FuelPercent;
            Coast(4);
            for (int frame=0; frame<450 && SceneManager.GetActiveScene().name!=ArtemisPrologue.DayOneScene; frame++) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(ArtemisPrologue.DayOneScene));
            Assert.That(Object.FindAnyObjectByType<DayOneMission>(), Is.Not.Null);
            yield return null;
            var placement = Object.FindAnyObjectByType<LunarLandingPlacement>();
            Assert.That(placement, Is.Not.Null);
            Assert.That(placement.Restored, Is.True);
            Assert.That(Vector3.Distance(placement.Lander.position, landedPosition), Is.LessThan(.01f));
            Assert.That(Quaternion.Angle(placement.Lander.rotation, landedRotation), Is.LessThan(.01f));
            foreach (var anchor in placement.Lander.GetComponentsInChildren<Transform>(true).Where(t => footAnchors.ContainsKey(t.name)))
                Assert.That(Vector3.Distance(anchor.position, footAnchors[anchor.name]), Is.LessThan(.01f), "着陆支腿接地点高度必须连续");
            Assert.That(LunarJourneyState.DescentFuelPercent, Is.EqualTo(landedFuel).Within(.01f));
            AssertNoFlightEngineAudio();
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            yield return null;
            placement = Object.FindAnyObjectByType<LunarLandingPlacement>();
            Assert.That(placement.Restored, Is.True);
            Assert.That(Vector3.Distance(placement.Lander.position, landedPosition), Is.LessThan(.01f), "次日仍使用实际着陆点");
            var boarding = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(t => t.name == "Ladder Boarding Approach");
            Assert.That(Vector3.Distance(boarding.position, placement.Lander.position), Is.LessThan(9), "登舱触发器必须跟随着陆器");
            AssertNoFlightEngineAudio();
            yield return AssertBoardedViewMatchesLander(placement);
        }

        private static IEnumerator AssertBoardedViewMatchesLander(LunarLandingPlacement placement)
        {
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            foreach (var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None))
                simulator.gameObject.SetActive(false);
            yield return ExpansionTestSteps.Wake(session);
            var lander = placement.Lander;
            var anchors = lander.GetComponentsInChildren<Transform>(true);
            var origin = anchors.Single(t => t.name == "Anchor_Origin");
            var front = anchors.Single(t => t.name == "Anchor_Front");
            var exteriorForward = Vector3.ProjectOnPlane(front.position - origin.position, Vector3.up).normalized;
            var crew = session.GetComponent<CrewMission>();
            var route = session.GetComponent<GroundCrewController>().Waypoints;
            Assert.That(Vector3.Distance(route[^1].position, crew.BoardingAnchor.position), Is.LessThan(1), "指挥官路线必须到达移动后的梯子");
            Assert.That(Vector3.Dot(crew.BoardingAnchor.position - lander.position, exteriorForward), Is.GreaterThan(5));
            var ascent = session.GetComponent<AscentMission>();
            var life = session.GetComponent<LifeSupportMission>();
            var steps = new LifeSupportSteps(session);
            try
            {
                steps.Don();
                life.AirlockRepair.SkipRepair();
                steps.MoveBody(life.DoorControl.position + Vector3.left * .8f);
                Assert.That(life.TryOpenDoor(), Is.True);
                steps.MoveBody(session.Exit.Volume.bounds.center);
                var hatch = Object.FindAnyObjectByType<HatchBoardingController>();
                Assert.That(hatch.CanBoard, Is.True);
                hatch.RequestBoarding(); session.Advance(0); ascent.Tick(.951f);
            }
            finally { steps.Dispose(); }
            yield return null;
            var presenter = session.GetComponent<FlightScenePresenter>();
            var layout = session.GetComponent<LunarViewLayout>();
            var window = presenter.FlightWorld.GetComponent<LunarWindowAnimation>();
            Assert.That(presenter.IsSeated, Is.True);
            var throughWindow = layout.OutsideWorld.TransformDirection(exteriorForward);
            Assert.That(Vector3.Angle(throughWindow, presenter.Seat.forward), Is.LessThan(.01f),
                "登舱后窗口前方必须与真实外观前方一致，不能翻转 180 度");
            Assert.That(Vector3.Distance(window.VirtualCraftPosition, layout.LaunchPosition), Is.LessThan(.01f));
            Assert.That(layout.LaunchPosition.y - lander.position.y, Is.EqualTo(3.6f).Within(.01f), "驾驶舱高度必须相对实际着陆支腿保存");
        }

        private static void AssertNoFlightEngineAudio()
        {
            var audible = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                .Where(a => a.isPlaying && a.volume > .001f && a.clip != null).ToArray();
            Debug.Log("STATION_AUDIO_AUDIT " + SceneManager.GetActiveScene().name + " " +
                string.Join("; ", audible.Select(a => a.name + ":" + a.clip.name + ":" + a.volume)));
            Assert.That(audible.Any(a => a.clip == FeedbackSounds.Get(FeedbackSound.EngineLoop) ||
                a.clip == FeedbackSounds.Get(FeedbackSound.ThrusterLoop)), Is.False,
                "着陆交接后基地不得播放飞行发动机循环声");
        }

        private static void Send(HTCViveControllerProfile.ViveController device, Vector2 axis, bool grip=false, bool trigger=false)
        {
            using (StateEvent.From(device,out var state))
            {
                device.isTracked.WriteValueIntoEvent(1f,state);
                device.trackingState.WriteValueIntoEvent(3,state);
                device.trackpad.WriteValueIntoEvent(axis,state);
                device.trackpadTouched.WriteValueIntoEvent(axis.sqrMagnitude>0 ? 1f : 0f,state);
                device.trackpadClicked.WriteValueIntoEvent(axis.sqrMagnitude>0 ? 1f : 0f,state);
                device.grip.WriteValueIntoEvent(grip?1f:0f,state);
                device.gripPressed.WriteValueIntoEvent(grip?1f:0f,state);
                device.trigger.WriteValueIntoEvent(trigger?1f:0f,state);
                device.triggerPressed.WriteValueIntoEvent(trigger?1f:0f,state);
                InputSystem.QueueEvent(state);
            }
            InputSystem.Update();
        }

        [UnityTest] public IEnumerator ViveGripsTriggerAndBothTrackpadsFlyAndRetry()
        {
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            left=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            right=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            InputSystem.SetDeviceUsage(left,"LeftHand");
            InputSystem.SetDeviceUsage(right,"RightHand");
            yield return null;
            Send(left,Vector2.zero,grip:true);
            Assert.That(flight.Phase,Is.EqualTo(LandingPhase.Separated));
            Send(left,Vector2.zero);
            Send(right,Vector2.zero,trigger:true);
            Assert.That(flight.Phase,Is.EqualTo(LandingPhase.DepartureBurn));
            Send(right,Vector2.zero);
            Coast(4.1f);
            Assert.That(flight.Phase,Is.EqualTo(LandingPhase.Approach));
            Physics.SyncTransforms();
            bool originalView=pilot.Cockpit;
            Send(right,Vector2.zero,grip:true);
            Assert.That(pilot.Cockpit,Is.Not.EqualTo(originalView));
            Send(right,Vector2.zero);
            Send(left,new Vector2(.72f,.72f));
            Send(right,new Vector2(.7f,.7f));
            for(int i=0;i<35;i++) yield return null;
            Assert.That(flight.Tilt,Is.GreaterThan(8));
            var localUp=Quaternion.Inverse(Quaternion.Euler(0,flight.Heading,0))*flight.Craft.up;
            Assert.That(localUp.x,Is.GreaterThan(.1f));
            Assert.That(localUp.z,Is.GreaterThan(.1f));
            Assert.That(Mathf.DeltaAngle(0,flight.Heading),Is.GreaterThan(10));
            Assert.That(flight.Velocity.y,Is.GreaterThan(0));
            Assert.That(flight.Thrust,Is.GreaterThan(.6f));
            Send(left,Vector2.zero);
            Send(right,Vector2.zero,trigger:true);
            Assert.That(flight.EngineOn,Is.False);
            Send(right,Vector2.zero);
            Coast(60);
            Assert.That(flight.Phase,Is.EqualTo(LandingPhase.Failed));
            Send(left,Vector2.zero,grip:true);
            Assert.That(flight.Phase,Is.EqualTo(LandingPhase.Approach));
            Assert.That(flight.Fault,Is.EqualTo(LandingFault.None));
        }
    }
}
