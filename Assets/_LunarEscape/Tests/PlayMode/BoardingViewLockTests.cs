using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace LunarEscape.Tests
{
    public sealed class BoardingViewLockTests
    {
        private ArtemisPrologue prologue;
        private ArtemisViewRig rig;
        private XRHMD headset;
        private Keyboard keyboard;
        private HTCViveControllerProfile.ViveController wand;
        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private readonly Vector3 roomOrigin = new(.8f, 1.72f, -.6f);

        [UnitySetUp] public IEnumerator Load()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            rig = Object.FindAnyObjectByType<ArtemisViewRig>();
            prologue.Timeline.enabled = false;
            prologue.Timeline.Evaluate(1f);
            prologue.SelectView(true);
            yield return null;
        }

        [TearDown] public void Cleanup()
        {
            if (wand != null && wand.added) InputSystem.RemoveDevice(wand);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (headset != null && headset.added) InputSystem.RemoveDevice(headset);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            LocalizationService.CarriedLanguage = null;
        }

        [UnityTest] public IEnumerator TheCrewEyeCanTurnAcrossTheEntireOpeningWhileTranslationStaysInsideTheSeat()
        {
            headset = InputSystem.AddDevice<XRHMD>();
            keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            wand = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            InputSystem.SetDeviceUsage(wand, "RightHand");
            Pose(roomOrigin, Quaternion.identity);
            yield return null;
            foreach (var seconds in new[] { 1f, 16f, 24f, LaunchCinematic.IgnitionTime + 2,
                LaunchCinematic.OrbitStartTime, LaunchCinematic.ArrivalShotStart + 4, LaunchCinematic.EndTime - 1 })
            {
                prologue.Timeline.Evaluate(seconds);
                yield return null;
                var turn = Quaternion.Euler(-15, 70, 4);
                Pose(roomOrigin + Vector3.right * 2, turn);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.Space));
                InputSystem.Update();
                yield return null;
                rig.SendMessage("BeforeRender", SendMessageOptions.RequireReceiver);
                Assert.That(prologue.CrewPerspective, Is.True);
                Assert.That(prologue.Mount, Is.SameAs(prologue.Timeline.CrewView));
                Assert.That(Vector3.Distance(rig.transform.position, rig.Eye.transform.position), Is.LessThan(.12f));
                Assert.That(Quaternion.Angle(rig.transform.rotation * turn, rig.Eye.transform.rotation), Is.LessThan(.2f));
                var actor = prologue.Timeline.Actors[2];
                Assert.That(actor.GetComponent<CrewSuitRig>().Body.enabled, Is.False);
                Assert.That(actor.Seated.Find("First-person lap").GetComponent<Renderer>().enabled, Is.False);
                Trigger(true);
                yield return null;
                Assert.That(prologue.CrewPerspective, Is.False);
                Assert.That(prologue.Mount, Is.SameAs(prologue.Timeline.InArrivalShot ?
                    prologue.Timeline.ArrivalShot.Observer : prologue.Timeline.RocketView));
                Assert.That(Vector3.Distance(rig.Eye.transform.position, prologue.Mount.position), Is.LessThan(.012f));
                Trigger(false);
                Trigger(true);
                Trigger(false);
                Assert.That(prologue.CrewPerspective, Is.True);
                Pose(roomOrigin, Quaternion.identity);
                yield return null;
            }
        }

        [UnityTest] public IEnumerator DesktopArrowsTurnTheEyeWithoutMovingItsAnchor()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            var film = prologue.Timeline;
            film.Evaluate(LaunchCinematic.OrbitStartTime);
            yield return null;
            var before = rig.Eye.transform.rotation;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.RightArrow));
            InputSystem.Update();
            for (float t = 0; t < .35f; t += Time.unscaledDeltaTime) yield return null;
            Assert.That(Quaternion.Angle(before, rig.Eye.transform.rotation), Is.GreaterThan(10f));
            Assert.That(Vector3.Distance(rig.Eye.transform.position, film.CrewView.position), Is.LessThan(.01f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
            InputSystem.Update();
            yield return null;
            Assert.That(prologue.CrewPerspective, Is.False);
            Assert.That(Vector3.Distance(rig.Eye.transform.position, film.RocketView.position), Is.LessThan(.01f));
            Assert.That(Quaternion.Angle(rig.Eye.transform.rotation, film.RocketView.rotation), Is.LessThan(.1f));
        }

        [UnityTest] public IEnumerator SeatedCrewScanThePanelWithoutLiftingOutOfTheirSeats()
        {
            var film = prologue.Timeline;
            film.Evaluate(LaunchCinematic.IgnitionTime);
            var helmets = new[] { film.Actors[0].Seated.Find("Helmet"), film.Actors[1].Seated.Find("Helmet") };
            var rotations = new[] { helmets[0].localRotation, helmets[1].localRotation };
            var centers = new Vector3[2];
            for (int i = 0; i < 2; i++)
                centers[i] = helmets[i].parent.InverseTransformPoint(helmets[i].GetComponent<Renderer>().bounds.center);
            film.Evaluate(LaunchCinematic.IgnitionTime + 5);
            for (int i = 0; i < 2; i++)
            {
                Assert.That(Quaternion.Angle(rotations[i], helmets[i].localRotation), Is.InRange(1f, 22f));
                Assert.That(Vector3.Distance(centers[i], helmets[i].parent.InverseTransformPoint(
                    helmets[i].GetComponent<Renderer>().bounds.center)), Is.LessThan(.015f));
            }
            yield return null;
        }
        [UnityTest] public IEnumerator CaptureTurningInsideTheCrewModule()
        {
            string folder = System.IO.Path.GetFullPath("Logs/FlightDec9");
            System.IO.Directory.CreateDirectory(folder);
            headset = InputSystem.AddDevice<XRHMD>();
            Pose(roomOrigin, Quaternion.identity);
            yield return null;
            prologue.Timeline.Evaluate(LaunchCinematic.IgnitionTime + 10);
            var target = RenderTexture.GetTemporary(1000, 680, 24);
            var image = new Texture2D(1000, 680, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                foreach (var sample in new[] { ("panel", Quaternion.Euler(-12, 0, 0)),
                    ("monitor", Quaternion.Euler(4, 44, 0)), ("crew", Quaternion.Euler(8, -64, 0)), ("left", Quaternion.Euler(0,-95,0)), ("right", Quaternion.Euler(0,95,0)), ("rear", Quaternion.Euler(0,179,0)) })
                {
                    Pose(roomOrigin, sample.Item2);
                    yield return null;
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(prologue.Eye,
                        new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    image.Apply();
                    PreviewEvidence.Write(System.IO.Path.Combine(folder, sample.Item1 + ".png"), image.EncodeToPNG());
                }
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Object.Destroy(image); }
        }

        private void Trigger(bool down)
        {
            using (StateEvent.From(wand, out var state))
            {
                wand.triggerPressed.WriteValueIntoEvent(down ? 1f : 0f, state);
                wand.trigger.WriteValueIntoEvent(down ? 1f : 0f, state);
                InputSystem.QueueEvent(state);
            }
            InputSystem.Update();
        }

        private void Pose(Vector3 position, Quaternion rotation, int trackingState = 3)
        {
            using (StateEvent.From(headset, out var state))
            {
                headset.centerEyePosition.WriteValueIntoEvent(position, state);
                headset.devicePosition.WriteValueIntoEvent(position, state);
                headset.centerEyeRotation.WriteValueIntoEvent(rotation, state);
                headset.deviceRotation.WriteValueIntoEvent(rotation, state);
                headset.isTracked.WriteValueIntoEvent(trackingState == 0 ? 0f : 1f, state);
                headset.trackingState.WriteValueIntoEvent(trackingState, state);
                InputSystem.QueueEvent(state);
            }
            InputSystem.Update();
        }
    }
}
