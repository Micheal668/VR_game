using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using static LunarEscape.Editor.LunarToolBuilder;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static class StandbyHabitatBuilder
    {
        const string Name = "North Crew Annex and Survey Rover";
        const string MeshDir = "Assets/_LunarEscape/Art/StationExpansion/Meshes/";
        static GameObject Box(Transform p,string n,Vector3 pos,Vector3 size,string mat,bool solid=true,Quaternion? rot=null)
            => Prim(p,n,PrimitiveType.Cube,pos,size,mat,rot,solid);
        static GameObject Drum(Transform p,string n,Vector3 pos,Vector3 size,string mat,Quaternion? rot=null,bool solid=false)
            => Prim(p,n,PrimitiveType.Cylinder,pos,size,mat,rot,solid);
        static XRSimpleInteractable Button(Transform p,params Collider[] faces)
        {
            var b=p.gameObject.AddComponent<XRSimpleInteractable>();b.colliders.Clear();b.colliders.AddRange(faces);return b;
        }
        public static void Apply(Transform ground, MeshCollider terrain)
        {
            if(ground==null||terrain==null)throw new ArgumentException("Crew annex needs the ground root and the physical lunar terrain.");
            var old=ground.Find(Name); if(old!=null)Object.DestroyImmediate(old.gameObject);
            var root=Frame(ground,Name,Vector3.zero);
            OpenLobbyDoorway(ground,root);
            var annex=Frame(root,"Crew Galley and Hygiene Compartment",new(0,0,4));
            BuildAnnex(annex);
            // The same physical display and housing serve the morning workboard and the incident instruments.
            // Their back plates touch the solid panels on either side of the lobby opening.
            PlaceBulkheadConsole(ground,"Habitat Environmental Console",-2.49f);
            PlaceBulkheadConsole(ground,"Habitat Supply Console",2.10f);
            var volume=annex.gameObject.AddComponent<BoxCollider>();volume.isTrigger=true;
            volume.size=new(6.7f,3.3f,4.4f);volume.center=new(0,1.65f,2.1f);
            var life=Object.FindAnyObjectByType<LifeSupportMission>(FindObjectsInactive.Include);
            if(life!=null)
            {
                var rooms=new SerializedObject(life).FindProperty("additionalHabitatVolumes");
                var keep=new List<BoxCollider>();
                for(int i=0;i<rooms.arraySize;i++)
                    if(rooms.GetArrayElementAtIndex(i).objectReferenceValue is BoxCollider c && c!=null)keep.Add(c);
                keep.Add(volume);life.ConfigureExpansion(keep.ToArray());EditorUtility.SetDirty(life);
            }
            Physics.SyncTransforms();
            BuildRover(root,terrain);
            Physics.SyncTransforms();
        }
        static void PlaceBulkheadConsole(Transform ground,string name,float x)
        {
            var canvas=ground.GetComponentsInChildren<RectTransform>(true).Single(t=>t.name==name);
            var housing=canvas.parent.Find(name+" Housing");
            if(housing==null)throw new InvalidOperationException("Housing missing for "+name);
            var pos=ground.TransformPoint(new Vector3(x,2.14f,3.717f));
            canvas.SetPositionAndRotation(pos,ground.rotation); housing.SetPositionAndRotation(pos,ground.rotation);
            EditorUtility.SetDirty(canvas);EditorUtility.SetDirty(housing);
        }
        // Replace a two-metre opening in only the north wall. Rebuilds always start with the original baked lobby meshes.
        // Top/bottom/side caps of the opening are covered by the new structural frame.
        static void OpenLobbyDoorway(Transform ground,Transform root)
        {
            var arc=ground.Find("Expanded Station Story");
            var wall=arc.Find("Architecture Collisions/Lobby north").GetComponent<BoxCollider>();
            wall.enabled=false;EditorUtility.SetDirty(wall);
            foreach(var f in arc.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name.StartsWith("Lobby__")))
            {
                var original=AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir+f.name+".asset");
                if(original==null || !original.isReadable)throw new InvalidOperationException("Missing lobby source "+f.name);
                var verts=original.vertices; var idx=original.triangles;
                var clone=Object.Instantiate(original); var kept=new List<int>();
                // Remove the north wall panels as whole faces. New insulated panels flank the doorway.
                for(int i=0;i<idx.Length;i+=3)
                {
                    bool north=true;
                    for(int j=0;j<3;j++)
                    {var p=f.transform.TransformPoint(verts[idx[i+j]]);
                     if(p.z<3.72f||p.z>4.22f||p.y<-.01f||p.y>3.32f){north=false;break;}}
                    if(!north){kept.Add(idx[i]);kept.Add(idx[i+1]);kept.Add(idx[i+2]);}
                }
                if(kept.Count==idx.Length){Object.DestroyImmediate(clone);continue;}
                clone.name="Annex opening "+f.name; clone.triangles=kept.ToArray();clone.RecalculateBounds();
                f.sharedMesh=ImportStationGeometry.SaveMesh(clone,MeshDir+clone.name+".asset");
                if(PrefabUtility.IsPartOfPrefabInstance(f))PrefabUtility.RecordPrefabInstancePropertyModifications(f);EditorUtility.SetDirty(f);
            }
            foreach(float side in new[]{-1f,1f})
            {
                Box(root,"Pressure bulkhead",new(side*2.50f,1.65f,4),new(3,3.30f,.22f),"EX_Shell");
                Box(root,"Insulated wall panel",new(side*2.5f,1.8f,3.865f),new(2.67f,1.95f,.046f),"EX_White",false);
                Box(root,"Scuff rail",new(side*2.50f,.40f,3.868f),new(2.98f,.54f,.05f),"EX_Blue",false);
                Box(root,"Access jamb",new(side*1.01f,1.23f,4),new(.14f,2.46f,.34f),"EX_Trim");
            }
            Box(root,"Pressure lintel",new(0,2.86f,4),new(2.08f,.88f,.28f),"EX_Shell");
            Sign(root,"Galley doorway plate","БЫТ  /  HAB   03",new(0,2.72f,3.84f),new(1.7f,.28f),.79f);
        }
        static void Sign(Transform p,string n,string text,Vector3 pos,Vector2 size,float font,Quaternion? facing=null)
        {
            var t=Text(p,n,pos,facing??Quaternion.identity,size,font,Color.white);t.text=text;
            t.enableAutoSizing=true;t.fontSizeMin=font*.50f;t.fontSizeMax=font;
        }
        static void BuildAnnex(Transform a)
        {
            var deck=Box(a,"Galley pressure deck",new(0,-.12f,2.12f),new(6.7f,.24f,4.26f),"EX_Floor");
            deck.AddComponent<TeleportationArea>();
            Box(a,"Radiation shield roof",new(0,3.37f,2.12f),new(6.76f,.20f,4.32f),"EX_Shell");
            Box(a,"North end cap",new(0,1.65f,4.22f),new(6.7f,3.30f,.17f),"EX_Shell");
            foreach(float x in new[]{-3.30f,3.30f})
            {
                Box(a,"Ribbed side wall",new(x,1.65f,2.12f),new(.18f,3.3f,4.26f),"EX_White");
                foreach(float z in new[]{.22f,1.85f,3.95f})Box(a,"Frame rib",new(x*.982f,1.66f,z),new(.18f,3.25f,.095f),"EX_Trim",false);
            }
            for(int i=-2;i<=2;i++)
            {
                Box(a,"Radiator fin",new(i*1.22f,3.55f,2.1f),new(.12f,.18f,4.18f),"EX_White",false);
                Box(a,"Deck weld",new(i*1.22f,.002f,2.1f),new(.014f,.004f,4.17f),"EX_Trim",false);
            }
            foreach(float z in new[]{1.1f,3.3f})
            {
                Box(a,"Recessed galley strip",new(0,3.23f,z),new(4.6f,.054f,.13f),"EX_Light",false);
                var l=Frame(a,"Galley light",new(0,2.87f,z)).gameObject.AddComponent<Light>();
                l.type=LightType.Point;l.intensity=2.2f;l.range=4.8f;l.color=new(.87f,.95f,1f);l.shadows=LightShadows.None;
            }
            var galley=Frame(a,"Galley counter",new(-1.40f,0,3.77f));
            Box(galley,"Meal preparation surface",new(0,.91f,0),new(2.9f,.09f,.64f),"EX_White");
            foreach(float x in new[]{-1.17f,1.17f})Box(galley,"Stowage locker",new(x,.43f,0),new(.50f,.85f,.57f),"EX_Blue");
            Box(galley,"Rail",new(0,1.04f,.285f),new(2.84f,.07f,.04f),"EX_Copper");
            Box(galley,"Splash panel",new(0,1.42f,.31f),new(2.88f,.78f,.04f),"EX_Trim",false);
            Sign(galley,"Kitchen inventory label","ПИТАНИЕ   /   GALLEY",new(0,1.63f,.278f),new(1.9f,.20f),.55f);
            Mug(galley,new(-.68f,.962f,-.10f));
            Bottle(galley,new(.16f,.962f,-.04f));
            var tray=Frame(galley,"Crew meal tin",new(.87f,1.003f,-.035f));
            Box(tray,"Insulated serving tin",Vector3.zero,new(.27f,.096f,.17f),"EX_White");
            Box(tray,"Blue latch",new(0,.013f,-.089f),new(.067f,.058f,.024f),"EX_Blue",false);Grab(tray,.31f);
            Refrigerator(a); Toilet(a);
        }
        static void Refrigerator(Transform a)
        {
            var fridge=Frame(a,"Refrigerator",new(-2.66f,0,1.65f),Quaternion.Euler(0,90,0));
            Box(fridge,"Insulated back",new(0,.91f,.38f),new(.91f,1.82f,.10f),"EX_White");
            foreach(float x in new[]{-.433f,.433f})Box(fridge,"Insulated side",new(x,.91f,0),new(.066f,1.82f,.76f),"EX_White");
            foreach(float y in new[]{.075f,1.765f})Box(fridge,"Insulated casing",new(0,y,0),new(.91f,.11f,.76f),"EX_White");
            foreach(float y in new[]{.54f,1.04f,1.42f})Box(fridge,"Cold shelf",new(0,y,0),new(.79f,.035f,.64f),"EX_Trim");
            var packet=Frame(fridge,"Chilled food pack",new(.03f,1.114f,-.025f));
            Box(packet,"Meal pouch",Vector3.zero,new(.22f,.107f,.14f),"EX_Copper");
            Box(packet,"Pack seal",new(0,.06f,0),new(.23f,.014f,.15f),"EX_White",false);Grab(packet,.20f);
            var hinge=Frame(fridge,"Refrigerator hinge",new(-.45f,0,-.405f));
            Box(hinge,"Thermal door",new(.45f,.91f,0),new(.90f,1.8f,.065f),"EX_White");
            Box(hinge,"Cooling controls",new(.45f,1.46f,-.046f),new(.39f,.20f,.032f),"EX_Blue",false);
            Sign(hinge,"Cold chain","04°C",new(.45f,1.47f,-.07f),new(.34f,.13f),.42f);
            var h=Box(hinge,"Refrigerator handle",new(.77f,1.09f,-.093f),new(.06f,.38f,.085f),"EX_Trim");
            var btn=Button(h.transform,h.GetComponent<Collider>());
            fridge.gameObject.AddComponent<HabitatAppliance>().Configure(hinge,btn,new(0,108,0));
            // Local -Z is the front. Rotate the unit towards the galley aisle.
            fridge.localRotation=Quaternion.Euler(0,-90,0);
        }
        static void Toilet(Transform a)
        {
            var wc=Frame(a,"Vacuum toilet compartment",new(2.23f,0,3.50f));
            Box(wc,"Privacy bulkhead",new(-.98f,1.16f,-.40f),new(.09f,2.32f,2.04f),"EX_White");
            Box(wc,"Privacy return",new(-.69f,1.16f,-1.38f),new(.63f,2.32f,.09f),"EX_White");
            Sign(wc,"WC sign","WC  /  САНУЗЕЛ",new(-.68f,1.70f,-1.438f),new(.57f,.24f),.48f);
            Box(wc,"Waste separator",new(0,.43f,.27f),new(.54f,.84f,.42f),"EX_Blue");
            Drum(wc,"Vacuum bowl",new(0,.44f,-.10f),new(.60f,.10f,.66f),"EX_White",solid:true);
            Drum(wc,"Dark recessed pan",new(0,.544f,-.12f),new(.385f,.006f,.45f),"EX_Trim");
            Box(wc,"Flush panel",new(0,1.06f,.28f),new(.46f,.34f,.14f),"EX_White");
            var hinge=Frame(wc,"Seat cover hinge",new(0,.573f,.16f));
            var lid=Drum(hinge,"Seat cover",new(0,0,-.25f),new(.58f,.025f,.61f),"EX_White");
            var coverCol=lid.AddComponent<BoxCollider>();
            var b=Button(lid.transform,coverCol);
            wc.gameObject.AddComponent<HabitatAppliance>().Configure(hinge,b,new(85,0,0));
            foreach(float x in new[]{-.42f,.42f})
                Drum(wc,"Seat handrail",new(x,.78f,-.11f),new(.04f,.22f,.04f),"EX_Copper",Quaternion.Euler(90,0,0));
        }
        static void Mug(Transform parent,Vector3 position)
        {
            var mug=Frame(parent,"Crew drinking cup",position);
            Drum(mug,"Insulated cup",new(0,.059f,0),new(.09f,.059f,.09f),"EX_White");
            Drum(mug,"Dark inner rim",new(0,.119f,0),new(.074f,.0015f,.074f),"EX_Trim");
            foreach(float y in new[]{.033f,.094f})Box(mug,"Cup handle bracket",new(.052f,y,0),new(.046f,.013f,.018f),"EX_Copper",false);
            Box(mug,"Cup handle",new(.073f,.064f,0),new(.012f,.070f,.018f),"EX_Copper",false);
            var c=mug.gameObject.AddComponent<BoxCollider>();c.center=new(.008f,.061f,0);c.size=new(.12f,.12f,.087f);Grab(mug,.18f);
        }
        static void Bottle(Transform parent,Vector3 position)
        {
            var bottle=Frame(parent,"Crew drinking flask",position);
            Drum(bottle,"Insulated flask",new(0,.111f,0),new(.097f,.11f,.097f),"EX_Blue");
            Drum(bottle,"Screw cap",new(0,.239f,0),new(.059f,.024f,.059f),"EX_Trim");
            Drum(bottle,"Flask stripe",new(0,.174f,0),new(.099f,.012f,.099f),"EX_Copper");
            var c=bottle.gameObject.AddComponent<CapsuleCollider>();c.center=new(0,.128f,0);c.height=.256f;c.radius=.049f;Grab(bottle,.42f);
        }
        static void Grab(Transform t,float mass)
        {
            var rb=t.gameObject.AddComponent<Rigidbody>();rb.mass=mass;rb.interpolation=RigidbodyInterpolation.Interpolate;
            var g=t.gameObject.AddComponent<XRGrabInteractable>();g.colliders.Clear();g.colliders.AddRange(t.GetComponentsInChildren<Collider>());
            InstallGrabComfort.ConfigurePhysicalGrab(g);g.useDynamicAttach=true;
            t.gameObject.AddComponent<ReturnFallenTool>().ConfigureFloorRecovery(-1.5f);
        }
        static Vector2[] PickCircuit(MeshCollider terrain)
        {
            // Search progressively smaller loops. Sample the full vehicle envelope well below the runtime step spacing of its own length.
            const int count=96;
            var hits=new Collider[80];
            var radii=new[]{new Vector2(7,2.4f),new Vector2(6,2.5f),new Vector2(5,2.7f),new Vector2(6.6f,4.7f)};
            int noFloor=0, grade=0, axle=0, blocked=0; var obstacles=new Dictionary<string,int>();
            foreach(var r in radii)foreach(float cz in new[]{12f,12.5f,13f,11.5f,13.5f,14f,10.5f,15f,16f,18f,20f,23f})
            foreach(float cx in new[]{0f,2f,-2f,4f,-4f,6f,-6f,8f,-8f,10f,-10f,12f,-12f,14f,-14f,18f,-18f,22f,-22f})
            {
                var route=new Vector2[count];bool good=true;
                for(int i=0;i<count && good;i++)
                {
                    float a=2*Mathf.PI*i/count;
                    var p=route[i]=new Vector2(cx+Mathf.Sin(a)*r.x,cz-Mathf.Cos(a)*r.y);
                    if(!GuidedSurfaceRover.Floor(terrain,p,out var g)){noFloor++;good=false;break;} if(g.normal.y<.85f){grade++;good=false;break;}
                    var tangent=new Vector3(Mathf.Cos(a)*r.x,0,Mathf.Sin(a)*r.y).normalized;
                    var yaw=Quaternion.LookRotation(tangent);
                    foreach(float sx in new[]{-.79f,.79f})foreach(float sz in new[]{-.94f,.94f})
                    {
                        var w=g.point+yaw*new Vector3(sx,0,sz);
                        if(!GuidedSurfaceRover.Floor(terrain,new(w.x,w.z),out var h)||h.normal.y<.79f||Mathf.Abs(h.point.y-g.point.y)>.39f){axle++;good=false;break;}
                    }
                    int n=Physics.OverlapBoxNonAlloc(g.point+Vector3.up*.89f,new(1.11f,.77f,1.53f),hits,yaw,~0,QueryTriggerInteraction.Ignore);
                    if(n>=hits.Length)good=false;
                    for(int j=0;j<n;j++)
                    {
                        if(hits[j]==terrain)continue;
                        var name=hits[j].name; obstacles.TryGetValue(name,out int before);obstacles[name]=before+1;blocked++;good=false;
                    }
                }
                if(good){Debug.Log($"ROVER_CIRCUIT center=({cx},{cz}) radii={r} samples={count}");return route;}
            }
            throw new InvalidOperationException($"North survey route failed. No terrain {noFloor}, steep center {grade}, wheel support {axle}, obstacles {blocked}: " + string.Join(", ",obstacles.OrderByDescending(x=>x.Value).Take(12).Select(x=>x.Key+"="+x.Value)));
        }
        static void BuildRover(Transform root,MeshCollider terrain)
        {
            var surveyed=PickCircuit(terrain);
            // Put the stop on the far side of the loop. Boarding, dismount and the display remain clear of the north wall.
            var route=Enumerable.Range(0,surveyed.Length).Select(i=>surveyed[(i+surveyed.Length*3/8)%surveyed.Length]).ToArray();
            GuidedSurfaceRover.Floor(terrain,route[0],out var first);
            var rv=Frame(root,"North Rim Survey Rover",Vector3.zero);var dir=route[1]-route[0];
            rv.SetPositionAndRotation(first.point,Quaternion.LookRotation(new(dir.x,0,dir.y)));
            Box(rv,"Pressurized battery tray",new(0,.39f,0),new(1.30f,.28f,2.38f),"EX_Blue");
            Box(rv,"Crew foot deck",new(0,.56f,0),new(1.61f,.085f,2.42f),"EX_Floor");
            Box(rv,"Driver seat",new(0,.76f,-.19f),new(.70f,.20f,.67f),"EX_Fabric");
            Box(rv,"Suspended seat back",new(0,1.01f,-.52f),new(.71f,.55f,.13f),"EX_Fabric",true,Quaternion.Euler(-8,0,0));
            Box(rv,"Instrument panel",new(0,1.0f,.65f),new(1.28f,.38f,.34f),"EX_White");
            Box(rv,"Dash fascia",new(0,1.0f,.468f),new(1.13f,.29f,.04f),"EX_Trim",false);
            foreach(float x in new[]{-.50f,.50f})
            {
                Box(rv,"Headlamp bracket",new(x,.71f,1.13f),new(.24f,.18f,.18f),"EX_Trim",false);
                Drum(rv,"Headlamp lens",new(x,.71f,1.238f),new(.142f,.018f,.14f),"EX_Light",Quaternion.Euler(90,0,0));
                Box(rv,"Rear equipment locker",new(x,.75f,-.94f),new(.40f,.35f,.48f),"EX_Shell");
                Box(rv,"Latch",new(x,.77f,-1.19f),new(.107f,.06f,.025f),"EX_Copper",false);
            }
            var wheels=new List<Transform>();
            foreach(float x in new[]{-.80f,.80f})foreach(float z in new[]{-.91f,.91f})
            {
                var w=Frame(rv,"Survey wheel "+wheels.Count,new(x,.3f,z));wheels.Add(w);
                var wp=w.position; GuidedSurfaceRover.Floor(terrain,new(wp.x,wp.z),out var h);w.position=new(wp.x,h.point.y+.30f,wp.z);
                Drum(w,"Wire tire",Vector3.zero,new(.60f,.107f,.60f),"EX_Trim",Quaternion.Euler(0,0,90));
                Drum(w,"Wheel hub",new(Mathf.Sign(x)*.115f,0,0),new(.31f,.022f,.31f),"EX_White",Quaternion.Euler(0,0,90));
                for(int t=0;t<12;t++)
                {
                    var q=Quaternion.Euler(t*30,0,0);
                    Box(w,"Tread",q*new Vector3(0,.294f,0),new(.20f,.014f,.054f),"EX_Floor",false,q);
                }
                float min=float.PositiveInfinity;
                foreach(var mf in w.GetComponentsInChildren<MeshFilter>())
                    foreach(var vertex in mf.sharedMesh.vertices)
                    {
                        var world=mf.transform.TransformPoint(vertex);
                        if(GuidedSurfaceRover.Floor(terrain,new(world.x,world.z),out var soil))
                            min=Mathf.Min(min,world.y-soil.point.y);
                    }
                if(!float.IsFinite(min))throw new InvalidOperationException("Wheel has no ground support.");
                w.position-=Vector3.up*(min+.010f); // Press the loaded tread 10 mm into regolith.
                var sphere=w.gameObject.AddComponent<SphereCollider>();sphere.radius=.28f;
                Box(rv,"Fender",new(x,.665f,z),new(.30f,.07f,.80f),"EX_White",false);
                Box(rv,"Wheel suspension",new(x*.78f,.36f,z),new(.29f,.10f,.11f),"EX_Trim",false);
            }
            var rb=rv.gameObject.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
            Box(rv,"Access step",new(.73f,.34f,-.10f),new(.45f,.08f,.48f),"EX_Trim");
            var point=Frame(rv,"Rover guidance controls",Vector3.zero);
            var board=Box(point,"Board control",new(.72f,.96f,.32f),new(.15f,.12f,.18f),"Guide Teal");
            var exit=Box(point,"Pilot stop control",new(.20f,1.02f,.425f),new(.16f,.12f,.065f),"Safety Amber");
            var b=Button(point,board.GetComponent<Collider>(),exit.GetComponent<Collider>());
            var display=Text(rv,"Route display",new(-.18f,1.07f,.439f),Quaternion.identity,new(.56f,.16f),.31f,Color.white);
            display.enableAutoSizing=true;display.fontSizeMin=.15f;display.fontSizeMax=.31f;
            display.text="ПОСАДКА · МАРШРУТ";
            Sign(rv,"Boarding plate","01  /  ROVER",new(.814f,.63f,.28f),new(.67f,.14f),.39f,Quaternion.Euler(0,-90,0));
            var seat=Frame(rv,"Seated eye reference",new(0,.86f,-.1f));
            var player=Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
            if(player==null)throw new InvalidOperationException("Rover passenger origin missing");
            var driver=rv.gameObject.AddComponent<GuidedSurfaceRover>();driver.Configure(terrain,player,seat,wheels.ToArray(),b,display,route);
            var near=first.point+rv.right*2.35f+rv.forward*.95f;
            if(GuidedSurfaceRover.Floor(terrain,new(near.x,near.z),out var g))
            {
                var sign=Frame(root,"Survey rover stop",Vector3.zero);sign.SetPositionAndRotation(g.point,rv.rotation);
                Box(sign,"Marker mast",new(0,.72f,0),new(.045f,1.44f,.045f),"EX_White");
                Box(sign,"Stop plate",new(0,1.35f,0),new(.77f,.35f,.046f),"EX_Blue");
                Sign(sign,"Stop number","R1 · ЛУНОХОД",new(0,1.36f,-.029f),new(.72f,.24f),.49f);
            }
        }
    }
}
