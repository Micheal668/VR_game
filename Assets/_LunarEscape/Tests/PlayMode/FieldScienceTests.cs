using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    public sealed class FieldScienceTests
    {
        [UnityTest] public IEnumerator RepairSampleAnalyzeAndRecoverTheSameDriveOnTheNextShift()
        {
            float previous = Time.captureDeltaTime; Time.captureDeltaTime=1f/30;
            PilotTestHand hand=null;
            try {
                yield return PreparationTestSteps.Morning();
                var prep=Object.FindAnyObjectByType<StationPreparation>();var field=prep.Research.Chamber;
                Assert.That(field,Is.Not.Null);var drive=prep.Research.Data[0];
                Assert.That(drive.gameObject.activeSelf,Is.True);Assert.That(drive.CanTake,Is.False);
                var xr=Object.FindAnyObjectByType<XRInteractionManager>();hand=new GameObject("Science test hand").AddComponent<PilotTestHand>();hand.interactionLayers=-1;
                var day=Object.FindAnyObjectByType<DayOneMission>();day.Suit.Don();
                var radio=field.SignalTarget.parent;UsabilityTestSteps.Move(day.Player,radio.position+radio.forward);
                var power=radio.Find("Transceiver reset").GetComponent<XRSimpleInteractable>();
                Press(xr,hand,power);Assert.That(field.SignalRepaired,Is.False);
                Press(xr,hand,field.SignalTarget.GetComponent<XRSimpleInteractable>());Press(xr,hand,power);Assert.That(field.SignalRepaired,Is.True);
                Assert.That(field.RockTargetCount,Is.EqualTo(1));
                var terrain=Object.FindAnyObjectByType<LunarTerrainLayout>().WalkableSurface;
                Assert.That(terrain.Raycast(new Ray(radio.position+Vector3.up*2,Vector3.down),out var hit,3),Is.True);
                Assert.That(radio.position.y,Is.EqualTo(hit.point.y).Within(.015f));
                Capture("transceiver", radio.position+radio.forward*2.6f+radio.right*.95f+Vector3.up*1.5f,radio.position+Vector3.up*1.1f,51);
                var rock=field.RockTarget.GetComponent<Collider>();var target=rock.bounds.center;
                foreach(var filter in field.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.transform.parent.name.StartsWith("Sampling outcrop")))
                {
                    var clearances=filter.sharedMesh.vertices.Select(v=>{
                        Vector3 point=filter.transform.TransformPoint(v);
                        Assert.That(terrain.Raycast(new Ray(new Vector3(point.x,terrain.bounds.max.y+1,point.z),Vector3.down),out var ground,terrain.bounds.size.y+2),Is.True);
                        return point.y-ground.point.y;
                    }).ToArray();
                    Assert.That(clearances.Count(y=>y<0),Is.GreaterThanOrEqualTo(Mathf.Max(1,clearances.Length/10)),filter.transform.parent.name+" 应有一片岩体嵌入可行走地形。");
                    Assert.That(clearances.Max(),Is.GreaterThan(.12f),"采样面仍要露出。");
                }
                Capture("sample-outcrop",target+new Vector3(-.8f,.84f,1.4f),target,49);
                Assert.That(field.Strike(target+Vector3.up*3,target+Vector3.up*2.8f),Is.False);
                var hammer=field.Hammer.GetComponent<XRGrabInteractable>();var grip=hammer.attachTransform;
                hand.transform.SetPositionAndRotation(grip.position,grip.rotation);hand.keepSelectedTargetValid=true;
                xr.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)hammer);
                Assert.That(hand.IsSelecting(hammer),Is.True);
                // Lift the hammer clear of its shelf and move it above the site without dragging it through the habitat wall.
                Vector3 lift=hand.transform.position+Vector3.up*1.6f+radio.forward*.5f;
                yield return MoveHand(hand,lift,3);
                var aim=target+Vector3.up*(rock.bounds.extents.y+1.65f);
                yield return MoveHand(hand,aim,4);
                UsabilityTestSteps.Move(day.Player,target+Vector3.forward*.85f);
                hand.transform.rotation=Quaternion.Euler(180,0,0);
                yield return MoveHand(hand,aim,2);
                var headOffset=hand.transform.rotation*(Quaternion.Inverse(grip.rotation)*(field.Hammer.Head.position-grip.position));
                Assert.That(rock.Raycast(new Ray(target+Vector3.up*2,Vector3.down),out var surface,4),Is.True);
                yield return MoveHand(hand,surface.point+Vector3.up*.29f-headOffset,2);
                yield return MoveHand(hand,surface.point-Vector3.up*.025f-headOffset,1.4f);
                Assert.That(field.RockCollectedCount,Is.EqualTo(1),$"Physical strike: selected={hand.IsSelecting(hammer)}, head={field.Hammer.Head.position:F3}, surface={surface.point:F3}, hand={hand.transform.position:F3}");
                Assert.That(field.Strike(target,target),Is.False);
                xr.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)hammer);
                var chip=field.Chips.Single(s=>s.gameObject.activeSelf);var slot=prep.Research.Rack.Slots[0];
                var lab=field.AnalyzerTarget.parent.parent;UsabilityTestSteps.Move(day.Player,lab.position+Vector3.forward);
                Assert.That(xr.IsSelectPossible(slot,chip.Grab),Is.False,"关闭的舱门不能接收样品。");
                Capture("analyzer-closed",lab.position+new Vector3(.42f,.54f,1.45f),lab.position+Vector3.up*.25f,45);
                var hinge=field.AnalyzerTarget.parent;var start=hinge.localRotation;
                Press(xr,hand,field.AnalyzerTarget.GetComponent<XRSimpleInteractable>());yield return null;yield return null;
                Assert.That(Quaternion.Angle(start,hinge.localRotation),Is.InRange(1f,65f));
                Assert.That(xr.IsSelectPossible(slot,chip.Grab),Is.False,"门尚未打开到操作角度。");
                for(int n=0;n<16;n++)yield return null;
                Assert.That(xr.IsSelectPossible(slot,chip.Grab),Is.True);
                // Stage the carried specimen just outside the open chamber, then insert and release it with the XR hand.
                Vector3 seat=slot.attachTransform.position, approach=seat+Vector3.forward*.47f;
                chip.Body.position=chip.transform.position=approach;
                chip.Body.linearVelocity=chip.Body.angularVelocity=Vector3.zero; Physics.SyncTransforms();
                hand.transform.SetPositionAndRotation(approach,chip.transform.rotation);
                xr.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)chip.Grab);
                Assert.That(hand.IsSelecting(chip.Grab),Is.True);
                yield return MoveHand(hand,seat,.80f);
                xr.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)chip.Grab);
                for(int n=0;n<40&&!slot.IsSelecting(chip.Grab);n++)yield return new WaitForFixedUpdate();
                Assert.That(slot.IsSelecting(chip.Grab),Is.True,$"舱内应能接住实际放下的标本。{chip.transform.position:F3} / {seat:F3}");
                for(int n=0;n<12;n++)yield return null;
                Assert.That(Vector3.Distance(chip.transform.position,seat),Is.LessThan(.06f));
                field.AdvanceRocks(12);Assert.That(field.AnalysisCount,Is.Zero);
                Assert.That(day.CoresStored,Is.Zero,"月岩和钻取的岩芯应独立计分。");
                Capture("analyzer-open",lab.position+new Vector3(.50f,.60f,1.48f),lab.position+new Vector3(-.12f,.24f,.18f),54);
                Press(xr,hand,field.AnalyzerTarget.GetComponent<XRSimpleInteractable>());for(int n=0;n<16;n++)yield return null;
                Assert.That(field.ChamberClosed,Is.True);field.AdvanceRocks(12);Assert.That(field.AnalysisCount,Is.EqualTo(1));
                Assert.That(field.Archive.TryRead(chip,out var rockData),Is.True);
                StringAssert.Contains(rockData,field.ChamberReadout());
                StringAssert.Contains("SiO2",field.ChamberReadout()); Assert.That(xr.IsSelectPossible(hand,chip.Grab),Is.False);
                Assert.That(xr.IsSelectPossible(hand,drive.Item.Grab),Is.False);yield return null;
                var display=prep.Research.transform.position;
                Capture("analysis-result",(display+lab.position)*.5f+new Vector3(.20f,.30f,1.60f),(display+lab.position)*.5f+Vector3.up*.12f,46);
                Assert.That(drive.ResearchReady,Is.True);Assert.That(drive.CanTake,Is.False,"常规班次数据写入后仍锁定");
                var pose=drive.transform.position;prep.CarryToNextDay();yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");PreparationTestSteps.DisableSimulator();yield return null;
                prep=Object.FindAnyObjectByType<StationPreparation>();field=prep.Research.Chamber;drive=prep.Research.Data[0];Assert.That(Vector3.Distance(drive.transform.position,pose),Is.LessThan(.01f));
                Assert.That(field.RockCollectedCount,Is.EqualTo(1));Assert.That(field.SignalRepaired,Is.True);Assert.That(field.AnalysisCount,Is.EqualTo(1));Assert.That(drive.CanTake,Is.True);
                Assert.That(field.Archive.TryRead(field.CollectedRock,out var recoveredData),Is.True);
                Assert.That(recoveredData,Is.EqualTo(rockData));
                Assert.That(prep.Research.Rack.Slots[0].IsSelecting(field.Chips.Single(s=>s.gameObject.activeSelf).Grab),Is.True,"封闭室内的标本也要在换班后留在原插槽。");
                var session=Object.FindAnyObjectByType<StationMissionSession>();session.enabled=false;yield return ExpansionTestSteps.Wake(session);
                yield return ExpansionTestSteps.Power(session);
                Capture("emergency-removable-usb",pose+new Vector3(.14f,.11f,.39f),pose+Vector3.forward*.033f,45);
                hand=new GameObject("Archive retrieval hand").AddComponent<PilotTestHand>();hand.interactionLayers=-1;xr=Object.FindAnyObjectByType<XRInteractionManager>();
                UsabilityTestSteps.Move(session.Player.GetComponent<CharacterController>(),drive.transform.position+Vector3.forward*.8f);
                hand.transform.position=drive.transform.position;xr.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)drive.Item.Grab);
                Assert.That(hand.IsSelecting(drive.Item.Grab),Is.True,"事故日可以用真实交互器拔出可交付的数据盘。");
                var pack=Object.FindAnyObjectByType<CargoPackZone>();var center=pack.Volume.transform.TransformPoint(pack.Volume.center);
                drive.transform.position=drive.Item.Body.position=center-drive.transform.TransformVector(drive.Item.Body.centerOfMass);
                Physics.SyncTransforms();xr.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)drive.Item.Grab);
                Assert.That(drive.Item.State,Is.EqualTo(CargoState.Packed));Assert.That(field.DriveRecovered,Is.True);
            } finally {Time.captureDeltaTime=previous;if(hand!=null)Object.Destroy(hand.gameObject);}
        }
        private static void Press(XRInteractionManager xr,PilotTestHand hand,XRSimpleInteractable button)
        {hand.transform.position=button.transform.position;xr.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)button);xr.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)button);}
        private static IEnumerator MoveHand(PilotTestHand hand,Vector3 target,float speed)
        {
            while(Vector3.Distance(hand.transform.position,target)>.001f)
            {
                hand.transform.position=Vector3.MoveTowards(hand.transform.position,target,speed*Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
            }
            for(int i=0;i<6;i++) yield return new WaitForFixedUpdate();
        }
        private static void Capture(string name,Vector3 eye,Vector3 target,float fov)
        {
            const string folder="Logs/FieldScience";Directory.CreateDirectory(folder);
            var camera=new GameObject("Science evidence").AddComponent<Camera>();camera.CopyFrom(Camera.main);camera.enabled=false;camera.nearClipPlane=.025f;
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));camera.fieldOfView=fov;
            var rt=RenderTexture.GetTemporary(1024,768,24);var image=new Texture2D(1024,768,TextureFormat.RGB24,false);var prior=RenderTexture.active;
            var hud=Object.FindAnyObjectByType<SuitHudPresenter>();
            var equipment=new[]{hud?.Hud,hud?.WristControls,GameObject.Find("Suit Shoulder Lamps")}.Where(o=>o!=null && o.activeSelf).ToArray();
            foreach(var o in equipment)o.SetActive(false);
            try {using var skipAvatar=UniformPresentationPreviewTests.SuppressTrackedAvatarsForCapture();RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1024,768),0,0);image.Apply();PreviewEvidence.Write(Path.Combine(folder,name+".png"),image.EncodeToPNG());}
            finally{foreach(var o in equipment)if(o!=null)o.SetActive(true);RenderTexture.active=prior;RenderTexture.ReleaseTemporary(rt);Object.Destroy(image);Object.Destroy(camera.gameObject);}
        }
    }
}
