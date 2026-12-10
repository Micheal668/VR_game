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
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    public sealed class ShiftOutcomeTests
    {
        private float delta;
        [SetUp] public void Begin(){delta=Time.captureDeltaTime;Time.captureDeltaTime=1f/30;}
        [TearDown] public void End()=>Time.captureDeltaTime=delta;
        private static IEnumerator Sleep(DayOneMission day)
        {
            UsabilityTestSteps.Move(day.Player,day.Bed.transform.position+Vector3.forward*.45f);
            var manager=Object.FindAnyObjectByType<XRInteractionManager>();var hand=new GameObject("Sleep interaction").AddComponent<PilotTestHand>();
            hand.transform.position=day.Bed.transform.position;manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)day.Bed);
            Assert.That(day.Current,Is.EqualTo(DayOneMission.Stage.Sleeping));Assert.That(day.Sleep(),Is.False,"重复选择床不能排队两次换班。");
            Object.Destroy(hand.gameObject);
            for(int n=0;n<360&&SceneManager.GetActiveScene().name!="11_LunarStation_LifeSupport";n++) yield return null;
            Assert.That(SceneManager.GetActiveScene().name,Is.EqualTo("11_LunarStation_LifeSupport"));yield return null;
        }
        [UnityTest] public IEnumerator SkipDirectlyAtBedAndPrepareEmergencySuppliesWithoutRoutineScore()
        {
            yield return PreparationTestSteps.Morning();var day=Object.FindAnyObjectByType<DayOneMission>();var prep=Object.FindAnyObjectByType<StationPreparation>();
            Assert.That(ShiftRecord.Count(day,prep),Is.Zero);yield return Sleep(day);Assert.That(ShiftRecord.DayPoints,Is.Zero);
            prep=Object.FindAnyObjectByType<StationPreparation>();var session=Object.FindAnyObjectByType<StationMissionSession>();session.enabled=false;
            yield return ExpansionTestSteps.Wake(session);Assert.That(prep.Cargo.Where(c=>c.NeedsCharging&&c.gameObject.activeSelf).All(c=>c.Fraction==0),Is.True);
            var before=prep.Cargo.First(c=>c.Item.Kind==CargoKind.Battery && c.gameObject.activeSelf);var dock=prep.Docks.First(d=>d.Kind==CargoKind.Battery);
            PreparationTestSteps.Connect(dock.Socket,before.Item.Grab);dock.Advance(30);Assert.That(before.Fraction,Is.Zero);
            yield return ExpansionTestSteps.Power(session);dock.Advance(30);Assert.That(before.Fraction,Is.EqualTo(1));
            var oxy=prep.Cargo.First(c=>c.Item.Kind==CargoKind.Oxygen && c.gameObject.activeSelf);dock=prep.Docks.First(d=>d.Kind==CargoKind.Oxygen);
            PreparationTestSteps.Connect(dock.Socket,oxy.Item.Grab);dock.Advance(30);Assert.That(oxy.Fraction,Is.Zero);
            session.Mission.Tick(session.Mission.RepairTask.RemainingSeconds+.01f,true,false);dock.Advance(30);Assert.That(oxy.Fraction,Is.EqualTo(1));
            Assert.That(ShiftRecord.DayPoints,Is.Zero,"事故当天的补救不追授常规班次分数。");
        }
        [UnityTest] public IEnumerator SelectingIndependentWorkAndPartialCreditSurviveSleepAndRetry()
        {
            yield return PreparationTestSteps.Morning();var day=Object.FindAnyObjectByType<DayOneMission>();var prep=Object.FindAnyObjectByType<StationPreparation>();
            var board=Object.FindAnyObjectByType<ShiftWorkboard>();Assert.That(board,Is.Not.Null);
            var buttons=board.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Select assignment ")).ToArray();Assert.That(buttons.Length,Is.EqualTo(12));
            foreach(var id in new[]{3,4,7,8,9})
            {var button=buttons.Single(b=>b.name=="Select assignment "+id);button.onClick.Invoke();Assert.That(day.SelectedTask,Is.EqualTo(id));
                var expected=id==3?prep.Docks.First(d=>d.Kind==CargoKind.Oxygen).transform:id==4?prep.Docks.First(d=>d.Kind==CargoKind.Battery).transform:id==7?prep.Research.Chamber.AnalyzerTarget:id==8?Object.FindAnyObjectByType<CrewHoop>().Ball.transform:day.Bed.transform;
                Assert.That(day.TaskTarget,Is.SameAs(expected),button.name);}
            buttons.Single(b=>b.name=="Select assignment 4").onClick.Invoke();yield return null;
            var canvas=(RectTransform)board.transform;var corners=new Vector3[4];canvas.GetWorldCorners(corners);var center=(corners[0]+corners[2])*.5f;
            Capture("day4-task-board",center-canvas.forward*(Vector3.Distance(corners[0],corners[3])*.93f),center,43);
            day.Panels[0].CleanInstantly();foreach(var b in prep.Cargo.Where(c=>c.Item.Kind==CargoKind.Battery && c.gameObject.activeSelf))
            {var port=prep.Docks.First(d=>d.Kind==CargoKind.Battery);PreparationTestSteps.Connect(port.Socket,b.Item.Grab);port.Advance(30);PreparationTestSteps.Disconnect(b.Item.Grab);}
            int partial=Mathf.RoundToInt(250f/day.PanelCount)+175;Assert.That(ShiftRecord.Count(day,prep),Is.EqualTo(partial));
            day.Panels[0].CleanInstantly();Assert.That(ShiftRecord.Count(day,prep),Is.EqualTo(partial),"不能刷重复清洗积分。");
            yield return Sleep(day);Assert.That(ShiftRecord.DayPoints,Is.EqualTo(partial));var session=Object.FindAnyObjectByType<StationMissionSession>();session.enabled=false;
            yield return ExpansionTestSteps.Wake(session);session.RetryMission();yield return null;Assert.That(ShiftRecord.DayPoints,Is.EqualTo(partial));
        }
        [UnityTest] public IEnumerator LaboratoryAcceptsDifferentValidPairsAndRejectsWrongDigits()
        {
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");PreparationTestSteps.DisableSimulator();var session=Object.FindAnyObjectByType<StationMissionSession>();session.enabled=false;
            yield return ExpansionTestSteps.Wake(session);yield return ExpansionTestSteps.Power(session);var puzzle=session.GetComponent<StationExpansionMission>().Laboratory;
            Assert.That(puzzle.IsEquation,Is.True);CollectionAssert.AreEquivalent(Enumerable.Range(0,10),puzzle.Modules.Select(m=>m.Identity));
            var solutions=(from a in puzzle.Modules from b in puzzle.Modules where a!=b && puzzle.Value(a.Identity,b.Identity)==puzzle.Answer select new[]{a,b}).ToList();
            // 例如 9-0=9 只有一个解。重发一个多解题，验证校验器并未记录“标准答案”那一对数字。
            for(int n=0;n<50 && solutions.Count<2;n++){puzzle.ResetPuzzle();for(int t=0;t<4;t++)yield return null;solutions=(from a in puzzle.Modules from b in puzzle.Modules where a!=b&&puzzle.Value(a.Identity,b.Identity)==puzzle.Answer select new[]{a,b}).ToList();}
            Assert.That(solutions.Count,Is.GreaterThan(1));var wrong=(from a in puzzle.Modules from b in puzzle.Modules where a!=b&&puzzle.Value(a.Identity,b.Identity)!=puzzle.Answer select new[]{a,b}).First();
            var p=puzzle.transform;
            Capture("emergency-equation-ready",p.TransformPoint(new Vector3(0,.22f,1.85f)),p.TransformPoint(new Vector3(0,-.13f,.14f)),48);
            foreach(var pair in new[]{wrong,solutions.First(),solutions.Last()}){
                foreach(var socket in puzzle.Sockets)socket.Clear();
                foreach(var tile in puzzle.Modules) tile.GetComponent<ReturnFallenTool>().ResetToStart();
                for(int frame=0;frame<4;frame++)yield return null;
                for(int i=0;i<2;i++) {
                    var slot=puzzle.Sockets[i].Socket;var digit=pair[i];
                    var rb=digit.GetComponent<Rigidbody>();
                    rb.position=slot.attachTransform.position;rb.rotation=slot.attachTransform.rotation;
                    digit.transform.SetPositionAndRotation(rb.position,rb.rotation);
                    Physics.SyncTransforms();
                    PreparationTestSteps.Connect(slot,digit.GetComponent<XRGrabInteractable>());
                }
                for(int frame=0;frame<12;frame++)yield return null;
                for(int i=0;i<2;i++){
                    Assert.That(puzzle.Sockets[i].Digit,Is.EqualTo(pair[i].Identity));
                    Assert.That(Vector3.Distance(pair[i].transform.position,puzzle.Sockets[i].Socket.attachTransform.position),Is.LessThan(.035f));
                }
                Assert.That(puzzle.IsSolved,Is.EqualTo(pair!=wrong));}
            yield return null;
            Capture("emergency-equation",p.TransformPoint(new Vector3(0,.22f,1.85f)),p.TransformPoint(new Vector3(0,-.13f,.14f)),48);
        }
        internal static void Capture(string name,Vector3 eye,Vector3 target,float fov)
        {
            const string folder="Logs/FieldScience";Directory.CreateDirectory(folder);var camera=new GameObject("Assignment preview").AddComponent<Camera>();camera.CopyFrom(Camera.main);camera.enabled=false;camera.nearClipPlane=.02f;
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));camera.fieldOfView=fov;const int w=1280,h=840;
            var rt=RenderTexture.GetTemporary(w,h,24);var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);var previous=RenderTexture.active;
            try{using var avatars=UniformPresentationPreviewTests.SuppressTrackedAvatarsForCapture();RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,w,h),0,0);pixels.Apply();PreviewEvidence.Write(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());}
            finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Object.Destroy(pixels);Object.Destroy(camera.gameObject);}
        }
    }
}
