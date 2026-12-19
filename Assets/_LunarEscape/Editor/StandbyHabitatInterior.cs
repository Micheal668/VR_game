using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using static LunarEscape.Editor.LunarToolBuilder;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    // 固定装饰在编辑器按材质合批。可拿起的食物、餐具和活动门各自保留物理体。
    public static partial class StandbyHabitatBuilder
    {
        private static readonly Quaternion Across = Quaternion.Euler(0,0,90);
        private static readonly Quaternion Forward = Quaternion.Euler(90,0,0);
        private static readonly Quaternion Reversed = Quaternion.Euler(0,180,0);

        static void WallPanels(Transform a)
        {
            var trim=Frame(a,"Habitat fittings",Vector3.zero);
            for (int i=0;i<6;i++)
            {
                float x=(i-2.5f)*1.058f;
                Box(trim,"Wall panel",new(x,1.56f,4.105f),new(1.043f,2.96f,.058f),"EX_White",false);
                Box(trim,"Wall bumper",new(x,.5f,4.067f),new(1.043f,.84f,.043f),"EX_Blue",false);
                foreach(float d in new[]{-.45f,.45f})
                    Drum(trim,"Fastener",new(x+d,2.88f,4.068f),new(.038f,.012f,.038f),"EX_Trim",Forward);
            }
            foreach (float side in new[]{-1f,1f})
            {
                for (int i=0;i<4;i++)
                {
                    float z=.62f+i*.993f;
                    Box(trim,"Hygiene liner",new(3.162f*side,1.53f,z),new(.093f,2.92f,.975f),"EX_Pillow",false);
                    Box(trim,"Rub strip",new(3.101f*side,.49f,z),new(.031f,.83f,.974f),"EX_Blue",false);
                }
                Box(trim,"Baseboard",new(side*3.077f,.064f,2.14f),new(.07f,.123f,3.98f),"EX_Trim",false);
                Box(trim,"Ceiling raceway",new(side*3.05f,3.12f,2.1f),new(.26f,.26f,3.98f),"EX_Trim",false,Quaternion.Euler(0,0,45));
                Box(trim,"Entry jamb",new(1.07f*side,1.19f,.15f),new(.116f,2.38f,.072f),"EX_Trim",false);
                Box(trim,"Entry safety band",new(1.07f*side,1.2f,.19f),new(.056f,1.22f,.012f),"Safety Amber",false);
            }
            Box(trim,"Wall service trunk",new(0,2.99f,4.041f),new(6.32f,.11f,.115f),"EX_Trim",false);
            for(int z=1;z<4;z++) Box(trim,"Floor seam",new(0,.001f,z),new(6.22f,.004f,.012f),"EX_Trim",false);
            Batch(trim,"Galley panel trim");
        }

        static void Cooktop(Transform g)
        {
            var trim=Frame(g,"Fitted galley",Vector3.zero);
            Box(g,"Under-counter storage",new(0,.45f,0),new(1.85f,.81f,.54f),"EX_Trim");
            for (int i=0;i<4;i++)
            {
                float x=(i-1.5f)*.7f;
                Box(trim,"Service cupboard",new(x,.49f,-.292f),new(.676f,.725f,.04f),"EX_Pillow",false);
                Box(trim,"Recessed drawer pull",new(x,.75f,-.321f),new(.26f,.036f,.026f),"EX_Trim",false);
                Box(g,"Overhead stowage",new(x,2.12f,.131f),new(.681f,.53f,.34f),"EX_White");
                Box(trim,"Overhead grip",new(x,1.969f,-.062f),new(.25f,.034f,.048f),"EX_Trim",false);
            }
            Box(trim,"Counter light",new(0,1.842f,.025f),new(2.56f,.018f,.068f),"EX_Pillow",false);
            Box(g,"Induction hob",new(-.56f,.970f,-.014f),new(1.025f,.03f,.54f),"Station Graphite");
            foreach (float x in new[]{-.80f,-.32f})
            {
                Drum(trim,"Heating zone",new(x,.986f,.012f),new(.38f,.002f,.38f),"EX_Pillow");
                Drum(trim,"Induction coil",new(x,.990f,.012f),new(.36f,.002f,.36f),"EX_Trim");
                Drum(trim,"Heat dial",new(x,1.00f,-.235f),new(.063f,.014f,.063f),"EX_Copper");
            }
            var pot=Frame(g,"Lidded cooking pot",new(-.80f,1.001f,.014f));
            Drum(pot,"Steel body",new(0,.101f,0),new(.325f,.099f,.325f),"EX_Trim");
            Drum(pot,"Polished rim",new(0,.19f,0),new(.344f,.012f,.344f),"EX_White");
            Drum(pot,"Fitted lid",new(0,.207f,0),new(.337f,.013f,.337f),"EX_Pillow");
            Drum(pot,"Lid knob",new(0,.243f,0),new(.062f,.025f,.062f),"Station Graphite");
            foreach(float side in new[]{-1f,1f})
                Box(pot,"Insulated handle",new(.19f*side,.155f,0),new(.084f,.04f,.092f),"Station Graphite",false);
            var col=pot.gameObject.AddComponent<BoxCollider>();col.center=new(0,.11f,0);col.size=new(.32f,.22f,.32f);
            Grab(pot,.75f);
            var pan=Frame(g,"Skillet",new(-.32f,1.002f,.01f));
            Drum(pan,"Pan rim",new(0,.036f,0),new(.344f,.032f,.344f),"EX_Trim");
            Drum(pan,"Nonstick surface",new(0,.066f,0),new(.319f,.004f,.319f),"Station Graphite");
            Box(pan,"Pan stem",new(.184f,.056f,0),new(.12f,.025f,.04f),"EX_Trim",false);
            Box(pan,"Skillet handle",new(.338f,.068f,0),new(.24f,.042f,.057f),"Station Graphite");
            var bowl=pan.gameObject.AddComponent<BoxCollider>();bowl.center=new(0,.036f,0);bowl.size=new(.334f,.067f,.334f);
            Grab(pan,.53f);
            var turner=Frame(g,"Cooking spatula",new(.081f,.975f,-.19f));
            Box(turner,"Grip",new(-.078f,0,0),new(.18f,.028f,.039f),"EX_Copper",false);
            Box(turner,"Shank",new(.046f,0,0),new(.102f,.011f,.023f),"EX_Trim",false);
            Box(turner,"Blade",new(.137f,0,0),new(.094f,.008f,.077f),"EX_Trim",false);
            foreach(float z in new[]{-.018f,0,.018f})Box(turner,"Slot",new(.137f,.005f,z),new(.053f,.003f,.006f),"Station Graphite",false);
            turner.gameObject.AddComponent<BoxCollider>().size=new(.353f,.029f,.055f);
            Grab(turner,.13f);

            // 水槽与弯管。
            Box(trim,"Sink flange",new(.934f,.965f,-.021f),new(.80f,.02f,.46f),"EX_Trim",false);
            Box(trim,"Sink well",new(.934f,.976f,-.021f),new(.72f,.005f,.39f),"Station Graphite",false);
            Drum(trim,"Drain",new(.927f,.981f,.007f),new(.091f,.004f,.091f),"EX_Pillow");
            Drum(trim,"Mixer stem",new(.922f,1.137f,.223f),new(.046f,.178f,.046f),"EX_Trim");
            Drum(trim,"Mixer arm",new(.922f,1.31f,.111f),new(.046f,.139f,.046f),"EX_Trim",Forward);
            Drum(trim,"Tap head",new(.922f,1.274f,0),new(.057f,.055f,.057f),"EX_Trim");
            foreach(float x in new[]{.785f,1.069f})
                Drum(trim,"Mixer tap",new(x,1.008f,.22f),new(.075f,.052f,.075f),x<.9f?"EX_Copper":"EX_Blue");
            Batch(trim,"Galley fixtures");
        }

        static void StockRefrigerator(Transform fridge)
        {
            var trim=Frame(fridge,"Cold store trim",Vector3.zero);
            Box(trim,"Cold lining",new(0,.94f,.318f),new(.80f,1.53f,.016f),"EX_Pillow",false);
            var labels=new[]{"ОВОЩИ","КОНСЕРВЫ","РАЦИОН","НАПИТКИ"};
            var heights=new[]{.13f,.5575f,1.0575f,1.4375f};
            for (int n=0;n<heights.Length;n++)
            {
                float y=heights[n];
                Box(trim,"Shelf trim",new(0,y-.027f,-.336f),new(.795f,.064f,.021f),"EX_Blue",false);
                Sign(fridge,"Shelf tag",labels[n],new(0,y-.028f,-.351f),new(.57f,.061f),.30f);
            }
            Box(trim,"Vegetable bin",new(0,.188f,-.28f),new(.766f,.105f,.041f),"EX_Pillow",false);
            foreach(int n in new[]{-1,0,1})
            {
                var fruit=Frame(fridge,n==0?"Red apple":"Orange",new(.205f*n,.218f,-.087f));
                Prim(fruit,"Fruit",PrimitiveType.Sphere,Vector3.zero,new(.165f,.164f,.16f),n==0?"EX_Red":"Safety Amber");
                Drum(fruit,"Stalk",new(0,.084f,0),new(.011f,.022f,.011f),"EX_Copper",Quaternion.Euler(8,0,14));
                Prim(fruit,"Leaf",PrimitiveType.Sphere,new(.023f,.081f,0),new(.055f,.012f,.025f),"EX_Green",Quaternion.Euler(0,0,18));
                fruit.gameObject.AddComponent<BoxCollider>().size=new(.14f,.164f,.14f);
                Grab(fruit,.17f);
                var tin=Frame(fridge,"Preserved meal",new(.215f*n,.665f,-.144f));
                Drum(tin,"Ration can",Vector3.zero,new(.166f,.102f,.166f),"EX_Pillow");
                Drum(tin,"Ingredient band",Vector3.zero,new(.17f,.064f,.17f),n<0?"EX_Blue":n==0?"EX_Copper":"EX_Green");
                foreach(float rim in new[]{-.10f,.10f})Drum(tin,"Tin rim",new(0,rim,0),new(.174f,.005f,.174f),"EX_Trim");
                Sign(tin,"Contents",n<0?"РЫБА":n==0?"МЯСО":"СУП",new(0,0,-.087f),new(.135f,.075f),.29f);
                tin.gameObject.AddComponent<BoxCollider>().size=new(.165f,.211f,.165f);
                Grab(tin,.32f);
                var drink=Frame(fridge,"Chilled drink",new(.209f*n,1.449f,-.102f));
                Drum(drink,"Juice",new(0,.097f,0),new(.118f,.095f,.118f),n<0?"EX_Green":n==0?"Safety Amber":"EX_Pillow");
                Drum(drink,"Band",new(0,.1f,0),new(.12f,.034f,.12f),"EX_White");
                Drum(drink,"Cap",new(0,.21f,0),new(.089f,.02f,.089f),"EX_Blue");
                var collider=drink.gameObject.AddComponent<BoxCollider>();collider.center=new(0,.115f,0);collider.size=new(.116f,.23f,.116f);
                Grab(drink,.27f);
            }
            var tub=Frame(fridge,"Fresh meal",new(.145f,1.123f,-.118f));
            Box(tub,"Meal box",Vector3.zero,new(.34f,.12f,.239f),"EX_Green");
            Box(tub,"Meal seal",new(0,.068f,0),new(.35f,.018f,.245f),"EX_Pillow",false);
            Sign(tub,"Meal tag","САЛАТ",new(0,0,-.124f),new(.277f,.074f),.36f);
            Grab(tub,.31f);
            Batch(trim,"Cold shelf fittings");
        }

        // 旋转截面形成连续的外壳、圆角座圈和内凹漏斗，盖板打开后可看到内壁。
        static Mesh BowlMesh()
        {
            Vector2[] profile = {
                new(.18f,.248f),new(.24f,.317f),new(.288f,.417f),new(.3f,.493f),
                new(.295f,.529f),new(.28f,.548f),new(.254f,.553f),new(.217f,.553f),
                new(.201f,.547f),new(.19f,.535f),new(.169f,.463f),new(.087f,.407f)
            };
            const int count=48;
            var vertices=new Vector3[profile.Length*count];
            var indices=new int[(profile.Length-1)*count*6];
            int t=0;
            for (int j=0;j<profile.Length;j++)
            for (int i=0;i<count;i++)
            {
                float angle=i*(2*Mathf.PI/count);
                int a=j*count+i, b=j*count+(i+1)%count;
                vertices[a]=new(profile[j].x*Mathf.Cos(angle),profile[j].y,profile[j].x*1.12f*Mathf.Sin(angle));
                if (j==0) continue;
                indices[t++]=a-count; indices[t++]=a; indices[t++]=b;
                indices[t++]=a-count; indices[t++]=b; indices[t++]=b-count;
            }
            var mesh=new Mesh{name="Hygiene ceramic", vertices=vertices, triangles=indices};
            mesh.RecalculateNormals();
            return ImportStationGeometry.SaveMesh(mesh,MeshDir+mesh.name+".asset");
        }

        static void Cubicle(Transform wc)
        {
            var trim=Frame(wc,"Cubicle fittings",Vector3.zero);
            Box(wc,"Privacy bulkhead",new(-.98f,1.61f,-.41f),new(.09f,3.22f,2.035f),"EX_White");
            Box(wc,"Privacy return",new(-.65f,1.61f,-1.38f),new(.68f,3.22f,.093f),"EX_White");
            Box(wc,"Privacy post",new(.80f,1.61f,-1.38f),new(.247f,3.22f,.093f),"EX_White");
            Box(wc,"Header",new(.175f,2.744f,-1.38f),new(1.0f,.97f,.093f),"EX_White");
            Box(trim,"Flush wall",new(0,1.5f,.50f),new(1.806f,2.96f,.054f),"EX_Pillow",false);
            foreach(float x in new[]{-.805f,.785f})
                Box(trim,"Service joint",new(x,1.53f,.453f),new(.025f,3.02f,.023f),"EX_Trim",false);
            Box(trim,"Access panel",new(0,1.47f,.44f),new(1.29f,1.47f,.057f),"EX_White",false);
            Box(trim,"Lower armor",new(0,.448f,.424f),new(1.75f,.873f,.072f),"EX_Blue",false);
            Box(trim,"Washable lining",new(-.926f,.47f,-.38f),new(.034f,.88f,1.869f),"EX_Blue",false);
            Box(trim,"Kick strip",new(-1.045f,.43f,-.4f),new(.056f,.807f,1.988f),"EX_Blue",false);
            Box(trim,"Door rail",new(-.34f,2.278f,-1.508f),new(2.172f,.14f,.177f),"EX_Trim",false);
            Box(trim,"Threshold",new(.18f,.008f,-1.492f),new(1.019f,.015f,.153f),"EX_Trim",false);
            Box(trim,"Doorway sign",new(.159f,2.514f,-1.45f),new(1.278f,.268f,.046f),"EX_Blue",false);
            Sign(wc,"WC sign","САНУЗЕЛ   /   WC",new(.157f,2.514f,-1.478f),new(1.18f,.209f),.78f);
            for (int i=0;i<5;i++)
                Box(trim,"Vent slot",new(-.67f,.294f+i*.049f,-1.439f),new(.405f,.017f,.018f),"EX_Trim",false);
            var leaf=Frame(wc,"Hygiene sliding door",new(.18f,1.115f,-1.497f));
            Box(leaf,"Door panel",Vector3.zero,new(.998f,2.194f,.092f),"EX_Pillow");
            Box(leaf,"Sealed insert",new(0,.25f,-.061f),new(.865f,1.52f,.039f),"EX_White",false);
            Box(leaf,"Wipe plate",new(0,-.806f,-.059f),new(.967f,.503f,.024f),"EX_Blue",false);
            Box(leaf,"Door trim",new(.468f,0,-.02f),new(.039f,2.19f,.095f),"EX_Trim",false);
            Box(leaf,"Pull recess",new(.338f,.01f,-.089f),new(.079f,.39f,.033f),"EX_Trim",false);
            Box(leaf,"Grip",new(.338f,.01f,-.11f),new(.023f,.35f,.036f),"EX_Copper",false);
            var legends=new TMP_Text[2];
            XRSimpleInteractable Pad(int index)
            {
                int side=index==0?-1:1;
                var pad=Frame(wc,index==0?"WC outer switch":"WC inner switch",new(.798f,1.242f,-1.38f+side*.078f),
                    index==0?Quaternion.identity:Reversed);
                Box(pad,"Bezel",Vector3.zero,new(.217f,.275f,.08f),"EX_Trim",false);
                var key=Box(pad,"Door key",new(0,0,-.048f),new(.191f,.237f,.035f),"EX_Blue");
                Box(pad,"Indicator",new(0,.061f,-.069f),new(.098f,.013f,.012f),"Safety Amber",false);
                var label=Text(pad,"Action",new(0,-.017f,-.069f),Quaternion.identity,new(.184f,.098f),.32f,Color.white);
                label.enableAutoSizing=true;label.fontSizeMin=.198f;label.fontSizeMax=.32f;
                legends[index]=label;
                return Button(pad,key.GetComponent<Collider>());
            }
            var entry=Pad(0);var exit=Pad(1);
            // 循环式真空马桶。按钮高于掀起后的座盖，左右扶手固定到设备背板。
            Box(wc,"Waste separator",new(0,.414f,.326f),new(.596f,.813f,.21f),"EX_Blue");
            Box(trim,"Cartridge cover",new(0,.23f,.077f),new(.467f,.4f,.065f),"EX_White",false);
            Drum(trim,"Pedestal",new(0,.216f,-.12f),new(.464f,.203f,.493f),"EX_Pillow");
            Drum(trim,"Floor seal",new(0,.025f,-.12f),new(.52f,.024f,.564f),"EX_Trim");
            var basin = Frame(wc,"Ceramic bowl",new(0,0,-.116f));
            var solid=basin.gameObject.AddComponent<BoxCollider>();
            solid.center=new(0,.407f,0);solid.size=new(.566f,.277f,.607f);
            basin.gameObject.AddComponent<MeshFilter>().sharedMesh=BowlMesh();
            basin.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Mat("EX_White");
            Drum(trim,"Waste inlet",new(0,.408f,-.116f),new(.19f,.004f,.2f),"Station Graphite");
            Drum(trim,"Hinge pin",new(0,.569f,.166f),new(.036f,.152f,.036f),"EX_Trim",Across);
            foreach (float x in new[]{-.118f,.118f})
                Box(trim,"Cover bracket",new(x,.518f,.205f),new(.043f,.124f,.10f),"EX_Pillow",false);
            var swirl=Frame(wc,"Vacuum rinse jets",new(0,.502f,-.116f));
            for(int i=0;i<10;i++)
            {
                var rot = Quaternion.Euler(0,36*i,0);
                Prim(swirl,"Foam",PrimitiveType.Sphere,rot*new Vector3(0,0,.136f),new(.085f,.018f,.035f),
                    i%2==0?"EX_White":"Guide Teal",rot*Quaternion.Euler(0,21,0));
            }
            Batch(swirl,"Vacuum rinse jets");
            swirl.gameObject.SetActive(false);
            Box(wc,"Flush panel",new(0,1.389f,.345f),new(.593f,.344f,.127f),"EX_Trim");
            var button=Frame(wc,"Flush key",new(0,1.409f,.268f));
            var face=Drum(button,"Flush piston",new(0,.026f,-.023f),new(.119f,.023f,.119f),"EX_Copper",Forward);
            var sensor=button.gameObject.AddComponent<BoxCollider>();sensor.center=new(0,.016f,-.024f);sensor.size=new(.157f,.166f,.066f);
            var rinse=Button(button,sensor);
            var lamp=Lamp(button,"Flush indicator",new(.177f,.023f,-.022f),.045f);
            var label=Text(button,"Flush label",new(0,-.088f,-.026f),Quaternion.identity,new(.39f,.069f),.375f,Color.white);
            label.gameObject.AddComponent<LocalizedText>().Configure(Object.FindAnyObjectByType<LocalizationService>(),"wc.rinse");
            var hinge=Frame(wc,"Seat cover hinge",new(0,.579f,.162f));
            var lid=Drum(hinge,"Seat cover",new(0,0,-.25f),new(.577f,.024f,.61f),"EX_White");
            var grip=Button(lid.transform,lid.AddComponent<BoxCollider>());
            wc.gameObject.AddComponent<HabitatAppliance>().Configure(hinge,grip,new(89,0,0));
            wc.gameObject.AddComponent<HygieneCompartment>().Configure(leaf,entry,exit,rinse,face.transform,swirl,lamp,legends);
            foreach(float x in new[]{-.42f,.42f})
            {
                Drum(trim,"Rail hub",new(x,.787f,.375f),new(.114f,.049f,.114f),"EX_Trim",Forward);
                Drum(trim,"Seat handrail",new(x,.787f,.017f),new(.047f,.365f,.047f),"EX_Copper",Forward);
                Drum(trim,"Armrest",new(x,.787f,-.15f),new(.058f,.179f,.058f),"Station Graphite",Forward);
            }
            Batch(trim,"Hygiene bulkhead");
        }
    }
}
