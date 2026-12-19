using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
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
                    var shoulder=active.Suit.Bones[pair.Item1==active.LeftGrip?3:6];
                    Assert.That(Vector3.Distance(center,pair.Item2.position),Is.LessThan(.003f),
                        $"{pair.Item1.name} reach={Vector3.Distance(shoulder.position,pair.Item2.position)} heightScale={active.AvatarScale} eye={eye.transform.position} controller={pair.Item2.position} shoulder={shoulder.position}");
                    var mesh=pair.Item1.Find("Hand and fingers").GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.vertexCount,Is.GreaterThan(150));
                    Assert.That(mesh.bounds.size.z,Is.InRange(.10f,.27f));
                    var cuff = mesh.vertices.Where(v => v.z < 0f).ToArray();
                    Assert.That(cuff.Length, Is.GreaterThanOrEqualTo(6));
                    foreach (var point in cuff)
                    {
                        Assert.That(point.z, Is.InRange(-.020f, -.005f), "网格边缘应收进袖口而非露出衬衫碎片");
                        Assert.That(new Vector2(point.x / .034f, point.y / .027f).magnitude, Is.LessThan(1f));
                    }
                    var skin=pair.Item1.Find("Hand and fingers").GetComponent<Renderer>().sharedMaterial;
                    Assert.That(skin.shader.isSupported,Is.True);
                    Assert.That(skin.shader.name,Is.EqualTo("Universal Render Pipeline/Lit"));
                    Assert.That(skin.color.r,Is.GreaterThan(skin.color.b));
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
                var hmd=InputSystem.AddDevice<XRHMD>();
                try
                {
                    var localEye=eye.transform.localPosition;
                    var rotation=eye.transform.localRotation;
                    void Head(bool tracked)
                    {
                        using(var state=StateEvent.From(hmd,out var input))
                        {
                            hmd.centerEyePosition.WriteValueIntoEvent(localEye,input);
                            hmd.devicePosition.WriteValueIntoEvent(localEye,input);
                            hmd.centerEyeRotation.WriteValueIntoEvent(rotation,input);
                            hmd.deviceRotation.WriteValueIntoEvent(rotation,input);
                            hmd.trackingState.WriteValueIntoEvent(tracked?3:0,input);
                            hmd.isTracked.WriteValueIntoEvent(tracked?1f:0f,input);
                            InputSystem.QueueEvent(input);
                        }
                        InputSystem.Update();
                    }
                    Head(true);yield return null;
                    Head(false);yield return null;
                    Set(left,Vector2.zero,localEye+3f*Vector3.forward);
                    Head(true);yield return null;yield return null;
                    foreach(var part in new[]{forearm,upper})
                        Assert.That(Vector3.Distance(part.position,part.TransformPoint(Vector3.forward)),Is.LessThan(.63f));
                    Set(left,Vector2.zero,frame.InverseTransformPoint(eye.transform.position+eye.transform.forward*.45f-up*.2f));
                    yield return null;yield return null;
                    Assert.That(Vector3.Distance(active.LeftGrip.TransformPoint(Vector3.forward*.056f),active.LeftController.position),Is.LessThan(.003f));
                }
                finally { InputSystem.RemoveDevice(hmd); }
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
        [UnityTest] public IEnumerator BothHandsStayAlignedThroughElbowSingularitiesRollAndTrackingDropouts()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            var day = Object.FindAnyObjectByType<DayOneMission>();
            var drivers = day.Player.GetComponentsInChildren<TrackedCrewSuit>(true);
            var background = InputSystem.settings.backgroundBehavior;
            var mode = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            var left = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            var right = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            var previous = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 90;
            try
            {
                InputSystem.SetDeviceUsage(left, "LeftHand");
                InputSystem.SetDeviceUsage(right, "RightHand");
                for (int i = 0; i < 550 && day.Current == DayOneMission.Stage.Waking; i++) yield return null;
                foreach (var eva in new[] { false, true })
                {
                    if (eva) day.Suit.Don();
                    yield return null;
                    var driver = drivers.Single(d => d.Suit.Body.enabled);
                    var frame = driver.LeftController.parent;
                    var shoulders = new[] { driver.Suit.Bones[3], driver.Suit.Bones[6] };
                    var grips = new[] { driver.LeftGrip, driver.RightGrip };
                    var elbows = grips.Select(g => g.Find("Upper sleeve")).ToArray();
                    var oldElbow = new Vector3[2];
                    var oldHand = new Quaternion[2];
                    float elbowStep = 0, handStep = 0, wristBend = 0, palmError = 0, jitter = 0;
                    // 穿过旧算法中肘向量与手臂平行的方向，再把手柄从正向翻到背向。
                    for (int stage = 0; stage < 3; stage++)
                    for (int step = -30; step <= 90; step++)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            float side = i == 0 ? -1 : 1;
                            float t = Mathf.Max(0, step) / 90f;
                            var aim = driver.transform.rotation * Quaternion.Euler(0, 0,
                                side * (stage == 1 ? 360 * t : stage == 2 ? .6f * (step % 2 == 0 ? 1 : -1) : 0));
                            var palm = shoulders[i].position + driver.transform.TransformDirection(new Vector3(0, -.15f, .52f));
                            if (stage == 0)
                            {
                                var pole = new Vector3(side * .70f, -.90f, -.40f);
                                var offset = new Vector3(.9f * side, .7f, 0) * (.13f * (2 * t - 1));
                                var cuff = shoulders[i].position + driver.transform.TransformDirection((pole + offset).normalized * .43f);
                                palm = cuff + aim * Quaternion.Euler(-22f, -side * 10, side * 34) * Vector3.forward * (.075f * driver.AvatarScale);
                            }
                            var local = frame.InverseTransformPoint(palm);
                            Set(i == 0 ? left : right, Vector2.zero, local, Quaternion.Inverse(frame.rotation) * aim,
                                trigger: step > 30, grip: step > 0 && step < 60, processNow: i == 1);
                        }
                        yield return null;
                        for (int i = 0; i < 2; i++)
                        {
                            var grip = grips[i];
                            var elbow = elbows[i].position;
                            if (step > 0)
                            {
                                var tracked = i == 0 ? driver.LeftController : driver.RightController;
                                palmError = Mathf.Max(palmError, Vector3.Distance(grip.TransformPoint(Vector3.forward * .056f), tracked.position));
                                wristBend = Mathf.Max(wristBend, Vector3.Angle(grip.forward, grip.TransformPoint(Vector3.back * .019f) - elbow));
                                elbowStep = Mathf.Max(elbowStep, Vector3.Distance(elbow, oldElbow[i]));
                                float angle = Quaternion.Angle(grip.rotation, oldHand[i]);
                                if (stage == 2) jitter = Mathf.Max(jitter, angle);
                                handStep = Mathf.Max(handStep, angle);
                            }
                            oldElbow[i] = elbow;
                            oldHand[i] = grip.rotation;
                        }
                    }
                    var previousPalm = grips[0].position;
                    using (StateEvent.From(left, out var input))
                    {
                        left.trackingState.WriteValueIntoEvent(0, input);
                        left.isTracked.WriteValueIntoEvent(0f, input);
                        InputSystem.QueueEvent(input);
                    }
                    InputSystem.Update();
                    yield return null;
                    float dropout = Vector3.Distance(previousPalm, grips[0].position);
                    string info = $"EVA={eva}, elbow={elbowStep:F4} m, wrist={wristBend:F1}°, step={handStep:F2}°, jitter={jitter:F2}°, palm={palmError:F4} m, dropout={dropout:F4} m";
                    TestContext.WriteLine(info);
                    Assert.That(elbowStep, Is.LessThan(.025f), info);
                    Assert.That(wristBend, Is.LessThan(60f), info);
                    Assert.That(handStep, Is.LessThan(10f), info);
                    Assert.That(jitter, Is.LessThan(.45f), info);
                    Assert.That(palmError, Is.LessThan(.003f), info);
                    Assert.That(dropout, Is.LessThan(.02f), info);
                }
            }
            finally
            {
                Time.captureDeltaTime = previous;
                InputSystem.RemoveDevice(left); InputSystem.RemoveDevice(right);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = mode;
            }
        }
        [UnityTest] public IEnumerator LookingStraightDownOverTheDrillDoesNotReverseTheShoulders()
        {
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var driver = Object.FindObjectsByType<TrackedCrewSuit>(FindObjectsSortMode.None).First(d => d.Suit.Body.enabled);
            var head = Camera.main.transform;
            var saved = head.rotation;
            var yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(head.forward, Vector3.up));
            try
            {
                for (int pitch = 65; pitch <= 105; pitch++)
                {
                    head.rotation = yaw * Quaternion.Euler(pitch, 0, 0);
                    driver.SendMessage("LateUpdate");
                    Assert.That(Quaternion.Angle(driver.transform.rotation, yaw), Is.LessThan(.2f), $"pitch={pitch}");
                }
            }
            finally { head.rotation = saved; }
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
        [UnityTest] public IEnumerator CommanderWearsTheBundledUniformWhenTheOptionalBodyIsMissing()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            yield return null; // 备用预制体在 Awake 后移交骨骼并移除临时 rig。
            var duty = Object.FindAnyObjectByType<CommanderStationDuty>();
            var uniform = duty.GetComponentsInChildren<CrewSuitRig>(true).Single(r=>r.Body.enabled);
            if (uniform.ImportedSkeleton)
            {
                uniform.Body.sharedMesh = null;
                duty.GetComponent<CrewWalkMotion>().SendMessage("Awake");
            }
            yield return null;yield return null;
            Assert.That(uniform.ImportedSkeleton,Is.False);
            Assert.That(uniform.Body.sharedMesh,Is.Not.Null);
            Assert.That(uniform.Body.enabled && uniform.Body.sharedMaterial.shader.isSupported,Is.True);
            Assert.That(duty.Terminal.gameObject.activeInHierarchy,Is.True);
            Assert.That(Vector3.Distance(duty.Terminal.position,uniform.Bones[5].position),Is.LessThan(.13f));
        }

        [UnityTest] public IEnumerator StationaryCommanderChecksHisWristTerminalAndStopsWhenHeWalks()
        {
            float previous=Time.captureDeltaTime;Time.captureDeltaTime=1f/30;
            try
            {
                yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
                PreparationTestSteps.DisableSimulator();yield return null;
                var duty=Object.FindAnyObjectByType<CommanderStationDuty>();
                var uniform=duty.GetComponentsInChildren<CrewSuitRig>(true).Single(r=>r.Body.enabled);
                Assert.That(uniform.ImportedSkeleton,Is.True,"查表预览必须使用原版 Eric。请先按 Models/Eric001/README.md 安装模型。");
                var wrist=uniform.Bones[5];var rest=wrist.position;
                AssertCuffBelowWatchFace(uniform,duty.Terminal);
                for(int i=0;i<230 && duty.InspectWeight<.99f;i++)yield return null;
                Assert.That(duty.InspectWeight,Is.GreaterThanOrEqualTo(.99f));
                Assert.That(duty.Terminal.gameObject.activeInHierarchy,Is.True);
                Assert.That(Vector3.Distance(rest,wrist.position),Is.GreaterThan(.12f));
                Assert.That(Vector3.Distance(duty.Terminal.position,wrist.position),Is.LessThan(.13f));
                AssertCuffBelowWatchFace(uniform,duty.Terminal);
                var actor=duty.transform;
                ShiftOutcomeTests.Capture("commander-eric-watch",actor.TransformPoint(new Vector3(-.2f,1.58f,1.32f)),
                    actor.TransformPoint(new Vector3(0,1.34f,.08f)),49);
                var right = uniform.Bones[8];
                var knuckle = right.Find("middle_01_r");
                Assert.That(Vector3.Angle(right.position - uniform.Bones[7].position, knuckle.position - right.position),
                    Is.LessThan(55f), "查看腕表时右手腕不能反折");
                for (int i = 0; i < 16; i++)
                {
                    var before = right.rotation;
                    var point = right.position;
                    duty.transform.position += duty.transform.forward * .045f;
                    yield return null;
                    Assert.That(Quaternion.Angle(before, right.rotation), Is.LessThan(22f), "起步时平滑放下手腕");
                    Assert.That(Vector3.Distance(point, right.position), Is.LessThan(.14f), "不可瞬移到行走姿势");
                }
                Assert.That(duty.InspectWeight,Is.Zero);
                Assert.That(duty.Terminal.gameObject.activeSelf,Is.False);
            }finally{Time.captureDeltaTime=previous;}
        }

        static void AssertCuffBelowWatchFace(CrewSuitRig uniform,Transform terminal)
        {
            var skin=uniform.Body;
            var glass=terminal.Find("Glass");
            var baked=new Mesh();
            try
            {
                skin.BakeMesh(baked,useScale:false);
                var bones=skin.bones;
                var weights=skin.sharedMesh.boneWeights;
                // 导入蒙皮已经包含模型缩放。只检查左前臂，排除点击屏幕的右手。
                var toGlass=glass.worldToLocalMatrix*Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
                var cuff=baked.vertices.Where((v,i)=>bones[weights[i].boneIndex0].IsChildOf(uniform.Bones[4]))
                    .Select(toGlass.MultiplyPoint3x4)
                    .Where(p=>Mathf.Abs(p.x)<.5f && Mathf.Abs(p.z)<.5f).ToArray();
                Assert.That(cuff,Is.Not.Empty,"表盘应贴着左袖口。");
                Assert.That(cuff.Max(p=>p.y),Is.LessThan(0f),"袖口不能穿过表盘。");
            }
            finally { Object.Destroy(baked); }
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
        [UnityTest] public IEnumerator RoverUsesTheWalkingPadAndReturnsControlToThePlayer()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            var rover = Object.FindAnyObjectByType<GuidedSurfaceRover>();
            var rig = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var body = rig.GetComponent<CharacterController>();
            var move = rig.GetComponentInChildren<ContinuousMoveProvider>(true);
            Assert.That(move.moveSpeed, Is.EqualTo(GroundCrewController.SurfaceSpeed).Within(.001f));
            var previous = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/60;
            var background = InputSystem.settings.backgroundBehavior;
            var mode = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            var left = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            var right = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            try
            {
                InputSystem.SetDeviceUsage(left, "LeftHand");
                InputSystem.SetDeviceUsage(right, "RightHand");
                yield return null;
                body.enabled = false;
                rig.MoveCameraToWorldLocation(rover.Seat.position + rover.transform.right * 1.6f + Vector3.up * .74f);
                body.enabled = true;
                var start = rover.transform.position;
                var direction = rover.transform.forward;
                Assert.That(rover.TryBoard(), Is.True);
                Set(left, Vector2.up);
                for (int i = 0; i < 55; i++) yield return null;
                Assert.That(Vector3.Dot(rover.transform.position - start, direction), Is.GreaterThan(2));
                Set(left, Vector2.zero);
                Set(right, Vector2.right);
                for (int i = 0; i < 32; i++) yield return null;
                Assert.That(Vector3.Angle(rover.transform.forward, direction), Is.GreaterThan(20));
                Set(right, Vector2.zero);
                Assert.That(rover.TryExit(), Is.True);
                Assert.That(body.enabled && move.isActiveAndEnabled, Is.True);
                Set(left, Vector2.up);
                Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.9f));
            }
            finally
            {
                rover.EndRide();
                InputSystem.RemoveDevice(left); InputSystem.RemoveDevice(right);
                Time.captureDeltaTime = previous;
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = mode;
            }
        }

        [UnityTest] public IEnumerator ViveTriggerInStationGrabsAnActualCircuitPlugAndSideGripStillWorksUpClose()
        {
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            var background = InputSystem.settings.backgroundBehavior;
            var mode = InputSystem.settings.editorInputBehaviorInPlayMode;
            var previous = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/30;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.RegisterLayout<HTCViveControllerProfile.ViveController>();
            var right = InputSystem.AddDevice<HTCViveControllerProfile.ViveController>();
            try
            {
                InputSystem.SetDeviceUsage(right,"RightHand");
                yield return ExpansionTestSteps.Wake(session);
                var board = session.GetComponent<StationExpansionMission>().Circuit;
                var controller = Object.FindAnyObjectByType<TrackedCrewSuit>().RightController;
                var hand = controller.GetComponentInChildren<NearFarInteractor>();
                var placement = hand.GetComponent<RemoteSocketPlacement>();
                var frame = controller.parent;
                var front = board.transform.forward;
                var plug = board.Modules[0];
                var point = plug.transform.position;
                ExpansionTestSteps.Move(session, point+front*1.85f);
                yield return null;
                void Pose(Vector3 position, Vector3 target, bool trigger=false, bool grip=false) =>
                    Set(right,Vector2.zero,frame.InverseTransformPoint(position),
                        Quaternion.Inverse(frame.rotation)*Quaternion.LookRotation(target-position),trigger,grip,processNow:false);
                var from = point+front*1.4f+Vector3.up*.12f;
                Pose(from,point);
                for(int i=0;i<6;i++)yield return null;
                var grab = plug.GetComponent<XRGrabInteractable>();
                var origin = hand.farInteractionCaster.castOrigin;
                Assert.That(hand.interactablesHovered.Contains(grab),Is.True,
                    $"aim {origin.position} {origin.forward} from {from} towards {point}, hover {hand.interactablesHovered.FirstOrDefault()}");
                Pose(from,point,true);
                for(int i=0;i<16;i++)yield return null;
                Assert.That(placement.CarryingByTrigger && hand.IsSelecting(grab),Is.True,
                    $"activate {hand.activateInput.ReadValue()} select {hand.selectInput.ReadValue()}");
                var socket = board.Sockets.Single(s=>s.Identity==plug.Identity).Socket;
                Pose(from,socket.attachTransform.position,true);
                for(int i=0;i<6;i++)yield return null;
                Assert.That(placement.Target,Is.SameAs(socket));
                Pose(from,socket.attachTransform.position);
                for(int i=0;i<10;i++)yield return null;
                Assert.That(socket.IsSelecting(grab),Is.True);
                var other = board.Modules[1];
                var start = other.transform.position;
                var near = start+front*.09f;
                ExpansionTestSteps.Move(session,start+front*.6f);
                yield return null;
                Pose(near,start);
                for(int i=0;i<6;i++)yield return null;
                Pose(near,start,grip:true);
                for(int i=0;i<6;i++)yield return null;
                var held = other.GetComponent<XRGrabInteractable>();
                Assert.That(hand.IsSelecting(held) && !placement.CarryingByTrigger,Is.True,
                    $"near {hand.enableNearCasting} {hand.transform.position} aim {origin.position} plug {start} grip {hand.selectInput.ReadValue()} hover {hand.interactablesHovered.FirstOrDefault()} selection {hand.firstInteractableSelected}");
                var slot = board.Sockets.Single(s=>s.Identity==other.Identity).Socket;
                var end = slot.attachTransform.position+front*.09f;
                Pose(end,end-front,grip:true);
                for(int i=0;i<12;i++)yield return null;
                Pose(end,end-front);
                for(int i=0;i<12;i++)yield return null;
                Assert.That(slot.IsSelecting(held),Is.True,$"position {other.transform.position} target {end}");
            }
            finally
            {
                InputSystem.RemoveDevice(right);
                Time.captureDeltaTime = previous;
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = mode;
            }
        }

        static void Set(HTCViveControllerProfile.ViveController device,Vector2 axis,Vector3 position=default,Quaternion? rotation=null,bool trigger=false,bool grip=false,bool processNow=true)
        {
            using(StateEvent.From(device,out var state))
            {
                device.trackpad.WriteValueIntoEvent(axis,state);device.trackpadClicked.WriteValueIntoEvent(1f,state);
                device.trackpadTouched.WriteValueIntoEvent(1f,state);device.trackingState.WriteValueIntoEvent(3,state);
                device.devicePosition.WriteValueIntoEvent(position,state);device.pointerPosition.WriteValueIntoEvent(position,state);
                device.deviceRotation.WriteValueIntoEvent(rotation??Quaternion.identity,state);device.pointerRotation.WriteValueIntoEvent(rotation??Quaternion.identity,state);
                device.trigger.WriteValueIntoEvent(trigger?1f:0f,state);
                device.triggerPressed.WriteValueIntoEvent(trigger?1f:0f,state);
                device.grip.WriteValueIntoEvent(grip?1f:0f,state);
                device.gripPressed.WriteValueIntoEvent(grip?1f:0f,state);
                device.isTracked.WriteValueIntoEvent(1f,state);InputSystem.QueueEvent(state);
            }
            if(processNow) InputSystem.Update();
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
