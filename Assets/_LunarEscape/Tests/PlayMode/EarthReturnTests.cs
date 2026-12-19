using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace LunarEscape.Tests
{
    public sealed class EarthReturnTests
    {
        private StationMissionSession session;
        private AscentMission flight;
        private EarthReturnMission journey;
        private EarthReturnPresenter view;
        private DockingConfig dockingConfig;
        private DockingConfig originalDockingConfig;
        private float oldDelta;
        [UnitySetUp] public IEnumerator Load()
        {
            oldDelta=Time.captureDeltaTime;Time.captureDeltaTime=1f/30;
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            foreach(var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None))simulator.gameObject.SetActive(false);
            session=Object.FindAnyObjectByType<StationMissionSession>();session.enabled=false;
            flight=session.GetComponent<AscentMission>();journey=session.GetComponent<EarthReturnMission>();view=session.GetComponent<EarthReturnPresenter>();
            originalDockingConfig=session.GetComponent<DockingMission>().Config;
            Assert.That(journey,Is.Not.Null);yield return ExpansionTestSteps.Wake(session);
        }
        [TearDown] public void Cleanup()
        {Time.captureDeltaTime=oldDelta;if(dockingConfig!=null)Object.Destroy(dockingConfig);}
        private IEnumerator Dock(bool rescue=false, bool captureApproach=false)
        {
            var docking=session.GetComponent<DockingMission>();
            dockingConfig=Object.Instantiate(originalDockingConfig);dockingConfig.ConfigureStart(new Vector3(0,0,captureApproach ? -10 : -.6f),Vector3.forward*.08f,Vector3.zero);docking.Configure(flight,dockingConfig);
            var steps=new LifeSupportSteps(session);
            try
            {
                // 保留第二天的钢梁阻挡规则，完成清障后才执行原来的登舱步骤。
                steps.Don();
                var blockade = Object.FindAnyObjectByType<BeamBlockade>();
                Assert.That(blockade, Is.Not.Null); Assert.That(blockade.Beams.Length, Is.EqualTo(3));
                Assert.That(Object.FindAnyObjectByType<LaserCutter>(), Is.Not.Null);
                blockade.ClearInstantly(); Assert.That(blockade.Cleared, Is.True);
                yield return ExpansionTestSteps.ClearExitPath();
                if(!rescue)steps.Board(flight);
                else
                {
                    steps.Don();
                    session.Mission.Tick(session.Mission.RepairTask.RemainingSeconds,true,false);session.Advance(session.Mission.Config.StabilizedSeconds);
                    yield return ExpansionTestSteps.Rescue(session);
                    var life=session.GetComponent<LifeSupportMission>();life.AirlockRepair.SkipRepair();
                    steps.MoveBody(life.DoorControl.position+Vector3.left*.8f);Assert.That(life.TryOpenDoor(),Is.True);
                    var ground=session.GetComponent<GroundCrewController>();float distance=0;
                    for(int w=1;w<ground.Waypoints.Count;w++)
                    {
                        var waypoint=ground.Waypoints[w];distance+=Vector3.Distance(ground.Waypoints[w-1].position,waypoint.position);steps.MoveBody(waypoint.position);
                        for(int i=0;i<240&&!ground.ReachedBoarding;i++)
                        {if(ground.RouteProgress>=distance-.86f&&waypoint!=ground.Waypoints.Last())break;session.Advance(.25f);}
                    }
                    Assert.That(ground.ReachedBoarding,Is.True);Object.FindAnyObjectByType<HatchBoardingController>().RequestBoarding();session.Advance(0);flight.Tick(.951f);
                    Assert.That(session.GetComponent<CrewMission>().CommanderBoarded,Is.True);
                }
            }
            finally{steps.Dispose();}
            flight.PowerOn();flight.StartNavigation();flight.Tick(flight.Config.NavigationSeconds);flight.PrepareEngine();flight.Tick(flight.Config.EngineSeconds);
            flight.Ignite();flight.Tick(flight.Config.IgnitionSeconds);flight.Tick(flight.OrbitAscentSeconds-flight.AirborneSeconds);
            flight.Circularize();flight.Tick(flight.Config.CircularizationSeconds);
            if (captureApproach) yield return CaptureDockingApproach();
            for (int i=0;i<400 && flight.Phase!=AscentPhase.Docked && flight.Phase!=AscentPhase.Failed;i++) flight.Tick(.25f);
            yield return null;
            Assert.That(flight.Phase,Is.EqualTo(AscentPhase.Docked),flight.Failure.ToString());
            Assert.That(journey.Phase,Is.EqualTo(EarthReturnPhase.AwaitingTransfer));
        }
        private void Next() { Assert.That(journey.Duration,Is.GreaterThan(0));journey.Tick(journey.Duration-journey.Elapsed+.0001f); }
        private IEnumerator Click(Button button)
        {
            Assert.That(button.gameObject.activeInHierarchy && button.IsInteractable(),Is.True,button.name);
            var raycasters=button.GetComponentInParent<Canvas>().GetComponents<BaseRaycaster>();
            Assert.That(raycasters.All(r=>r.enabled),Is.True,"Return UI must remain on the flight interaction whitelist.");
            var camera=session.Player.Camera;var rect=button.GetComponent<RectTransform>();
            var rotation=camera.transform.rotation;camera.transform.rotation=Quaternion.LookRotation(rect.position-camera.transform.position);yield return null;
            Canvas.ForceUpdateCanvases();var point=RectTransformUtility.WorldToScreenPoint(camera,rect.position);
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
            Assert.That(hits.Count,Is.GreaterThan(0));Assert.That(hits[0].gameObject.GetComponentInParent<Button>(),Is.SameAs(button),string.Join(",",hits.Select(h=>h.gameObject.name)));
            // 使用事件系统派发实际 UI 点击，确认监听和射线遮挡均正确。
            ExecuteEvents.Execute(button.gameObject,new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
            camera.transform.rotation=rotation;yield return null;
        }
        private void AdvanceUntil(Func<bool> condition, float step = .05f)
        {
            for (int i = 0; i < 10000 && !condition() && !journey.IsFailed && !journey.IsComplete; i++) journey.Tick(step);
            Assert.That(condition(), Is.True, journey.Phase + " " + journey.Failure);
        }
        private void EnterOrbitHold()
        {
            journey.Confirm(); Next(); Next(); journey.Confirm(); Next(); journey.Confirm();
            AdvanceUntil(() => journey.Phase == EarthReturnPhase.OrbitHold);
        }
        private void EnterCoast()
        {
            journey.Confirm(); Next(); Next(); journey.Confirm(); Next(); journey.Confirm(); Next();
            Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.Coast));
            Assert.That(journey.Duration, Is.EqualTo(EarthReturnMission.CoastDuration));
        }
        private void CoastTo(float elapsed)
        {
            Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.Coast));
            Assert.That(elapsed, Is.GreaterThanOrEqualTo(journey.Elapsed - .001f));
            journey.Tick(Mathf.Max(0, elapsed - journey.Elapsed));
            Assert.That(journey.Elapsed, Is.EqualTo(elapsed).Within(.002f));
        }
        private Transform[] TrackedTransforms()
        {
            var children = session.Player.GetComponentsInChildren<Transform>(true);
            return new[] { session.Player.Camera.transform,
                children.Single(t => t.name == "Left Controller"), children.Single(t => t.name == "Right Controller") };
        }
        private static void AssertPose(Transform target, Vector3 position, Quaternion rotation, bool local = false)
        {
            // 远处的独立转场布景会经过大坐标；世界坐标回到座位允许 1 mm 浮点误差，局部追踪保持更严阈值。
            Assert.That(Vector3.Distance(local ? target.localPosition : target.position, position), Is.LessThan(local ? .0001f : .001f), target.name);
            Assert.That(Quaternion.Angle(local ? target.localRotation : target.rotation, rotation), Is.LessThan(.01f), target.name);
        }
        private float ObservedEarthDiameter()
        {
            float radius = view.Earth.lossyScale.x * .5f;
            float distance = Vector3.Distance(session.Player.Camera.transform.position, view.Earth.position);
            Assert.That(distance, Is.GreaterThan(radius));
            return 2 * Mathf.Asin(radius / distance) * Mathf.Rad2Deg;
        }
        private void EnterEntry(float angle = 6.5f)
        {
            EnterOrbitHold();
            for (int i = 0; i < Mathf.RoundToInt((angle - 3) * 2); i++) journey.Steeper();
            journey.Confirm(); Next(); Next(); Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.Entry));
        }
        private void AutomaticLanding(float step = .05f)
        {
            for (int i = 0; i < 10000 && !journey.IsComplete && !journey.IsFailed; i++)
            {
                if (journey.CanDeployParachutes && journey.AltitudeKm <= 3) journey.DeployParachutes();
                if (journey.CanReleaseHeatShield && journey.AltitudeKm <= .8f) journey.ReleaseHeatShield();
                journey.Tick(step);
            }
        }
        [UnityTest] public IEnumerator LatestDayTwoDockingContinuesIntoCompleteAssemblyAndNominalReturn()
        {
            yield return Dock(true, true);
            var score=session.GetComponent<MissionScore>();var snapshot=score.Result;var summary=session.GetComponent<MissionScorePresenter>();
            Assert.That(summary.Panel.activeSelf,Is.False);
            var target=session.GetComponent<FlightScenePresenter>().FlightWorld.GetComponent<OrbiterView>().Target;
            var assembly=target.Find("Complete Orbital Return Assembly");
            var returnShell=view.HeatShield.parent;
            var targetShell=assembly.Find(returnShell.name);
            Assert.That(targetShell,Is.Not.Null);
            foreach(var root in new[]{assembly,view.World.transform})
            {
                Assert.That(root.Find("Orbital Transfer Module"),Is.Null,"不保留重复的灰色指令舱");
                Assert.That(root.GetComponentsInChildren<MeshFilter>(true).Any(m=>m.sharedMesh.name.StartsWith("Orbital ")),Is.False);
            }
            var dockingRing=targetShell.Find("Docking capture ring");
            var ringCentre=target.InverseTransformPoint(dockingRing.TransformPoint(dockingRing.GetComponent<MeshFilter>().sharedMesh.bounds.center));
            Assert.That(ringCentre.x,Is.EqualTo(0).Within(.001f));Assert.That(ringCentre.y,Is.EqualTo(0).Within(.001f));
            Assert.That(ringCentre.z,Is.InRange(0,.15f),"返回舱原有对接环贴合对接坐标原点");
            var targetService=assembly.Find("Service and Propulsion Module");
            foreach(var mesh in view.ServiceModule.GetComponentsInChildren<MeshFilter>(true))
                Assert.That(targetService.Find(mesh.name).GetComponent<MeshFilter>().sharedMesh,Is.SameAs(mesh.sharedMesh),"两个视角使用同一个服务舱模型");
            yield return Click(view.TransferButton);Next();Next();
            Assert.That(journey.CommanderTransferred,Is.True);
            Assert.That(view.ServiceModule.gameObject.activeInHierarchy,Is.True);
            var service=view.ServiceModule.localPosition;var lander=view.Lander.localPosition;
            var returnRing=returnShell.Find("Docking capture ring");
            var portPosition=returnRing.position;
            yield return Capture("return-main-complete-assembly");
            yield return Click(view.ActionButton);journey.Tick(2);
            Assert.That(returnRing.position,Is.EqualTo(portPosition));Assert.That(view.ServiceModule.localPosition,Is.EqualTo(service));
            Assert.That(Vector3.Distance(lander,view.Lander.localPosition),Is.GreaterThan(5));
            yield return Capture("return-main-ascent-separation");Next();
            yield return Click(view.ActionButton);AdvanceUntil(()=>journey.Phase==EarthReturnPhase.OrbitHold);
            Assert.That(returnRing.position,Is.EqualTo(portPosition));Assert.That(view.ServiceModule.localPosition,Is.EqualTo(service));
            for(int i=0;i<7;i++)yield return Click(view.SteeperButton);
            yield return Click(view.ActionButton);Next();journey.Tick(1);
            Assert.That(returnRing.position,Is.EqualTo(portPosition));
            Assert.That(Vector3.Distance(view.ServiceModule.localPosition,service),Is.GreaterThan(2));
            yield return Capture("return-main-orbital-separation");Next();journey.Tick(8);
            yield return Capture("return-main-entry");
            AdvanceUntil(()=>journey.CanDeployParachutes);float height=journey.AltitudeKm;
            yield return Capture("return-main-altitude-window");
            yield return Click(view.DeployChutesButton);Assert.That(journey.AltitudeKm,Is.EqualTo(height));
            journey.Tick(.4f);yield return Capture("return-main-parachute-extraction");journey.Tick(1.7f);
            yield return Capture("return-main-parachutes");
            AdvanceUntil(()=>journey.CanReleaseHeatShield);height=journey.AltitudeKm;
            yield return Click(view.ReleaseShieldButton);Assert.That(journey.AltitudeKm,Is.EqualTo(height));
            journey.Tick(1);Assert.That(journey.AltitudeKm,Is.LessThan(height));yield return Capture("return-main-heat-shield");
            AutomaticLanding();yield return Capture("return-main-splashdown");
            Assert.That(journey.IsComplete,Is.True);Assert.That(journey.FlightElapsed,Is.EqualTo(EarthReturnMission.NominalFlightSeconds).Within(.06f));
            Assert.That(summary.Panel.activeInHierarchy,Is.True);Assert.That(score.Result,Is.SameAs(snapshot));
            yield return Click(summary.RetryButton);Assert.That(journey.Phase,Is.EqualTo(EarthReturnPhase.Inactive));
            Assert.That(Object.FindAnyObjectByType<BeamBlockade>().Cleared,Is.False,"第二天重开仍恢复钢梁");
        }
        [UnityTest] public IEnumerator TransitChangesThreeFixedViewsInBlackoutAndPreservesCabinAndTracking()
        {
            yield return Dock(); EnterCoast();
            var presentation = session.GetComponent<FlightScenePresenter>();
            var origin = session.Player.Origin.transform;
            var seatPosition = origin.position; var seatRotation = origin.rotation;
            var previousPosition = seatPosition; var previousRotation = seatRotation;
            var fixedParts = new[] { view.World.transform, view.HeatShield.parent, view.ServiceModule };
            var fixedPositions = fixedParts.Select(t => t.position).ToArray();
            var fixedRotations = fixedParts.Select(t => t.rotation).ToArray();
            var tracked = TrackedTransforms();
            var localPositions = tracked.Select(t => t.localPosition).ToArray();
            var localRotations = tracked.Select(t => t.localRotation).ToArray();
            int relocations = 0;
            void CheckFrame()
            {
                bool moved = Vector3.Distance(origin.position, previousPosition) > .0001f
                    || Quaternion.Angle(origin.rotation, previousRotation) > .01f;
                if (moved)
                {
                    relocations++;
                    Assert.That(journey.TransitFade, Is.EqualTo(1).Within(.0001f), "换观察位前任务必须已经全黑");
                    Assert.That(presentation.FadeAlpha, Is.EqualTo(1).Within(.0001f), "真实头显淡出层必须覆盖换位");
                    Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.Coast));
                    float expected = relocations == 1 ? EarthReturnMission.TransitViewEnterTime
                        : relocations == 2 ? EarthReturnMission.TransitArrivalStart : EarthReturnMission.TransitCabinReturnTime;
                    Assert.That(journey.Elapsed, Is.EqualTo(expected).Within(.025f));
                    Assert.That(view.InTransitExteriorView, Is.EqualTo(relocations < 3));
                    previousPosition = origin.position; previousRotation = origin.rotation;
                }
                Assert.That(view.InTransitExteriorView, Is.EqualTo(journey.TransitExterior));
                for (int i = 0; i < fixedParts.Length; i++) AssertPose(fixedParts[i], fixedPositions[i], fixedRotations[i]);
                for (int i = 0; i < tracked.Length; i++) AssertPose(tracked[i], localPositions[i], localRotations[i], true);
                if (view.InTransitExteriorView)
                {
                    Assert.That(Vector3.Distance(origin.position, seatPosition), Is.GreaterThan(5), "必须真正进入外景观察位");
                    Assert.That(view.Dashboard.activeInHierarchy, Is.False, "舱内仪表盘不能悬浮在外景前方");
                }
            }
            journey.Changed += CheckFrame;
            try
            {
                // 同时覆盖任务内部 .02s 子步和真实帧末的座位锁，不能只检查公开外景标志。
                while (journey.Phase == EarthReturnPhase.Coast)
                {
                    journey.Tick(.23f); yield return null; CheckFrame();
                }
                Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.EarthApproach));
                Assert.That(relocations, Is.EqualTo(3));
                AssertPose(origin, seatPosition, seatRotation);
                Assert.That(view.InTransitExteriorView, Is.False);
                Assert.That(presentation.FadeAlpha, Is.Zero);
                Assert.That(view.Dashboard.activeInHierarchy, Is.True);
            }
            finally { journey.Changed -= CheckFrame; }
        }
        [UnityTest] public IEnumerator TransitKeepsDistantEarthThenShowsTheShipArrivingAboveEarth()
        {
            yield return Dock(); EnterCoast();
            var language = Object.FindAnyObjectByType<LocalizationService>();
            language.SetLanguage(GameLanguage.Russian);
            Assert.That(journey.TimeCompression, Is.EqualTo(1));
            double departure = journey.SimulatedSeconds;
            var radius = view.Earth.localScale;
            CoastTo(EarthReturnMission.TransitViewRevealTime + .05f); yield return null;
            Assert.That(journey.TransitFade, Is.Zero); Assert.That(view.InTransitExteriorView, Is.True);
            float first = ObservedEarthDiameter(), previous = first;
            Assert.That(first, Is.InRange(1.6f, 2.1f));
            yield return Capture("return-transit-far-start", folder: "Logs/TransitPreview", currentView: true);
            AssertEarthVisibleInMainCamera("earth-visible-far-start");
            while (journey.Elapsed < EarthReturnMission.TransitFadeStart - .051f)
            {
                CoastTo(Mathf.Min(EarthReturnMission.TransitFadeStart - .05f, journey.Elapsed + .25f));
                float diameter = ObservedEarthDiameter();
                Assert.That(diameter, Is.GreaterThanOrEqualTo(previous - .001f));
                Assert.That(diameter - previous, Is.LessThan(.1f), "亮屏远景中的地球只能缓慢增大");
                Assert.That(diameter, Is.LessThanOrEqualTo(3));
                Assert.That(view.Earth.localScale, Is.EqualTo(radius));
                Assert.That(journey.TransitFade, Is.Zero);
                previous = diameter;
            }
            Assert.That(previous, Is.GreaterThan(first + .4f));
            Assert.That(previous, Is.InRange(2.5f, 3));
            yield return Capture("return-transit-far-end", folder: "Logs/TransitPreview", currentView: true);
            AssertEarthVisibleInMainCamera("earth-visible-far-end");
            while (journey.Elapsed < EarthReturnMission.TransitBlackStart - .011f)
            {
                CoastTo(Mathf.Min(EarthReturnMission.TransitBlackStart - .01f, journey.Elapsed + .1f));
                if (!journey.TransitArrival) Assert.That(ObservedEarthDiameter(), Is.LessThanOrEqualTo(3));
            }
            float distantAltitude = journey.AltitudeKm;
            Assert.That(journey.ShowingHomeCaption, Is.False);
            Assert.That(EarthReturnMission.TransitBlackEnd - EarthReturnMission.TransitBlackStart, Is.EqualTo(5f));
            for (int i = 0; i < 150; i++)
            {
                CoastTo(EarthReturnMission.TransitBlackStart + (i + .5f) / 30f);
                Assert.That(journey.ShowingHomeCaption, Is.True);
                Assert.That(journey.CanPause, Is.False);
                Assert.That(journey.TransitFade, Is.EqualTo(1));
                Assert.That(session.GetComponent<FlightScenePresenter>().FadeAlpha, Is.EqualTo(1));
                Assert.That(view.TransitTitle.gameObject.activeInHierarchy, Is.True);
                Assert.That(view.TransitTitle.text, Is.EqualTo("Мы почти дома."));
                if (i == 75 || i == 149)
                {
                    yield return null;
                    Assert.That(view.TransitTitle.isTextOverflowing, Is.False);
                    TransferCaptionChecks.AssertBlackWithText(session.Player.Camera);
                }
            }
            Assert.That(journey.AltitudeKm, Is.LessThan(distantAltitude * .1f));
            CoastTo(EarthReturnMission.TransitBlackEnd + .55f); yield return null;
            Assert.That(journey.ShowingHomeCaption, Is.False);
            Assert.That(journey.SimulatedSeconds - departure, Is.EqualTo(4 * 86400 + .55).Within(.05));
            Assert.That(journey.TimeCompression, Is.EqualTo(1));
            Assert.That(view.TransitTitle.text, Is.EqualTo("ДЕНЬ 10 · ОРБИТА ЗЕМЛИ"));
            Assert.That(view.TransitTitle.isTextOverflowing, Is.False);
            Assert.That(view.InTransitArrivalView, Is.True);
            var observerPosition = view.ArrivalShot.Observer.position;
            float previousShipDistance = Vector3.Distance(view.ArrivalShot.Ship.position, observerPosition);
            float arrivalEnd = EarthReturnMission.TransitCabinReturnTime - .4f;
            while (journey.Elapsed < arrivalEnd - .005f)
            {
                Assert.That(journey.TransitFade, Is.Zero);
                Assert.That(session.GetComponent<FlightScenePresenter>().FadeAlpha, Is.Zero);
                Assert.That(view.ArrivalShot.Observer.position, Is.EqualTo(observerPosition));
                float shipDistance = Vector3.Distance(view.ArrivalShot.Ship.position, observerPosition);
                Assert.That(shipDistance, Is.LessThanOrEqualTo(previousShipDistance + .01f));
                previousShipDistance = shipDistance;
                CoastTo(Mathf.Min(arrivalEnd, journey.Elapsed + .1f));
            }
            CoastTo(EarthReturnMission.TransitFadeEnd + .05f); yield return null;
            Assert.That(view.TransitTitle.gameObject.activeInHierarchy, Is.False);
            Assert.That(journey.TransitFade, Is.Zero); Assert.That(view.InTransitExteriorView, Is.False);
            Assert.That(journey.AltitudeKm, Is.EqualTo(10000).Within(1));
            Assert.That(ObservedEarthDiameter(), Is.GreaterThan(15));
            Assert.That(view.Earth.localScale, Is.EqualTo(radius));
            yield return Capture("return-transit-near-earth", folder: "Logs/TransitPreview", currentView: true);
            AssertEarthVisibleInMainCamera("earth-visible-near-earth", requireWholeGlobe: false);
            Next(); Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.EarthApproach));
            Next();
            Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.OrbitHold));
            Assert.That(view.Dashboard.GetComponentsInChildren<TMP_Text>().Select(t => t.text),
                Does.Contain("ДЕНЬ 10 · ОРБИТА ЗЕМЛИ"));
            Assert.That(journey.AltitudeKm, Is.EqualTo(220));
        }
        [UnityTest] public IEnumerator NoPauseControlsOnReturnAndInternalFreezePreservesTrackedPoses()
        {
            yield return Dock(); EnterCoast(); CoastTo(EarthReturnMission.TransitViewRevealTime + 1); yield return null;
            Assert.That(journey.CanPause, Is.True);
            Assert.That(Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Select(button => button.name), Has.None.EqualTo("Pause Return Animation").And.None.EqualTo("Pause Trans Earth Coast"));
            journey.TogglePause(); Assert.That(journey.Paused, Is.True);
            var origin = session.Player.Origin.transform;
            var position = origin.position; var rotation = origin.rotation;
            var globe = view.Earth.position; var globeRotation = view.Earth.rotation;
            float elapsed = journey.Elapsed, flightElapsed = journey.FlightElapsed;
            double simulated = journey.SimulatedSeconds;
            var tracked = TrackedTransforms();
            var localPositions = tracked.Select(t => t.localPosition).ToArray();
            var localRotations = tracked.Select(t => t.localRotation).ToArray();
            try
            {
                for (int i = 0; i < tracked.Length; i++)
                {
                    tracked[i].localPosition += new Vector3(.05f * (i + 1), .03f, -.02f);
                    tracked[i].localRotation *= Quaternion.Euler(3, 7, 0);
                }
                journey.Tick(30); yield return null;
                Assert.That(journey.Elapsed, Is.EqualTo(elapsed)); Assert.That(journey.FlightElapsed, Is.EqualTo(flightElapsed));
                Assert.That(journey.SimulatedSeconds, Is.EqualTo(simulated));
                AssertPose(origin, position, rotation); AssertPose(view.Earth, globe, globeRotation);
                for (int i = 0; i < tracked.Length; i++)
                    AssertPose(tracked[i], localPositions[i] + new Vector3(.05f * (i + 1), .03f, -.02f), localRotations[i] * Quaternion.Euler(3, 7, 0), true);
                journey.TogglePause(); Assert.That(journey.Paused, Is.False);
                journey.Tick(.25f); yield return null;
                Assert.That(journey.Elapsed, Is.GreaterThan(elapsed)); AssertPose(origin, position, rotation);
            }
            finally
            {
                for (int i = 0; i < tracked.Length; i++) tracked[i].SetLocalPositionAndRotation(localPositions[i], localRotations[i]);
            }
            CoastTo(EarthReturnMission.TransitBlackEnd + 1);
            Assert.That(journey.CanPause, Is.True, "目的地镜头中也应可以暂停");
            var ship = view.ArrivalShot.Ship.position;
            journey.TogglePause(); journey.Tick(2); yield return null;
            Assert.That(journey.Paused, Is.True); Assert.That(view.ArrivalShot.Ship.position, Is.EqualTo(ship));
            journey.TogglePause();
            CoastTo(EarthReturnMission.TransitCabinReturnTime);
            Assert.That(journey.CanPause, Is.False, "只有短暂换位淡出时禁用暂停");
        }
        [UnityTest] public IEnumerator OversizedTransitStepReturnsToSeatAndRetryClearsEveryViewTransition()
        {
            foreach (float checkpoint in new[] { -1f, EarthReturnMission.TransitViewEnterTime - .1f,
                EarthReturnMission.TransitViewRevealTime + .2f, EarthReturnMission.TransitBlackStart + .2f,
                EarthReturnMission.TransitCabinReturnTime + .2f })
            {
                yield return Dock(); EnterCoast();
                var origin = session.Player.Origin.transform;
                var position = origin.position; var rotation = origin.rotation;
                if (checkpoint < 0)
                {
                    journey.Tick(EarthReturnMission.CoastDuration + .5f); yield return null;
                    Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.EarthApproach));
                    Assert.That(journey.Elapsed, Is.EqualTo(.5f).Within(.002f));
                    AssertPose(origin, position, rotation);
                    Assert.That(view.InTransitExteriorView || journey.TransitExterior, Is.False);
                    Assert.That(journey.TransitFade, Is.Zero);
                    Assert.That(session.GetComponent<FlightScenePresenter>().FadeAlpha, Is.Zero);
                }
                else
                {
                    CoastTo(checkpoint); yield return null;
                    if (journey.CanPause) journey.TogglePause();
                }
                session.RetryMission(); yield return null;
                Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.Inactive));
                Assert.That(view.InTransitExteriorView || journey.TransitExterior || journey.Paused || journey.CanPause, Is.False);
                Assert.That(view.TransitTitle != null && view.TransitTitle.gameObject.activeInHierarchy, Is.False);
                Assert.That(journey.TransitFade, Is.Zero);
                Assert.That(view.World.activeSelf || view.Dashboard.activeSelf, Is.False);
                var presentation = session.GetComponent<FlightScenePresenter>();
                Assert.That(presentation.FadeAlpha, Is.Zero); Assert.That(presentation.GroundRoot.activeSelf, Is.True);
                Assert.That(session.GetComponent<FlightSeatLock>().IsLocked, Is.False);
                Object.Destroy(dockingConfig); dockingConfig = null; yield return ExpansionTestSteps.Wake(session);
            }
        }
#if UNITY_EDITOR
        [UnityTest, Category("PreviewCapture"), Timeout(300000)]
        public IEnumerator CaptureCompleteTransitFromTheRealMainCamera()
        {
            yield return Dock(); EnterCoast();
            const int fps = 30, width = 1280, height = 720;
            const float approachSeconds = 5, holdSeconds = 2;
            int frames = Mathf.RoundToInt((EarthReturnMission.CoastDuration + approachSeconds + holdSeconds) * fps);
            string folder = Path.GetFullPath("Logs/TransitPreview"); Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "lunar-earth-return.mp4");
            string capturePath = Path.Combine(folder, "lunar-earth-return-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".mp4");
            var camera = session.Player.Camera;
            var presentation = session.GetComponent<FlightScenePresenter>();
            var origin = session.Player.Origin.transform;
            var seatPosition = origin.position; var seatRotation = origin.rotation;
            var previousPosition = origin.position; var previousRotation = origin.rotation;
            int relocations = 0;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previousTarget = RenderTexture.active;
            var track = new VideoTrackAttributes { width = width, height = height, frameRate = new MediaRational(fps), includeAlpha = false };
            try
            {
                using (var encoder = new MediaEncoder(capturePath, track))
                {
                    int homeFrames = 0;
                    for (int frame = 0; frame < frames; frame++)
                    {
                        journey.Tick(1f / fps); yield return null;
                        if (journey.ShowingHomeCaption) ++homeFrames;
                        if (Vector3.Distance(origin.position, previousPosition) > .0001f
                            || Quaternion.Angle(origin.rotation, previousRotation) > .01f)
                        {
                            Assert.That(presentation.FadeAlpha, Is.EqualTo(1).Within(.0001f));
                            relocations++; previousPosition = origin.position; previousRotation = origin.rotation;
                        }
                        // 直接渲染真实主相机：不复制相机、不改视角、层掩码或主界面，也不隐藏淡出球。
                        ReadCameraFrame(camera, target, pixels);
                        Assert.That(encoder.AddFrame(pixels), Is.True, "Video frame " + frame);
                        if (frame == 18 * fps || frame == 20 * fps || frame == 22 * fps)
                        {
                            Assert.That(presentation.FadeAlpha, Is.Zero);
                            Assert.That(view.InTransitArrivalView, Is.True);
                            PreviewEvidence.Write(Path.Combine(folder, "earth-arrival-" + frame + ".png"), pixels.EncodeToPNG());
                        }
                        if (frame == 3 * fps) AssertEarthVisibleInMainCamera("video-earth-far-start");
                        if (frame == 10 * fps) AssertEarthVisibleInMainCamera("video-earth-far-end");
                        if (frame == Mathf.RoundToInt((EarthReturnMission.TransitFadeEnd + .5f) * fps))
                            AssertEarthVisibleInMainCamera("video-earth-near", requireWholeGlobe: false);
                    }
                    Assert.That(homeFrames, Is.EqualTo(5 * fps).Within(1));
                }
                Assert.That(journey.Phase, Is.EqualTo(EarthReturnPhase.OrbitHold));
                Assert.That(relocations, Is.EqualTo(3)); AssertPose(origin, seatPosition, seatRotation);
                Assert.That(view.InTransitExteriorView, Is.False); Assert.That(presentation.FadeAlpha, Is.Zero);
                Assert.That(new FileInfo(capturePath).Length, Is.GreaterThan(100000));
                File.Copy(capturePath, path, true);
                Debug.Log("EARTH_RETURN_MAIN_CAMERA_VIDEO " + path + " frames=" + frames + " fps=" + fps);
            }
            finally
            {
                RenderTexture.active = previousTarget; RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels);
            }
        }
#endif
        private static void ReadCameraFrame(Camera camera, RenderTexture target, Texture2D pixels)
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
        private void AssertEarthVisibleInMainCamera(string name, bool requireWholeGlobe = true)
        {
            const int width = 1280, height = 720;
            string folder = Path.GetFullPath("Logs/TransitPreview"); Directory.CreateDirectory(folder);
            var camera = session.Player.Camera; var renderer = view.Earth.GetComponent<Renderer>();
            float radius = view.Earth.lossyScale.x * .5f;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previousCameraTarget = camera.targetTexture;
            Vector3 viewport, right, up; bool inFrustum;
            try
            {
                // RenderRequest 同样临时使用这个目标尺寸；投影诊断必须使用相同宽高比。
                camera.targetTexture = target;
                viewport = camera.WorldToViewportPoint(view.Earth.position);
                right = camera.WorldToViewportPoint(view.Earth.position + camera.transform.right * radius);
                up = camera.WorldToViewportPoint(view.Earth.position + camera.transform.up * radius);
                inFrustum = GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), renderer.bounds);
            }
            finally { camera.targetTexture = previousCameraTarget; }
            bool layerVisible = (camera.cullingMask & (1 << view.Earth.gameObject.layer)) != 0;
            float distance = Vector3.Distance(camera.transform.position, view.Earth.position);
            string report = "phase=" + journey.Phase + " elapsed=" + journey.Elapsed.ToString("F4")
                + " fade=" + session.GetComponent<FlightScenePresenter>().FadeAlpha.ToString("F4")
                + "\ncamera.position=" + camera.transform.position.ToString("F4")
                + " rotation=" + camera.transform.rotation.ToString("F4") + " forward=" + camera.transform.forward.ToString("F4")
                + " fov=" + camera.fieldOfView + " aspect=" + camera.aspect + " captureAspect=" + width / (float)height
                + " near=" + camera.nearClipPlane + " far=" + camera.farClipPlane
                + " cullingMask=" + camera.cullingMask
                + "\nearth.position=" + view.Earth.position.ToString("F4") + " scale=" + view.Earth.lossyScale.ToString("F4")
                + " active=" + view.Earth.gameObject.activeInHierarchy + " renderer.enabled=" + renderer.enabled
                + " layer=" + view.Earth.gameObject.layer + " layerVisible=" + layerVisible
                + "\nviewport=" + viewport.ToString("F6") + " frustum=" + inFrustum + " bounds=" + renderer.bounds
                + " distance=" + distance + " radius=" + radius + " angularDiameter=" + ObservedEarthDiameter();
            string reportPath = Path.Combine(folder, name + ".txt"); File.WriteAllText(reportPath, report);
            Debug.Log("EARTH_VISIBILITY " + report.Replace('\n', ' '));
            bool wasEnabled = renderer.enabled;
            try
            {
                ReadCameraFrame(camera, target, pixels);
                PreviewEvidence.Write(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
                var visible = pixels.GetPixels32();
                Assert.That(view.Earth.gameObject.activeInHierarchy && wasEnabled && layerVisible, Is.True, report);
                Assert.That(inFrustum, Is.True, report);
                Assert.That(viewport.z, Is.GreaterThan(camera.nearClipPlane + radius), report);
                Assert.That(camera.farClipPlane, Is.GreaterThan(viewport.z + radius), report);
                if (requireWholeGlobe)
                {
                    Assert.That(viewport.x, Is.InRange(.02f, .98f), report);
                    Assert.That(viewport.y, Is.InRange(.02f, .98f), report);
                }
                // 此帧只用于可见性诊断，不写入视频；恢复后主相机仍使用真实场景。
                renderer.enabled = false; ReadCameraFrame(camera, target, pixels); renderer.enabled = wasEnabled;
                var hidden = pixels.GetPixels32();
                PreviewEvidence.Write(Path.Combine(folder, name + "-without-earth.png"), pixels.EncodeToPNG());
                float radiusX = Mathf.Abs(right.x - viewport.x) * width + 4, radiusY = Mathf.Abs(up.y - viewport.y) * height + 4;
                int left = Mathf.Clamp(Mathf.FloorToInt(viewport.x * width - radiusX), 0, width);
                int bottom = Mathf.Clamp(Mathf.FloorToInt(viewport.y * height - radiusY), 0, height);
                int endX = Mathf.Clamp(Mathf.CeilToInt(viewport.x * width + radiusX), 0, width);
                int endY = Mathf.Clamp(Mathf.CeilToInt(viewport.y * height + radiusY), 0, height);
                int changed = 0, bright = 0;
                for (int y = bottom; y < endY; y++) for (int x = left; x < endX; x++)
                {
                    var a = visible[y * width + x]; var b = hidden[y * width + x];
                    int difference = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                    if (difference <= 12) continue;
                    changed++; if (Mathf.Max(a.r, Mathf.Max(a.g, a.b)) > 24) bright++;
                }
                int minimum = Mathf.Max(12, Mathf.RoundToInt((endX - left) * (endY - bottom) * .01f));
                report += "\nroi=" + new RectInt(left, bottom, endX - left, endY - bottom)
                    + " changedPixels=" + changed + " visiblePixels=" + bright + " minimum=" + minimum;
                File.WriteAllText(reportPath, report);
                Assert.That(changed, Is.GreaterThanOrEqualTo(minimum), "地球必须实际改变主相机画面，不能只在视锥或角直径数值中存在。\n" + report);
                Assert.That(bright, Is.GreaterThanOrEqualTo(minimum), "地球必须有可辨认的像素，而非近乎纯黑。\n" + report);
            }
            finally
            {
                renderer.enabled = wasEnabled; RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels);
            }
        }
        [UnityTest] public IEnumerator EarthSurfaceAndAltitudeRemainContinuousAcrossEveryDescentAction()
        {
            yield return Dock();EnterEntry();
            float height=journey.AltitudeKm,distance=view.EarthSurfaceDistance,atmosphere=view.Atmosphere;
            var globe=view.Earth.localPosition;var radius=view.Earth.localScale;
            var monitor=session.GetComponent<EarthReturnExteriorMonitor>();yield return null;
            for(int i=0;i<2000&&!journey.IsComplete;i++)
            {
                if(journey.CanDeployParachutes && journey.AltitudeKm<3 || journey.CanReleaseHeatShield && journey.AltitudeKm<.8f)
                {
                    yield return null;
                    float before=journey.AltitudeKm;var position=monitor.TrackingCamera.transform.position;
                    if(journey.CanDeployParachutes)journey.DeployParachutes();else journey.ReleaseHeatShield();
                    yield return null;
                    Assert.That(journey.AltitudeKm,Is.EqualTo(before));Assert.That(Vector3.Distance(position,monitor.TrackingCamera.transform.position),Is.LessThan(.001f));
                }
                journey.Tick(.025f);
                Assert.That(journey.IsFailed,Is.False);Assert.That(journey.AltitudeKm,Is.LessThan(height));
                Assert.That(view.EarthSurfaceDistance,Is.LessThan(distance+.005f));Assert.That(view.Atmosphere,Is.GreaterThanOrEqualTo(atmosphere-.00001f));
                Assert.That(Vector3.Distance(globe,view.Earth.localPosition),Is.LessThan(25),"不能切换或瞬移到地面背景");
                Assert.That(view.Earth.localScale,Is.EqualTo(radius));Assert.That(view.Earth.gameObject.activeInHierarchy,Is.True);
                height=journey.AltitudeKm;distance=view.EarthSurfaceDistance;atmosphere=view.Atmosphere;globe=view.Earth.localPosition;
            }
            Assert.That(journey.IsComplete,Is.True);Assert.That(view.Ocean.localPosition.y,Is.EqualTo(.08f).Within(.001f));
        }
        [UnityTest] public IEnumerator MissingEitherAltitudeWindowKeepsFallingAndEndsInFailure()
        {
            foreach(bool missShield in new[]{false,true})
            {
                yield return Dock();EnterEntry();
                if(missShield){AdvanceUntil(()=>journey.CanDeployParachutes);journey.DeployParachutes();}
                AdvanceUntil(()=>journey.Phase==EarthReturnPhase.HardLanding);
                Assert.That(journey.Failure,Is.EqualTo(missShield?EarthReturnFailure.MissedHeatShield:EarthReturnFailure.MissedParachutes));
                float h=journey.AltitudeKm,v=journey.SpeedKmS;journey.Tick(.6f);
                Assert.That(journey.AltitudeKm,Is.LessThan(h));Assert.That(journey.SpeedKmS,Is.GreaterThan(v));
                journey.DeployParachutes();journey.ReleaseHeatShield();journey.Tick(20);
                Assert.That(journey.IsFailed,Is.True);Assert.That(journey.IsComplete,Is.False);Assert.That(journey.AltitudeKm,Is.Zero);
                var labels=session.GetComponent<MissionScorePresenter>().Panel.GetComponentsInChildren<LocalizedText>();
                Assert.That(labels.Any(l=>l.Key==journey.FailureKey),Is.True);
                session.RetryMission();yield return ExpansionTestSteps.Wake(session);
            }
        }
        [UnityTest] public IEnumerator WindowEdgesAllowActionsButOutsideWindowsDoNot()
        {
            foreach(bool lowerEdge in new[]{false,true})
            {
                yield return Dock();EnterEntry();Next();
                journey.DeployParachutes();journey.ReleaseHeatShield();Assert.That(journey.ParachutesDeployed||journey.HeatShieldReleased,Is.False);
                journey.Tick((lowerEdge?9:3)-journey.DescentElapsed);
                Assert.That(journey.CanDeployParachutes,Is.True,journey.AltitudeKm.ToString("F5"));
                journey.DeployParachutes();Assert.That(journey.ParachutesDeployed,Is.True);
                journey.ReleaseHeatShield();Assert.That(journey.HeatShieldReleased,Is.False);
                journey.Tick((lowerEdge?18:12)-journey.DescentElapsed);
                Assert.That(journey.CanReleaseHeatShield,Is.True,journey.AltitudeKm.ToString("F5"));
                journey.ReleaseHeatShield();AutomaticLanding();Assert.That(journey.IsComplete,Is.True);
                session.RetryMission();yield return ExpansionTestSteps.Wake(session);
            }
        }
        [UnityTest] public IEnumerator CanopiesAndRopesStartOutsideThePressureShellAndNeverScaleThroughIt()
        {
            yield return Dock();EnterEntry();AdvanceUntil(()=>journey.CanDeployParachutes);journey.DeployParachutes();
            var rig=view.World.GetComponentInChildren<EarthReturnParachutes>(true);Assert.That(rig,Is.Not.Null);
            foreach(float age in new[]{0f,.1f,.3f,.65f,1.2f,2f})
            {
                journey.Tick(Mathf.Max(0,age-journey.ParachuteAge));
                Assert.That(rig.transform.localScale,Is.EqualTo(Vector3.one));
                foreach(var canopy in rig.Canopies)
                    foreach(var v in canopy.GetComponent<MeshFilter>().sharedMesh.vertices)
                    {
                        var local=view.World.transform.InverseTransformPoint(canopy.TransformPoint(v));
                        Assert.That(local.y>4.1f || new Vector2(local.x,local.z).magnitude>1.55f,Is.True,"伞衣不得出现在舱内");
                    }
                foreach(var rope in rig.Lines)
                {
                    var start=rope.GetPosition(0);Assert.That(start.y,Is.EqualTo(2.8f).Within(.001f));
                    for(int i=0;i<=10;i++)
                    {var point=Vector3.Lerp(start,rope.GetPosition(1),i/10f);Assert.That(point.y>4.1f||new Vector2(point.x,point.z).magnitude>1.55f,Is.True,"伞绳不得穿壳");}
                }
            }
            for(int i=0;i<3;i++)for(int j=i+1;j<3;j++)
                Assert.That(Vector3.Distance(rig.Canopies[i].localPosition,rig.Canopies[j].localPosition),Is.GreaterThan(6.8f));
        }
        [UnityTest] public IEnumerator ThrottleSteeringPauseAndLiveCameraRespectTheSharedClock()
        {
            yield return Dock();journey.Confirm();Next();Next();journey.Confirm();Next();
            for(int i=0;i<5;i++)yield return Click(view.ThrottleDownButton);
            journey.Confirm();journey.Tick(3);Assert.That(journey.Elapsed,Is.Zero);
            for(int i=0;i<10;i++)yield return Click(view.ThrottleUpButton);
            journey.Tick(1.5f);Assert.That(journey.Elapsed,Is.EqualTo(3).Within(.001f));AdvanceUntil(()=>journey.Phase==EarthReturnPhase.OrbitHold);
            var earth=view.Earth.localPosition;yield return Click(view.TurnRightButton);Assert.That(Vector3.Distance(earth,view.Earth.localPosition),Is.GreaterThan(10));
            var monitor=session.GetComponent<EarthReturnExteriorMonitor>();yield return null;
            Assert.That(monitor.Feed.IsCreated(),Is.True);Assert.That(monitor.UsesStereo,Is.False);Assert.That(monitor.TrackingCamera.cullingMask&(1<<5),Is.Zero);
            foreach(var module in new[]{view.HeatShield.parent,view.ServiceModule})
            {
                var bounds=module.GetComponentsInChildren<Renderer>().First().bounds;
                foreach(var renderer in module.GetComponentsInChildren<Renderer>())bounds.Encapsulate(renderer.bounds);
                var point=monitor.TrackingCamera.WorldToViewportPoint(bounds.center);
                Assert.That(point.z,Is.GreaterThan(0));Assert.That(point.x,Is.InRange(.1f,.9f));Assert.That(point.y,Is.InRange(.1f,.9f));
            }
            for(int i=0;i<7;i++)journey.Steeper();journey.Confirm();AdvanceUntil(()=>journey.CanDeployParachutes);
            yield return Capture("return-main-side-monitor",new Vector3(.15f,1.5f,-.9f),Quaternion.Euler(0,42,0));
            yield return Click(view.DeployChutesButton);journey.Tick(.8f);yield return null;
            var origin=session.Player.Origin.transform;var position=origin.position;var head=session.Player.Camera.transform;
            var oldHead=head.localPosition;var cameraPosition=monitor.TrackingCamera.transform.position;float height=journey.AltitudeKm;
            journey.TogglePause();journey.Tick(20);head.localPosition+=new Vector3(.1f,.03f,0);yield return null;
            Assert.That(journey.AltitudeKm,Is.EqualTo(height));Assert.That(monitor.TrackingCamera.transform.position,Is.EqualTo(cameraPosition));
            Assert.That(origin.position,Is.EqualTo(position));Assert.That(head.localPosition,Is.EqualTo(oldHead+new Vector3(.1f,.03f,0)));
            journey.TogglePause();AutomaticLanding();Assert.That(journey.IsComplete,Is.True);
            session.RetryMission();yield return null;
            Assert.That(monitor.Feed,Is.Null);Assert.That(monitor.TrackingCamera,Is.Null);Assert.That(journey.Throttle,Is.EqualTo(.5f));Assert.That(journey.HeadingDegrees,Is.Zero);
            Assert.That(view.HeatShield.localPosition,Is.EqualTo(Vector3.zero));head.localPosition=oldHead;
        }
        [UnityTest] public IEnumerator EntryCorridorEdgesAndDifferentFrameStepsAgree()
        {
            foreach(float step in new[]{.013f,.37f})foreach(float angle in new[]{5f,5.5f,7.5f,8f})
            {
                yield return Dock();EnterEntry(angle);AutomaticLanding(step);
                bool safe=angle>=5.5f&&angle<=7.5f;
                Assert.That(journey.IsComplete,Is.EqualTo(safe),angle+" / "+step);
                Assert.That(journey.IsFailed,Is.EqualTo(!safe));
                if(safe)Assert.That(journey.FlightElapsed,Is.EqualTo(EarthReturnMission.NominalFlightSeconds).Within(.08f));
                else Assert.That(journey.Failure,Is.EqualTo(angle>7.5f?EarthReturnFailure.TooSteep:EarthReturnFailure.TooShallow));
                session.RetryMission();yield return ExpansionTestSteps.Wake(session);
            }
        }
        private void StepToward(EarthReturnPhase target)
        {
            if(journey.Phase==EarthReturnPhase.OrbitHold)
            {
                int clicks=target==EarthReturnPhase.Breakup?18:target==EarthReturnPhase.SkipOut?0:7;
                for(int i=0;i<clicks;i++)journey.Steeper();journey.Confirm();return;
            }
            if(!journey.IsAnimating){journey.Confirm();return;}
            if(target!=EarthReturnPhase.HardLanding && target!=EarthReturnPhase.Failed)
            {
                if(journey.CanDeployParachutes){journey.DeployParachutes();return;}
                if(journey.CanReleaseHeatShield){journey.ReleaseHeatShield();return;}
            }
            journey.Tick(.1f);
        }
        [UnityTest] public IEnumerator RetryAtEveryStageRestoresTwoDaySceneAndReturnState()
        {
            foreach(var target in Enum.GetValues(typeof(EarthReturnPhase)).Cast<EarthReturnPhase>().Where(p=>p!=EarthReturnPhase.Inactive))
            {
                yield return Dock();
                for(int i=0;i<2500&&journey.Phase!=target;i++)StepToward(target);
                Assert.That(journey.Phase,Is.EqualTo(target));session.RetryMission();yield return null;
                Assert.That(journey.Phase,Is.EqualTo(EarthReturnPhase.Inactive));Assert.That(journey.FlightElapsed,Is.Zero);Assert.That(journey.DescentElapsed,Is.Zero);
                Assert.That(journey.ParachutesDeployed||journey.HeatShieldReleased||journey.Paused,Is.False);Assert.That(journey.Failure,Is.EqualTo(EarthReturnFailure.None));
                Assert.That(view.World.activeSelf||view.Dashboard.activeSelf,Is.False);Assert.That(view.Atmosphere,Is.Zero);
                var presentation=session.GetComponent<FlightScenePresenter>();Assert.That(presentation.GroundRoot.activeSelf,Is.True);Assert.That(presentation.FadeAlpha,Is.Zero);
                Assert.That(session.GetComponent<FlightSeatLock>().IsLocked,Is.False);Assert.That(Object.FindAnyObjectByType<BeamBlockade>().Cleared,Is.False);
                Object.Destroy(dockingConfig);dockingConfig=null;yield return ExpansionTestSteps.Wake(session);
            }
        }
        [UnityTest] public IEnumerator AllThreeLanguagesFitEveryReturnStageAndOnlyOneClockAdvances()
        {
            yield return Dock();journey.Confirm();Next();journey.Tick(2);
            float elapsed=journey.Elapsed;session.enabled=true;yield return null;session.enabled=false;
            Assert.That(journey.Elapsed,Is.EqualTo(elapsed+Time.deltaTime).Within(.002f));
            journey.Tick(float.NaN);journey.Tick(float.PositiveInfinity);journey.Tick(-2);Assert.That(float.IsFinite(journey.Elapsed),Is.True);
            var language=Object.FindAnyObjectByType<LocalizationService>();var last=EarthReturnPhase.Inactive;
            for(int i=0;i<2500&&!journey.IsComplete;i++)
            {
                if(journey.Phase!=last)
                {
                    foreach(var current in new[]{GameLanguage.Chinese,GameLanguage.English,GameLanguage.Russian})
                    {
                        language.SetLanguage(current);Canvas.ForceUpdateCanvases();
                        foreach(var label in view.Dashboard.GetComponentsInChildren<TMP_Text>())
                        {
                            label.ForceMeshUpdate();Assert.That(label.isTextOverflowing,Is.False,current+" "+journey.Phase+" "+label.name+": "+label.text);
                            Assert.That(label.text.Contains("return."),Is.False,label.text);
                            foreach(char c in label.text.Where(c=>!char.IsWhiteSpace(c)))Assert.That(label.font.HasCharacter(c,true),Is.True,"Missing glyph "+c);
                        }
                    }
                    last=journey.Phase;
                }
                StepToward(EarthReturnPhase.Complete);
            }
            Assert.That(journey.IsComplete,Is.True);
        }
        private IEnumerator CaptureDockingApproach()
        {
            for(int i=0;i<3;i++)yield return null;
            var optics=Object.FindAnyObjectByType<DockingCameraDisplay>();
            Assert.That(optics,Is.Not.Null);Assert.That(optics.Feed,Is.Not.Null);
            var previous=RenderTexture.active;var pixels=new Texture2D(optics.Feed.width,optics.Feed.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=optics.Feed;pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0);pixels.Apply();
                PreviewEvidence.Write("Docs/Previews/return-connected-docking-feed.png",pixels.EncodeToPNG());
            }
            finally{RenderTexture.active=previous;Object.Destroy(pixels);}
        }
        private IEnumerator Capture(string name,Vector3? position=null,Quaternion? rotation=null,string folder="Docs/Previews",bool currentView=false)
        {
            for(int i=0;i<3;i++)yield return null;
            var obj=new GameObject("Return evidence camera");var camera=obj.AddComponent<Camera>();camera.CopyFrom(session.Player.Camera);camera.enabled=false;
            camera.transform.SetPositionAndRotation(session.Player.Camera.transform.position,currentView?session.Player.Camera.transform.rotation:Quaternion.Euler(-22,0,0));camera.fieldOfView=76;
            camera.farClipPlane=currentView?session.Player.Camera.farClipPlane:150000;
            if(position.HasValue)camera.transform.SetPositionAndRotation(view.World.transform.TransformPoint(position.Value),rotation.Value);
            if(name=="return-three-seats")camera.cullingMask |= 1<<LayerMask.NameToLayer("Player Head");
            var rt=new RenderTexture(1600,1100,24);var pixels=new Texture2D(1600,1100,TextureFormat.RGB24,false);var previous=RenderTexture.active;
            try
            {
                rt.Create();camera.targetTexture=rt;camera.enabled=true;for(int i=0;i<3;i++)yield return null;
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,1600,1100),0,0);pixels.Apply();
                Directory.CreateDirectory(folder);PreviewEvidence.Write(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());
                var monitor=session.GetComponent<EarthReturnExteriorMonitor>();
                if(monitor.Feed!=null)
                {
                    var frame=new Texture2D(768,432,TextureFormat.RGB24,false);RenderTexture.active=monitor.Feed;frame.ReadPixels(new Rect(0,0,768,432),0,0);frame.Apply();
                    PreviewEvidence.Write(Path.Combine(folder,name+"-feed.png"),frame.EncodeToPNG());Object.Destroy(frame);
                }
            }
            finally{RenderTexture.active=previous;camera.targetTexture=null;rt.Release();Object.Destroy(pixels);Object.Destroy(rt);Object.Destroy(obj);}
        }
    }
}
