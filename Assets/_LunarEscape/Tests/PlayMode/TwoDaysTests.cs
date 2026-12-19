using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace LunarEscape.Tests
{
    // 测试用的手：射线交互器，侧键与扳机都用手动数值驱动，走与真实手柄相同的输入读取路径。
    internal sealed class ToolHand
    {
        public readonly XRRayInteractor Hand;
        private readonly XRInteractionManager manager;

        public ToolHand()
        {
            manager = Object.FindAnyObjectByType<XRInteractionManager>();
            Hand = new GameObject("Tool test hand").AddComponent<XRRayInteractor>();
            Hand.interactionManager = manager;
            Hand.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            Hand.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        }

        public void Grab(TriggerTool tool)
        {
            var attach = tool.Grab.attachTransform != null ? tool.Grab.attachTransform : tool.transform;
            Hand.transform.SetPositionAndRotation(attach.position, attach.rotation);
            manager.SelectEnter((IXRSelectInteractor)Hand, (IXRSelectInteractable)tool.Grab);
        }
        public void Release(TriggerTool tool) { if (Hand.IsSelecting(tool.Grab)) manager.SelectExit((IXRSelectInteractor)Hand, (IXRSelectInteractable)tool.Grab); }
        public void Trigger(float value) { Hand.activateInput.manualValue = value; Hand.activateInput.manualPerformed = value > 0.5f; }

        // 让工具的作用端（喷嘴、钻头、激光口）落在指定位置并朝向指定方向：反推手的位置。
        public void Aim(TriggerTool tool, Vector3 muzzle, Vector3 direction, Vector3 up)
        {
            var rotation = Quaternion.LookRotation(direction, up) * Quaternion.Inverse(tool.Muzzle.localRotation);
            var offset = tool.Muzzle.localPosition - tool.Grab.attachTransform.localPosition;
            Hand.transform.SetPositionAndRotation(muzzle - rotation * offset, rotation);
        }

        public void Dispose() { if (Hand != null) Object.Destroy(Hand.gameObject); }
    }

    // 第一天（场景 12）：普通班次——气闸出舱、氮气吹板、取芯钻、样品入架、睡觉进入第二天。
    public sealed class DayOneTests
    {
        private DayOneMission day; private ToolHand hand; private float previousDelta;

        [UnitySetUp] public IEnumerator Load()
        {
            previousDelta = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 30;
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            foreach (var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None)) simulator.gameObject.SetActive(false);
            yield return null; yield return null;
            day = Object.FindAnyObjectByType<DayOneMission>();
            Assert.That(day, Is.Not.Null, "请先执行 Lunar Escape → Build Day One Scene");
            hand = new ToolHand();
        }

        [TearDown] public void Restore() { Time.captureDeltaTime = previousDelta; hand?.Dispose(); }

        [UnityTest] public IEnumerator EmergencyShiftTitleAppearsOnceOnSleepAndOnceOnDirectLoad()
        {
            Time.captureDeltaTime = .1f;
            var oldHeading = Object.FindAnyObjectByType<ScreenFade>().transform.Find("Day Title").GetComponent<TMPro.TMP_Text>();
            Assert.That(day.Sleep(), Is.True);
            for (int i = 0; i < 100 && day != null; i++)
            {
                Assert.That(oldHeading.alpha, Is.Zero, "离开常规班次时只显示黑幕");
                yield return null;
            }
            const string emergency = "11_LunarStation_LifeSupport";
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(emergency));
            for (int load = 0; load < 2; load++)
            {
                if (load == 1) yield return SceneManager.LoadSceneAsync(emergency);
                var heading = Object.FindAnyObjectByType<ScreenFade>().transform.Find("Day Title").GetComponent<TMPro.TMP_Text>();
                int appearances = 0;
                bool visible = false;
                for (int i = 0; i < 85; i++)
                {
                    bool showing = heading.alpha > .01f && !string.IsNullOrEmpty(heading.text);
                    if (showing && !visible) appearances++;
                    visible = showing;
                    yield return null;
                }
                Assert.That(appearances, Is.EqualTo(1));
                Assert.That(visible, Is.False);
            }
        }

        [UnityTest] public IEnumerator SuitConsoleRequiresTheSameNearbyHoldAsTheEmergencyShift()
        {
            var console = SuitConsole();
            var progress = console.transform.parent.GetComponentsInChildren<Image>(true)
                .Single(image => image.name == "Suit Seal Progress Fill");
            var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            console.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That(day.Suit.SuitWorn, Is.False, "A click cannot skip the rack hold.");
            console.OnPointerDown(pointer);
            for (int frame = 0; frame < 12; frame++) yield return null;
            console.OnPointerUp(pointer);
            Assert.That(day.Suit.Progress, Is.Zero, "The player must stand beside the rack.");
            // 玩家从统一后的控制台正前方操作，也必须处于两天相同的可用范围内。
            Move(console.transform.position + Vector3.left);
            console.OnPointerDown(pointer);
            for (int frame = 0; frame < 60; frame++) yield return null;
            console.OnPointerUp(pointer);
            Assert.That(day.Suit.Progress, Is.EqualTo(.5f).Within(.03f));
            Assert.That(progress.fillAmount, Is.EqualTo(day.Suit.Progress).Within(.02f), "原控制台进度条应显示第一天的穿戴进度。");
            float paused = day.Suit.Progress;
            for (int frame = 0; frame < 12; frame++) yield return null;
            Assert.That(day.Suit.Progress, Is.EqualTo(paused));
            console.OnPointerDown(pointer);
            for (int frame = 0; frame < 64; frame++) yield return null;
            Assert.That(day.Suit.SuitWorn, Is.True);
            console.OnPointerUp(pointer);
            for (int frame = 0; frame < 2; frame++) yield return null;

            Assert.That(day.Suit.CanReturn, Is.True, "玩家仍在有空气的衣架旁，可以长按归还。");
            console.GetComponent<Button>().onClick.Invoke();
            Assert.That(day.Suit.SuitWorn, Is.True, "单击不能跳过归还的长按过程。");
            console.OnPointerDown(pointer);
            for (int frame = 0; frame < 60; frame++) yield return null;
            console.OnPointerExit(pointer);
            Assert.That(day.Suit.SuitWorn, Is.True);
            Assert.That(day.Suit.Progress, Is.EqualTo(.5f).Within(.03f));
            Assert.That(progress.fillAmount, Is.EqualTo(day.Suit.Progress).Within(.02f));
            paused = day.Suit.Progress;
            for (int frame = 0; frame < 12; frame++) yield return null;
            Assert.That(day.Suit.Progress, Is.EqualTo(paused), "射线离开按钮后归还进度应暂停。");
            console.OnPointerDown(pointer);
            for (int frame = 0; frame < 64; frame++) yield return null;
            Assert.That(day.Suit.SuitWorn, Is.False, "同一控制台长按完成后应归还宇航服。");
            for (int frame = 0; frame < 12; frame++) yield return null;
            Assert.That(day.Suit.Progress, Is.Zero, "归还后必须先松手，不能继续长按自动再次穿戴。");
            Assert.That(day.Suit.SuitWorn, Is.False);
            console.OnPointerUp(pointer);
        }

        [UnityTest] public IEnumerator BothDaysUseTheSameSuitConsoleButtonPose()
        {
            var first = SuitConsole().GetComponent<RectTransform>();
            Canvas.ForceUpdateCanvases();
            var firstCorners = new Vector3[4];
            first.GetWorldCorners(firstCorners);
            var firstRotation = first.rotation;
            var firstSize = new Vector2(Vector3.Distance(firstCorners[0], firstCorners[3]),
                Vector3.Distance(firstCorners[0], firstCorners[1]));
            Assert.That(first.parent.name, Is.EqualTo("Suit Service Console"));
            Assert.That(first.parent.parent.name, Is.EqualTo("Wall Suit Rack"));
            CaptureSuitConsole("day-one");

            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            for (int frame = 0; frame < 3; frame++) yield return null;
            var second = SuitConsole().GetComponent<RectTransform>();
            Canvas.ForceUpdateCanvases();
            var secondCorners = new Vector3[4];
            second.GetWorldCorners(secondCorners);
            var secondSize = new Vector2(Vector3.Distance(secondCorners[0], secondCorners[3]),
                Vector3.Distance(secondCorners[0], secondCorners[1]));
            Assert.That(second.parent.name, Is.EqualTo("Suit Service Console"));
            Assert.That(second.parent.parent.name, Is.EqualTo("Wall Suit Rack"));
            for (int corner = 0; corner < firstCorners.Length; corner++)
                Assert.That(Vector3.Distance(firstCorners[corner], secondCorners[corner]), Is.LessThan(.001f),
                    "两天的穿戴按钮世界四角必须重合，不能重新放到衣架旁的另一处。");
            Assert.That(Quaternion.Angle(firstRotation, second.rotation), Is.LessThan(.1f));
            Assert.That(Vector2.Distance(firstSize, secondSize), Is.LessThan(.001f), "两天的按钮实际宽高必须一致。");
            CaptureSuitConsole("day-two");
        }

        private static SuitRackInteractor SuitConsole()
        {
            var controls = Object.FindObjectsByType<SuitRackInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(control => control.GetComponent<Button>() != null).ToArray();
            Assert.That(controls.Length, Is.EqualTo(1), "场景中只能有一个宇航服穿戴UI按钮。");
            var control = controls[0];
            Assert.That(control.isActiveAndEnabled, Is.True);
            Assert.That(control.name, Is.EqualTo("Hold to Don Suit"));
            var canvas = control.GetComponentInParent<Canvas>();
            Assert.That(canvas, Is.Not.Null);
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.WorldSpace));
            Assert.That(canvas.GetComponent<GraphicRaycaster>()?.isActiveAndEnabled, Is.True, "鼠标应能操作同一世界空间按钮。");
            Assert.That(canvas.GetComponent<TrackedDeviceGraphicRaycaster>()?.isActiveAndEnabled, Is.True,
                "VR手柄射线应能操作同一世界空间按钮。");
            Assert.That(control.GetComponent<Button>().targetGraphic.raycastTarget, Is.True);
            return control;
        }

        private static void CaptureSuitConsole(string fileName)
        {
            // 批处理没有 Game View 的预热帧，先刷新世界空间文字再抓取当前场景。
            foreach (var text in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)) text.ForceMeshUpdate(false, true);
            Canvas.ForceUpdateCanvases();
            var camera = new GameObject("Suit console comparison camera").AddComponent<Camera>();
            camera.CopyFrom(Camera.main);
            camera.enabled = false;
            camera.nearClipPlane = .03f;
            camera.fieldOfView = 64f;
            var eye = new Vector3(1.45f, 1.65f, -2.25f);
            var targetPoint = new Vector3(3.47f, 1.35f, -2.4f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(targetPoint - eye));
            var target = RenderTexture.GetTemporary(1600, 1000, 24);
            var texture = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                texture.Apply();
                Directory.CreateDirectory("Logs/SuitButtonPreview");
                File.WriteAllBytes("Logs/SuitButtonPreview/" + fileName + ".png", texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(texture);
                Object.Destroy(camera.gameObject);
            }
        }

        [UnityTest] public IEnumerator SceneIsAnOrdinaryShiftWithoutTheIncident()
        {
            Assert.That(Object.FindAnyObjectByType<StationMission>(), Is.Null, "第一天没有倒计时任务");
            Assert.That(Object.FindAnyObjectByType<LifeSupportMission>(), Is.Null);
            Assert.That(Object.FindAnyObjectByType<BeamBlockade>(), Is.Null, "第二天的钢梁不在第一天");
            Assert.That(day.Panels.Length, Is.EqualTo(4));
            Assert.That(day.Sites.Length, Is.EqualTo(2));
            Assert.That(day.Rack.Capacity, Is.EqualTo(3));
            yield return null;
            var holsters = Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None);
            Assert.That(holsters.Length, Is.EqualTo(4));
            Assert.That(holsters.All(h => h.HasTool), "氮气枪、取芯钻与第二天使用的切割器共用两天的工具布局");
            Assert.That(RenderSettings.sun.intensity, Is.GreaterThan(1f), "月昼");
            Assert.That(Object.FindAnyObjectByType<SpaceAudio>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<MusicDirector>().Choose(), Is.EqualTo(MusicTrack.Calm), "舱内平静的音乐");
        }

        [UnityTest] public IEnumerator MorningCallFromMissionControlThenCommander()
        {
            yield return Said("cup_d1_morning", 12f);
            yield return Said("cmd_d1_wake", 20f);
            Assert.That(day.Current, Is.EqualTo(DayOneMission.Stage.Working));
        }

        [UnityTest] public IEnumerator AirlockNeedsTheSuitAndSealsAirInside()
        {
            var airlock = day.Airlock;
            bool denied = false; airlock.Denied += _ => denied = true;
            airlock.RequestOutside();
            Assert.That(denied, "没穿航天服不能泄压出舱");
            Assert.That(airlock.Pressurized);

            day.Suit.Don();
            airlock.RequestOutside();
            for (float t = 0; t < 8f && airlock.Cycling; t += Time.deltaTime) yield return null;
            Assert.That(airlock.Cycling, Is.False);
            Assert.That(airlock.OuterOpen && !airlock.InnerOpen, "外门开、内门关");
            Assert.That(airlock.Pressurized, Is.False);
            Move(airlock.Chamber.center);
            yield return null;
            Assert.That(day.PlayerHasAir, Is.False, "抽空的气闸室里没有空气");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(Object.FindAnyObjectByType<SpaceAudio>().InVacuum, "真空中外界声音变闷");
            Move(new Vector3(12f, 0f, 1.7f));
            yield return null;
            Assert.That(Object.FindAnyObjectByType<MusicDirector>().Choose(), Is.EqualTo(MusicTrack.None), "舱外没有音乐（音乐只在基地舱内播放）");

            Move(airlock.Chamber.center);
            airlock.RequestInside();
            for (float t = 0; t < 8f && airlock.Cycling; t += Time.deltaTime) yield return null;
            Assert.That(airlock.Pressurized && airlock.InnerOpen && !airlock.OuterOpen);
            Assert.That(day.PlayerHasAir, "复压后气闸室有空气");
            // A ray can cycle the chamber before its user steps in.
            var outsideLanding = airlock.Entrance(DayOneAirlock.Side.Outside).position + Vector3.right * .8f;
            var insideLanding = airlock.Entrance(DayOneAirlock.Side.Inside).position + Vector3.left * .8f;
            airlock.RecallFromLanding(outsideLanding);
            Assert.That(airlock.Cycling, Is.True);
            airlock.FinishCycle();
            Assert.That(airlock.OuterOpen && !airlock.InnerOpen, Is.True);
            airlock.RecallFromLanding(insideLanding);
            Assert.That(airlock.Cycling, Is.True);
            airlock.FinishCycle();
            Assert.That(airlock.InnerOpen && !airlock.OuterOpen, Is.True);
        }

        [Test] public void AirlockFramesFillTheEdgesAndLeaveTheOpenDoorwayClear()
        {
            var airlock = day.Airlock;
            void Check(string prefix, float x, float jambZ, float headerY, bool closed)
            {
                Physics.SyncTransforms();
                bool Blocked(float y, float z) => Physics.Raycast(new Vector3(x - .3f, y, z), Vector3.right,
                    .6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                foreach (var part in new[] { "south jamb", "north jamb", "header", "threshold" })
                {
                    var frame = GameObject.Find(prefix + " hatch " + part);
                    Assert.That(frame.GetComponent<Renderer>().enabled);
                    Assert.That(frame.GetComponent<BoxCollider>().enabled);
                }
                Assert.That(Blocked(1.6f, jambZ) && Blocked(headerY, 1.7f) && Blocked(.02f, 1.7f));
                Assert.That(Blocked(1.6f, 1.7f), Is.EqualTo(closed));
            }
            Check("Inner", 4f, .82f, 2.58f, false);
            Check("Outer", 8.02f, .73f, 3.25f, true);
            day.Suit.Don();
            airlock.RequestOutside();
            airlock.FinishCycle();
            Check("Inner", 4f, .82f, 2.58f, true);
            Check("Outer", 8.02f, .73f, 3.25f, false);
        }

        [UnityTest] public IEnumerator TriggerDrivesTheNitrogenJetThatCleansAPanel()
        {
            var blower = day.Blower; var panel = day.Panels[0];
            yield return null;
            var layer = panel.DustLayer.transform;
            Vector3 normal = -layer.forward;
            // 功能测试从已把工具带到室外开始；不可用抓取目标瞬移穿过舱壁作为前置步骤。
            PrepareToolOutside(blower, layer.position + normal * 1.4f, -normal, layer.up);
            var previous = hand.Hand.selectActionTrigger;
            hand.Grab(blower);
            yield return null;
            Assert.That(blower.IsHeld, "在室外拿起氮气枪");
            Assert.That(hand.Hand.selectActionTrigger, Is.EqualTo(XRBaseInputInteractor.InputTriggerType.Sticky), "拿着工具时这只手改为粘手握持");
            yield return null; yield return null;
            Assert.That(blower.IsHeld, "松开侧键工具也不会掉");

            hand.Trigger(0f);
            hand.Aim(blower, layer.position + normal * 0.5f, -normal, layer.up);
            for (int i = 0; i < 20; i++) yield return null;
            Assert.That(panel.Cleanliness, Is.Zero, "不扣扳机不出气");

            hand.Trigger(1f);
            float tank = blower.Tank;
            int refills=0;
            var socket=Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None).Single(s=>s.Tool==blower).Socket;
            // 后方大板按实际尺寸扫满整个表面，喷嘴保持在可触达的 1.4 米距离。
            for (int pass = 0; pass < 3 && !panel.IsClean; pass++)
                for (int y = -3; y <= 3 && !panel.IsClean; y++)
                    for (int x = -2; x <= 2 && !panel.IsClean; x++)
                    {
                        var point = layer.TransformPoint(new Vector3(x * .21f, y * .14f, 0));
                        if(blower.Tank<=.01f){
                            hand.Trigger(0);hand.Release(blower);
                            PreparationTestSteps.Connect(socket,blower.Grab);
                            for(float t=0;t<6f && blower.Tank<1f;t+=Time.deltaTime)yield return null;
                            Assert.That(blower.Tank,Is.EqualTo(1f),"工具架应能补满氮气");++refills;
                            PrepareToolOutside(blower,point+normal*1.4f,-normal,layer.up);hand.Grab(blower);
                            yield return null;hand.Trigger(1f);
                        }
                        hand.Aim(blower, point + normal * 1.4f, -normal, layer.up);
                        for (float t = 0; t < .45f && !panel.IsClean; t += Time.deltaTime) yield return null;
                    }
            Assert.That(panel.IsClean, "吹净：" + panel.Cleanliness);
            Assert.That(refills,Is.Zero,"一整块大板的正常清洗不应耗尽一瓶氮气");
            Assert.That(blower.Tank, Is.LessThan(tank), "消耗氮气");
            Assert.That(day.PanelsClean, Is.EqualTo(1));
            hand.Trigger(0f);
            hand.Release(blower);
            yield return null;
            Assert.That(hand.Hand.selectActionTrigger, Is.EqualTo(previous), "放下后恢复原来的握持方式");
        }

        [UnityTest] public IEnumerator OneTankCleansTwoOfFourPanelsWithEvenSprayPasses()
        {
            var gun = day.Blower;
            Assert.That(day.Panels.Length, Is.EqualTo(4));
            var first = day.Panels[0].DustLayer.transform;
            PrepareToolOutside(gun, first.position - first.forward * 1.4f, first.forward, first.up);
            hand.Grab(gun);
            foreach (var panel in day.Panels)
            {
                if (gun.Tank <= 0) break;
                var layer = panel.DustLayer.transform;
                Vector3 Point(float x, float y) => layer.TransformPoint(x, y, 0) - layer.forward * 1.4f;
                hand.Trigger(0);
                hand.Aim(gun, Point(-.42f, -.42f), layer.forward, layer.up);
                for (int i = 0; i < 15; i++) yield return null;
                // 由下向上蛇形扫过七行，每行约一秒；移向下一块板时松开扳机。
                hand.Trigger(1);
                for (int row = 0; row < 14 && !panel.IsClean && gun.Tank > 0; row++)
                    for (int i = 0; i < 33 && !panel.IsClean && gun.Tank > 0; i++)
                    {
                        float x = Mathf.Lerp(-.42f, .42f, i / 32f) * (row % 2 == 0 ? 1 : -1);
                        hand.Aim(gun, Point(x, ((row % 7) - 3) * .14f), layer.forward, layer.up);
                        yield return null;
                    }
                Debug.Log($"N2 sweep {panel.name} clean={panel.Cleanliness:F3}, remaining={gun.Tank:F3}");
            }
            Assert.That(day.PanelsClean, Is.EqualTo(2));
            Assert.That(day.Panels[2].Cleanliness, Is.LessThan(.4f));
            Assert.That(gun.Tank, Is.Zero);
        }

        [UnityTest] public IEnumerator NitrogenStationRefillsAPartialTankOnlyWhenTheNozzleIsAtThePort()
        {
            var gun = day.Blower;
            var port = gun.FieldPort;
            Assert.That(port, Is.Not.Null);
            Assert.That(NitrogenBlower.FullTankSeconds, Is.InRange(9f * 1.6f, 9f * 2f));
            var point = port.position + port.forward * .12f;
            PrepareToolOutside(gun, point, -port.forward, Vector3.up);
            hand.Grab(gun);
            hand.Aim(gun, point, -port.forward, Vector3.up);
            hand.Trigger(1);
            for (int i = 0; i < 90; i++) yield return null;
            Assert.That(gun.Tank, Is.EqualTo(1 - 3f / NitrogenBlower.FullTankSeconds).Within(.008f));
            Assert.That(gun.Refilling, Is.False);
            hand.Aim(gun, point + port.forward * .6f, -port.forward, Vector3.up);
            for (int i = 0; i < 15; i++) yield return null;
            hand.Trigger(0);
            var before = gun.Tank;
            for (int i = 0; i < 12; i++) yield return null;
            Assert.That(gun.Tank, Is.EqualTo(before).Within(.0005f));
            hand.Aim(gun, point, -port.forward, Vector3.up);
            for (int i = 0; i < 45 && gun.Tank < 1; i++) yield return null;
            Assert.That(gun.Tank, Is.EqualTo(1));
            Assert.That(gun.Refilling, Is.False);
            hand.Trigger(1);
            for (int i = 0; i < 20; i++) yield return null;
            hand.Trigger(0); hand.Release(gun);
            var dock = Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None).Single(s => s.Tool == gun);
            Assert.That(gun.Tank, Is.LessThan(1));
            PreparationTestSteps.Connect(dock.Socket, gun.Grab);
            for (int i = 0; i < 15; i++) yield return null;
            Assert.That(gun.Docked, Is.True);
            Assert.That(gun.Tank, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator EmptyBlowerRefillsAtTheSolarStationAndWorksAgain()
        {
            var gun = day.Blower;
            var port = gun.FieldPort;
            var point = port.position + port.forward * .12f;
            PrepareToolOutside(gun,point,-port.forward,Vector3.up);
            hand.Grab(gun);
            hand.Aim(gun,point,-port.forward,Vector3.up);
            int warnings = 0;
            gun.Emptied += () => warnings++;
            Time.captureDeltaTime = .25f;
            hand.Trigger(1);
            for (int i=0;i<500 && gun.Tank>0;i++) yield return null;
            Assert.That(gun.Tank,Is.Zero);
            Assert.That(warnings,Is.EqualTo(1));
            yield return null;
            Assert.That(gun.Refilling || gun.Working,Is.False);
            Time.captureDeltaTime = 1f/30;
            yield return null;
            hand.Trigger(0);
            for(int i=0;i<60;i++)yield return null;
            Assert.That(gun.Refilling,Is.True);
            Assert.That(gun.Tank,Is.EqualTo(.5f).Within(.02f));
            for(int i=0;i<63;i++)yield return null;
            Assert.That(gun.Tank,Is.EqualTo(1));
            hand.Trigger(1);
            yield return null;yield return null;
            Assert.That(gun.Working && gun.Tank<1,Is.True);
        }

        [UnityTest] public IEnumerator PartlyBuriedDrillCanLiftReleaseAndResumeAtTheSameHole()
        {
            var drill = day.Drill;
            var site = day.Sites[0];
            PrepareToolOutside(drill, site.Surface + Vector3.up * .25f, Vector3.down, Vector3.forward);
            hand.Grab(drill);
            for (int i = 0; i < 50 && drill.Seated == null; i++) yield return null;
            Assert.That(drill.Seated, Is.SameAs(site));
            site.Advance(site.TargetDepth * .75f);
            yield return null;
            yield return null;
            Assert.That(drill.Muzzle.position.y, Is.LessThan(site.Surface.y - .15f));
            var original = hand.Hand.transform.position;
            hand.Hand.transform.position = original + Vector3.up * .23f;
            for (int i = 0; i < 20; i++) yield return null;
            var body = drill.GetComponent<Rigidbody>();
            Assert.That(drill.Seated, Is.Null, "小幅抬腕后不应再次吸入导向套");
            Assert.That(body.isKinematic, Is.False);
            Assert.That(drill.Muzzle.position.y, Is.GreaterThan(site.Surface.y + .1f));
            hand.Hand.transform.position = original;
            for (int i = 0; i < 50 && drill.Seated == null; i++) yield return null;
            Assert.That(drill.Seated, Is.SameAs(site));
            Assert.That(site.Progress, Is.EqualTo(.75f).Within(.01f));
            hand.Release(drill);
            Assert.That(drill.Seated, Is.Null);
            Assert.That(body.isKinematic, Is.False);
            Assert.That(body.position.y - site.Surface.y, Is.GreaterThan(-drill.Muzzle.localPosition.y));
            Assert.That(drill.Grab.trackPosition && drill.Grab.trackRotation, Is.True);
            yield return null;
            hand.Grab(drill);
            for (int i = 0; i < 50 && drill.Seated == null; i++) yield return null;
            Assert.That(drill.Seated, Is.SameAs(site));
            site.CompleteInstantly();
            for (int i = 0; i < 24; i++) yield return null;
            Assert.That(drill.Seated, Is.Null);
            Assert.That(drill.IsHeld && !body.isKinematic, Is.True);
            Assert.That(drill.Muzzle.position.y, Is.GreaterThan(site.Surface.y - .03f));
            Assert.That(Vector3.Distance(site.Core.transform.position, site.Surface), Is.LessThan(.85f));
        }

        [UnityTest] public IEnumerator DrillAtTheRightSpeedProducesACoreButFullThrottleJams()
        {
            var drill = day.Drill; var site = day.Sites[0];
            yield return null;
            PrepareToolOutside(drill, site.Surface + new Vector3(.6f, .3f, 0f), Vector3.down, Vector3.forward);
            hand.Grab(drill);
            yield return null;
            // 扳机原始值 → 去掉死区后的转速：raw = 0.08 + rpm × 0.92。
            float Raw(float rpm) => 0.08f + rpm * 0.92f;
            // 键鼠模拟器的情形：手腕拧得很歪、手也够不到地面（钻头离地约 30 cm、偏离中心 30 cm）。
            hand.Hand.transform.SetPositionAndRotation(site.Surface + new Vector3(0.3f, 1.3f, 0f), Quaternion.Euler(60f, 40f, 35f));
            for (float t = 0f; t < 2f && drill.Seated != site; t += Time.deltaTime) yield return null;
            if (drill.Seated != site) LogDrillCaptureState(drill, site);
            Assert.That(Vector3.Angle(drill.transform.up, Vector3.up), Is.LessThan(1f), "钻始终竖直，不随手腕歪斜");
            Assert.That(drill.Seated, Is.SameAs(site), "靠近定位环自动落进导向套");
            for (float t = 0; t < 25f && !site.Completed; t += Time.deltaTime)
            {
                hand.Trigger(Raw((site.Band.x + site.Band.y) * 0.5f));
                yield return null;
            }
            Assert.That(site.Completed, "合适转速下钻到目标深度：" + site.Depth);
            Assert.That(drill.Overheated, Is.False, "合适转速不会卡钻");
            for (float t = 0; t < 1f; t += Time.deltaTime) yield return null;
            Assert.That(site.Core.gameObject.activeInHierarchy, "岩芯从孔里顶出来");
            Assert.That(day.CoresDrilled, Is.EqualTo(1));

            var second = day.Sites[1];
            // 第二段独立验证过热规则，先在第二个孔位拿起工具，不能把埋入第一孔的钻杆横拖穿过月壤。
            hand.Release(drill);
            yield return null;
            PrepareToolOutside(drill, second.Surface + new Vector3(.3f, .3f, 0f), Vector3.down, Vector3.forward);
            hand.Grab(drill);
            for (float t = 0f; t < 2f && drill.Seated != second; t += Time.deltaTime) yield return null;
            Assert.That(drill.Seated, Is.SameAs(second));
            bool jammed = false; drill.Jammed += _ => jammed = true;
            for (float t = 0; t < 12f && !jammed; t += Time.deltaTime)
            {
                hand.Aim(drill, new Vector3(second.Surface.x, second.Bottom - 0.01f, second.Surface.z), Vector3.down, Vector3.forward);
                hand.Trigger(1f);
                yield return null;
            }
            Assert.That(jammed && drill.Overheated, "一直满转速会过热卡钻");
            hand.Trigger(0f);
            for (float t = 0; t < 6f && drill.Overheated; t += Time.deltaTime) yield return null;
            Assert.That(drill.Overheated, Is.False, "松开扳机冷却后恢复");
        }

        private void LogDrillCaptureState(CoreDrill drill, DrillSite site)
        {
            var body = drill.GetComponent<Rigidbody>();
            var grab = drill.Grab;
            var attach = grab.firstInteractorSelecting?.GetAttachTransform(grab);
            TestContext.WriteLine($"DRILL_CAPTURE site={site.Surface:F4}, tip={drill.Muzzle.position:F4}, body={body.position:F4}, "
                + $"hand={hand.Hand.transform.position:F4}, attach={(attach != null ? attach.position.ToString("F4") : "none")}, "
                + $"target={grab.GetTargetPose().position:F4}, selected={grab.isSelected}, kinematic={body.isKinematic}, "
                + $"tracking={grab.trackPosition}/{grab.trackRotation}, tilt={Vector3.Angle(drill.transform.up, Vector3.up):F3}");
            var bounds = drill.GetComponent<BoxCollider>().bounds;
            float radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude + .01f;
            float bottom = site.Surface.y + .04f + radius;
            float top = Mathf.Max(bottom, bounds.max.y - radius);
            var lower = new Vector3(bounds.center.x, bottom, bounds.center.z);
            var upper = new Vector3(bounds.center.x, top, bounds.center.z);
            var delta = Vector3.ProjectOnPlane(site.Surface - body.position, Vector3.up);
            string Names(Collider[] colliders) => string.Join(" | ", colliders.Where(c => c.attachedRigidbody != body)
                .Select(c => c.name + " [" + c.GetType().Name + "] bounds=" + c.bounds));
            TestContext.WriteLine($"DRILL_CAPTURE volume lower={lower:F4}, upper={upper:F4}, radius={radius:F4}, delta={delta:F4}");
            TestContext.WriteLine("DRILL_CAPTURE start overlaps: " + Names(Physics.OverlapCapsule(lower, upper, radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)));
            TestContext.WriteLine("DRILL_CAPTURE end overlaps: " + Names(Physics.OverlapCapsule(lower + delta, upper + delta, radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)));
            if (delta.sqrMagnitude > .000001f)
                TestContext.WriteLine("DRILL_CAPTURE sweep: " + string.Join(" | ", Physics.CapsuleCastAll(lower, upper, radius,
                    delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(h => h.collider.attachedRigidbody != body).Select(h => h.collider.name + " at " + h.distance.ToString("F4"))));
        }

        private void PrepareToolOutside(TriggerTool tool, Vector3 muzzlePosition, Vector3 direction, Vector3 up)
        {
            var grab = tool.Grab;
            if (grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            var rotation = Quaternion.LookRotation(direction, up) * Quaternion.Inverse(tool.Muzzle.localRotation);
            var muzzleOffset = Quaternion.Inverse(tool.transform.rotation) * (tool.Muzzle.position - tool.transform.position);
            var position = muzzlePosition - rotation * muzzleOffset;
            var body = tool.GetComponent<Rigidbody>();
            body.position = position; body.rotation = rotation;
            tool.transform.SetPositionAndRotation(position, rotation);
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
        }

        [UnityTest] public IEnumerator CoresInTheLabRackThenSleepLeadsToDayTwo()
        {
            for (float t = 0; t < 6f; t += Time.deltaTime) yield return null;
            day.Suit.Don();
            foreach (var panel in day.Panels) panel.CleanInstantly();
            foreach (var site in day.Sites) site.CompleteInstantly();
            for (float t = 0; t < 1f; t += Time.deltaTime) yield return null;
            Assert.That(day.WorkDone, Is.False);
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var slots = day.Rack.GetComponentsInChildren<XRSocketInteractor>();
            yield return PreparationTestSteps.ChamberDoor(true);
            for (int i = 0; i < day.Sites.Length; i++)
            {
                var core = day.Sites[i].Core;
                core.transform.position = slots[i].attachTransform.position;
                manager.SelectEnter((IXRSelectInteractor)slots[i], (IXRSelectInteractable)core.Grab);
                yield return null;
            }
            Assert.That(day.CoresStored, Is.EqualTo(2));
            Assert.That(day.CoresDelivered,Is.EqualTo(2));
            var prep=Object.FindAnyObjectByType<StationPreparation>();
            Assert.That(day.WorkDone, Is.False);
            var chip = PreparationTestSteps.CollectRock(prep);
            PreparationTestSteps.Connect(slots[2], chip.Grab);
            Assert.That(day.Rack.Stored, Is.EqualTo(3));
            Assert.That(prep.Research.Chamber.RockLoaded, Is.True);
            StringAssert.Contains("3/3", prep.Research.Chamber.ChamberReadout());
            prep.Research.Advance(30);
            Assert.That(prep.Research.Chamber.AnalysisCount, Is.Zero, "开门时不分析");
            var beforeRemoving=ShiftRecord.Count(day,prep);
            PreparationTestSteps.Disconnect(day.Sites[0].Core.Grab);
            Assert.That(day.CoresStored,Is.EqualTo(1));
            Assert.That(ShiftRecord.Count(day,prep),Is.EqualTo(beforeRemoving),"取出已交付的岩芯不应扣掉本班次积分。");
            PreparationTestSteps.Connect(slots[0],day.Sites[0].Core.Grab);
            Assert.That(ShiftRecord.Count(day,prep),Is.EqualTo(beforeRemoving),"同一岩芯反复插入不会增加积分。");
            yield return PreparationTestSteps.ChamberDoor(false);
            prep.Research.Advance(10);
            Assert.That(prep.Research.Chamber.Archive.RecordedSamples, Is.EqualTo(1));
            Assert.That(day.WorkDone, Is.True);
            prep.Research.Advance(10);
            yield return null;
            Assert.That(prep.Research.Chamber.AnalysisCount, Is.EqualTo(3));
            Assert.That(day.Current, Is.EqualTo(DayOneMission.Stage.Evening), "全部完成，收工");
            yield return Said("cup_d1_night", 40f);
            UsabilityTestSteps.ReturnSuit(day);
            Assert.That(day.Sleep(), "收工后可以睡觉");
            for (float t = 0; t < 12f && SceneManager.GetActiveScene().name != "11_LunarStation_LifeSupport"; t += Time.deltaTime) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("11_LunarStation_LifeSupport"), "醒来就是第二天的事故");
        }

        private void Move(Vector3 point)
        {
            var body = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().GetComponent<CharacterController>();
            var center = body.transform.TransformPoint(body.center);
            body.enabled = false; body.transform.position += new Vector3(point.x - center.x, 0f, point.z - center.z); body.enabled = true;
            Physics.SyncTransforms();
        }

        private IEnumerator Said(string id, float timeout)
        {
            for (float end = Time.time + timeout; Time.time < end && !day.Voice.History.Contains(id);) yield return null;
            Assert.That(day.Voice.History, Does.Contain(id), "应说出 " + id + "；已说：" + string.Join(", ", day.Voice.History));
        }
    }

    // 第二天（场景 11）：出口被钢梁堵住，用激光切割器沿切割线切断。
    public sealed class DayTwoCutterTests
    {
        private StationMissionSession session; private BeamBlockade blockade; private ToolHand hand; private float previousDelta;

        [UnitySetUp] public IEnumerator Load()
        {
            previousDelta = Time.captureDeltaTime; Time.captureDeltaTime = 1f / 30;
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            foreach (var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None)) simulator.gameObject.SetActive(false);
            yield return null;
            session = Object.FindAnyObjectByType<StationMissionSession>(); session.enabled = false;
            blockade = Object.FindAnyObjectByType<BeamBlockade>();
            Assert.That(blockade, Is.Not.Null, "请先执行 Lunar Escape → Install Day Two: Exit Beams and Laser Cutter");
            hand = new ToolHand();
            while (Time.time < 1.05f) yield return null;
        }

        [TearDown] public void Restore() { Time.captureDeltaTime = previousDelta; hand?.Dispose(); }

        [UnityTest] public IEnumerator DayTwoOpensWithItsTitle()
        {
            var fade = Object.FindAnyObjectByType<ScreenFade>();
            Assert.That(fade, Is.Not.Null);
            yield return null;
            Assert.That(fade.Busy, "开场显示“第二天”标题");
        }

        [UnityTest] public IEnumerator BeamsBlockTheExitUntilCutAlongTheirLines()
        {
            Assert.That(blockade.Beams.Length, Is.EqualTo(3));
            Assert.That(blockade.Cleared, Is.False);
            var doorway = blockade.transform.position;
            Assert.That(Physics.CheckCapsule(new Vector3(doorway.x, 0.35f, doorway.z), new Vector3(doorway.x, 1.6f, doorway.z), 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "钢梁堵住出口");

            var cutter = blockade.Cutter;
            yield return null;
            hand.Grab(cutter);
            yield return null;
            Assert.That(cutter.IsHeld, "从支架上取下切割器");
            hand.Trigger(0.75f);
            foreach (var beam in blockade.Beams)
                foreach (var line in beam.Cuts)
                {
                    // 光点贴近线（25 cm），沿线来回扫，直到切开；中途过热就松开冷却。
                    var facing = beam.transform.forward;
                    for (float t = 0, s = 0; t < 20f && !line.Severed; t += Time.deltaTime, s += Time.deltaTime)
                    {
                        if (cutter.Overheated) { hand.Trigger(0f); yield return null; continue; }
                        hand.Trigger(0.75f);
                        float k = Mathf.PingPong(s * 0.8f, 1f);
                        var point = Vector3.Lerp(line.WorldFrom, line.WorldTo, k);
                        hand.Aim(cutter, point + facing * 0.25f, -facing, Vector3.up);
                        yield return null;
                    }
                    Assert.That(line.Severed, beam.name + " " + line.name + " 进度 " + line.Progress);
                }
            hand.Trigger(0f);
            Assert.That(blockade.Cleared, "三根钢梁全部切落");
            for (float t = 0; t < 3f; t += Time.deltaTime) yield return null;
            Assert.That(blockade.Beams.All(b => b.transform.position.y < 1.4f || b.Dropped), "钢梁倒下");
        }

        [UnityTest] public IEnumerator FullPowerOnTheSteelOverheatsTheCutter()
        {
            var cutter = blockade.Cutter;
            yield return null;
            hand.Grab(cutter);
            yield return null;
            var beam = blockade.Beams[0];
            bool hot = false; cutter.OverheatedEvent += _ => hot = true;
            hand.Trigger(1f);
            // 打在梁中部（不在切割线上）：只冒火花不切，但照样发热。
            for (float t = 0; t < 8f && !hot; t += Time.deltaTime)
            {
                hand.Aim(cutter, beam.transform.position + beam.transform.forward * 0.25f, -beam.transform.forward, Vector3.up);
                yield return null;
            }
            Assert.That(hot && cutter.Overheated, "满功率几秒就过热");
            Assert.That(beam.Cuts.All(c => c.Progress == 0f), "打偏不算切");
        }
    }
}
