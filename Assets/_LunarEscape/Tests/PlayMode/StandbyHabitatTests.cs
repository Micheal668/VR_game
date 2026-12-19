using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine.Rendering;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace LunarEscape.Tests
{
    public sealed class StandbyHabitatTests
    {
        float previousDelta;
        [SetUp] public void StepClock() { previousDelta=Time.captureDeltaTime;Time.captureDeltaTime=1f/30; }
        [TearDown] public void RestoreClock() => Time.captureDeltaTime=previousDelta;
        static void PutEye(XROrigin player, Vector3 world)
        {
            var body=player.GetComponent<CharacterController>(); bool before=body.enabled;body.enabled=false;
            player.MoveCameraToWorldLocation(world);body.enabled=before;Physics.SyncTransforms();
        }
        [UnityTest] public IEnumerator RefrigeratorOpensAndFoodCanBeCarriedOutToTheWorktop()
        {
            yield return PreparationTestSteps.Morning();
            var fridge=GameObject.Find("Refrigerator").GetComponent<HabitatAppliance>();
            var hand=new GameObject("Galley test hand").AddComponent<PilotTestHand>();
            hand.interactionLayers=-1;
            var manager=Object.FindAnyObjectByType<XRInteractionManager>();
            var item=fridge.transform.Find("Fresh meal").GetComponent<XRGrabInteractable>();
            PutEye(Object.FindAnyObjectByType<XROrigin>(),fridge.transform.TransformPoint(0,1.52f,-1.23f));
            var position=item.transform.position;
            hand.transform.position=fridge.Handle.transform.position;
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)fridge.Handle);
            manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)fridge.Handle);
            yield return new WaitForSeconds(.97f);
            Assert.That(fridge.IsOpen, Is.True);
            Assert.That(Vector3.Distance(position,item.transform.position),Is.LessThan(.06f));
            hand.transform.SetPositionAndRotation(item.transform.position,item.transform.rotation);
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)item);
            Assert.That(hand.IsSelecting(item),Is.True);
            foreach(var goal in new[]{new Vector3(-1.45f,1.16f,5.82f),new Vector3(-.72f,1.27f,6.35f),new Vector3(-.72f,1.27f,7.77f)})
            {
                for(int n=0;n<65 && Vector3.Distance(hand.transform.position,goal)>.005f;n++)
                {
                    hand.transform.position=Vector3.MoveTowards(hand.transform.position,goal,.034f);
                    yield return new WaitForFixedUpdate();
                }
            }
            yield return new WaitForSeconds(.28f);
            Assert.That(item.transform.position.x,Is.GreaterThan(-1.05f),"应能从冰箱取出餐盒");
            manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)item);
            yield return new WaitForSeconds(.78f);
            Assert.That(item.transform.position.y,Is.InRange(.98f,1.16f),"餐盒应稳放在料理台上");
            Assert.That(item.transform.position.z,Is.InRange(7.43f,8.04f));
            Object.Destroy(hand.gameObject);
        }

        [UnityTest] public IEnumerator HygieneDoorProtectsThePlayerAndFlushWorksWithOrWithoutTheLid()
        {
            foreach(var path in new[]{"11_LunarStation_LifeSupport","12_LunarStation_DayOne"})
            {
                yield return SceneManager.LoadSceneAsync(path);
                PreparationTestSteps.DisableSimulator();
                var session=Object.FindAnyObjectByType<StationMissionSession>();
                if(session!=null){session.enabled=false;yield return ExpansionTestSteps.Wake(session);}
                var wc=Object.FindAnyObjectByType<HygieneCompartment>();
                var player=Object.FindAnyObjectByType<XROrigin>();
                var manager=Object.FindAnyObjectByType<XRInteractionManager>();
                var hand=new GameObject("Crew hygiene test hand").AddComponent<PilotTestHand>();
                hand.interactionLayers=-1;
                void Press(XRSimpleInteractable button)
                {
                    hand.transform.position=button.transform.position;
                    manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)button);
                    Assert.That(hand.IsSelecting(button),Is.True);
                    manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)button);
                }
                var closed=wc.Leaf.position;
                PutEye(player,closed+new Vector3(0,.4f,-.64f));
                Press(wc.Outside);
                yield return new WaitForSeconds(.85f);
                Assert.That(wc.IsOpen && wc.Leaf.position.x<closed.x-.97f,Is.True);
                PutEye(player,closed+Vector3.up*.4f);
                Press(wc.Inside);
                yield return new WaitForSeconds(.5f);
                Assert.That(wc.IsOpen, Is.True,"人在门框内必须能继续通过");
                PutEye(player,closed+new Vector3(0,.38f,.62f));
                Press(wc.Inside);
                yield return new WaitForSeconds(.85f);
                Assert.That(wc.IsOpen,Is.False);
                Assert.That(Vector3.Distance(wc.Leaf.position,closed), Is.LessThan(.002f));
                var cover=wc.GetComponent<HabitatAppliance>();
                for(int n=0;n<2;n++)
                {
                    if (n>0) Press(cover.Handle);
                    yield return new WaitForSeconds(.85f);
                    Press(wc.Flush);
                    yield return new WaitForSeconds(.6f);
                    Assert.That(wc.Flushing,Is.True);
                    Assert.That(wc.transform.Find("Vacuum rinse jets").gameObject.activeSelf,Is.True);
                    Assert.That(cover.IsOpen,Is.EqualTo(n==1));
                    Press(wc.Flush);
                    yield return new WaitForSeconds(HygieneCompartment.CycleSeconds-.4f);
                    Assert.That(wc.Flushing,Is.False,"连续按键不能重启还未结束的冲洗循环");
                    Assert.That(wc.transform.Find("Vacuum rinse jets").gameObject.activeSelf,Is.False);
                }
                Press(wc.Inside);
                yield return new WaitForSeconds(.93f);
                Assert.That(wc.IsOpen,Is.True);
                Object.Destroy(hand.gameObject);
            }
        }

        [UnityTest] public IEnumerator BothShiftsKeepTheGalleyDoorwayPressureAndInteractiveFurnishings()
        {
            foreach(var path in new[]{"11_LunarStation_LifeSupport","12_LunarStation_DayOne"})
            {
                yield return SceneManager.LoadSceneAsync(path); PreparationTestSteps.DisableSimulator();yield return null;
                var annex=GameObject.Find("Crew Galley and Hygiene Compartment");Assert.That(annex,Is.Not.Null);
                var center=annex.transform.TransformPoint(new(0,1.3f,2));
                Assert.That(annex.GetComponent<BoxCollider>().bounds.Contains(center),Is.True);
                var day=Object.FindAnyObjectByType<DayOneMission>();
                if(day!=null)Assert.That(day.InsideHabitat(center),Is.True);
                var entry=annex.transform.position;
                Physics.SyncTransforms();
                Assert.That(Physics.CheckCapsule(entry+Vector3.up*.31f,entry+Vector3.up*1.65f,.28f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),Is.False,"A real capsule must fit through the lobby bulkhead.");
                CheckClearDoorway(annex.transform);
                var fixtures=annex.GetComponentsInChildren<HabitatAppliance>();
                Assert.That(fixtures.Select(f=>f.name),Is.EquivalentTo(new[]{"Refrigerator","Vacuum toilet compartment"}));
                foreach(var f in fixtures)
                {
                    Assert.That(f.Handle.colliders,Is.Not.Empty);
                    var closed=f.Hinge.localRotation;
                    f.Toggle();
                    float deadline=Time.time+1.25f; while(Time.time<deadline && Quaternion.Angle(closed,f.Hinge.localRotation)<78)yield return null;
                    Assert.That(Quaternion.Angle(closed,f.Hinge.localRotation),Is.GreaterThan(72));
                    f.Toggle();
                }
                var loose=annex.GetComponentsInChildren<XRGrabInteractable>();
                CollectionAssert.IsSubsetOf(new[]{"Crew drinking cup","Crew drinking flask","Crew meal tin","Chilled food pack",
                    "Lidded cooking pot","Skillet","Cooking spatula","Orange","Preserved meal","Fresh meal","Chilled drink"},loose.Select(x=>x.name));
                var food=annex.transform.Find("Refrigerator").GetComponentsInChildren<XRGrabInteractable>();
                Assert.That(food.Length, Is.GreaterThanOrEqualTo(10));
                foreach(var item in food)
                {
                    var p=item.transform.parent.InverseTransformPoint(item.transform.position);
                    Assert.That(Mathf.Abs(p.z), Is.LessThan(.33f),item.name);
                    Assert.That(p.y,Is.GreaterThan(.127f),item.name);
                }
                foreach(var g in loose){Assert.That(g.colliders,Is.Not.Empty);Assert.That(g.GetComponent<Rigidbody>().isKinematic,Is.False);}
                Assert.That(Object.FindAnyObjectByType<GuidedSurfaceRover>(),Is.Not.Null);
            }
        }
        [UnityTest,Category("PreviewCapture"),Timeout(180000)]
        public IEnumerator PhotographTheWorkingAnnexAndGroundedRoverInDaylight()
        {
            yield return PreparationTestSteps.Morning();
            var a=GameObject.Find("Crew Galley and Hygiene Compartment").transform;
            var rover=Object.FindAnyObjectByType<GuidedSurfaceRover>();
            CheckClearDoorway(a);
            var h=Object.FindAnyObjectByType<SuitHudPresenter>();
            var hud=new[]{h?.Hud,h?.WristControls,GameObject.Find("Suit Shoulder Lamps")}.Where(o=>o!=null && o.activeSelf).ToArray();
            foreach(var o in hud)o.SetActive(false);
            using var skipAvatar=UniformPresentationPreviewTests.SuppressTrackedAvatarsForCapture();
            try
            {
                var door=a.position;
                Physics.SyncTransforms();
                Assert.That(Physics.CheckCapsule(door+Vector3.up*.31f,door+Vector3.up*1.65f,.28f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),Is.False);
                Capture("01-lobby-to-galley",a.TransformPoint(new(0,1.56f,-2.28f)),a.TransformPoint(new(-.20f,1.25f,2.1f)),67);
                var fixtures=a.GetComponentsInChildren<HabitatAppliance>();
                foreach(var f in fixtures)f.Toggle();
                yield return new WaitForSeconds(.97f);
                Capture("02-galley-and-open-refrigerator",a.TransformPoint(new(.96f,1.57f,.67f)),
                    a.TransformPoint(new(-1.85f,1.0f,2.50f)),70);
                Capture("03-vacuum-toilet",a.TransformPoint(new(2.62f,1.55f,1.25f)),
                    a.TransformPoint(new(2.22f,.77f,3.54f)),58);
                var wheels=rover.transform.Cast<Transform>().Where(t=>t.name.StartsWith("Survey wheel ")).ToArray();
                Assert.That(wheels.Length,Is.EqualTo(4));
                foreach(var wheel in wheels)
                {
                    var p=wheel.position;
                    Assert.That(GuidedSurfaceRover.Floor(rover.Terrain,new(p.x,p.z),out var floor),Is.True);
                    var tire=wheel.Find("Wire tire").GetComponent<Renderer>();
                    float low=float.PositiveInfinity;
                    foreach(var mesh in wheel.GetComponentsInChildren<MeshFilter>())
                        foreach(var vertex in mesh.sharedMesh.vertices)
                        {
                            var v=mesh.transform.TransformPoint(vertex);
                            Assert.That(GuidedSurfaceRover.Floor(rover.Terrain,new(v.x,v.z),out var h0),Is.True);
                            low=Mathf.Min(low,v.y-h0.point.y);
                        }
                    Assert.That(low,Is.InRange(-.022f,.003f),wheel.name+" rendered tread must touch its actual local terrain.");
                    Assert.That(tire.bounds.min.y,Is.EqualTo(floor.point.y).Within(.11f),wheel.name+" tire needs physical contact at rest.");
                }
                var rv=rover.transform;
                var sceneEye=StandingEye(rover,rv.position+new Vector3(3.65f,0,1.05f),1.64f);
                var target=rv.position+Vector3.up*.71f;
                Assert.That(!Physics.Linecast(sceneEye,target,out var block,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    block.collider.transform.IsChildOf(rv),Is.True,"The exterior camera cannot be placed inside the habitat.");
                Capture("04-rover-at-north-stop",sceneEye,target,54);
                var closeEye=StandingEye(rover,rv.TransformPoint(new(-2.10f,0,1.23f)),1.0f);
                Capture("05-tire-and-regolith",closeEye,rv.TransformPoint(new(-.76f,.31f,.78f)),50);
            }
            finally{foreach(var o in hud)if(o!=null)o.SetActive(true);}
        }

        static Vector3 StandingEye(GuidedSurfaceRover rover,Vector3 desired,float eyeHeight)
        {
            Assert.That(GuidedSurfaceRover.Floor(rover.Terrain,new(desired.x,desired.z),out var floor),Is.True);
            Assert.That(floor.normal.y,Is.GreaterThan(.85f),"Picture requires a surface suitable for a standing player.");
            var feet=floor.point+Vector3.up*.03f;
            var blockers=Physics.OverlapCapsule(feet+Vector3.up*.22f,feet+Vector3.up*1.52f,.22f,~0,QueryTriggerInteraction.Ignore);
            Assert.That(blockers.Any(c=>c!=rover.Terrain),Is.False,"The photographed viewpoint must fit a real player capsule.");
            return feet+Vector3.up*eyeHeight;
        }

        [UnityTest] public IEnumerator NoGapsInRenderedGroundAroundTheRoverCabinAndDismounts()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");PreparationTestSteps.DisableSimulator();yield return null;
            var rover=Object.FindAnyObjectByType<GuidedSurfaceRover>();
            var surface=rover.Terrain;
            Assert.That(surface.enabled && surface.gameObject.activeInHierarchy && surface.GetComponent<MeshRenderer>().enabled,Is.True);
            Assert.That(surface.sharedMesh,Is.SameAs(surface.GetComponent<MeshFilter>().sharedMesh));
            // Beyond the walkable tile the station displays a stitched, visual-only ridge mesh.
            // Probe its actual render triangles as well, without adding collision to the production landscape.
            var distant=surface.transform.parent.Find("Distant crater ridges").GetComponent<MeshFilter>();
            Assert.That(distant.gameObject.activeInHierarchy && distant.GetComponent<Renderer>().enabled,Is.True);
            var farProbe=new GameObject("Distant mesh visibility probe");
            farProbe.transform.SetPositionAndRotation(distant.transform.position,distant.transform.rotation);
            farProbe.transform.localScale=distant.transform.lossyScale;
            var far=farProbe.AddComponent<MeshCollider>();far.sharedMesh=distant.sharedMesh;Physics.SyncTransforms();
            void SeeGround(Vector3 eye)
            {
                foreach(float degree in new[]{-10f,-28f})
                    for(int bearing=0;bearing<360;bearing+=30)
                    {
                        var dir=Quaternion.Euler(-degree,bearing,0)*Vector3.forward;
                        var ray=new Ray(eye,dir);
                        Assert.That(surface.Raycast(ray,out _,150)||far.Raycast(ray,out _,600),Is.True,
                            "The visible mesh must fill downward views from the actual rider or dismount eye near "+eye+" bearing "+bearing);
                    }
            }
            try {
            var path=rover.Circuit;
            for(int i=0;i<path.Length;i++)
            {
                Assert.That(GuidedSurfaceRover.Floor(surface,path[i],out var center),Is.True);
                SeeGround(center.point+Vector3.up*1.60f);
                var along=(path[(i+1)%path.Length]-path[i]).normalized;var side=new Vector2(along.y,-along.x);
                int exits=0;
                foreach(float sign in new[]{-1f,1f})
                {
                    if(!GuidedSurfaceRover.Floor(surface,path[i]+sign*side*1.65f,out var floor)||floor.normal.y<.82f)continue;
                    var foot=floor.point+Vector3.up*.04f;
                    if(Physics.OverlapCapsule(foot+Vector3.up*.25f,foot+Vector3.up*1.56f,.25f,~0,QueryTriggerInteraction.Ignore)
                        .Any(c=>c!=surface && !c.transform.IsChildOf(rover.transform)))continue;
                    exits++;SeeGround(foot+Vector3.up*1.60f);
                }
                Assert.That(exits,Is.GreaterThan(0),"At least one usable dismount needs continuous terrain at waypoint "+i);
            }
            } finally {Object.DestroyImmediate(farProbe);}
        }

        static void CheckClearDoorway(Transform annex)
        {
            var corridor=new Bounds(annex.position+Vector3.up*1.35f+Vector3.back*.05f,new Vector3(1.70f,1.68f,.78f));
            foreach(string name in new[]{"Habitat Environmental Console","Habitat Supply Console"})
            {
                var canvas=GameObject.Find(name).GetComponent<RectTransform>();var corners=new Vector3[4];canvas.GetWorldCorners(corners);
                var box=new Bounds(corners[0],Vector3.zero);foreach(var corner in corners)box.Encapsulate(corner);
                Assert.That(box.Intersects(corridor),Is.False,name+" would intercept controller rays and block the doorway view.");
                var housing=canvas.parent.Find(name+" Housing");
                foreach(var r in housing.GetComponentsInChildren<Renderer>())
                    Assert.That(r.bounds.Intersects(corridor),Is.False,r.name+" intrudes into the entrance.");
            }
            // Test the actual saved mesh faces. Imported room meshes span the whole lobby,
            // so their AABBs alone cannot establish that the center opening is visible.
            var extra=new System.Collections.Generic.List<MeshCollider>();
            try
            {
                var ground=annex.parent.parent;
                foreach(var m in ground.GetComponentsInChildren<MeshFilter>())
                {
                    var r=m.GetComponent<MeshRenderer>();if(r==null||!r.enabled||m.sharedMesh==null||!r.bounds.Intersects(corridor))continue;
                    var probe=new GameObject(m.name+" visibility probe");
                    probe.transform.SetPositionAndRotation(m.transform.position,m.transform.rotation);probe.transform.localScale=m.transform.lossyScale;
                    var c=probe.AddComponent<MeshCollider>();c.sharedMesh=m.sharedMesh;extra.Add(c);
                }
                Physics.SyncTransforms();
                foreach(float x in new[]{-.68f,0f,.68f})foreach(float y in new[]{.72f,1.42f,1.78f,2.04f})
                {
                    var ray=new Ray(annex.TransformPoint(new Vector3(x,y,-.55f)),annex.forward);
                    foreach(var c in extra)Assert.That(c.Raycast(ray,out _,1.0f),Is.False,c.name+" blocks the visible entrance at "+x+","+y);
                }
            }
            finally{foreach(var c in extra)Object.DestroyImmediate(c.gameObject);}
        }

        static void Capture(string name,Vector3 position,Vector3 target,float fov)
        {
            string folder=Path.GetFullPath("Logs/Dec9/StandbyHabitat");Directory.CreateDirectory(folder);
            var cameraObject=new GameObject("Habitat inspection camera");var camera=cameraObject.AddComponent<Camera>();
            camera.CopyFrom(Camera.main);camera.enabled=false;camera.stereoTargetEye=StereoTargetEyeMask.None;
            camera.nearClipPlane=.035f;camera.fieldOfView=fov;
            camera.transform.SetPositionAndRotation(position,Quaternion.LookRotation(target-position,Vector3.up));
            var targetTexture=RenderTexture.GetTemporary(1080,720,24);
            var pixels=new Texture2D(1080,720,TextureFormat.RGB24,false);var old=RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=targetTexture});
                RenderTexture.active=targetTexture;pixels.ReadPixels(new Rect(0,0,1080,720),0,0);pixels.Apply();
                PreviewEvidence.Write(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());
            }
            finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(targetTexture);Object.Destroy(pixels);Object.Destroy(cameraObject);}
        }
        [UnityTest] public IEnumerator ManualRoverBoardsLocallyBrakesTurnsReversesAndCompletesSurvey()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");PreparationTestSteps.DisableSimulator();yield return null;
            var rover=Object.FindAnyObjectByType<GuidedSurfaceRover>();Assert.That(rover,Is.Not.Null);
            var player=Object.FindAnyObjectByType<XROrigin>();var body=player.GetComponent<CharacterController>();
            var locomotion=player.GetComponentsInChildren<LocomotionProvider>(true);
            Assert.That(rover.Circuit.Length,Is.GreaterThan(24)); Assert.That(rover.Controls.colliders.Count,Is.EqualTo(2));
            Assert.That(rover.TryBoard(),Is.False,"A remote controller ray cannot board across the habitat.");
            PutEye(player,rover.Seat.position+rover.transform.right*1.55f+Vector3.up*.69f);
            var original=locomotion.Select(p=>p.enabled).ToArray();
            Assert.That(rover.TryBoard(),Is.True);Assert.That(body.enabled,Is.False);Assert.That(locomotion.All(p=>!p.enabled),Is.True);
            var start=rover.transform.position; var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position=start+rover.transform.forward*.95f+Vector3.up*.84f;
            Physics.SyncTransforms();rover.Advance(.06f,Vector2.up);
            Assert.That(rover.Moving,Is.False);Assert.That(rover.Occupied,Is.True);
            Assert.That(Vector3.Distance(start,rover.transform.position),Is.LessThan(.001f));
            Assert.That(rover.TryExit(),Is.True);Assert.That(body.enabled,Is.True);
            CollectionAssert.AreEqual(original,locomotion.Select(p=>p.enabled).ToArray());
            obstacle.SetActive(false); Object.Destroy(obstacle); Physics.SyncTransforms();
            Assert.That(rover.TryBoard(),Is.True);
            Assert.That(rover.Moving,Is.False);
            var heading = rover.transform.forward;
            for (int i = 0; i < 21; ++i) rover.Advance(.06f, Vector2.up);
            var moved = Vector3.Dot(rover.transform.position - start, heading);
            Assert.That(moved, Is.GreaterThan(GroundCrewController.SurfaceSpeed),
                $"车速必须高于步行。位置 {rover.transform.position:F2}");
            for (int i = 0; i < 10; ++i) rover.Advance(.06f, Vector2.zero);
            Assert.That(rover.Moving, Is.False);
            var stop = rover.transform.position;
            for (int i = 0; i < 10; ++i) rover.Advance(.06f, Vector2.right);
            Assert.That(Vector3.Angle(heading, rover.transform.forward), Is.InRange(30f, 35f));
            for (int i = 0; i < 10; ++i) rover.Advance(.06f, Vector2.left);
            for (int i = 0; i < 16; ++i) rover.Advance(.06f, Vector2.down);
            Assert.That(Vector3.Dot(rover.transform.position - stop, heading), Is.LessThan(-1.5f));
            for (int pass = 0; pass < 12 && !rover.SurveyCompleted; ++pass)
                for (int i = 0; i < 24; ++i)
                    rover.Advance(.06f, i < 16 ? (pass % 2 == 0 ? Vector2.up * .62f : Vector2.down) : Vector2.zero);
            Assert.That(rover.SurveyCompleted, Is.True, $"里程 {rover.Travel}/{rover.SurveyDistance}");
            Assert.That(rover.Occupied, Is.True, "达到勘测目标后仍可继续驾驶");
            Assert.That(rover.TryExit(), Is.True);
            Assert.That(body.enabled,Is.True);CollectionAssert.AreEqual(original,locomotion.Select(p=>p.enabled).ToArray());
            var cam=player.Camera.transform.position; Assert.That(GuidedSurfaceRover.Floor(rover.Terrain,new(cam.x,cam.z),out var floor),Is.True);
            Assert.That(cam.y-floor.point.y,Is.EqualTo(player.CameraInOriginSpaceHeight+.045f).Within(.08f));
        }
    }
}
