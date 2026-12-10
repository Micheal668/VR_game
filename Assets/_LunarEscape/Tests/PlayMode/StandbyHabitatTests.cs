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
                Assert.That(loose.Select(x=>x.name),Is.EquivalentTo(new[]{"Crew drinking cup","Crew drinking flask","Crew meal tin","Chilled food pack"}));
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
        [UnityTest] public IEnumerator RoverBoardsLocallyStopsForObstaclesAndFinishesItsLoop()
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
            Physics.SyncTransforms();rover.Advance(.06f);
            Assert.That(rover.Moving,Is.False);Assert.That(rover.Occupied,Is.True);
            Assert.That(Vector3.Distance(start,rover.transform.position),Is.LessThan(.001f));
            Assert.That(rover.TryExit(),Is.True);Assert.That(body.enabled,Is.True);
            CollectionAssert.AreEqual(original,locomotion.Select(p=>p.enabled).ToArray());
            obstacle.SetActive(false); Object.Destroy(obstacle); Physics.SyncTransforms();
            Assert.That(rover.TryBoard(),Is.True); float travel=0;
            for(int i=0;i<1500 && rover.Moving;i++)
            {
                var old=rover.transform.position;rover.Advance(.06f);
                travel+=Vector3.Distance(old,rover.transform.position);
            }
            Assert.That(travel,Is.GreaterThan(23));Assert.That(rover.Moving,Is.False);
            Assert.That(rover.Occupied,Is.False,"The circuit finishes at its stop and returns a grounded player.");
            Assert.That(Vector3.Distance(start,rover.transform.position),Is.LessThan(.55f));
            Assert.That(body.enabled,Is.True);CollectionAssert.AreEqual(original,locomotion.Select(p=>p.enabled).ToArray());
            var cam=player.Camera.transform.position; Assert.That(GuidedSurfaceRover.Floor(rover.Terrain,new(cam.x,cam.z),out var floor),Is.True);
            Assert.That(cam.y-floor.point.y,Is.EqualTo(player.CameraInOriginSpaceHeight+.045f).Within(.08f));
        }
    }
}
