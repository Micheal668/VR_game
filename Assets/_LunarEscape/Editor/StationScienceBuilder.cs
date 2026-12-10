using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using static LunarEscape.Editor.LunarToolBuilder;
using Object=UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static class StationScienceBuilder
    {
        const string Name="Field Science Equipment";
        public static void Apply(Transform ground)
        {
            var prep=ground.GetComponentInChildren<StationPreparation>(true);
            if(prep==null) throw new InvalidOperationException("Station preparation is required before building field science.");
            var old=prep.transform.Find(Name); if(old!=null) Object.DestroyImmediate(old.gameObject);
            var root=Frame(prep.transform,Name,Vector3.zero);
            var science=root.gameObject.AddComponent<LunarFieldScience>();
            var terrain=Object.FindAnyObjectByType<LunarTerrainLayout>(FindObjectsInactive.Include).WalkableSurface;
            Physics.SyncTransforms();
            Vector3 Surface(float x,float z)
            { var ray=new Ray(new Vector3(x,terrain.bounds.max.y+1,z),Vector3.down); if(!terrain.Raycast(ray,out var hit,terrain.bounds.size.y+2)) throw new InvalidOperationException("Missing field terrain"); return hit.point; }
            GroundSolarFieldRocks.Apply(ground,terrain);
            var radio=Frame(root,"Surface telemetry transceiver",Surface(-7.6f,-6.4f),Quaternion.Euler(0,180,0));
            Box(radio,"Footplate",new(0,.055f,0),new(.80f,.15f,.65f),"EX_Trim");
            Box(radio,"Antenna mast",new(0,.93f,0),new(.095f,1.75f,.095f),"EX_White");
            Box(radio,"Receiver enclosure",new(0,1.1f,.09f),new(.69f,.44f,.20f),"EX_White");
            Box(radio,"Gasket",new(0,1.1f,.195f),new(.64f,.38f,.018f),"EX_Trim",false);
            var plug=Control(radio,"Cable locking collar",new(.20f,1.12f,.226f),new(.13f,.075f,.07f),"Safety Amber");
            Prim(radio,"Coax feed",PrimitiveType.Cylinder,new(.20f,.97f,.22f),new(.027f,.11f,.027f),"Station Graphite");
            var reset=Control(radio,"Transceiver reset",new(-.20f,1.12f,.22f),new(.095f,.075f,.045f),"Guide Teal");
            var lamp=Lamp(radio,"Link status",new(0,1.12f,.225f),.047f);
            var text=Text(radio,"Transceiver status",new(0,1.23f,.209f),Quaternion.Euler(0,180,0), new(.58f,.08f),.32f,Color.white);
            Auto(text,.12f,.32f);
            var dish=Frame(radio,"Directional antenna",new(0,1.83f,0),Quaternion.Euler(-28,-20,0));
            var shell=Frame(dish,"Dish reflector",Vector3.zero);
            shell.gameObject.AddComponent<MeshFilter>().sharedMesh=Dish(); shell.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Mat("EX_White");
            Prim(dish,"Feed horn",PrimitiveType.Cylinder,new(0,0,.28f),new(.07f,.05f,.07f),"EX_Copper",Quaternion.Euler(90,0,0));
            for(int n=0;n<3;n++){float a=n*Mathf.PI*2/3; Beam(dish,"Feed strut",new(.29f*Mathf.Cos(a),.29f*Mathf.Sin(a),.095f),new(0,0,.29f));}
            Box(radio,"Hammer shelf",new(.55f,.86f,.06f),new(.45f,.045f,.42f),"EX_Trim");
            Box(radio,"Shelf bracket",new(.23f,.85f,.03f),new(.47f,.055f,.06f),"EX_Trim");
            var ht=Frame(root,"Geology sampling hammer",radio.TransformPoint(new Vector3(.55f,.935f,.06f)),Quaternion.Euler(0,0,90));
            var shaft=Box(ht,"Insulated grip",new(0,-.075f,0),new(.045f,.18f,.052f),"Station Graphite");
            Box(ht,"Copper shaft",new(0,.10f,0),new(.033f,.19f,.037f),"EX_Copper");
            var head=Box(ht,"Chisel and striking face",new(0,.21f,0),new(.13f,.058f,.06f),"EX_Trim");
            Prim(ht,"Identification band",PrimitiveType.Cylinder,new(0,-.12f,0),new(.053f,.012f,.06f),"Safety Amber");
            var hg=Grab(ht,.65f); hg.attachTransform=Frame(ht,"Hammer grip anchor",shaft.transform.localPosition); hg.useDynamicAttach=false;
            var hammer=ht.gameObject.AddComponent<SamplingHammer>(); hammer.Configure(head.transform,science);
            var locs=new[]{new Vector2(-17.9f,-6.2f),new Vector2(-19.5f,-8.6f),new Vector2(-16.1f,-8.2f)};
            var rocks=new Collider[3];var chips=new CoreSample[3];
            for(int i=0;i<3;i++)
            {
                var loc=locs[i]; var rock=Frame(root,"Sampling outcrop "+(i+1),Surface(loc.x,loc.y),Quaternion.Euler(0,53*i,0));
                var stone=Stone(rock,i,new(.83f,.56f,.74f)); rocks[i]=stone.gameObject.AddComponent<MeshCollider>();
                var stoneCol=(MeshCollider)rocks[i];stoneCol.sharedMesh=stone.GetComponent<MeshFilter>().sharedMesh;stoneCol.convex=true;
                terrain.Raycast(new Ray(rock.position+Vector3.up,Vector3.down),out var bed,2);
                rock.rotation=Quaternion.FromToRotation(Vector3.up,bed.normal)*rock.rotation;
                var clearances=stoneCol.sharedMesh.vertices.Select(vertex=>{var pt=stone.TransformPoint(vertex);return pt.y-Surface(pt.x,pt.z).y;}).OrderBy(v=>v).ToArray();
                // Embed the lowest tenth of the visible stone in regolith, including on the crater slope.
                rock.position-=Vector3.up*(clearances[clearances.Length/10]+.012f);
                var ct=Frame(root,"Geology specimen "+(i+1),rock.position+Vector3.up*.5f); var cv=Stone(ct,i,new(.086f,.074f,.083f));
                var c=cv.gameObject.AddComponent<MeshCollider>();c.sharedMesh=cv.GetComponent<MeshFilter>().sharedMesh;c.convex=true;
                Grab(ct,.16f); chips[i]=ct.gameObject.AddComponent<CoreSample>();ct.gameObject.SetActive(false);
            }
            var rack=prep.Research.Rack.transform;
            var lab=Frame(root,"Bench spectrometer",rack.position);
            Box(lab,"Worktop",new(0,-.035f,.012f),new(1.12f,.07f,.57f),"EX_Trim");
            foreach(float x in new[]{-.48f,.48f})foreach(float z in new[]{-.21f,.23f})Box(lab,"Bench leg",new(x,-.57f,z),new(.035f,1.04f,.035f),"EX_Trim");
            Box(lab,"Chamber left wall",new(-.44f,.235f,0),new(.045f,.47f,.43f),"EX_Blue");
            Box(lab,"Controller housing",new(.38f,.235f,0),new(.16f,.47f,.43f),"EX_Blue");
            Box(lab,"Chamber rear wall",new(-.045f,.235f,-.195f),new(.76f,.47f,.038f),"EX_Trim");
            Box(lab,"Chamber lid",new(-.045f,.465f,0),new(.84f,.035f,.43f),"EX_Blue");
            Box(lab,"Sample pan",new(-.05f,.022f,0),new(.78f,.029f,.41f),"Station Graphite");
            // The same cradle holds a rod through its central gap or a short chip resting on the two lips.
            foreach(var slot in prep.Research.Rack.Slots)
            {
                var p=lab.InverseTransformPoint(slot.attachTransform.position);
                foreach(float side in new[]{-1f,1f})
                {
                    Box(lab,"Cradle leg",p+new Vector3(side*.046f,-.103f,-.026f),new(.013f,.135f,.018f),"EX_Trim",false);
                    Box(lab,"Specimen support",p+new Vector3(side*.035f,-.036f,0),new(.034f,.015f,.088f),"EX_Copper",false);
                }
            }
            foreach(var child in rack.Cast<Transform>().Where(t=>t.name=="Rack Back" || t.name=="Rack Base")) child.gameObject.SetActive(false);
            var hinge=Frame(lab,"Chamber hinge",new(-.44f,.235f,.23f));
            foreach(float y in new[]{-.16f,.16f}) Prim(hinge,"Door hinge knuckle",PrimitiveType.Cylinder,new(0,y,0),new(.036f,.048f,.036f),"EX_Copper");
            Box(hinge,"Door slab",new(.375f,0,0),new(.75f,.448f,.027f),"EX_Trim");
            Box(hinge,"Inspection pane",new(.36f,0,.018f),new(.57f,.32f,.013f),"Station Graphite",false);
            for(int k=-3;k<=3;k++)Box(hinge,"Window mesh",new(.36f,k*.039f,.026f),new(.57f,.007f,.005f),"EX_Trim",false);
            var door=Control(hinge,"Chamber handle",new(.69f,0,.055f),new(.045f,.29f,.062f),"EX_Copper");
            var dock=Frame(lab,"Archive port",new(.38f,.22f,.235f));
            Box(lab,"Port bezel",new(.38f,.22f,.218f),new(.10f,.063f,.015f),"Station Graphite",false);
            var drive=prep.Research.Data[0]; BuildDrive(drive,prep,dock);
            prep.Research.ConfigureChamber(science);
            science.Configure(prep,plug,reset,lamp,text,hinge,door,dock,rocks,chips,hammer);
            EditorUtility.SetDirty(prep.Research); EditorUtility.SetDirty(drive); Physics.SyncTransforms();
        }
        static void Auto(TMP_Text text,float min,float max) {text.textWrappingMode=TextWrappingModes.Normal;text.enableAutoSizing=true;text.fontSizeMin=min;text.fontSizeMax=max;}
        static GameObject Box(Transform p,string n,Vector3 pos,Vector3 size,string mat,bool solid=true)=>Prim(p,n,PrimitiveType.Cube,pos,size,mat,collider:solid);
        static XRSimpleInteractable Control(Transform p,string n,Vector3 pos,Vector3 size,string mat)
        {var t=Frame(p,n,pos);var visual=Box(t,"Contact",Vector3.zero,size,mat);var b=t.gameObject.AddComponent<XRSimpleInteractable>();b.colliders.Add(visual.GetComponent<Collider>());return b;}
        static XRGrabInteractable Grab(Transform t,float mass)
        {var rb=t.gameObject.AddComponent<Rigidbody>();rb.mass=mass;rb.interpolation=RigidbodyInterpolation.Interpolate;var g=t.gameObject.AddComponent<XRGrabInteractable>(); InstallGrabComfort.ConfigurePhysicalGrab(g);g.useDynamicAttach=true;g.colliders.Clear();g.colliders.AddRange(t.GetComponentsInChildren<Collider>());t.gameObject.AddComponent<ReturnFallenTool>();return g;}
        static Transform Stone(Transform parent,int i,Vector3 scale)
        { const string path="Assets/_LunarEscape/Art/LunarSurfaceDetail/"; var t=Frame(parent,"Lunar breccia",Vector3.zero);t.localScale=scale;
          t.gameObject.AddComponent<MeshFilter>().sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(path+"Meshes/Lunar Breccia 0"+(i+1)+" LOD0.asset");t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(path+"Lunar Angular Breccia.mat");return t; }
        static void BuildDrive(PreparedCargo drive,StationPreparation prep,Transform dock)
        { var t=drive.transform;var old=t.Find("Archive USB housing");if(old!=null)Object.DestroyImmediate(old.gameObject);
          foreach(var r in t.GetComponentsInChildren<Renderer>(true))r.enabled=false;
          foreach(var c in t.GetComponentsInChildren<Collider>(true))c.enabled=false;
          t.SetPositionAndRotation(dock.position,dock.rotation);
          var holder=Frame(t,"Archive USB housing",Vector3.zero); var s=t.lossyScale; holder.localScale=new(1/s.x,1/s.y,1/s.z);
          Box(holder,"Removable memory",new(0,0,.046f),new(.076f,.027f,.112f),"EX_Copper",false);
          Box(holder,"Plug",new(0,0,-.018f),new(.045f,.016f,.030f),"EX_Trim",false);
          Box(holder,"Grip band",new(0,0,.084f),new(.079f,.031f,.026f),"Station Graphite",false);
          var cbox=holder.gameObject.AddComponent<BoxCollider>();cbox.size=new(.082f,.04f,.142f);cbox.center=new(0,0,.035f);
          drive.Item.Grab.colliders.Clear();drive.Item.Grab.colliders.Add(cbox);drive.Item.Grab.attachTransform=holder;drive.Item.Grab.useDynamicAttach=true;
          var marker=t.GetComponent<ScienceArchiveDrive>()??t.gameObject.AddComponent<ScienceArchiveDrive>();marker.Configure(prep);
          EditorUtility.SetDirty(drive.Item.Grab); }
        static void Beam(Transform p,string n,Vector3 a,Vector3 b)
        {var delta=b-a; Prim(p,n,PrimitiveType.Cylinder,(a+b)*.5f,new(.013f,delta.magnitude*.5f,.013f),"EX_Trim",Quaternion.FromToRotation(Vector3.up,delta));}
        static Mesh Dish()
        { const string path="Assets/_LunarEscape/Art/LunarSurfaceDetail/Meshes/Telemetry reflector.asset";
          var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null)return existing;
          const int seg=40,rings=5; var vs=new System.Collections.Generic.List<Vector3>();var tris=new System.Collections.Generic.List<int>();
          for(int face=0;face<2;face++) { int o=vs.Count; vs.Add(new(0,0,-.018f*face));for(int j=1;j<=rings;j++)for(int i=0;i<seg;i++){float a=i*Mathf.PI*2/seg, r=(float)j/rings;vs.Add(new(.40f*r*Mathf.Cos(a),.40f*r*Mathf.Sin(a),.125f*r*r-.018f*face));}
            void Tri(int a,int b,int c){tris.Add(o+a);tris.Add(o+(face==0?b:c));tris.Add(o+(face==0?c:b));}
            for(int i=0;i<seg;i++){int k=(i+1)%seg;Tri(0,1+i,1+k);for(int j=1;j<rings;j++){int lo=1+(j-1)*seg,hi=lo+seg;Tri(lo+i,hi+i,hi+k);Tri(lo+i,hi+k,lo+k);}} }
          int outer=1+(rings-1)*seg, back=1+seg*rings;for(int i=0;i<seg;i++){int j=(i+1)%seg;tris.AddRange(new[]{outer+i,outer+i+back,outer+j+back,outer+i,outer+j+back,outer+j});}
          var mesh=new Mesh{name="Telemetry reflector"};mesh.SetVertices(vs);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh; }
    }
}
