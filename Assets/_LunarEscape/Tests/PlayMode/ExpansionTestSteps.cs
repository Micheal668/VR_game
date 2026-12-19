using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    internal static class ExpansionTestSteps
    {
        public static IEnumerator Wake(StationMissionSession session)
        {
            yield return null; // Let a pending retry reset the opening sequence.
            var story = session.GetComponent<StationExpansionMission>();
            for (int i = 0; i < 180 && !story.IntroComplete; i++) yield return null;
            Assert.That(story.IntroComplete, Is.True);
            Assert.That(session.Mission.Phase, Is.EqualTo(StationMissionPhase.Repair));
        }
        public static void Move(StationMissionSession session, Vector3 point)
        {
            var body = session.Exit.PlayerBody; var center = body.transform.TransformPoint(body.center);
            body.enabled = false; body.transform.position += new Vector3(point.x-center.x,0,point.z-center.z);
            body.enabled = true; Physics.SyncTransforms();
        }
        public static IEnumerator Solve(StationPatchPuzzle puzzle)
        {
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var hand = new GameObject("Circuit insertion test hand").AddComponent<PilotTestHand>(); hand.interactionLayers = -1;
            var choices = puzzle.Modules;
            foreach (var module in choices)
            {
                var grab = module.GetComponent<XRGrabInteractable>();
                var socket = puzzle.Sockets.Single(s => s.Identity == module.Identity).Socket;
                grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                hand.transform.SetPositionAndRotation(grab.transform.position,grab.transform.rotation); yield return null;
                manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)grab); yield return null; yield return null;
                hand.transform.position += socket.attachTransform.position - module.transform.position;
                for(int i=0;i<8;i++)yield return new WaitForFixedUpdate();
                manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
                for(int i=0;i<50&&!socket.IsSelecting(grab);i++)yield return new WaitForFixedUpdate();
                Assert.That(socket.IsSelecting(grab),Is.True,module.name);
            }
            Object.Destroy(hand.gameObject);
            Assert.That(puzzle.IsSolved,Is.True);
        }
        public static IEnumerator Power(StationMissionSession session)
        {
            var story = session.GetComponent<StationExpansionMission>();
            if (!story.Circuit.IsSolved) yield return Solve(story.Circuit);
            Object.FindAnyObjectByType<HabitatBreaker>().SwitchOn(); yield return null;
            Assert.That(Object.FindAnyObjectByType<HabitatBreaker>().IsOn,Is.True);
        }
        public static IEnumerator Breach(StationMissionSession session, int count = StationExpansionMission.RequiredHits)
        {
            var story = session.GetComponent<StationExpansionMission>();
            var hammer = story.Hammer;
            var grab = hammer.GetComponent<XRGrabInteractable>();
            var manager = Object.FindAnyObjectByType<XRInteractionManager>();
            var hand = new GameObject("Rescue hammer hand").AddComponent<PilotTestHand>();
            hand.interactionLayers = -1;
            var grip = grab.attachTransform;
            hand.transform.SetPositionAndRotation(grip.position,grip.rotation);
            yield return null;
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
            yield return new WaitForFixedUpdate();
            Assert.That(hammer.IsHeld,Is.True);
            Vector3 headFromGrip = Quaternion.Inverse(grip.rotation) * (hammer.Head.position - grip.position);
            var rotation = Quaternion.identity;
            // 先从托架水平抽出，再沿走廊携带。保持工具本身的碰撞和追踪设置。
            var start = hand.transform.position;
            for (int i=1;i<=16;i++)
            {
                hand.transform.position = start + Vector3.forward * (.035f*i);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(hammer.Head.position.z, Is.GreaterThan(start.z + .3f),"锤头应能轻松离开支架");
            foreach (var corner in new[]{new Vector3(-.46f,1.32f,1.65f), new Vector3(-7.5f,1.25f,1.87f)})
            {
                start = hand.transform.position;
                var angle = hand.transform.rotation;
                for (int i=1;i<=65;i++)
                {
                    hand.transform.SetPositionAndRotation(Vector3.Lerp(start,corner,i/65f),Quaternion.Slerp(angle,rotation,i/65f));
                    yield return new WaitForFixedUpdate();
                }
            }
            Move(session,new Vector3(-7.5f,0,1.81f));
            for (int n=0; n<count; n++)
            {
                var ready = new Vector3(-7.5f + .06f*n, 1.24f+.04f*n, 2.26f);
                hand.transform.SetPositionAndRotation(ready - rotation * headFromGrip,rotation);
                for (int frame=0; frame<25; ++frame) yield return new WaitForFixedUpdate();
                Assert.That(story.DoorHits,Is.EqualTo(n), "收锤时不应误触");
                for (int frame=1; frame<=9; ++frame)
                {
                    hand.transform.position = ready - rotation * headFromGrip + Vector3.forward * (.065f*frame);
                    yield return new WaitForFixedUpdate();
                }
                for (int frame=0; frame<17; ++frame) yield return new WaitForFixedUpdate();
                Assert.That(story.DoorHits,Is.EqualTo(n+1), $"每次挥动只能击中一次，锤头 {hammer.Head.position}");
                Assert.That(story.DoorUnlocked,Is.EqualTo(n+1==StationExpansionMission.RequiredHits));
                var marks = story.BedroomDoor.Find("Progressive door damage");
                Assert.That(marks.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(n+1));
            }
            manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
            Object.Destroy(hand.gameObject);
        }

        public static IEnumerator Rescue(StationMissionSession session)
        {
            var story = session.GetComponent<StationExpansionMission>();
            Move(session,new Vector3(-7.5f,0,1.7f)); session.Advance(2.01f);
            yield return Power(session);
            yield return Breach(session);
            Assert.That(story.DoorUnlocked,Is.True);
            session.Advance(25); yield return null;
            Assert.That(story.CommanderSuited,Is.True);
        }

        public static IEnumerator ClearExitPath()
        {
            var blockade = Object.FindAnyObjectByType<BeamBlockade>();
            if (blockade == null) yield break;
            blockade.ClearInstantly();
            // 切断后仍需让物理钢梁倒下，不能靠推进任务时钟跳过真实帧中的清障动画。
            for (int i = 0; i < 150 && blockade.Beams.Any(beam => !beam.PassageCleared); i++) yield return null;
            Assert.That(blockade.Cleared && blockade.Beams.All(beam => beam.PassageCleared), Is.True);
        }
    }
}
