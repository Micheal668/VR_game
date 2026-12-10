using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class NumericLabelOrientationTests
    {
        private float previousDelta;
        [SetUp] public void UseDeterministicFrames() { previousDelta = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 30; }
        [TearDown] public void RestoreFrameTiming() => Time.captureDeltaTime = previousDelta;

        [UnityTest] public IEnumerator StationCountersRemainReadableFromTheirWorkingSidesOnBothDays()
        {
            foreach (string scene in new[] { ArtemisPrologue.DayOneScene, "11_LunarStation_LifeSupport" })
            {
                bool firstDay = scene == ArtemisPrologue.DayOneScene;
                StationMissionSession session = null;
                if (firstDay) yield return PreparationTestSteps.Morning();
                else
                {
                    yield return SceneManager.LoadSceneAsync(scene);
                    PreparationTestSteps.DisableSimulator();
                    session = Object.FindAnyObjectByType<StationMissionSession>();
                    session.enabled = false;
                    yield return ExpansionTestSteps.Wake(session);
                }
                var preparation = Object.FindAnyObjectByType<StationPreparation>();
                Assert.That(preparation, Is.Not.Null);
                var view = new GameObject("Station numeric label inspection").AddComponent<Camera>();
                view.enabled = false;
                LifeSupportSteps steps = null;
                try
                {
                    if (firstDay) Object.FindAnyObjectByType<DayOneMission>().Suit.Don();
                    else
                    {
                        steps = new LifeSupportSteps(session);
                        steps.Don();
                        session.GetComponent<LifeSupportMission>().RestorePreparedSuit(12, 80);
                    }
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
                    {
                        string bench = kind == CargoKind.Oxygen ? "Oxygen Filling Bench" : "Battery Charging Bench";
                        var labels = preparation.GetComponentsInChildren<TMP_Text>(true)
                            .Where(text => text.name.StartsWith("Port Status ") && text.transform.parent.name == bench).ToArray();
                        Assert.That(labels.Length, Is.EqualTo(preparation.Docks.Count(dock => dock.Kind == kind)).And.GreaterThan(0));
                        var operatorEye = kind == CargoKind.Oxygen ? new Vector3(-13.7f, 1.6f, 1.7f) : new Vector3(-13.2f, 1.6f, 2.95f);
                        foreach (var label in labels) AssertReadable(view, label, operatorEye, Vector3.up);
                        var cargo=preparation.Cargo.First(c=>c.Item.Kind==kind && c.gameObject.activeInHierarchy);
                        var plate=cargo.Readout;
                        Assert.That(plate.transform.parent.name,Is.EqualTo("Identification plate"));
                        AssertReadable(view,plate,plate.transform.position-cargo.transform.forward*.48f,cargo.transform.up);
                    }
                    AssertReadable(view, preparation.Research.GetComponentInChildren<TMP_Text>(true),
                        new Vector3(-7.8f, 1.6f, -2.7f), Vector3.up);
                    var bars=preparation.Blower.transform.Find("Charge display");
                    Assert.That(bars,Is.Not.Null);
                    var cells=bars.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.StartsWith("Cell ")).ToArray();
                    Assert.That(cells.Length,Is.EqualTo(5));Assert.That(cells.All(r=>r.enabled),Is.True);
                    Assert.That(preparation.Blower.transform.Find("Tank Gauge").gameObject.activeSelf,Is.False);
                    foreach (var tool in new TriggerTool[] { preparation.Drill })
                    {
                        var label = tool.GetComponentInChildren<TMP_Text>(true);
                        AssertReadable(view, label, tool.transform.TransformPoint(new Vector3(0, .65f, -.75f)), tool.transform.up);
                    }

                    var hud = Object.FindAnyObjectByType<SuitHudPresenter>(FindObjectsInactive.Include);
                    Assert.That(hud, Is.Not.Null);
                    Assert.That(hud.Hud.activeInHierarchy, Is.True, "醒来穿戴后从实际可见的 HUD 检查数字");
                    var playerEye = Camera.main.transform;
                    var hudLabels = hud.Hud.GetComponentsInChildren<TMP_Text>(true);
                    // 第一班只显示导航；第二班低氧时再检查实际出现的警告数字。
                    var hudNames = firstDay ? new[] { "Escape Route" } : new[] { "Escape Route", "Body Temperature" };
                    foreach (string name in hudNames)
                        AssertReadable(view, hudLabels.Single(text => text.name == name), playerEye.position, playerEye.up);

                    if (!firstDay)
                    {
                        var life = session.GetComponent<LifeSupportMission>();
                        life.RestorePreparedSuit(100, 100);
                        life.AirlockRepair.SkipRepair();
                        steps.MoveBody(life.DoorControl.position + Vector3.left * .8f);
                        Assert.That(life.TryOpenDoor(), Is.True);
                        var exit = session.Exit.Volume;
                        steps.MoveBody(exit.transform.TransformPoint(exit.center));
                        var hatch = Object.FindAnyObjectByType<HatchBoardingController>();
                        Assert.That(hatch.CanBoard, Is.True);
                        hatch.RequestBoarding();
                        session.Advance(0);
                        var flight = session.GetComponent<AscentMission>();
                        flight.Tick(.951f);
                        Assert.That(flight.Phase, Is.EqualTo(AscentPhase.Startup));
                        yield return null;
                        Canvas.ForceUpdateCanvases();
                        AssertCockpit(view);
                    }
                }
                finally { steps?.Dispose(); Object.Destroy(view.gameObject); }
            }
        }

        private static void AssertCockpit(Camera view)
        {
            var cabin = Object.FindAnyObjectByType<FlightScenePresenter>();
            var screens = Object.FindAnyObjectByType<CockpitScreenPresenter>();
            var layout = Object.FindAnyObjectByType<LifeSupportSceneLayout>();
            Assert.That(cabin, Is.Not.Null);
            Assert.That(screens, Is.Not.Null);
            Assert.That(layout, Is.Not.Null);
            var pilotEye = cabin.Seat.position + Vector3.up * 1.65f;
            foreach (var gauge in new[] { screens.Oxygen, screens.Power, screens.Thermal })
            {
                AssertReadable(view, gauge.ValueLabel, pilotEye, Vector3.up);
                AssertReadable(view, gauge.RemainingLabel, pilotEye, Vector3.up);
            }
            var navigationLabels = layout.NavigationScreen.GetComponentsInChildren<TMP_Text>(true);
            foreach (string name in new[] { "Dock Telemetry", "Dock Alignment" })
                AssertReadable(view, navigationLabels.Single(text => text.name == name), pilotEye, Vector3.up);
        }

        private static void AssertReadable(Camera view, TMP_Text label, Vector3 eye, Vector3 up)
        {
            Assert.That(label, Is.Not.Null);
            Assert.That(label.gameObject.activeInHierarchy, Is.True, label.name + " 必须在当前玩家状态中实际可见");
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(label.transform.position - eye, up));
            string previousText = label.text;
            var previousWrap = label.textWrappingMode;
            var previousOverflow = label.overflowMode;
            try
            {
                // 视点来自玩家操作位置；用非对称数字检查投影，不能从标签自身旋转推导视点。
                label.text = "129";
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                label.ForceMeshUpdate(true, true);
                var characters = label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(character => character.isVisible).ToArray();
                Assert.That(characters.Length, Is.EqualTo(3), label.name);
                float previousX = float.NegativeInfinity;
                foreach (var character in characters)
                {
                    Vector3 Screen(Vector3 local) => view.WorldToViewportPoint(label.transform.TransformPoint(local));
                    var left = Screen(character.bottomLeft);
                    var right = Screen(character.bottomRight);
                    var top = Screen(character.topLeft);
                    float center = Screen((character.bottomLeft + character.topRight) * .5f).x;
                    Assert.That(left.z, Is.GreaterThan(0), label.name + " 必须在观察者前方");
                    Assert.That(right.x, Is.GreaterThan(left.x), label.name + " 字形不能左右镜像");
                    Assert.That(top.y, Is.GreaterThan(left.y), label.name + " 字形不能上下颠倒");
                    Assert.That(center, Is.GreaterThan(previousX), label.name + " 数字顺序必须从左到右");
                    previousX = center;
                }
            }
            finally
            {
                label.text = previousText;
                label.textWrappingMode = previousWrap;
                label.overflowMode = previousOverflow;
                label.ForceMeshUpdate(true, true);
            }
        }
    }
}
