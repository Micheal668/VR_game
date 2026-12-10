using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace LunarEscape.Tests
{
    public sealed class StationPlayerUpgradeTests
    {
        [UnityTest] public IEnumerator TrackedGripReachesBeyondOldArmLimitAndOnlyOneOutfitIsVisible()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            var day=Object.FindAnyObjectByType<DayOneMission>();
            var eye=Camera.main;
            var drivers=day.Player.GetComponentsInChildren<TrackedCrewSuit>(true);
            var active=drivers.Single(d=>d.name.Contains("Uniform"));
            var suit=drivers.Single(d=>d!=active);
            var background=InputSystem.settings.backgroundBehavior;var mode=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            var left=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            var right=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            var prev=Time.captureDeltaTime;Time.captureDeltaTime=1f/30;
            try
            {
                InputSystem.SetDeviceUsage(left,"LeftHand");InputSystem.SetDeviceUsage(right,"RightHand");
                var fade=Object.FindAnyObjectByType<ScreenFade>();
                for(int i=0;i<240 && (day.Current==DayOneMission.Stage.Waking || fade.CoverAlpha>.01f);i++)yield return null;
                var up=Vector3.up;var forward=Vector3.ProjectOnPlane(eye.transform.forward,up).normalized;
                var across=Vector3.Cross(up,forward);
                var leftTarget=eye.transform.position+forward*.88f-across*.28f-up*.25f;
                var rightTarget=eye.transform.position+forward*.46f+across*.17f-up*.21f;
                var frame=active.LeftController.parent;
                var leftLocal=frame.InverseTransformPoint(leftTarget);
                Set(left,Vector2.zero,leftLocal);Set(right,Vector2.zero,frame.InverseTransformPoint(rightTarget));
                for(int i=0;i<3;i++)yield return null;
                Assert.That(left.isTracked.isPressed && (left.trackingState.ReadValue() & 3)==3,Is.True,"Left Vive did not receive its grip pose");
                Assert.That(Vector3.Distance(active.LeftController.localPosition,leftLocal),Is.LessThan(.015f),"Left pose driver must receive the extended arm pose");
                Assert.That(active.LeftGrip.gameObject.activeInHierarchy,Is.True);
                Assert.That(suit.LeftGrip.gameObject.activeInHierarchy,Is.False);
                foreach(var d in drivers)
                    Assert.That(eye.cullingMask & 1<<d.Suit.Body.gameObject.layer,Is.Zero,"向下看时，不能看到未做腿部追踪的身躯。");
                foreach(var pair in new[]{(active.LeftGrip,active.LeftController),(active.RightGrip,active.RightController)})
                {
                    Vector3 center=pair.Item1.TransformPoint(Vector3.forward*.056f);
                    Assert.That(Vector3.Distance(center,pair.Item2.position),Is.LessThan(.003f));
                    var mesh=pair.Item1.Find("Hand and fingers").GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.vertexCount,Is.GreaterThan(150));
                    Assert.That(mesh.bounds.size.z,Is.InRange(.10f,.27f));
                }
                // Photograph the actual player's view with both hands raised and turned inward.
                // The straight-arm reach above is a separate check and is kept at full extension.
                var body=day.Player;body.enabled=false;
                body.transform.position+=new Vector3(-7.6f-eye.transform.position.x,0,1.7f-eye.transform.position.z);
                body.enabled=true;
                var origin=body.GetComponent<Unity.XR.CoreUtils.XROrigin>();
                origin.MatchOriginUpCameraForward(up,Vector3.right);
                for(int i=0;i<3;i++)yield return null;
                forward=Vector3.ProjectOnPlane(eye.transform.forward,up).normalized;across=Vector3.Cross(up,forward);
                foreach(int side in new[]{-1,1})
                {
                    var point=eye.transform.position+forward*(side<0?.46f:.41f)+across*side*.20f-up*.115f;
                    var rotation=Quaternion.LookRotation(forward*.30f-across*side*.73f+up*.46f,up);
                    Set(side<0?left:right,Vector2.zero,frame.InverseTransformPoint(point),Quaternion.Inverse(frame.rotation)*rotation);
                }
                for(int i=0;i<5;i++)yield return null;
                var forearm=active.LeftGrip.Find("Forearm sleeve");var upper=active.LeftGrip.Find("Upper sleeve");
                Assert.That(Vector3.Distance(forearm.TransformPoint(Vector3.forward),upper.position),Is.LessThan(.015f));
                Assert.That(Vector3.Distance(upper.TransformPoint(Vector3.forward),active.Suit.Bones[3].position),Is.LessThan(.015f));
                Capture(eye,"player-hands");
                day.Suit.Don();active.SendMessage("LateUpdate");suit.SendMessage("LateUpdate");
                Assert.That(suit.LeftGrip.gameObject.activeInHierarchy,Is.True);
                Assert.That(active.LeftGrip.gameObject.activeInHierarchy,Is.False);
                // Allow the visor to display the next task after the completed suit change.
                for(int i=0;i<16;i++)yield return null;
                Assert.That(day.Guidance().key, Is.Not.EqualTo("guide.suit"));
                Capture(eye,"player-eva-hands");
            }
            finally{Time.captureDeltaTime=prev;InputSystem.RemoveDevice(left);InputSystem.RemoveDevice(right);
                InputSystem.settings.backgroundBehavior=background;InputSystem.settings.editorInputBehaviorInPlayMode=mode;}
        }
        [UnityTest] public IEnumerator BothShiftsKeepCargoReadoutsOnTheirCasesAndShareTheOpenWaistPouch()
        {
            string meshName=null;
            foreach(var scene in new[]{"12_LunarStation_DayOne","11_LunarStation_LifeSupport"})
            {
                yield return SceneManager.LoadSceneAsync(scene);PreparationTestSteps.DisableSimulator();yield return null;
                var preparation=Object.FindAnyObjectByType<StationPreparation>();
                var item=preparation.Cargo.First(c=>c.Item.Kind==CargoKind.Battery && c.gameObject.activeInHierarchy);
                var label=item.Readout.transform;
                Assert.That(label.parent.name, Is.EqualTo("Identification plate"));
                var front=label.parent.Find("Instrument bezel").GetComponent<Renderer>();
                Assert.That(Vector3.Distance(front.bounds.ClosestPoint(label.position),label.position),Is.LessThan(.01f));
                var local=Quaternion.Inverse(item.transform.rotation)*label.rotation;
                Camera.main.transform.Rotate(0,100,0);
                yield return null;yield return null;
                Assert.That(Quaternion.Angle(local,Quaternion.Inverse(item.transform.rotation)*label.rotation),Is.LessThan(.03f));
                var shell=Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Single(m=>m.name=="Soft canvas shell");
                Assert.That(shell.sharedMesh.vertexCount,Is.GreaterThan(150));Assert.That(shell.GetComponent<Collider>(),Is.Null);
                if(meshName!=null)Assert.That(shell.sharedMesh.name,Is.EqualTo(meshName));meshName=shell.sharedMesh.name;
            }
        }
        [UnityTest] public IEnumerator StationaryCommanderChecksHisWristTerminalAndStopsWhenHeWalks()
        {
            float previous=Time.captureDeltaTime;Time.captureDeltaTime=1f/30;
            try
            {
                yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
                PreparationTestSteps.DisableSimulator();yield return null;
                var duty=Object.FindAnyObjectByType<CommanderStationDuty>();
                var uniform=duty.GetComponentsInChildren<CrewSuitRig>(true).Single(r=>r.ImportedSkeleton);
                var wrist=uniform.Bones[5];var rest=wrist.position;
                for(int i=0;i<230 && duty.InspectWeight<.9f;i++)yield return null;
                Assert.That(duty.InspectWeight,Is.GreaterThanOrEqualTo(.9f));
                Assert.That(duty.Terminal.gameObject.activeInHierarchy,Is.True);
                Assert.That(Vector3.Distance(rest,wrist.position),Is.GreaterThan(.12f));
                Assert.That(Vector3.Distance(duty.Terminal.position,wrist.position),Is.LessThan(.13f));
                for(int i=0;i<6;i++){duty.transform.position+=duty.transform.forward*.045f;yield return null;}
                Assert.That(duty.InspectWeight,Is.Zero);
                Assert.That(duty.Terminal.gameObject.activeSelf,Is.False);
            }finally{Time.captureDeltaTime=previous;}
        }

        [UnityTest] public IEnumerator RightPadTurnsWithoutStrafingAndLeftPadStillWalks()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");PreparationTestSteps.DisableSimulator();
            var day=Object.FindAnyObjectByType<DayOneMission>();var eye=Camera.main;
            var move=day.Player.GetComponentInChildren<ContinuousMoveProvider>(true);
            var turn=day.Player.GetComponentInChildren<ContinuousTurnProvider>(true);
            Assert.That(move.rightHandMoveInput.inputSourceMode,Is.EqualTo(XRInputValueReader.InputSourceMode.Unused));
            Assert.That(turn.leftHandTurnInput.inputSourceMode,Is.EqualTo(XRInputValueReader.InputSourceMode.Unused));
            Assert.That(turn.isActiveAndEnabled,Is.True);Assert.That(move.moveSpeed,Is.GreaterThan(2.5f));
            var initial=day.Player.transform.rotation;
            var prev=Time.captureDeltaTime;Time.captureDeltaTime=1f/60;
            var background=InputSystem.settings.backgroundBehavior;var mode=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            var right=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();var left=InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            try{
                InputSystem.SetDeviceUsage(right,"RightHand");InputSystem.SetDeviceUsage(left,"LeftHand");yield return null;
                Set(right,Vector2.right);var start=eye.transform.position;
                for(int i=0;i<15;i++)yield return null;
                Assert.That(Quaternion.Angle(initial,day.Player.transform.rotation),Is.InRange(6f,24f));
                Assert.That(Vector3.ProjectOnPlane(eye.transform.position-start,Vector3.up).magnitude,Is.LessThan(.03f));
                Set(right,Vector2.zero);Set(left,Vector2.up);
                Assert.That(move.leftHandMoveInput.ReadValue().y,Is.GreaterThan(.9f));
                Assert.That(turn.rightHandTurnInput.ReadValue().sqrMagnitude,Is.LessThan(.001f));
            }finally{InputSystem.RemoveDevice(left);InputSystem.RemoveDevice(right);Time.captureDeltaTime=prev;InputSystem.settings.backgroundBehavior=background;InputSystem.settings.editorInputBehaviorInPlayMode=mode;}
        }
        static void Set(HTCViveControllerProfile.ViveController device,Vector2 axis,Vector3 position=default,Quaternion? rotation=null)
        {
            using(StateEvent.From(device,out var state))
            {
                device.trackpad.WriteValueIntoEvent(axis,state);device.trackpadClicked.WriteValueIntoEvent(1f,state);
                device.trackpadTouched.WriteValueIntoEvent(1f,state);device.trackingState.WriteValueIntoEvent(3,state);
                device.devicePosition.WriteValueIntoEvent(position,state);device.pointerPosition.WriteValueIntoEvent(position,state);
                device.deviceRotation.WriteValueIntoEvent(rotation??Quaternion.identity,state);device.pointerRotation.WriteValueIntoEvent(rotation??Quaternion.identity,state);
                device.isTracked.WriteValueIntoEvent(1f,state);InputSystem.QueueEvent(state);
            }
            InputSystem.Update();
        }
        static void Capture(Camera camera,string name)
        {
            var target=RenderTexture.GetTemporary(1024,768,24);var previous=RenderTexture.active;var pixels=new Texture2D(1024,768,TextureFormat.RGB24,false);
            try{
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=target});
                RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,1024,768),0,0);pixels.Apply();
                Directory.CreateDirectory("Logs/Dec9/player");
                File.WriteAllBytes("Logs/Dec9/player/"+name+".png",pixels.EncodeToPNG());
            }finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);Object.Destroy(pixels);}
        }
    }
}
