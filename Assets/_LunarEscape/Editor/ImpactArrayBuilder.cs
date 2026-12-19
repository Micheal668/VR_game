using System.Linq;
using UnityEditor;
using UnityEngine;
using static LunarEscape.Editor.LunarToolBuilder;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    internal static class ImpactArrayBuilder
    {
        public static void Install(Transform root, MeshCollider floor)
        {
            var hit = Object.FindObjectsByType<DustyPanel>(FindObjectsInactive.Include)
                .Single(panel => Vector3.Distance(panel.transform.position,new(-20,1.55f,4.5f)) < .1f);
            var original = new[]{"EX_White","EX_Solar","EX_Trim"}.Select(mat =>
                GameObject.Find("SolarArray__"+mat).GetComponent<MeshFilter>()).ToArray();
            foreach (var filter in original)
            {
                if (!filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount!=1)
                    throw new System.InvalidOperationException("太阳能阵列须保留单材质可读网格");
                var flags = GameObjectUtility.GetStaticEditorFlags(filter.gameObject);
                GameObjectUtility.SetStaticEditorFlags(filter.gameObject,flags & ~StaticEditorFlags.BatchingStatic);
            }
            root.gameObject.AddComponent<RupturedSolarArray>().Configure(hit.transform,original);
            var frame = Frame(root,"Collapsed solar wing",Vector3.zero);
            var far = Frame(frame,"Buckled frame",new(-20.88f,1.74f,4.17f),
                Quaternion.Euler(0,0,-46)*Quaternion.Euler(26,0,0));
            var near = Frame(frame,"Sheared frame",new(-19.05f,.47f,5.04f),
                Quaternion.Euler(0,-12,-12)*Quaternion.Euler(16,0,0));
            Wing(far,4,9);
            Wing(near,3,6);

            // 折断端保留弯曲的导轨和断缆，另外三边仍有着地点。
            void Support(Transform wing, Vector3 socket, Vector3 kink, Vector3 foot)
            {
                var socketPoint = wing.TransformPoint(socket);
                var contact = Ground(floor,foot) - Vector3.up*.034f;
                Rod(frame,contact,kink,.085f,"EX_White");
                Rod(frame,kink,socketPoint,.085f,"EX_White");
                Rod(frame,contact,Vector3.Lerp(contact,kink,.19f),.106f,"EX_Trim");
            }
            Support(far,new(-.72f,-.04f,-1.62f),new(-21.55f,1.32f,3.35f),new(-21.2f,0,2.9f));
            Support(far,new(-.72f,-.04f,1.61f),new(-21.46f,.40f,6.11f),new(-21.2f,0,6.1f));
            Support(near,new(.48f,-.04f,1.19f),new(-19.02f,.02f,6.23f),new(-18.8f,0,6.1f));
            var bent = new Vector3(-18.28f,1.12f,2.76f);
            Rod(frame,Ground(floor,new(-18.80f,0,2.9f))-Vector3.up*.04f,new(-18.72f,.66f,2.99f),.093f,"EX_White");
            Rod(frame,new(-18.72f,.66f,2.99f),bent,.093f,"EX_White");
            Rod(frame,bent,bent+new Vector3(.04f,-.06f,-.15f),.083f,"EX_Char");
            var fracture = far.TransformPoint(new(.94f,.03f,-2.16f));
            var bend = fracture+new Vector3(.49f,-.55f,-.18f);
            Rod(frame,fracture,bend,.074f,"EX_Trim");
            Rod(frame,bend,bend+new Vector3(-.34f,-.49f,.12f),.074f,"EX_White");
            for (int i=0;i<3;i++)
            {
                Vector3 p = fracture+new Vector3(-.09f*i,0,0);
                for (int j=1;j<=6;j++)
                {
                    Vector3 q=fracture+new Vector3(-.09f*i+.24f*Mathf.Sin(j*.74f+i*.54f),-j*(.192f+i*.026f),-.069f*j);
                    Rod(frame,p,q,.024f,i==0?"Safety Amber":"Station Graphite");
                    p=q;
                }
            }
            Batch(frame,"Broken photovoltaic array");
            var workLight=Frame(root,"Array emergency lamp",new(-16.24f,3.10f,1.89f)).gameObject.AddComponent<Light>();
            workLight.type=LightType.Spot;
            workLight.transform.rotation=Quaternion.LookRotation(new(-4f,-1.65f,1.1f));
            workLight.spotAngle=109; workLight.innerSpotAngle=72;
            workLight.color=new Color(.73f,.85f,1);workLight.range=8.5f;workLight.intensity=15f;
            workLight.shadows=LightShadows.None;
        }

        // 一侧残存四列电池，另一侧倒在支架脚边。缺口处露出绝缘层、母线和断边。
        private static void Wing(Transform panel,int columns,int rows)
        {
            float w=columns*.5f, d=rows*.5f;
            void Bar(Vector3 point, Vector3 size,string mat) =>
                Prim(panel,"Frame member",PrimitiveType.Cube,point,size,mat);
            var collider=panel.gameObject.AddComponent<BoxCollider>();
            collider.size=new(w,.145f,d);
            for (int x=0;x<columns;x++)
            {
                float u=(x+.5f)*.5f-w*.5f;
                int start=columns==4 ? Mathf.Max(0,x-1) : Mathf.Max(0,2-x);
                float voidSize=start*.5f;
                Bar(new(u,0,voidSize*.5f),new(.495f,.116f,d-voidSize),"EX_Trim");
                for (int y=start;y<rows;y++)
                {
                    float v=(y+.5f)*.5f-d*.5f;
                    bool burnt=y==start && start>0 || y==1 && x%2==1;
                    Bar(new(u,.065f,v),new(.47f,.018f,.47f),burnt?"EX_Char":"EX_Solar");
                    if (!burnt) Bar(new(u,.076f,v),new(.011f,.006f,.47f),"EX_White");
                    else Prim(panel,"Torn bus",PrimitiveType.Cube,new(u,.094f,v),new(.017f,.02f,.53f),"EX_Copper",
                        Quaternion.Euler(8,x*29-24,0));
                }
                Bar(new(u,.036f,-d*.5f+voidSize),new(.507f,.1f,.059f),start>0?"EX_Char":"EX_White");
            }
            Bar(new(0,.045f,d*.5f),new(w,.087f,.054f),"EX_White");
            foreach (int side in new[]{-1,1})
                Bar(new(side*w*.5f,0,0),new(.06f,.14f,d+.05f),"EX_White");
        }

        internal static Vector3 Ground(MeshCollider terrain,Vector3 p)
        {
            if (terrain.Raycast(new Ray(new(p.x,50,p.z),Vector3.down),out var hit,100)) return hit.point;
            throw new System.InvalidOperationException("撞击位置下方缺少月面碰撞");
        }

        private static void Rod(Transform parent,Vector3 a,Vector3 b,float diameter,string mat)
            => Prim(parent,"Bracing",PrimitiveType.Cylinder,(a+b)*.5f,new(diameter,Vector3.Distance(a,b)*.5f,diameter),
                    mat,Quaternion.FromToRotation(Vector3.up,b-a));
    }
}
