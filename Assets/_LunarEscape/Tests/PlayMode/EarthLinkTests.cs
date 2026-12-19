using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    public sealed class EarthLinkTests
    {
        private float originalDelta;
        private StationMissionSession session;
        private MissionVoice voice;
        private EarthLinkTerminal terminal;
        private static string BoardNotice => GameObject.Find("Life Support Instructions").GetComponent<LocalizedText>().Key;

        [SetUp] public void Begin()
        {
            originalDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/30;
        }

        [TearDown] public void End() => Time.captureDeltaTime = originalDelta;

        private static void Press(XRSimpleInteractable button)
        {
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var hand = new GameObject("Radio test hand").AddComponent<PilotTestHand>();
            hand.interactionLayers = -1;
            hand.transform.position = button.transform.position;
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)button);
            Assert.That(hand.IsSelecting(button), Is.True);
            manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)button);
            Object.Destroy(hand.gameObject);
        }

        private IEnumerator Antenna(bool reset, bool check = false)
        {
            yield return PreparationTestSteps.Morning();
            var prep = Object.FindAnyObjectByType<StationPreparation>();
            var science = prep.Research.Chamber;
            var day = Object.FindAnyObjectByType<DayOneMission>();
            Assert.That(day.Voice.Lines.Single(l => l.id == "cup_d1_morning").speaker, Is.EqualTo(VoiceSpeaker.Station));
            terminal = Object.FindAnyObjectByType<EarthLinkTerminal>();
            Assert.That(terminal.Online || terminal.CanConnect || terminal.NeedsRestart, Is.False);
            Assert.That(science.ReturnToBase.gameObject.activeInHierarchy, Is.False);
            day.Suit.Don();
            var mast = science.SignalTarget.parent;
            UsabilityTestSteps.Move(day.Player, mast.position + mast.forward);
            Press(science.SignalTarget.GetComponent<XRSimpleInteractable>());
            Assert.That(terminal.Online, Is.False);
            if (reset) Press(mast.Find("Transceiver reset").GetComponent<XRSimpleInteractable>());
            Assert.That(terminal.CanConnect, Is.EqualTo(reset));
            Assert.That(science.ReturnToBase.gameObject.activeInHierarchy, Is.EqualTo(reset));
            Assert.That(terminal.Online || terminal.NeedsRestart, Is.False);
            Assert.That(terminal.TryTransmit(), Is.False, "修塔不会代替实验室开机");
            Assert.That(day.Voice.History.Any(id => id.StartsWith("earth_")), Is.False);
            if (check)
            {
                UsabilityTestSteps.Move(day.Player, new(-6.3f,0,-1.55f));
                Press(terminal.Transmit);
                Assert.That(terminal.ReportSent, Is.False);
                Assert.That(terminal.ScreenMessage,Is.EqualTo(Object.FindAnyObjectByType<LocalizationService>().Format("radio.welcome")));
                Assert.That(terminal.Online, Is.True);
                Assert.That(terminal.TryTransmit(), Is.False);
                voice = day.Voice;
                yield return AwaitVoice("earth_welcome", 2);
                Assert.That(voice.History.Where(id => id.StartsWith("earth_")), Is.EqualTo(new[] { "earth_welcome" }));
            }
            if (check)
            {
                yield return ShiftOutcomeTests.Sleep(day);
                Assert.That(ShiftRecord.DayPoints,Is.EqualTo(200),"开机不重复计算修塔分数");
            }
            else
            {
                prep.CarryToNextDay();
                yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            }
            PreparationTestSteps.DisableSimulator();
            session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            terminal = Object.FindAnyObjectByType<EarthLinkTerminal>();
            voice = Object.FindAnyObjectByType<MissionVoice>();
            yield return ExpansionTestSteps.Wake(session);
            yield return null;
            Assert.That(terminal.CanConnect, Is.EqualTo(reset));
            Assert.That(terminal.NeedsRestart, Is.EqualTo(reset));
            Assert.That(terminal.Online, Is.False, "陨石撞击后，昨天试过或没试过的终端都已掉线");
            Assert.That(terminal.ReportSent, Is.False);
            Assert.That(Object.FindAnyObjectByType<LunarFieldScience>().ReturnToBase.gameObject.activeInHierarchy, Is.False);
            Assert.That(voice.History.Any(id => id.StartsWith("earth_")), Is.False);
            Assert.That(voice.History.Count(id => id == "cup_exp_wake"), Is.EqualTo(1));
            Assert.That(terminal.TryTransmit(), Is.False, "卧室里不能隔墙发报");
            ExpansionTestSteps.Move(session,new(-6.3f,0,-1.55f));
            session.Advance(.7f);
            Assert.That(BoardNotice, Is.EqualTo(reset ? "lifeground.transmit" : "lifeground.local"));
        }

        private IEnumerator AwaitVoice(string line, int seconds = 22)
        {
            for (int i=0;i<30*seconds && !voice.History.Contains(line);i++) yield return null;
            Assert.That(voice.History, Does.Contain(line), string.Join(",",voice.History));
        }

        [UnityTest] public IEnumerator ReturningFromTheRepairedMastGuidesToTheLabButDoesNotMakeTheCall()
        {
            yield return PreparationTestSteps.Morning();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            var field = Object.FindAnyObjectByType<LunarFieldScience>();
            var mast = field.SignalTarget.parent;
            var button = field.ReturnToBase;
            var lang = Object.FindAnyObjectByType<LocalizationService>();
            var travel = day.Player.GetComponentInChildren<MissionTeleportationProvider>(true);
            bool originalTravel = travel.enabled;
            voice = day.Voice;
            terminal = day.Radio;
            day.Suit.Don();
            day.Airlock.RequestOutside();
            day.Airlock.FinishCycle();
            day.SelectTask(5);
            var pocket = Object.FindAnyObjectByType<SamplePocket>().GetComponentInChildren<XRSocketInteractor>();
            var sample = PreparationTestSteps.CollectRock(Object.FindAnyObjectByType<StationPreparation>());
            var collector = new GameObject("Rock sample hand").AddComponent<PilotTestHand>();
            collector.interactionLayers = -1;
            try { yield return StationPreparationTests.StowSample(day,collector,sample,pocket); }
            finally { Object.Destroy(collector.gameObject); }
            UsabilityTestSteps.Move(day.Player,mast.position + mast.forward * 1.15f);
            Assert.That(day.PlayerOutside,Is.True);
            Assert.That(button.gameObject.activeInHierarchy,Is.False);
            Press(field.SignalTarget.GetComponent<XRSimpleInteractable>());
            Assert.That(button.gameObject.activeInHierarchy,Is.False);
            Press(field.SignalTarget.GetComponent<XRSimpleInteractable>());
            Assert.That(terminal.CanConnect && !terminal.Online,Is.True);
            Assert.That(button.gameObject.activeInHierarchy,Is.True);
            Assert.That(day.TaskTarget,Is.SameAs(day.Airlock.transform),"可继续步行经气闸回舱");
            yield return new WaitForSeconds(1.6f);
            Assert.That(day.PlayerOutside,Is.True,"修好后可继续舱外活动");
            Assert.That(voice.History.Any(id=>id.StartsWith("earth_")),Is.False);
            Press(button);
            Assert.That(day.ReturningFromMast,Is.True);
            for (int i=0; i<90 && day.ReturningFromMast; i++) yield return null;
            Assert.That(day.ReturningFromMast,Is.False);
            Assert.That(day.PlayerOutside,Is.False,"从塔旁回到大厅");
            Assert.That(day.Airlock.Contains(day.Player.transform.TransformPoint(day.Player.center)),Is.False);
            Assert.That(day.SuitWorn && day.PlayerHasAir && day.Airlock.InnerOpen && !day.Airlock.OuterOpen,Is.True);
            Assert.That(travel.enabled,Is.EqualTo(originalTravel));
            Assert.That(pocket.IsSelecting(sample.Grab),Is.True);
            Assert.That(Vector3.Distance(pocket.attachTransform.position,sample.Grab.GetAttachTransform(pocket).position),Is.LessThan(.03f));
            Assert.That(day.TaskTarget,Is.SameAs(terminal.Transmit.transform));
            Assert.That(day.CurrentTask,Is.EqualTo(lang.Format("guide.radio")));
            Assert.That(terminal.Online || terminal.TryTransmit(),Is.False);
            UsabilityTestSteps.Move(day.Player,new(-6.3f,0,-1.55f));
            Press(terminal.Transmit);
            yield return AwaitVoice("earth_welcome",2);
            Assert.That(terminal.Online && !terminal.ReportSent,Is.True);
            Assert.That(day.SelectedTask,Is.Zero);
            Assert.That(voice.Lines.Single(l=>l.id=="earth_welcome").speaker,Is.EqualTo(VoiceSpeaker.GroundOperator));
            Assert.That(terminal.TryTransmit(),Is.False);
            yield return new WaitForSeconds(15);
            Assert.That(voice.History.Where(id=>id.StartsWith("earth_")),Is.EqualTo(new[]{"earth_welcome"}));
        }

        [UnityTest] public IEnumerator LabCallRequiresBothThePlugAndTheReset()
        {
            yield return PreparationTestSteps.Morning();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            var field = Object.FindAnyObjectByType<LunarFieldScience>();
            terminal = day.Radio;
            UsabilityTestSteps.Move(day.Player,new(-6.3f,0,-1.55f));
            Press(terminal.Transmit);
            Assert.That(terminal.Online || terminal.CanConnect, Is.False);
            Assert.That(field.OperateSignal(true),Is.False);
            Assert.That(field.OperateSignal(false),Is.True);
            Press(terminal.Transmit);
            Assert.That(terminal.Online || terminal.CanConnect, Is.False);
            yield return new WaitForSeconds(2);
            Assert.That(day.Voice.History.Any(id=>id.StartsWith("earth_")),Is.False);
        }

        [UnityTest] public IEnumerator MissingResetCannotBeBypassedOnEvacuationDay()
        {
            yield return Antenna(false);
            var science = Object.FindAnyObjectByType<LunarFieldScience>();
            Assert.That(science.OperateSignal(true),Is.False);
            Assert.That(science.SignalTarget.GetComponent<XRSimpleInteractable>().enabled,Is.False);
            Assert.That(science.SignalTarget.parent.Find("Link status").GetComponent<CockpitLamp>().State, Is.EqualTo(LampState.Fault));
            Press(terminal.Transmit);
            Assert.That(terminal.ReportSent,Is.False);
            yield return ExpansionTestSteps.Power(session);
            yield return new WaitForSeconds(15);
            Assert.That(voice.History.Any(id=>id.StartsWith("earth_")),Is.False);
            Assert.That(voice.History.Count(id=>id=="cup_exp_wake"), Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator EmptyBackupBatteryRejectsTheCallEvenWithAWorkingTower()
        {
            yield return Antenna(true);
            session.GetComponent<LifeSupportMission>().DrainBasePower(100);
            session.Advance(.1f);
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(terminal.Online, Is.False);
            Assert.That(terminal.ScreenMessage,Is.EqualTo(Object.FindAnyObjectByType<LocalizationService>().Format("radio.no_power")));
            Press(terminal.Transmit);
            Assert.That(terminal.ReportSent, Is.False);
            Assert.That(BoardNotice, Is.EqualTo("lifeground.local"));
            Assert.That(voice.History.Any(id=>id.StartsWith("earth_")),Is.False);
        }

        [UnityTest] public IEnumerator OptionalCallDetectsOutOfOrderRepairsAndAwardsOnce()
        {
            yield return Antenna(true,true);
            yield return ExpansionTestSteps.Power(session);
            yield return new WaitForSeconds(14);
            Assert.That(voice.History.Any(id=>id.StartsWith("earth_")),Is.False,"通电和昨天试机都不会自动求救");
            VoiceLine answer = null;
            voice.LineStarted += line => { if (line.id=="earth_copy") answer=line; };
            Press(terminal.Transmit);
            Assert.That(terminal.ReportSent,Is.True);
            Assert.That(terminal.TryTransmit(), Is.False);
            StringAssert.Contains("+"+ShiftRecord.ContactBonus, terminal.ScreenMessage);
            session.Advance(.1f);
            Assert.That(BoardNotice, Is.EqualTo("lifeground.contact"));
            yield return AwaitVoice("earth_copy",2);
            Assert.That(answer.speaker, Is.EqualTo(VoiceSpeaker.GroundOperator));
            Assert.That(answer.clip.length, Is.GreaterThan(2));
            yield return AwaitVoice("earth_flow");
            Assert.That(voice.History.Where(id => id.StartsWith("earth_")).Take(2), Is.EqualTo(new[] { "earth_copy", "earth_flow" }));
            Assert.That(voice.History, Does.Not.Contain("earth_welcome"));
            yield return ExpansionTestSteps.Breach(session);
            yield return AwaitVoice("earth_quarters_ok");
            Assert.That(voice.History,Does.Not.Contain("earth_power"));
            Assert.That(voice.History,Does.Not.Contain("earth_power_ok"));
            Assert.That(voice.History,Does.Not.Contain("earth_quarters"));
            Assert.That(voice.History.Count(id=>id=="earth_copy"),Is.EqualTo(1));
            session.Advance(3400);
            yield return null;
            var score = session.GetComponent<MissionScore>().Result;
            Assert.That(score.RescuePoints,Is.EqualTo(80 + 100 + ShiftRecord.ContactBonus));
            session.RetryMission();
            yield return ExpansionTestSteps.Wake(session);
            Assert.That(terminal.Online, Is.False);
            Assert.That(terminal.NeedsRestart, Is.True);
            Assert.That(terminal.ReportSent, Is.False);
            yield return new WaitForSeconds(15);
            Assert.That(voice.History.Count(id=>id=="earth_copy"),Is.EqualTo(1));
            Assert.That(voice.History.Count(id=>id=="earth_quarters_ok"),Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator GroundControlAcknowledgesEachAirlockRepairWithoutImposingAnOrder()
        {
            yield return Antenna(true);
            Press(terminal.Transmit);
            yield return AwaitVoice("earth_copy");
            var life = session.GetComponent<LifeSupportMission>();
            var driver = new AirlockTestDriver(life.AirlockRepair);
            try
            {
                var valve = driver.Valve;
                yield return driver.TurnValve((valve.GreenZone.x+valve.GreenZone.y)*.5f*valve.TurnDirection);
                Assert.That(valve.IsFixed, Is.True);
                yield return AwaitVoice("earth_valve_ok");
                yield return driver.ReplaceFuse();
                yield return AwaitVoice("earth_fuse_ok");
                yield return driver.UnboltAll(Object.FindAnyObjectByType<RepairTool>());
                yield return AwaitVoice("earth_latches_ok");
                yield return driver.PullLever(1.8f);
                yield return AwaitVoice("earth_release_ok");
                Assert.That(voice.History, Does.Not.Contain("earth_valve"));
                Assert.That(voice.History.Count(id=>id=="earth_valve_ok"),Is.EqualTo(1));
            }
            finally { driver.Dispose(); }
        }

        [UnityTest] public IEnumerator AntennaAloneEnablesTheEmergencyBattery()
        {
            yield return Antenna(true);
            Assert.That(session.GetComponent<StationExpansionMission>().Powered,Is.False);
            Press(terminal.Transmit);
            Assert.That(terminal.ReportSent,Is.True);
            yield return AwaitVoice("earth_copy");
            yield return AwaitVoice("earth_power");
            Assert.That(terminal.Online, Is.True);
            Assert.That(terminal.NeedsRestart, Is.False);
            Assert.That(voice.History.Where(id => id.StartsWith("earth_")).Take(2), Is.EqualTo(new[] { "earth_copy", "earth_power" }));
            Assert.That(voice.History, Does.Not.Contain("earth_welcome"));
            yield return ExpansionTestSteps.Power(session);
            yield return AwaitVoice("earth_power_ok");
            Assert.That(voice.History.Count(id=>id=="earth_power_ok"),Is.EqualTo(1));
        }

        private static NearFarInteractor RayHand(Transform parent)
        {
            var controller = new GameObject("Radio ray test");
            controller.transform.SetParent(parent,false);
            var hand = controller.AddComponent<NearFarInteractor>();
            hand.enableUIInteraction = false;
            hand.enableNearCasting = false;
            hand.interactionLayers = -1;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
            hand.selectInput.inputSourceMode = hand.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            controller.AddComponent<RemoteSocketPlacement>();
            return hand;
        }

        [UnityTest] public IEnumerator ReturnKeyAcceptsTheTriggerAndBringsAHeldGeologyHammerIntoTheHall()
        {
            yield return PreparationTestSteps.Morning();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            var field = Object.FindAnyObjectByType<LunarFieldScience>();
            var mast = field.SignalTarget.parent;
            day.Suit.Don();
            day.Airlock.RequestOutside();
            day.Airlock.FinishCycle();
            UsabilityTestSteps.Move(day.Player,mast.position + mast.forward * 1.15f);
            var ray = RayHand(day.Player.transform);
            var other = new GameObject("Geology hand").AddComponent<PilotTestHand>();
            other.transform.SetParent(day.Player.transform,false);
            other.interactionLayers = -1;
            other.keepSelectedTargetValid = true;
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var hammer = field.Hammer.GetComponent<XRGrabInteractable>();
            var grip = hammer.attachTransform;
            var locale = Object.FindAnyObjectByType<LocalizationService>();
            var original = locale.CurrentLanguage;
            try
            {
                other.transform.SetPositionAndRotation(grip.position,grip.rotation);
                manager.SelectEnter((IXRSelectInteractor)other,(IXRSelectInteractable)hammer);
                Assert.That(other.IsSelecting(hammer),Is.True);
                var from = other.transform.position;
                for (int i=1;i<=16;++i)
                {
                    other.transform.position=Vector3.Lerp(from,mast.TransformPoint(new(.39f,1.30f,.98f)),i/16f);
                    yield return new WaitForFixedUpdate();
                }
                foreach (var target in new[]{field.SignalTarget.GetComponent<XRSimpleInteractable>(),
                    mast.Find("Transceiver reset").GetComponent<XRSimpleInteractable>(),field.ReturnToBase})
                {
                    var center = target.colliders.Single().bounds.center;
                    var aim = mast.TransformPoint(new(-.2f,1.46f,1.1f));
                    ray.transform.SetPositionAndRotation(aim,Quaternion.LookRotation(center-aim));
                    Physics.SyncTransforms();
                    for (int i=0;i<6;++i) yield return null;
                    Assert.That(ray.interactablesHovered.Contains(target),Is.True,target.name);
                    if (target == field.ReturnToBase)
                    {
                        foreach (var language in new[]{GameLanguage.Russian,GameLanguage.Chinese,GameLanguage.English})
                        {
                            locale.SetLanguage(language);
                            yield return new WaitForSecondsRealtime(.32f);
                            var text = target.GetComponentInChildren<TMPro.TMP_Text>();
                            Assert.That(text.text,Is.EqualTo(locale.Format("guide.mast_home")));
                            foreach (var label in mast.GetComponentsInChildren<TMPro.TMP_Text>().Concat(day.Radio.GetComponentsInChildren<TMPro.TMP_Text>()))
                            {
                                label.ForceMeshUpdate();
                                Assert.That(label.isTextOverflowing,Is.False,label.text);
                            }
                        }
                    }
                    ray.selectInput.QueueManualState(true,1f);
                    for (int i=0;i<4;i++) yield return null;
                    ray.selectInput.QueueManualState(false,0f);
                    for (int i=0;i<4;i++) yield return null;
                }
                Assert.That(day.ReturningFromMast, Is.True);
                for (int i=0;i<90 && day.ReturningFromMast;i++) yield return null;
                Assert.That(day.PlayerOutside || day.ReturningFromMast, Is.False);
                Assert.That(day.Radio.Online, Is.False);
                Assert.That(other.IsSelecting(hammer),Is.True);
                Assert.That(Vector3.Distance(grip.position,other.transform.position),Is.LessThan(.15f));
                manager.SelectExit((IXRSelectInteractor)other,(IXRSelectInteractable)hammer);
                yield return new WaitForFixedUpdate();
                Assert.That(hammer.GetComponent<Rigidbody>().linearVelocity.magnitude,Is.LessThan(2f));
            }
            finally
            {
                locale.SetLanguage(original);
                Object.Destroy(other.gameObject);
                Object.Destroy(ray.gameObject);
            }
        }

        [UnityTest] public IEnumerator BothControllerRaysReachTheDeskButtonAndTheReportFitsTheDisplay()
        {
            yield return Antenna(true);
            ExpansionTestSteps.Move(session,new(-7.05f,0,-1.55f));
            var language = Object.FindAnyObjectByType<LocalizationService>();
            var initial = language.CurrentLanguage;
            var hand = RayHand(session.Player.transform);
            var controller = hand.gameObject;
            var labels = terminal.GetComponentsInChildren<TMPro.TMP_Text>();
            try
            {
                var button = terminal.Transmit;
                var center = button.colliders.Single().bounds.center;
                foreach (float side in new[]{-.21f,.21f})
                {
                    var from = new Vector3(-6.60f,1.43f,-1.55f+side);
                    controller.transform.SetPositionAndRotation(from,Quaternion.LookRotation(center-from));
                    Physics.SyncTransforms();
                    for (int i=0;i<6;i++) yield return null;
                    Assert.That(hand.interactablesHovered.Contains(button),Is.True,"桌面和机壳不能挡住手柄射线");
                }
                Assert.That(terminal.ReportSent,Is.False);
                for (int state=0;state<2;state++)
                {
                    if (state==1)
                    {
                        hand.selectInput.QueueManualState(true,1f);
                        for (int i=0;i<5;i++) yield return null;
                        Assert.That(terminal.ReportSent,Is.True);
                        hand.selectInput.QueueManualState(false,0f);
                    }
                    foreach (var locale in new[]{GameLanguage.Russian,GameLanguage.Chinese,GameLanguage.English})
                    {
                        language.SetLanguage(locale);
                        yield return new WaitForSecondsRealtime(.32f);
                        Assert.That(terminal.ScreenMessage,Is.EqualTo(language.Format(state==0?"radio.sos":"radio.ack",ShiftRecord.ContactBonus)));
                        foreach (var label in labels)
                        {
                            label.ForceMeshUpdate();
                            Assert.That(label.isTextOverflowing,Is.False,label.text);
                        }
                    }
                }
            }
            finally { language.SetLanguage(initial); Object.Destroy(controller); }
        }
    }
}
