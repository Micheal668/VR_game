using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class CommanderEvacuationTests
    {
        private StationMissionSession session;
        private LifeSupportMission life;
        private CrewMission crew;
        private GroundCrewController route;
        private LifeSupportSteps actions;
        private float previousDelta;
        private GameObject testObstacle;

        [UnitySetUp] public IEnumerator Load()
        {
            previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30;
            LunarJourneyState.BeginLaunch();
            yield return LoadStation();
        }

        private IEnumerator LoadStation()
        {
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            session = Object.FindAnyObjectByType<StationMissionSession>(); session.enabled = false;
            life = session.GetComponent<LifeSupportMission>();
            crew = session.GetComponent<CrewMission>();
            route = session.GetComponent<GroundCrewController>();
            actions = new LifeSupportSteps(session);
            yield return ExpansionTestSteps.Wake(session);
            actions.Don();
            yield return ExpansionTestSteps.Rescue(session);
            Assert.That(life.DoorOpen, Is.False);
            Assert.That(crew.CommanderState, Is.EqualTo(CrewState.Following));
        }

        [TearDown] public void Cleanup()
        {
            actions?.Dispose();
            if (testObstacle != null) Object.Destroy(testObstacle);
            Time.captureDeltaTime = previousDelta;
            LunarJourneyState.BeginLaunch();
        }

        private void OpenAirlock()
        {
            life.AirlockRepair.SkipRepair();
            actions.MoveBody(life.DoorControl.position + Vector3.left * .8f);
            Assert.That(life.TryOpenDoor(), Is.True);
            // 玩家留在大厅，NPC 必须自己完成整条撤离路线。
            actions.MoveBody(new Vector3(-2, 0, -2));
        }

        [UnityTest] public IEnumerator RunsAfterOpeningThenWaitsAtShipRegardlessOfPlayerPosition()
        {
            var before = crew.Commander.position;
            session.Advance(3);
            Assert.That(Vector3.Distance(crew.Commander.position, before), Is.LessThan(.001f), "未开气闸不能出发。");
            yield return ExpansionTestSteps.ClearExitPath();
            OpenAirlock();
            yield return ReachShip();
            Assert.That(crew.IsCommanderAtBoardingPoint, Is.True);
            Assert.That(crew.CommanderBoarded, Is.False, "到门口等待不能自动替玩家登船。");
            var waiting = crew.Commander.position;
            actions.MoveBody(new Vector3(-13, 0, 1.7f)); session.Advance(3);
            actions.MoveBody(new Vector3(55, 0, 10)); session.Advance(3);
            Assert.That(Vector3.Distance(waiting, crew.Commander.position), Is.LessThan(.001f), "等待时不能再追随玩家穿越船体。");
            actions.MoveBody(session.Exit.Volume.bounds.center);
            var hatch = Object.FindAnyObjectByType<HatchBoardingController>();
            Assert.That(hatch.CanBoard, Is.True);
            hatch.RequestBoarding(); session.Advance(0); session.GetComponent<AscentMission>().Tick(.951f);
            Assert.That(crew.CommanderBoarded, Is.True);
            session.RetryMission(); yield return ExpansionTestSteps.Wake(session);
            Assert.That(route.RouteProgress, Is.Zero);
            Assert.That(route.WaitingAtShip, Is.False);
        }

        [UnityTest] public IEnumerator SolidObstacleStopsTheCrewAndRemovingItAllowsDeparture()
        {
            testObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            testObstacle.name = "Evacuation test barrier";
            testObstacle.transform.position = new Vector3(12, 1.1f, 1.7f);
            testObstacle.transform.localScale = new Vector3(.35f, 2.2f, 3);
            Physics.SyncTransforms();
            yield return ExpansionTestSteps.ClearExitPath();
            OpenAirlock();
            for (int i = 0; i < 160 && !route.RouteBlocked; i++) { session.Advance(.1f); yield return null; }
            Assert.That(route.BlockingCollider, Is.SameAs(testObstacle.GetComponent<Collider>()),
                "路线应停在真实障碍前，实际阻挡：" + route.BlockingCollider);
            Assert.That(crew.Commander.position.x, Is.LessThan(11.6f));
            var stopped = crew.Commander.position;
            session.Advance(3);
            Assert.That(crew.Commander.position, Is.EqualTo(stopped));
            Object.Destroy(testObstacle); testObstacle = null; yield return null;
            Physics.SyncTransforms();
            yield return ReachShip();
        }

        [UnityTest] public IEnumerator PlayerArrivingFirstCanWaitForAJointDepartureAtTheActualLandedHatch()
        {
            actions.Dispose(); actions = null;
            // 这个偏移曾使指挥官在着陆区南侧的坑缘停住。
            SetJourney("HasLanding", true);
            SetJourney("LandedPosition", LunarJourneyState.LandingSiteOrigin + Vector3.right * 5);
            SetJourney("LandedRotation", Quaternion.identity);
            yield return LoadStation();
            yield return ExpansionTestSteps.ClearExitPath();
            OpenAirlock();
            var hatch = Object.FindAnyObjectByType<HatchBoardingController>();
            actions.MoveBody(session.Exit.Volume.bounds.center);
            hatch.RequestBoarding(); hatch.RequestBoarding();
            Assert.That(hatch.WaitingForCommander, Is.True, "同一帧的重复输入不能让玩家单飞。");
            session.Advance(.1f);
            Assert.That(route.RouteProgress, Is.InRange(.01f,.04f), "指挥官应从静止开始加速。");
            actions.MoveBody(new Vector3(12, 0, 1.7f)); yield return null;
            Assert.That(hatch.WaitingForCommander, Is.False);
            actions.MoveBody(session.Exit.Volume.bounds.center);
            hatch.RequestBoarding();
            for (int i = 0; i < 380 && !crew.CommanderBoarded; i++)
            {
                Assert.That(route.RouteBlocked, Is.False, $"阻挡物 {route.BlockingCollider}，指挥官 {crew.Commander.position}");
                session.Advance(.1f);
                yield return null;
            }
            Assert.That(crew.CommanderBoarded, Is.True);
            session.GetComponent<AscentMission>().Tick(.951f);
            yield return null;
            var cabin = Object.FindFirstObjectByType<CrewCabinLayout>(FindObjectsInactive.Include);
            Assert.That(cabin.Companion.activeInHierarchy, Is.True);
            Assert.That(cabin.Companion.GetComponentsInChildren<Renderer>(), Has.Some.Matches<Renderer>(r=>r.enabled));
            Assert.That(crew.Commander.gameObject.activeSelf, Is.False);
        }

        [UnityTest] public IEnumerator FeetFollowARaisedWalkableSurfaceInsteadOfTheFlatRouteMarkers()
        {
            testObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            testObstacle.name = "Evacuation low step";
            testObstacle.transform.position = new Vector3(16, .08f, 1.7f);
            testObstacle.transform.localScale = new Vector3(3, .24f, 3);
            Physics.SyncTransforms();
            yield return ExpansionTestSteps.ClearExitPath();
            OpenAirlock();
            float maximumHeight = float.NegativeInfinity;
            for (int i = 0; i < 420 && !route.WaitingAtShip; i++)
            {
                session.Advance(.1f);
                var feet = crew.Commander.position;
                if (feet.x > 15 && feet.x < 17) maximumHeight = Mathf.Max(maximumHeight, feet.y);
                Assert.That(route.RouteBlocked, Is.False, "障碍：" + route.BlockingCollider + "，位置：" + feet);
                yield return null;
            }
            Assert.That(maximumHeight, Is.InRange(.195f, .225f), "脚底必须随实际台阶抬高。");
            Assert.That(route.WaitingAtShip, Is.True);
        }

        [UnityTest] public IEnumerator RelocatedAndTurnedLanderStillHasAGroundedIndependentArrival()
        {
            actions.Dispose(); actions = null;
            // 模拟上个场景保存的着陆结果，验证真实 Awake 重定位与路线重算的组合。
            SetJourney("HasLanding", true);
            SetJourney("LandedPosition", LunarJourneyState.LandingSiteOrigin + new Vector3(1.5f, 0, 1));
            SetJourney("LandedRotation", Quaternion.Euler(0, 32, 0));
            yield return LoadStation();
            Assert.That(Object.FindAnyObjectByType<LunarLandingPlacement>().Restored, Is.True);
            yield return ExpansionTestSteps.ClearExitPath();
            OpenAirlock();
            yield return ReachShip();
            Assert.That(crew.IsCommanderAtBoardingPoint, Is.True);
        }

        [UnityTest] public IEnumerator UncutExitBeamsStopTheCrewUntilTheyFallClear()
        {
            OpenAirlock();
            for (int i = 0; i < 100 && !route.RouteBlocked; i++) { session.Advance(.1f); yield return null; }
            Assert.That(route.RouteBlocked, Is.True);
            Assert.That(route.BlockingCollider.GetComponentInParent<CutBeam>(), Is.Not.Null);
            var stopped = crew.Commander.position;
            Object.FindAnyObjectByType<BeamBlockade>().ClearInstantly();
            session.Advance(.2f);
            Assert.That(route.RouteBlocked, Is.True, "刚切断的直立钢梁尚未放行。");
            Assert.That(crew.Commander.position, Is.EqualTo(stopped));
            yield return ExpansionTestSteps.ClearExitPath();
            yield return ReachShip();
        }

        private IEnumerator ReachShip()
        {
            float previous = route.RouteProgress;
            for (int i = 0; i < 700 && !route.WaitingAtShip; i++)
            {
                var before = crew.Commander.position;
                session.Advance(.1f);
                Assert.That(route.RouteProgress, Is.GreaterThanOrEqualTo(previous));
                Assert.That(route.RouteBlocked, Is.False, "障碍：" + route.BlockingCollider + "，位置：" + crew.Commander.position);
                var delta=crew.Commander.position-before;
                Assert.That(Vector3.ProjectOnPlane(delta,Vector3.up).magnitude, Is.LessThan(.36f), "每 0.1 秒水平行程受奔跑速度限制。");
                Assert.That(Mathf.Abs(delta.y),Is.LessThan(.35f),"脚底应连续贴合坡道，不应跃过障碍物。");
                previous = route.RouteProgress;
                Assert.That(HasFootSupport(crew.Commander.position), Is.True, "脚底 35 厘米范围内应有贴合的可行走实体。");
                yield return null;
            }
            Assert.That(route.WaitingAtShip, Is.True, "玩家不移动时也必须到达飞船。");
            Assert.That(Vector3.Distance(Vector3.ProjectOnPlane(crew.Commander.position, Vector3.up),
                Vector3.ProjectOnPlane(route.Waypoints[^1].position, Vector3.up)), Is.LessThan(.02f));
        }

        private static bool HasFootSupport(Vector3 feet)
        {
            // 坡面或台阶边缘可以支撑脚掌边缘；同时限制水平范围和垂直间隙，不能悬浮。
            for (int i = -1; i < 16; i++)
            {
                float angle = i * Mathf.PI / 8;
                var offset = i < 0 ? Vector3.zero : new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .35f;
                if (Physics.Raycast(feet + offset + Vector3.up * .025f, Vector3.down,
                    out var ground, .055f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && ground.normal.y >= .70f && Mathf.Abs(feet.y - ground.point.y) < .03f) return true;
            }
            return false;
        }

        private static void SetJourney(string name, object value)
            => typeof(LunarJourneyState).GetField("<" + name + ">k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);
    }
}
