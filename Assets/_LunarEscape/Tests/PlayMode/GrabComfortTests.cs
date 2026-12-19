using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    // 远距离抓取的物体应被吸到手上，而不是悬停在射线命中处。
    public sealed class GrabComfortTests
    {
        [UnityTest] public IEnumerator FarGrabbedItemsSnapToTheHand()
        {
            foreach (string scene in new[] { "11_LunarStation_LifeSupport", "12_LunarStation_DayOne" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                yield return null;
                var hands = Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Assert.That(hands.Length, Is.GreaterThanOrEqualTo(2), "左右手都有 Near-Far 交互器");
                Assert.That(hands.All(h => h.farAttachMode == InteractorFarAttachMode.Near),
                    scene + ": 请执行 Lunar Escape → Install Grab Comfort: Items Snap To Hand (All Scenes)");
            }
        }

        [UnityTest] public IEnumerator WorkToolsReachTheHandFollowItAndFallAfterTheSecondGrip()
        {
            float previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            NearFarInteractor hand = null;
            try
            {
                yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
                foreach (var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None))
                    simulator.gameObject.SetActive(false);
                yield return null;
                yield return null;
                var origin = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
                var handObject = new GameObject("Work tool near-far test hand");
                handObject.transform.SetParent(origin.transform, false);
                hand = handObject.AddComponent<NearFarInteractor>();
                hand.enableNearCasting = false;
                hand.enableUIInteraction = false;
                // 工具本身也必须覆盖手柄默认的远端附着模式。
                hand.farAttachMode = InteractorFarAttachMode.Far;
                hand.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                hand.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
                var placement = handObject.AddComponent<RemoteSocketPlacement>();

                var holsters = Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None);
                Assert.That(holsters.Length, Is.EqualTo(4), "气闸存放两把切割器、一支氮气枪和一把取样钻");
                foreach (var holster in holsters)
                {
                    var tool = holster.Tool;
                    var grab = tool.Grab;
                    var body = tool.GetComponent<Rigidbody>();
                    Assert.That(holster.HasTool, Is.True, tool.name + " starts in its rack");
                    Assert.That(holster.Socket.showInteractableHoverMeshes, Is.False, tool.name);
                    var parts = tool.GetComponentsInChildren<MeshRenderer>(true)
                        .Where(r => r.GetComponent<TMPro.TMP_Text>() == null && r.GetComponentInParent<CockpitLamp>() == null)
                        .ToDictionary(r => r, r => (r.sharedMaterial, Tint(r)));
                    void CheckColours()
                    {
                        foreach(var part in parts)
                        {
                            Assert.That(part.Key.sharedMaterial,Is.SameAs(part.Value.Item1),tool.name+" "+part.Key.name);
                            Assert.That(Tint(part.Key),Is.EqualTo(part.Value.Item2),tool.name+" "+part.Key.name);
                        }
                    }
                    // 将真实工具和插座移到空旷处，独立验证射线抓取与释放重力。
                    holster.transform.position = new Vector3(100f, 4f, 100f);
                    for (int frame = 0; frame < 30; frame++) yield return null;
                    hand.transform.position = grab.attachTransform.position + Vector3.back * 2f;
                    hand.transform.rotation = Quaternion.LookRotation(grab.colliders[0].bounds.center - hand.transform.position);
                    Physics.SyncTransforms();
                    for (int frame = 0; frame < 4; frame++) yield return null;
                    Assert.That(hand.interactablesHovered.Contains(grab), Is.True, tool.name + " is reached by the far ray");
                    hand.activateInput.QueueManualState(true,1);
                    for(int frame=0;frame<24;frame++)yield return null;
                    Assert.That(hand.IsSelecting(grab) && placement.CarryingByTrigger,Is.True,tool.name+" trigger");
                    Assert.That(tool.Trigger,Is.Zero,tool.name+" must stay off during transport");
                    CheckColours();
                    hand.transform.LookAt(holster.Socket.attachTransform.position);
                    for(int frame=0;frame<5;frame++)yield return null;
                    Assert.That(placement.Target,Is.SameAs(holster.Socket));
                    hand.activateInput.QueueManualState(false,0);
                    for(int frame=0;frame<24;frame++)yield return null;
                    Assert.That(holster.HasTool,Is.True,tool.name+" rack");
                    CheckColours();
                    hand.transform.LookAt(grab.colliders[0].bounds.center);
                    for(int frame=0;frame<4;frame++)yield return null;

                    Grip(hand, true);
                    for (int frame = 0; frame < 30; frame++) yield return null;
                    Assert.That(hand.IsSelecting(grab), Is.True, tool.name + " is selected by the first grip press");
                    Assert.That(hand.selectActionTrigger, Is.EqualTo(XRBaseInputInteractor.InputTriggerType.Sticky));
                    Grip(hand, false);
                    for (int frame = 0; frame < 4; frame++) yield return null;
                    Assert.That(hand.IsSelecting(grab), Is.True, tool.name + " remains held after the first grip release");
                    Assert.That(holster.HasTool, Is.False);
                    Assert.That(hand.interactionAttachController.hasOffset, Is.False);
                    Assert.That(Vector3.Distance(grab.attachTransform.position, hand.transform.position), Is.LessThan(.025f), tool.name + " reaches the hand");

                    hand.transform.position += new Vector3(.6f, .15f, -.3f);
                    hand.transform.rotation *= Quaternion.Euler(0f, 25f, 0f);
                    for (int frame = 0; frame < 20; frame++) yield return null;
                    Assert.That(Vector3.Distance(grab.attachTransform.position, hand.transform.position), Is.LessThan(.025f), tool.name + " follows the hand");
                    // 取芯钻按既有设计保持竖直，仅跟随手柄的水平转向。
                    var expectedRotation = tool is CoreDrill
                        ? Quaternion.LookRotation(Vector3.ProjectOnPlane(hand.transform.forward, Vector3.up))
                        : hand.transform.rotation;
                    Assert.That(Quaternion.Angle(grab.attachTransform.rotation, expectedRotation), Is.LessThan(1f));

                    Grip(hand, true);
                    yield return null;
                    yield return null;
                    Grip(hand, false);
                    for (int frame = 0; frame < 4; frame++) yield return null;
                    Assert.That(grab.isSelected, Is.False, tool.name + " releases after the second grip");
                    CheckColours();
                    Assert.That(body.isKinematic, Is.False);
                    Assert.That(body.useGravity, Is.True);
                    Assert.That(hand.selectActionTrigger, Is.EqualTo(XRBaseInputInteractor.InputTriggerType.StateChange));
                    float releaseHeight = body.position.y;
                    for (int step = 0; step < 12; step++) yield return new WaitForFixedUpdate();
                    Assert.That(body.position.y, Is.LessThan(releaseHeight - .02f), tool.name + " falls instead of floating");
                    hand.transform.position += Vector3.right * 10f;
                }
            }
            finally
            {
                if (hand != null) Object.Destroy(hand.gameObject);
                Time.captureDeltaTime = previousDelta;
            }
        }

        private static Color Tint(Renderer part)
        {
            var block = new MaterialPropertyBlock();
            part.GetPropertyBlock(block);
            return block.HasColor("_BaseColor") ? block.GetColor("_BaseColor") : part.sharedMaterial.color;
        }

        private static void Grip(NearFarInteractor hand, bool pressed)
        {
            // StateChange 和 Sticky 除持续数值外还需要按下、松开帧边沿。
            hand.selectInput.QueueManualState(pressed, pressed ? 1f : 0f);
        }
    }
}
