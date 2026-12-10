using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LunarEscape.Tests
{
    public sealed class ArtemisHeadsetClearanceTests
    {
        private ArtemisPrologue prologue;
        private ArtemisViewRig rig;
        private XRHMD headset;
        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private readonly Vector3 initial = new(.8f, 1.72f, -.6f);

        [UnitySetUp] public IEnumerator Load()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            prologue.Timeline.enabled = false;
            prologue.Timeline.Evaluate(LaunchCinematic.OrbitStartTime + 2);
            rig = Object.FindAnyObjectByType<ArtemisViewRig>();
            headset = InputSystem.AddDevice<XRHMD>();
        }

        [TearDown] public void Cleanup()
        {
            if (headset != null && headset.added) InputSystem.RemoveDevice(headset);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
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

        private Vector3 EyeOffset => rig.transform.InverseTransformPoint(rig.Eye.transform.position);

        [UnityTest] public IEnumerator EnteringCabinRecentersRoomDisplacementButKeepsHeadRotation()
        {
            Pose(initial, Quaternion.identity);
            yield return null;
            prologue.Timeline.Evaluate(1); yield return null;
            var moved = initial + new Vector3(1.2f, -.35f, -.8f);
            var looking = Quaternion.Euler(7, 32, -3);
            Pose(moved, looking);
            yield return null;
            prologue.Timeline.Evaluate(LaunchCinematic.OrbitStartTime);
            yield return null;
            Assert.That(EyeOffset.magnitude, Is.LessThan(.02f), "外景中移动的房间距离不能带入座舱。");
            Assert.That(Quaternion.Angle(Quaternion.Inverse(rig.transform.rotation) * rig.Eye.transform.rotation, looking), Is.LessThan(.2f));
            var lean = new Vector3(.05f, -.04f, .03f);
            Pose(moved + lean, looking);
            yield return null;
            Assert.That(Vector3.Distance(EyeOffset, lean), Is.LessThan(.02f), "重新定位后仍保留自然头部平移。");
            Assert.That(rig.HeadBoundaryFade, Is.Zero);
        }

        [UnityTest] public IEnumerator IncompleteTrackingCannotCalibrateAndRecoveryDoesNotJumpIntoSeat()
        {
            prologue.SelectView(true);
            Pose(Vector3.zero, Quaternion.identity, 2);
            yield return null;
            Assert.That(rig.HeadBoundaryFade, Is.EqualTo(1), "仅旋转有效时不能用零位置建立座舱参考。");
            Pose(initial, Quaternion.identity);
            yield return null;
            Assert.That(EyeOffset.magnitude, Is.LessThan(.02f));
            Pose(initial, Quaternion.identity, 0);
            yield return null;
            Pose(initial + new Vector3(2, .4f, -1), Quaternion.Euler(0, 18, 0));
            yield return null;
            Assert.That(EyeOffset.magnitude, Is.LessThan(.02f), "追踪恢复后的原点变化必须重新对齐座位。");
            Assert.That(rig.HeadBoundaryFade, Is.Zero);
        }

        [UnityTest] public IEnumerator ExcessPositionIsRemovedAtFinalPoseButOrientationAndFadeAreKept()
        {
            Pose(initial, Quaternion.identity);
            yield return null;
            var overlay = rig.Eye.GetComponentsInChildren<Image>().Single(image => image.name == "Fade to lunar orbit");
            Pose(initial + new Vector3(2, -.8f, 1), Quaternion.Euler(0, 65, 0));
            rig.SendMessage("BeforeRender", SendMessageOptions.RequireReceiver);
            Assert.That(EyeOffset.magnitude, Is.InRange(.095f, .105f));
            Assert.That(Quaternion.Angle(rig.transform.rotation * Quaternion.Euler(0, 65, 0), rig.Eye.transform.rotation), Is.LessThan(.2f));
            rig.SetSceneFade(overlay, new Color(0, 0, 0, .4f));
            rig.SendMessage("BeforeRender", SendMessageOptions.RequireReceiver);
            Assert.That(overlay.color.a, Is.EqualTo(.4f).Within(.001f));
            var seat = prologue.Timeline.Actors[2].Seated;
            foreach (string part in new[] { "First-person lap", "Suit Body", "Helmet" })
                Assert.That(seat.Find(part).GetComponent<Renderer>().enabled, Is.False);
        }

        [UnityTest] public IEnumerator SeatedEyeHasStereoClearanceAndTheClosedPressureShellSurroundsTheRearAndSides()
        {
            var film=prologue.Timeline;film.Evaluate(LaunchCinematic.IgnitionTime);
            Pose(new Vector3(1,.83f,-1),Quaternion.identity);yield return null;
            var model=film.Rocket.CabinModel;
            var seats=new System.Collections.Generic.List<Collider>();
            var shell=new System.Collections.Generic.List<Collider>();
            var temporary=new System.Collections.Generic.List<Collider>();
            void Include(MeshFilter f,System.Collections.Generic.List<Collider> destination)
            {
                Assert.That(f.GetComponent<Renderer>().enabled,Is.True,f.name);
                var c=f.gameObject.AddComponent<MeshCollider>();c.sharedMesh=f.sharedMesh;
                destination.Add(c);temporary.Add(c);
            }
            try
            {
                foreach(var f in model.GetComponentsInChildren<MeshFilter>())
                {
                    if(f.name.StartsWith("Seat 2 "))Include(f,seats);
                    if(f.name=="Bell pressure shell"||f.name.StartsWith("Window ")&&f.name.EndsWith("pressure glass"))Include(f,shell);
                }
                Include(film.Rocket.HatchDoor.GetComponent<MeshFilter>(),shell);
                Assert.That(shell.Count,Is.EqualTo(6));Assert.That(seats.Count,Is.GreaterThan(6));
                Physics.SyncTransforms();
                var eye=film.Rocket.Seat;
                // 10 cm lean, 38 mm eye offset and 90 mm for a wide-field near-plane corner.
                var inside=Physics.OverlapSphere(eye.position,.228f,~0,QueryTriggerInteraction.Ignore);
                Assert.That(inside.Any(c=>seats.Contains(c)),Is.False,"A real near plane must clear the central back, headrest and harness during a rearward turn.");
                foreach(float pitch in new[]{-24f,0f,24f})
                    for(int yaw=1;yaw<360;yaw+=15)
                    {
                        var ray=new Ray(eye.position,eye.rotation*Quaternion.Euler(pitch,yaw,0)*Vector3.forward);
                        Assert.That(shell.Any(c=>c.Raycast(ray,out _,4)),Is.True,"Unsealed sight line at pitch "+pitch+" yaw "+yaw);
                    }
                foreach(float yaw in new[]{-95f,95f,179f})
                {
                    var q=Quaternion.Euler(-4,yaw,2);Pose(new Vector3(1.0f,.84f,-1.23f),q);yield return null;
                    rig.SendMessage("BeforeRender",SendMessageOptions.RequireReceiver);
                    Assert.That(Quaternion.Angle(rig.Eye.transform.rotation,rig.transform.rotation*q),Is.LessThan(.25f));
                    Assert.That(EyeOffset.magnitude,Is.LessThan(.105f));Assert.That(rig.HeadBoundaryFade,Is.Zero);
                }
            }
            finally {foreach(var c in temporary)Object.Destroy(c);}
        }

        [UnityTest] public IEnumerator BoardingAndTransferKeepOnePlayerCameraRegardlessOfStartingHeight()
        {
            var film=prologue.Timeline;
            var start=new Vector3(-2,2.14f,1.56f);
            Pose(start,Quaternion.identity);yield return null;
            foreach(float t in new[]{.2f,10f,16.3f,18.3f,20.4f,23.5f,LaunchCinematic.BoosterReleaseTime,
                LaunchCinematic.OrbitStartTime,LaunchCinematic.TranspositionTurnTime,LaunchCinematic.ArrivalShotStart+2,LaunchCinematic.EndTime-.5f})
            {
                film.Evaluate(t);prologue.SelectView(false);yield return null;
                var q=Quaternion.Euler(5,178,0);
                Pose(start+new Vector3(0,-1.17f,-.5f),q);yield return null;
                rig.SendMessage("BeforeRender",SendMessageOptions.RequireReceiver);
                var screens=Camera.allCameras.Where(c=>c.gameObject.scene==prologue.gameObject.scene && c.targetTexture==null).ToArray();
                Assert.That(screens,Is.EquivalentTo(new[]{rig.Eye}));
                Assert.That(Camera.main,Is.SameAs(rig.Eye));
                Assert.That(prologue.Mount,Is.SameAs(film.CrewView));
                Assert.That(Vector3.Distance(rig.Eye.transform.position,film.CrewView.position),
                    Is.LessThan(film.Actors[2].Boarded?.12f:.012f),"Tracked room height or a spectator position leaked into the eye at "+t);
                Assert.That(Quaternion.Angle(rig.transform.rotation*q,rig.Eye.transform.rotation),Is.LessThan(.25f));
                Assert.That(film.Actors[2].GetComponent<CrewSuitRig>().Helmet.enabled,Is.False);
            }
        }
        [UnityTest] public IEnumerator LanderCockpitAlsoRecentersAfterAnExteriorRoomMovement()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisLanding.SceneName);
            yield return null;
            rig = Object.FindAnyObjectByType<ArtemisViewRig>();
            var pilot = Object.FindAnyObjectByType<ArtemisLandingPilot>();
            Pose(initial, Quaternion.identity);
            yield return null;
            var seated = initial + new Vector3(-1.4f, -.5f, .7f);
            Pose(seated, Quaternion.Euler(0, 26, 0));
            yield return null;
            pilot.SetCockpit(true);
            yield return null;
            Assert.That(EyeOffset.magnitude, Is.LessThan(.02f));
            Assert.That(rig.HeadBoundaryFade, Is.Zero);
            Pose(seated + new Vector3(0, .08f, .1f), Quaternion.Euler(-9, 20, 0));
            yield return null;
            Assert.That(Vector3.Distance(EyeOffset, new Vector3(0, .08f, .1f)), Is.LessThan(.02f));
        }
    }
}
