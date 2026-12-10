using System.Collections;
using System.Collections.Generic;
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
    // 使用场景里的真实物品和 XRI 选择流程，检查手柄越墙后物体仍停留在墙前。
    public sealed class HeldItemCollisionTests
    {
        private float previousCapture, previousFixed;
        private GameObject wallObject, handObject;
        private XRRayInteractor hand;
        private XRInteractionManager manager;
        private BoxCollider wall;
        private readonly Vector3 start = new(500f, 4f, 500f);

        [SetUp] public void Timing()
        {
            previousCapture = Time.captureDeltaTime;
            previousFixed = Time.fixedDeltaTime;
            Time.captureDeltaTime = Time.fixedDeltaTime = .02f;
        }

        [TearDown] public void Cleanup()
        {
            Time.captureDeltaTime = previousCapture;
            Time.fixedDeltaTime = previousFixed;
            if (handObject != null) Object.Destroy(handObject);
            if (wallObject != null) Object.Destroy(wallObject);
        }

        [UnityTest] public IEnumerator DayOneItemsStopAtThinWallsAndFollowAgainWhenTheHandReturns()
        {
            yield return Prepare("12_LunarStation_DayOne");
            var items = Object.FindObjectsByType<TriggerTool>(FindObjectsSortMode.None)
                .GroupBy(t => t.GetType()).Select(g => g.First().Grab).ToList();
            items.Add(Object.FindAnyObjectByType<CrewHoop>().Ball);
            items.Add(Object.FindObjectsByType<CargoItem>(FindObjectsSortMode.None).First().Grab);
            Assert.That(items.Count, Is.EqualTo(5), "切割器、吹枪、取芯钻、篮球、物资均要接受墙面阻挡。");
            foreach (var grab in items) yield return PushThroughWallAndReturn(grab);
        }

        [UnityTest] public IEnumerator DayTwoRepairItemsAndFarGrabRespectWallCollision()
        {
            yield return Prepare("11_LunarStation_LifeSupport");
            var items = new List<XRGrabInteractable>
            {
                Object.FindAnyObjectByType<RepairTool>().Grab,
                Object.FindObjectsByType<AirlockFuse>(FindObjectsSortMode.None).First().Grab,
                Object.FindObjectsByType<LaserCutter>(FindObjectsSortMode.None).First().Grab
            };
            foreach (var grab in items) yield return PushThroughWallAndReturn(grab, true);
        }

        private IEnumerator Prepare(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            PreparationTestSteps.DisableSimulator();
            // 隔离碰撞区位于基地外，暂停篮球离开卧室后的自动回收。
            var hoop = Object.FindAnyObjectByType<CrewHoop>();
            if (hoop != null) hoop.enabled = false;
            yield return null;
            manager = Object.FindAnyObjectByType<XRInteractionManager>();
            handObject = new GameObject("Held item wall verification hand");
            hand = handObject.AddComponent<XRRayInteractor>();
            hand.interactionManager = manager;
            hand.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            hand.selectInput.manualPerformed = true;
            hand.selectInput.manualValue = 1f;
            hand.keepSelectedTargetValid = true;
            hand.useForceGrab = true;
            wallObject = new GameObject("Held item thin test wall");
            wallObject.transform.position = start + Vector3.right;
            wall = wallObject.AddComponent<BoxCollider>();
            wall.size = new Vector3(.04f, 8f, 8f);
            yield return null;
        }

        private IEnumerator PushThroughWallAndReturn(XRGrabInteractable grab, bool farGrab = false)
        {
            manager.CancelInteractableSelection((IXRSelectInteractable)grab);
            var body = grab.GetComponent<Rigidbody>();
            body.position = start;
            body.rotation = Quaternion.identity;
            grab.transform.SetPositionAndRotation(start, Quaternion.identity);
            grab.SetTargetPose(new Pose(start, Quaternion.identity));
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            var attach = grab.attachTransform != null ? grab.attachTransform : grab.transform;
            var rest = attach.position;
            hand.transform.SetPositionAndRotation(rest + (farGrab ? Vector3.right * 2f : Vector3.zero), Quaternion.identity);
            Physics.SyncTransforms();
            // 先让取消插座选择的 Late 阶段完成，再通过真实手部交互器拿起。
            yield return null;
            manager.SelectEnter((IXRSelectInteractor)hand, grab);
            Assert.That(hand.IsSelecting(grab), Is.True, grab.name);
            Assert.That(body.isKinematic, Is.False, grab.name + " must use physical hand tracking");
            if (!farGrab)
            {
                for (int step = 0; step < 30; step++) yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(attach.position, rest), Is.LessThan(.06f), grab.name + " reaches the hand in free space");
                // 控制器单帧移动两米，必须覆盖快速运动穿过薄墙的情况。
                hand.transform.position = rest + Vector3.right * 2f;
            }
            for (int step = 0; step < 90; step++)
            {
                yield return new WaitForFixedUpdate();
                AssertBeforeWall(grab);
            }
            Assert.That(grab.transform.position.x, Is.GreaterThan(start.x + .35f), grab.name + " actually travels to the wall");
            hand.transform.rotation = Quaternion.Euler(0f, 85f, 0f);
            hand.transform.position += Vector3.forward * .4f;
            for (int step = 0; step < 40; step++)
            {
                yield return new WaitForFixedUpdate();
                AssertBeforeWall(grab);
            }
            hand.transform.SetPositionAndRotation(rest, Quaternion.identity);
            for (int step = 0; step < 60; step++) yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Distance(attach.position, rest), Is.LessThan(.06f), grab.name + " follows again after retreating from the wall");
            manager.SelectExit((IXRSelectInteractor)hand, grab);
            yield return null;
            // 已完成的物件移开，避免影响下一个物件的接触。
            body.position = start + Vector3.back * 10f;
            grab.transform.position = body.position;
            grab.SetTargetPose(new Pose(body.position, body.rotation));
        }

        private void AssertBeforeWall(XRGrabInteractable grab)
        {
            foreach (var shape in grab.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger))
            {
                Assert.That(shape.bounds.max.x, Is.LessThan(wall.bounds.min.x + .025f),
                    grab.name + ": visible collider crossed the thin wall");
                if (Physics.ComputePenetration(shape, shape.transform.position, shape.transform.rotation,
                        wall, wall.transform.position, wall.transform.rotation, out _, out float depth))
                    Assert.That(depth, Is.LessThan(.025f), grab.name + ": deep penetration");
            }
            // 握把和钻机横把也是可见实体，不能只验证过小的碰撞盒。
            foreach (var part in grab.GetComponentsInChildren<MeshRenderer>()
                         .Where(r => r.name.Contains("Grip") || r.name == "T Handle"))
                Assert.That(part.bounds.max.x, Is.LessThan(wall.bounds.min.x + .025f),
                    grab.name + "/" + part.name + ": visible handle crossed the wall");
        }
    }
}
