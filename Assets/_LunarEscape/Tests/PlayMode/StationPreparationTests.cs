using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    internal static class PreparationTestSteps
    {
        public static void DisableSimulator()
        { foreach (var s in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None)) s.gameObject.SetActive(false); }
        public static IEnumerator Morning()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne"); DisableSimulator();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            for (int i = 0; i < 220 && day.Current == DayOneMission.Stage.Waking; i++) yield return null;
            Assert.That(day.Current, Is.EqualTo(DayOneMission.Stage.Working));
        }
        public static CoreSample CollectRock(StationPreparation prep)
        {
            var field = prep.Research.Chamber;
            Assert.That(field.RockTargetCount, Is.EqualTo(1));
            Vector3 center = field.RockTarget.GetComponent<Collider>().bounds.center;
            Assert.That(field.Strike(center + Vector3.up, center), Is.True);
            return field.CollectedRock;
        }
        public static void Connect(XRSocketInteractor socket, XRGrabInteractable grab)
        {
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            if (grab.isSelected) manager.CancelInteractableSelection((IXRSelectInteractable)grab);
            manager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)grab);
            Assert.That(socket.IsSelecting(grab), Is.True);
        }
        public static void Disconnect(XRGrabInteractable grab)
        { if (grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab); }
        public static IEnumerator ChamberDoor(bool open)
        {
            var chamber=Object.FindAnyObjectByType<StationPreparation>().Research.Chamber;
            chamber.SetDoor(open);
            for(int i=0;i<60;i++)
            {
                if(open ? Quaternion.Angle(Quaternion.identity,chamber.AnalyzerTarget.parent.localRotation)>100 : chamber.ChamberClosed) yield break;
                yield return null;
            }
            Assert.Fail("分析舱门未达到所需位置。");
        }
        // 旧的补给、HUD 与飞行用例从“第一天已准备齐全”的真实工作站流程开始。
        public static IEnumerator PreparedDayTwo()
        {
            yield return Morning();
            var prep = Object.FindAnyObjectByType<StationPreparation>();
            foreach (var item in prep.Cargo.Where(c => c.NeedsCharging && c.gameObject.activeSelf))
            {
                var port = prep.Docks.First(d => d.Kind == item.Item.Kind);
                Connect(port.Socket, item.Item.Grab); port.Advance(20); Disconnect(item.Item.Grab);
                Assert.That(item.Fraction, Is.EqualTo(1));
            }
            foreach (var site in prep.Sites) site.CompleteInstantly();
            for (int i = 0; i < 25; i++) yield return null;
            yield return ChamberDoor(true);
            for (int i = 0; i < prep.Research.Cores.Length; i++) Connect(prep.Research.Rack.Slots[i], prep.Research.Cores[i].Grab);
            Connect(prep.Research.Rack.Slots[2], CollectRock(prep).Grab);
            yield return ChamberDoor(false);
            prep.Research.Advance(20);
            Assert.That(prep.Research.Completed, Is.EqualTo(2));
            Assert.That(prep.Research.Chamber.AnalysisCount, Is.EqualTo(3));
            prep.CarryToNextDay();
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport"); DisableSimulator(); yield return null;
        }
    }

    public sealed class StationPreparationTests
    {
        private StationPreparation prep;
        private float oldDelta;
        [UnitySetUp] public IEnumerator Load()
        {
            oldDelta = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 30;
            yield return PreparationTestSteps.Morning(); prep = Object.FindAnyObjectByType<StationPreparation>();
            Assert.That(prep, Is.Not.Null); Assert.That(prep.Initialized, Is.True);
        }
        [TearDown] public void Restore() => Time.captureDeltaTime = oldDelta;
        private PreparedCargo Supply(CargoKind kind) => prep.Cargo.First(c => c.Item.Kind == kind && c.gameObject.activeSelf);
        private SupplyChargingDock Port(CargoKind kind) => prep.Docks.First(d => d.Kind == kind);
        private IEnumerator NextDay()
        {
            prep.CarryToNextDay(); yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator(); yield return null;
            prep = Object.FindAnyObjectByType<StationPreparation>();
        }
        private static IEnumerator Wake(StationMissionSession session)
        { session.enabled = false; yield return ExpansionTestSteps.Wake(session); }

        [UnityTest] public IEnumerator SingleCoreWritesUsbWhichCanBeTakenAndPackedAfterSleep()
        {
            var day = Object.FindAnyObjectByType<DayOneMission>();
            var research = prep.Research;
            var field = research.Chamber;
            prep.Sites[0].CompleteInstantly();
            yield return new WaitForSeconds(.65f);
            var pocket = Object.FindAnyObjectByType<SamplePocket>();
            day.Suit.Don();
            var sampler = new GameObject("Single sample test hand").AddComponent<PilotTestHand>();
            sampler.interactionLayers = -1;
            try
            {
                yield return StowSample(day, sampler, research.Cores[0], pocket.GetComponentInChildren<XRSocketInteractor>());
            }
            finally { Object.Destroy(sampler.gameObject); }
            UsabilityTestSteps.Move(day.Player, research.Rack.transform.position + Vector3.forward);
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(day.Guidance().key, Is.EqualTo("guide.core.store"), "单个岩芯回舱后直接引导分析");
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Connect(research.Rack.Slots[1], research.Cores[0].Grab);
            foreach (int task in new[] { 7, 11, 0 })
            {
                day.SelectTask(task);
                Assert.That(day.Guidance().key, Is.EqualTo("guide.samples.close"));
                Assert.That(day.Guidance().target, Is.SameAs(field.AnalyzerTarget));
            }
            Assert.That(research.Rack.Stored, Is.EqualTo(1));
            Assert.That(field.Archive.RecordedSamples, Is.Zero);
            yield return PreparationTestSteps.ChamberDoor(false);
            research.Advance(18);
            Assert.That(field.Archive.RecordedSamples, Is.EqualTo(1));
            Assert.That(research.Data[0].ResearchReady, Is.True);
            Assert.That(research.Data[0].CanTake, Is.False);
            StringAssert.Contains("USB", field.ChamberReadout());
            Assert.That(field.Archive.TryRead(research.Cores[0], out var result), Is.True);
            StringAssert.Contains(result, field.ChamberReadout());
            Assert.That(field.Archive.TryRead(research.Cores[1], out _), Is.False);
            Assert.That(day.Sleep(), Is.True);
            for (int i = 0; i < 180 && day != null; i++) yield return null;
            yield return null;
            PreparationTestSteps.DisableSimulator();
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            yield return Wake(session);
            prep = Object.FindAnyObjectByType<StationPreparation>();
            field = prep.Research.Chamber;
            var usb = prep.Research.Data[0];
            Assert.That(usb.CanTake && field.Archive.Docked, Is.True);
            Assert.That(field.Archive.RecordedSamples, Is.EqualTo(1));
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var hand = new GameObject("USB test hand").AddComponent<PilotTestHand>();
            hand.interactionLayers = -1;
            try
            {
                UsabilityTestSteps.Move(session.Exit.PlayerBody, usb.transform.position + Vector3.forward * .75f);
                yield return null;
                hand.transform.position = usb.transform.position;
                Assert.That(manager.IsSelectPossible(hand, usb.Item.Grab), Is.True);
                manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)usb.Item.Grab);
                Assert.That(field.Archive.Docked, Is.False);
                var pack = Object.FindAnyObjectByType<CargoPackZone>();
                var center = pack.Volume.transform.TransformPoint(pack.Volume.center);
                usb.transform.position = usb.Item.Body.position = center - usb.transform.TransformVector(usb.Item.Body.centerOfMass);
                Physics.SyncTransforms();
                manager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)usb.Item.Grab);
                Assert.That(usb.Item.State, Is.EqualTo(CargoState.Packed));
                Assert.That(field.DriveRecovered, Is.True);
                Assert.That(field.Archive.TryRead(prep.Research.Cores[0], out var recovered), Is.True);
                Assert.That(recovered, Is.EqualTo(result), "换日和装包后保留原始分析结果。");
                session.RetryMission();
                Assert.That(field.Archive.Docked, Is.True);
                Assert.That(field.Archive.RecordedSamples, Is.EqualTo(1));
            }
            finally { Object.Destroy(hand.gameObject); }
        }

        [UnityTest] public IEnumerator TwoCoresAndARockTravelInThePocketAndCanBeGrippedBack()
        {
            var pocket = Object.FindAnyObjectByType<SamplePocket>();
            var slots = pocket.GetComponentsInChildren<XRSocketInteractor>();
            var hand = new GameObject("Pocket test hand").AddComponent<PilotTestHand>();
            hand.interactionLayers = -1;
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            try
            {
                day.Suit.Don();
                foreach (var site in prep.Sites) site.CompleteInstantly();
                for (int i = 0; i < 25; i++) yield return null;
                var rock = PreparationTestSteps.CollectRock(prep);
                var samples = prep.Research.Cores.Append(rock).ToArray();
                Assert.That(samples.Length, Is.EqualTo(3));
                Assert.That(slots.Length, Is.EqualTo(3));
                foreach (var core in samples)
                    yield return StowSample(day, hand, core, slots.First(s => !s.hasSelection));
                Assert.That(prep.Research.Rack.Stored, Is.Zero);
                UsabilityTestSteps.Move(day.Player, prep.Research.Rack.transform.position + Vector3.forward);
                for (int i = 0; i < 6; i++) yield return null;
                foreach (var core in samples)
                    Assert.That(Vector3.Distance(pocket.transform.position, core.transform.position), Is.LessThan(.25f));
                var first = prep.Research.Cores[0];
                hand.transform.position = first.transform.position;
                manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)first.Grab);
                Assert.That(hand.IsSelecting(first.Grab), Is.True);
                for (int i = 0; i < 4; i++) yield return null;
                yield return MovePocketCore(hand, first, first.transform.position + Vector3.up * .5f, first.transform.rotation);
                yield return PreparationTestSteps.ChamberDoor(true);
                PreparationTestSteps.Connect(prep.Research.Rack.Slots[0], first.Grab);
                Assert.That(prep.Research.Rack.Stored, Is.EqualTo(1));
                Assert.That(slots.Count(s => s.hasSelection), Is.EqualTo(2));
                yield return NextDay();
                pocket = Object.FindAnyObjectByType<SamplePocket>();
                Assert.That(pocket.GetComponentsInChildren<XRSocketInteractor>().Count(s => s.hasSelection), Is.EqualTo(2));
                var carriedRock = prep.Research.Chamber.CollectedRock;
                Assert.That(carriedRock, Is.Not.Null);
                var sleeveAfterSleep = pocket.GetComponentsInChildren<XRSocketInteractor>().Single(s => s.IsSelecting(carriedRock.Grab));
                var session = Object.FindAnyObjectByType<StationMissionSession>();
                yield return Wake(session);
                PreparationTestSteps.Disconnect(carriedRock.Grab);
                session.RetryMission();
                yield return null;
                Assert.That(sleeveAfterSleep.IsSelecting(carriedRock.Grab), Is.True);
                Assert.That(prep.Research.Rack.Stored, Is.EqualTo(1));
            }
            finally { if (hand != null) Object.Destroy(hand.gameObject); }
        }

        internal static IEnumerator StowSample(DayOneMission day, PilotTestHand hand, CoreSample core, XRSocketInteractor sleeve)
        {
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            // 玩家先走到取芯点旁；物理抓取不能把岩芯从舱外隔墙瞬移进卧室腰包。
            var approach = core.transform.position + Vector3.back * .8f;
            var surface = Object.FindAnyObjectByType<LunarTerrainLayout>().WalkableSurface;
            Assert.That(GuidedSurfaceRover.Floor(surface, new(approach.x, approach.z), out var ground), Is.True);
            // 月面有高度差，跨孔传送测试玩家时也要把脚落在实际地表。
            UsabilityTestSteps.Move(day.Player, new Vector3(approach.x, ground.point.y, approach.z));
            day.Player.enabled = false;
            day.Player.transform.position = new Vector3(day.Player.transform.position.x, ground.point.y + .05f, day.Player.transform.position.z);
            day.Player.enabled = true;
            Physics.SyncTransforms();
            for (int i = 0; i < 6; i++) yield return null;
            hand.transform.SetPositionAndRotation(core.transform.position, core.transform.rotation);
            manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)core.Grab);
            for (int i = 0; i < 4; i++) yield return null;
            var socketAttach = core.Grab.GetAttachTransform(sleeve);
            var localAttachPosition = core.transform.InverseTransformPoint(socketAttach.position);
            var localAttachRotation = Quaternion.Inverse(core.transform.rotation) * socketAttach.rotation;
            var seatedRotation = sleeve.attachTransform.rotation * Quaternion.Inverse(localAttachRotation);
            var seatedPosition = sleeve.attachTransform.position - seatedRotation * localAttachPosition;
            // 三份样品各有独立套筒。先高于已存岩芯，再垂直下放到空套筒，不能瞄准已占据的袋中心。
            yield return MovePocketCore(hand, core,
                new Vector3(core.transform.position.x, seatedPosition.y + .42f, core.transform.position.z),
                core.transform.rotation);
            yield return MovePocketCore(hand, core, seatedPosition + Vector3.up * .42f, seatedRotation);
            yield return MovePocketCore(hand, core, seatedPosition + Vector3.up * .03f, seatedRotation);
            Assert.That(Quaternion.Angle(core.transform.rotation, seatedRotation), Is.LessThan(3f),
                core.name + " 应竖直对准空套筒。");
            manager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)core.Grab);
            for (int i = 0; i < 20 && !sleeve.IsSelecting(core.Grab); i++) yield return null;
            Assert.That(sleeve.IsSelecting(core.Grab), Is.True, core.name + " 应进入所对准的空套筒。");
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(Vector3.Distance(core.Grab.GetAttachTransform(sleeve).position, sleeve.attachTransform.position),
                Is.LessThan(.015f));
        }

        private static IEnumerator MovePocketCore(PilotTestHand hand, CoreSample core, Vector3 point, Quaternion rotation)
        {
            var start = hand.transform.position;
            var startRotation = hand.transform.rotation;
            var dynamicAttach = core.Grab.GetAttachTransform(hand);
            var localAttachPosition = core.transform.InverseTransformPoint(dynamicAttach.position);
            var localAttachRotation = Quaternion.Inverse(core.transform.rotation) * dynamicAttach.rotation;
            var target = point + rotation * localAttachPosition;
            var targetRotation = rotation * localAttachRotation;
            int frames = Mathf.Max(20, Mathf.CeilToInt(Vector3.Distance(start, target) / .025f));
            for (int frame = 1; frame <= frames; frame++)
            {
                float t = frame / (float)frames;
                hand.transform.SetPositionAndRotation(Vector3.Lerp(start, target, t), Quaternion.Slerp(startRotation, targetRotation, t));
                yield return null;
            }
            for (int frame = 0; frame < 30 && Vector3.Distance(core.transform.position, point) > .025f; frame++) yield return null;
            Assert.That(Vector3.Distance(core.transform.position, point), Is.LessThan(.04f),
                $"{core.name} target={point:F3}, actual={core.transform.position:F3}, " +
                $"held={hand.IsSelecting(core.Grab)}, nearby={string.Join(",",Physics.OverlapSphere(core.transform.position,.23f).Select(c=>c.name))}");
        }

        [UnityTest] public IEnumerator EmptySuppliesRequireTheCorrectPhysicalPortAndPauseWhenRemoved()
        {
            Assert.That(prep.Cargo.Length, Is.EqualTo(18)); Assert.That(prep.Docks.Length, Is.EqualTo(6));
            Assert.That(prep.Cargo.Where(c => c.NeedsCharging).All(c => c.Fraction == 0 && !c.PreparedOnDayOne), Is.True);
            Assert.That(prep.Cargo.Where(c => c.IsResearch).All(c => !c.CanTake), Is.True);
            Assert.That(prep.Cargo.Where(c => c.IsResearch && c.gameObject.activeSelf), Is.EquivalentTo(new[] { prep.Research.Data[0] }));
            var oxygen = Supply(CargoKind.Oxygen); var battery = Supply(CargoKind.Battery); var port = Port(CargoKind.Oxygen);
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            Assert.That(port.Accepts(battery.Item), Is.False); Assert.That(manager.IsSelectPossible(port.Socket, battery.Item.Grab), Is.False);
            Assert.That(manager.IsSelectPossible(prep.Research.Rack.Slots[0], oxygen.Item.Grab), Is.False);
            var hand = new GameObject("Preparation hand").AddComponent<PilotTestHand>();
            hand.interactionLayers = -1;
            try
            {
                hand.transform.SetPositionAndRotation(oxygen.transform.position, oxygen.transform.rotation);
                yield return null;
                manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)oxygen.Item.Grab);
                yield return null; yield return null;
                var grab = oxygen.Item.Grab;
                Assert.That(hand.IsSelecting(grab), Is.True);
                Assert.That(port.Highlighted, Is.True);
                Assert.That(Port(CargoKind.Battery).Highlighted, Is.False);
                Assert.That(port.GetComponentInChildren<LineRenderer>().positionCount, Is.EqualTo(32));
                Assert.That(Port(CargoKind.Battery).GetComponentInChildren<LineRenderer>().positionCount, Is.EqualTo(4));
                hand.transform.position += port.Socket.attachTransform.position - grab.GetAttachTransform(port.Socket).position;
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(grab.GetAttachTransform(port.Socket).position, port.Socket.attachTransform.position), Is.LessThan(.10f), "瓶子随手移到接口");
                manager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
                for (int i = 0; i < 45 && port.Connected != oxygen; i++) yield return new WaitForFixedUpdate();
                Assert.That(port.Connected, Is.SameAs(oxygen), "放到接口后，真实 XR 插槽接住瓶子");
                Assert.That(oxygen.Item.State, Is.EqualTo(CargoState.World));
                port.Advance(5); Assert.That(oxygen.Fraction, Is.InRange(.25f, .35f));
                Assert.That(oxygen.PreparedOnDayOne, Is.True);
                manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
                hand.transform.position += Vector3.forward * .8f;
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(port.Connected, Is.Null);
                float stopped = oxygen.Fraction;
                for (int i = 0; i < 20; i++) yield return null;
                Assert.That(oxygen.Fraction, Is.EqualTo(stopped), "拿出后暂停充装");
            }
            finally { Object.Destroy(hand.gameObject); }
        }

        [UnityTest] public IEnumerator SleepCarriesPartialChargesResearchAndMovedSuppliesAndRetryRestoresThem()
        {
            var day = Object.FindAnyObjectByType<DayOneMission>(); day.Suit.Don();
            foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
            { var port = Port(kind); PreparationTestSteps.Connect(port.Socket, Supply(kind).Item.Grab); port.Advance(5); }
            foreach (var panel in prep.Panels) panel.CleanInstantly();
            foreach (var site in prep.Sites) site.CompleteInstantly();
            for (int i = 0; i < 25; i++) yield return null;
            prep.Research.enabled = false;
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Connect(prep.Research.Rack.Slots[0], prep.Research.Cores[0].Grab);
            yield return PreparationTestSteps.ChamberDoor(false); prep.Research.Advance(18);
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Connect(prep.Research.Rack.Slots[1], prep.Research.Cores[1].Grab);
            yield return PreparationTestSteps.ChamberDoor(false); prep.Research.Advance(9);
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Connect(prep.Research.Rack.Slots[2], PreparationTestSteps.CollectRock(prep).Grab);
            yield return PreparationTestSteps.ChamberDoor(false);
            Assert.That(prep.Research.Completed, Is.EqualTo(1));
            var moved = Supply(CargoKind.RepairKit); moved.transform.position += Vector3.up * .2f; moved.Item.Body.position = moved.transform.position;
            yield return null;
            var ids = prep.Cargo.Where(c => c.gameObject.activeSelf).Select(c => c.Id).OrderBy(s => s).ToArray();
            var fractions = prep.Cargo.ToDictionary(c => c.Id, c => c.Fraction);
            var movedId = moved.Id; var movedPosition = moved.transform.position;
            UsabilityTestSteps.ReturnSuit(day);
            Assert.That(day.Sleep(), Is.True);
            for (int i = 0; i < 350 && SceneManager.GetActiveScene().name != "11_LunarStation_LifeSupport"; i++) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("11_LunarStation_LifeSupport"));
            PreparationTestSteps.DisableSimulator(); yield return null;
            prep = Object.FindAnyObjectByType<StationPreparation>();
            Assert.That(prep.Cargo.Where(c => c.gameObject.activeSelf).Select(c => c.Id).OrderBy(s => s), Is.EqualTo(ids));
            foreach (var entry in prep.Cargo) Assert.That(entry.Fraction, Is.EqualTo(fractions[entry.Id]).Within(.002f), entry.Id);
            Assert.That(prep.Research.GetProgress(0), Is.EqualTo(1)); Assert.That(prep.Research.GetProgress(1), Is.EqualTo(.5f));
            Assert.That(prep.Research.SlotFor(1), Is.EqualTo(1)); Assert.That(prep.Research.Rack.Stored, Is.EqualTo(3));
            Assert.That(prep.Sites.All(s => s.Completed), Is.True, "采样孔保持已钻取外观");
            // 睡觉时物理仍可自然落下，继承的是换日前的最终落点。
            var restored = prep.Cargo.Single(c => c.Id == movedId);
            Assert.That(Vector2.Distance(new Vector2(restored.transform.position.x, restored.transform.position.z), new Vector2(movedPosition.x, movedPosition.z)), Is.LessThan(.05f));
            foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery }) Assert.That(Port(kind).Connected, Is.SameAs(Supply(kind)));
            var session = Object.FindAnyObjectByType<StationMissionSession>(); yield return Wake(session);
            var batteryBefore = Supply(CargoKind.Battery).Fraction; Port(CargoKind.Battery).Advance(20);
            Assert.That(Supply(CargoKind.Battery).Fraction, Is.EqualTo(batteryBefore), "断电不能充电");
            yield return ExpansionTestSteps.Power(session);
            var oxygenBefore = Supply(CargoKind.Oxygen).Fraction; Port(CargoKind.Oxygen).Advance(20);
            Assert.That(Supply(CargoKind.Oxygen).Fraction, Is.EqualTo(oxygenBefore), "氧气机修好之前不能继续充氧");
            session.Mission.Tick(session.Mission.RepairTask.RemainingSeconds + .01f, true, false);
            foreach (var port in prep.Docks) port.Advance(30);
            Assert.That(Supply(CargoKind.Oxygen).Fraction, Is.EqualTo(1)); Assert.That(Supply(CargoKind.Battery).Fraction, Is.EqualTo(1));
            prep.Research.Advance(30); Assert.That(prep.Research.Completed, Is.EqualTo(2));
            Assert.That(prep.Research.Chamber.AnalysisCount, Is.EqualTo(3));
            session.RetryMission();
            foreach (var entry in prep.Cargo) Assert.That(entry.Fraction, Is.EqualTo(fractions[entry.Id]).Within(.002f), "重试 " + entry.Id);
            Assert.That(prep.Research.Completed, Is.EqualTo(1)); Assert.That(prep.Research.GetProgress(1), Is.EqualTo(.5f));
            Assert.That(prep.Cargo.Where(c => c.gameObject.activeSelf).Select(c => c.Id).OrderBy(s => s), Is.EqualTo(ids));
        }

        [UnityTest] public IEnumerator UnpreparedSuppliesCanBeFilledAfterPowerAndRepair()
        {
            yield return NextDay(); var session = Object.FindAnyObjectByType<StationMissionSession>(); yield return Wake(session);
            yield return ExpansionTestSteps.Power(session);
            session.Mission.Tick(session.Mission.RepairTask.RemainingSeconds + .01f, true, false);
            foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
            {
                var item = Supply(kind); var port = Port(kind);
                PreparationTestSteps.Connect(port.Socket, item.Item.Grab); port.Advance(100);
                Assert.That(item.Fraction, Is.GreaterThan(0)); Assert.That(item.Item.UsableFraction, Is.EqualTo(item.Fraction));
                Assert.That(session.GetComponent<LifeSupportMission>().CanUseSupply(item.Item), Is.False);
            }
            Assert.That(prep.Research.Data.All(c => !c.CanTake), Is.True);
            Assert.That(prep.Research.Data[0].gameObject.activeSelf, Is.True, "没有数据时仍能在仪器上看到锁定的U盘。");
            Assert.That(prep.Research.Soil.All(c => !c.gameObject.activeSelf), Is.True);
            yield return PreparationTestSteps.Morning(); prep = Object.FindAnyObjectByType<StationPreparation>();
            Assert.That(prep.Cargo.Where(c => c.NeedsCharging).All(c => !c.PreparedOnDayOne && c.Fraction == 0), Is.True, "新一轮第一天没有上轮资源");
        }

        [UnityTest] public IEnumerator ResearchPausesOnRemovalProducesEachRewardOnceAndLayoutMatchesAcrossDays()
        {
            var roots = new[] { "Oxygen Repair Station", "Backup Circuit Panel", "Earth link station", "Habitat Environmental Console", "Habitat Supply Console", "Suit Service Console", "Oxygen Filling Bench", "Battery Charging Bench", "Lunar Sample Analyzer", "Day One Tool Rack" };
            var poses = roots.ToDictionary(n => n, n => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(t => t.name == n).position);
            prep.Research.enabled = false; prep.Sites[0].CompleteInstantly();
            for (int i = 0; i < 25; i++) yield return null;
            var core = prep.Research.Cores[0]; var slot = prep.Research.Rack.Slots[0];
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Connect(slot, core.Grab); yield return PreparationTestSteps.ChamberDoor(false); prep.Research.Advance(6);
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Disconnect(core.Grab); prep.Research.Advance(30);
            Assert.That(prep.Research.GetProgress(0), Is.EqualTo(1f / 3).Within(.001f));
            PreparationTestSteps.Connect(slot, core.Grab); yield return PreparationTestSteps.ChamberDoor(false); prep.Research.Advance(12);
            Assert.That(prep.Research.Data.Count(c => c.gameObject.activeSelf), Is.EqualTo(1));
            Assert.That(prep.Research.Soil.Count(c => c.gameObject.activeSelf), Is.EqualTo(1));
            prep.Research.Data[0].gameObject.SetActive(false);
            yield return PreparationTestSteps.ChamberDoor(true);
            PreparationTestSteps.Disconnect(core.Grab); PreparationTestSteps.Connect(slot, core.Grab);
            yield return PreparationTestSteps.ChamberDoor(false); prep.Research.Advance(100);
            Assert.That(prep.Research.Data[0].gameObject.activeSelf, Is.False, "取走产物后不能重复产出");
            prep.Research.Data[0].gameObject.SetActive(true);
            var language = Object.FindAnyObjectByType<LocalizationService>();
            foreach (var lang in new[] { GameLanguage.Chinese, GameLanguage.English, GameLanguage.Russian })
            {
                language.SetLanguage(lang); yield return null;
                prep.Research.enabled = true; yield return null; prep.Research.enabled = false;
                var labels = prep.GetComponentsInChildren<TMP_Text>(true).Concat(prep.Cargo.SelectMany(c => c.GetComponentsInChildren<TMP_Text>(true)))
                    .Concat(Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t.name == "Task List"));
                foreach (var label in labels.Where(t => t.gameObject.activeInHierarchy))
                { label.ForceMeshUpdate(); Assert.That(label.isTextOverflowing, Is.False, lang + " " + label.name + " " + label.text); Assert.That(label.text.Contains("prep."), Is.False); }
                yield return Capture("preparation-day1-lab-" + lang, new Vector3(-7.7f, 1.9f, -.04f), new Vector3(-7.9f, 1.25f, -1.55f), 60);
            }
            yield return Capture("preparation-day1-engineering", new Vector3(-11.65f, 1.8f, 1.7f), new Vector3(-14.4f, 1.3f, 1.7f), 75);
            yield return Capture("preparation-day1-oxygen", new Vector3(-14.7f, 1.85f, 1.65f), new Vector3(-14.7f, 1.18f, .43f), 60);
            yield return NextDay();
            foreach (var entry in poses)
            { var root = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(t => t.name == entry.Key); Assert.That(Vector3.Distance(root.position, entry.Value), Is.LessThan(.001f), entry.Key); }
            var session = Object.FindAnyObjectByType<StationMissionSession>(); yield return Wake(session); yield return ExpansionTestSteps.Power(session);
            yield return Capture("preparation-day2-engineering", new Vector3(-11.65f, 1.8f, 1.7f), new Vector3(-14.4f, 1.3f, 1.7f), 75);
            yield return Capture("preparation-day2-lab", new Vector3(-7.7f, 1.9f, -.04f), new Vector3(-7.9f, 1.25f, -1.55f), 60);
        }

        [UnityTest] public IEnumerator HalfFullSuppliesRefillSuitAndShipProportionallyAndRetryCannotDuplicateThem()
        {
            foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
            {
                var item = Supply(kind); var port = Port(kind);
                PreparationTestSteps.Connect(port.Socket, item.Item.Grab); port.Advance(10); PreparationTestSteps.Disconnect(item.Item.Grab);
                Assert.That(item.Fraction, Is.EqualTo(.5f));
            }
            yield return NextDay();
            var session = Object.FindAnyObjectByType<StationMissionSession>(); yield return Wake(session);
            var life = session.GetComponent<LifeSupportMission>(); var inventory = session.GetComponent<CargoInventory>();
            var settings = Object.Instantiate(life.Config);
            JsonUtility.FromJsonOverwrite("{\"suitOxygenRange\":{\"x\":30,\"y\":30},\"suitPowerRange\":{\"x\":30,\"y\":30}}", settings);
            life.Configure(settings, session, inventory, life.SuitRack, life.DoorControl, life.HabitatVolume);
            session.RetryMission(); yield return ExpansionTestSteps.Wake(session);
            life.RestorePreparedSuit(30, 30); // 半满补给测试从明确的低余量开始；跨天继承另有完整睡眠测试。
            var steps = new LifeSupportSteps(session); var hand = new GameObject("Fraction supply hand").AddComponent<PilotTestHand>();
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var flight = session.GetComponent<AscentMission>(); var flightSettings = Object.Instantiate(flight.Config);
            try
            {
                yield return null; steps.Don();
                foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
                {
                    var item = Supply(kind).Item;
                    manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)item.Grab);
                    float before = kind == CargoKind.Oxygen ? life.SuitOxygen : life.SuitPower;
                    Assert.That(life.TryUseSupply(item), Is.True);
                    Assert.That(kind == CargoKind.Oxygen ? life.SuitOxygen : life.SuitPower,
                        Is.EqualTo(before + (kind == CargoKind.Oxygen ? settings.OxygenRefillPercent : settings.BatteryRefillPercent) * .5f).Within(.001f));
                    Assert.That(life.TryUseSupply(item), Is.False); Assert.That(item.State, Is.EqualTo(CargoState.Consumed));
                }
                session.RetryMission(); yield return ExpansionTestSteps.Wake(session); steps.Don();
                foreach (var kind in new[] { CargoKind.Oxygen, CargoKind.Battery })
                {
                    var item = Supply(kind).Item; Assert.That(item.UsableFraction, Is.EqualTo(.5f));
                    manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)item.Grab);
                    var volume = Object.FindAnyObjectByType<CargoPackZone>().Volume;
                    item.transform.position = volume.transform.TransformPoint(volume.center) - item.transform.TransformVector(item.Body.centerOfMass);
                    item.Body.position = item.transform.position; Physics.SyncTransforms();
                    Assert.That(inventory.TryPack(item), Is.True);
                }
                flightSettings.ConfigureVitals(100, 100, 30); flight.Configure(flightSettings, session.Mission, inventory);
                Object.FindAnyObjectByType<BeamBlockade>().ClearInstantly(); steps.Board(flight);
                float oxygen = flight.Oxygen, power = flight.Power;
                Assert.That(flight.UseSupply(CargoKind.Oxygen), Is.True); Assert.That(flight.Oxygen, Is.EqualTo(oxygen + 45).Within(.001f));
                Assert.That(flight.UseSupply(CargoKind.Battery), Is.True); Assert.That(flight.Power, Is.EqualTo(power + 22.5f).Within(.001f));
                Assert.That(flight.UseSupply(CargoKind.Oxygen), Is.False); Assert.That(flight.UseSupply(CargoKind.Battery), Is.False);
            }
            finally { steps.Dispose(); Object.Destroy(hand.gameObject); Object.Destroy(settings); Object.Destroy(flightSettings); }
        }

        private static IEnumerator Capture(string name, Vector3 eye, Vector3 target, float fov)
        {
            var obj = new GameObject("Preparation capture"); var camera = obj.AddComponent<Camera>();
            camera.CopyFrom(Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera); camera.enabled = false;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye)); camera.fieldOfView = fov;
            var render = new RenderTexture(1600, 1000, 24); var texture = new Texture2D(1600, 1000, TextureFormat.RGB24, false); var previous = RenderTexture.active;
            try
            {
                render.Create(); camera.targetTexture = render; camera.enabled = true; for (int i = 0; i < 5; i++) yield return null;
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = render }); RenderTexture.active = render;
                texture.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); texture.Apply(); Directory.CreateDirectory("Docs/Previews"); PreviewEvidence.Write("Docs/Previews/" + name + ".png", texture.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; camera.targetTexture = null; render.Release(); Object.Destroy(render); Object.Destroy(texture); Object.Destroy(obj); }
        }
    }
}
