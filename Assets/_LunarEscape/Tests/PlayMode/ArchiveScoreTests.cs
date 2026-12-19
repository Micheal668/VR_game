using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape.Tests
{
    public sealed class ArchiveScoreTests
    {
        private enum Manifest { Archive, Ordinary, Empty }
        private float originalStep;
        [SetUp] public void SetStep() { originalStep=Time.captureDeltaTime; Time.captureDeltaTime=1f/30; }
        [TearDown] public void RestoreStep() => Time.captureDeltaTime=originalStep;

        [UnityTest] public IEnumerator DockingWithAnalyzedAndLoadedArchiveAwardsItsDeliveryBonus()
            => RunEvacuation(Manifest.Archive);
        [UnityTest] public IEnumerator OrdinaryLoadedDataCoreCannotReplaceArchiveLeftAtTheInstrument()
            => RunEvacuation(Manifest.Ordinary);
        [UnityTest] public IEnumerator SkippingResearchLeavesAnEmptyLockedArchiveAndNoDeliveryBonus()
            => RunEvacuation(Manifest.Empty);

        private static IEnumerator RunEvacuation(Manifest manifest)
        {
            if (manifest == Manifest.Empty)
            {
                yield return PreparationTestSteps.Morning();
                Object.FindAnyObjectByType<StationPreparation>().CarryToNextDay();
                yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
                PreparationTestSteps.DisableSimulator(); yield return null;
            }
            else yield return PreparationTestSteps.PreparedDayTwo();

            var session=Object.FindAnyObjectByType<StationMissionSession>(); session.enabled=false;
            yield return ExpansionTestSteps.Wake(session);
            var prep=Object.FindAnyObjectByType<StationPreparation>();
            var field=prep.Research.Chamber; var archive=prep.Research.Data[0];
            var flight=session.GetComponent<AscentMission>(); var docking=session.GetComponent<DockingMission>();
            var original=docking.Config; var shortApproach=Object.Instantiate(original);
            shortApproach.ConfigureStart(new Vector3(0,0,-.6f),Vector3.forward*.08f,Vector3.zero); docking.Configure(flight,shortApproach);
            var hand=new GameObject("Archive cargo hand").AddComponent<PilotTestHand>(); hand.interactionLayers=-1;
            var xr=Object.FindAnyObjectByType<XRInteractionManager>(); var path=new LifeSupportSteps(session);
            try
            {
                path.Don();
                Assert.That(archive.ResearchReady,Is.EqualTo(manifest!=Manifest.Empty));
                Assert.That(xr.IsSelectPossible(hand,archive.Item.Grab),Is.EqualTo(manifest!=Manifest.Empty));
                PreparedCargo taking=null;
                if (manifest==Manifest.Archive) taking=archive;
                if (manifest==Manifest.Ordinary)
                {
                    // Seed an existing non-archive data cartridge to test identity even with equal cargo kinds.
                    taking=prep.Research.Data[1]; taking.gameObject.SetActive(true);
                    taking.SendMessage("CompleteResearch",SendMessageOptions.RequireReceiver);
                    Assert.That(taking.Item.Kind,Is.EqualTo(archive.Item.Kind));
                    Assert.That(taking.GetComponent<ScienceArchiveDrive>(),Is.Null);
                }
                if (taking!=null)
                {
                    path.MoveBody(taking.transform.position+Vector3.forward*.6f);
                    hand.transform.position=taking.transform.position;
                    xr.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)taking.Item.Grab);
                    Assert.That(taking.Item.State,Is.EqualTo(CargoState.Held));
                    var box=Object.FindAnyObjectByType<CargoPackZone>().Volume;
                    taking.transform.position=taking.Item.Body.position=box.transform.TransformPoint(box.center)-taking.transform.TransformVector(taking.Item.Body.centerOfMass);
                    Physics.SyncTransforms(); xr.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)taking.Item.Grab);
                    Assert.That(taking.Item.State,Is.EqualTo(CargoState.Packed));
                }
                yield return ExpansionTestSteps.ClearExitPath();
                path.Board(flight);
                if(taking!=null) Assert.That(taking.Item.State,Is.EqualTo(CargoState.Loaded),"登舱后实际物品应在清单中标记为已装船。");
                Assert.That(archive.Item.State==CargoState.Loaded,Is.EqualTo(manifest==Manifest.Archive));
                var life=session.GetComponent<LifeSupportMission>(); var story=session.GetComponent<StationExpansionMission>();
                int otherPoints=(story.Circuit.SolvedThisAttempt?80:0)+(story.DoorUnlocked?100:0)+(story.ReportSent?ShiftRecord.ContactBonus:0)
                    +(life.DoorRepaired?100:0)+(Object.FindAnyObjectByType<BeamBlockade>(FindObjectsInactive.Include).Cleared?120:0);
                flight.PowerOn(); flight.StartNavigation(); flight.Tick(flight.Config.NavigationSeconds);
                flight.PrepareEngine(); flight.Tick(flight.Config.EngineSeconds); flight.Ignite(); flight.Tick(flight.Config.IgnitionSeconds);
                flight.Tick(flight.OrbitAscentSeconds-flight.AirborneSeconds); flight.Circularize(); flight.Tick(flight.Config.CircularizationSeconds);
                for(int i=0;i<400 && !flight.IsTerminal;i++) flight.Tick(.25f);
                yield return null;
                Assert.That(flight.Phase,Is.EqualTo(AscentPhase.Docked),flight.Failure.ToString());
                Assert.That(field.gameObject.activeInHierarchy,Is.False,"飞行时应在地面设备卸载显示的正常条件下结算。");
                var result=session.GetComponent<MissionScore>().Result; Assert.That(result,Is.Not.Null);
                Assert.That(result.ArchiveDelivered,Is.EqualTo(manifest==Manifest.Archive));
                Assert.That(result.RescuePoints,Is.EqualTo(otherPoints+(manifest==Manifest.Archive?200:0)));
                Assert.That(result.Snapshot.RecoveredDataCores,Is.EqualTo(taking!=null?1:0));
                Assert.That(result.ScienceScore,Is.EqualTo(taking!=null?600:0));
                // Isolate ending selection at full preparation and full survival using the actual delivery decision above.
                CrewStatus Alive(CrewRole r)=>new(r,CrewState.Survived,100,0,true);
                var best=new MissionScoreSnapshot(MissionScoreOutcome.Docked,AscentFailure.None,Alive(CrewRole.Player),
                    Alive(CrewRole.Commander),Alive(CrewRole.OrbitalPilot),true,true,true,true,true,60,30,
                    result.Snapshot.RecoveredDataCores,0,90,90,90,90);
                var ending=MissionScoreEvaluator.Evaluate(best,ShiftRecord.DayMaximum,result.RescuePoints,true,result.ArchiveDelivered);
                Assert.That(ending.ReturnEndingKey,Is.EqualTo(manifest==Manifest.Archive?"shift.ending.science":"shift.ending.crew"));
            }
            finally { path.Dispose(); Object.Destroy(hand.gameObject); Object.Destroy(shortApproach); }
        }
    }
}
