using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    // 仅重建基地指挥官的站服；玩家、挂架和宇航服共用资源保持各自的模型。
    public static class BuildCommanderUniform
    {
        private const string Root = BuildNpcLocomotion.Root;
        private static readonly Vector3[] Rest =
        {
            new(0,.90f,-.04f), new(0,1.23f,-.04f), new(0,1.50f,-.025f),
            new(-.22f,1.40f,-.04f), new(-.265f,1.16f,-.02f), new(-.265f,.93f,.015f),
            new(.22f,1.40f,-.04f), new(.265f,1.16f,-.02f), new(.265f,.93f,.015f),
            new(-.112f,.90f,-.04f), new(-.112f,.46f,-.04f), new(-.112f,.105f,-.015f),
            new(.112f,.90f,-.04f), new(.112f,.46f,-.04f), new(.112f,.105f,-.015f)
        };

        public static void Apply(CrewSuitRig rig)
        {
            var joints = rig.Bones.Take(9).ToList();
            for (int side = 0; side < 2; side++)
            {
                string label = side == 0 ? "Left" : "Right";
                Transform parent = joints[0];
                foreach (string name in new[] { " Thigh", " Shin", " Foot" })
                {
                    var joint = parent.Find(label + name);
                    if (joint == null) { joint = new GameObject(label + name).transform; joint.SetParent(parent, false); }
                    joints.Add(joint); parent = joint;
                }
            }
            for (int i = 0; i < joints.Count; i++)
            {
                joints[i].SetPositionAndRotation(rig.transform.TransformPoint(Rest[i]), rig.transform.rotation);
                joints[i].localScale = Vector3.one;
            }
            var skin = Material("Commander Skin", new Color(.53f,.345f,.255f), .24f);
            var cloth = Material("Commander Navy Workwear", new Color(.045f,.091f,.135f), .16f);
            var seam = Material("Commander Workwear Seams", new Color(.075f,.135f,.18f), .12f);
            var dark = Material("Commander Workwear Inset", new Color(.025f,.045f,.066f), .16f);
            var pale = Material("Commander Woven Marking", new Color(.61f,.65f,.63f), .12f);
            var amber = Material("Commander Service Patch", new Color(.52f,.24f,.075f), .14f);
            var metal = Material("Commander Buckle", new Color(.22f,.26f,.27f), .35f);
            var sole = Material("Commander Boot Rubber", new Color(.025f,.032f,.038f), .12f);
            var leather = Material("Commander Uniform Boots", new Color(.045f,.058f,.066f), .22f);
            var body = Body();
            Assign(rig.Body, body.Mesh("Commander Uniform Body", joints),
                new[] { cloth,seam,dark,skin,pale,amber,metal,sole,leather }, joints);
            var head = Head();
            Assign(rig.Helmet, head.Mesh("Commander Uniform Head", joints, true), new[]
            {
                skin, Material("Commander Skin Highlight",new Color(.56f,.37f,.28f),.23f),
                Material("Commander Short Hair",new Color(.047f,.032f,.024f),.18f),
                Material("Commander Hair Strands",new Color(.085f,.066f,.048f),.20f),
                Material("Commander Lips",new Color(.40f,.205f,.165f),.25f),
                Material("Commander Eye White",new Color(.70f,.71f,.66f),.32f),
                Material("Commander Iris",new Color(.11f,.16f,.15f),.35f),
                Material("Commander Pupil",new Color(.012f,.015f,.014f),.32f),
                Material("Commander Face Creases",new Color(.205f,.105f,.075f),.14f)
            }, joints);
            rig.Configure(joints.ToArray(),rig.Body,rig.Helmet);
            EditorUtility.SetDirty(rig);
            if (PrefabUtility.IsPartOfPrefabInstance(rig)) PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        }

        private static void Assign(SkinnedMeshRenderer skin,Mesh mesh,Material[] materials,List<Transform> bones)
        {
            skin.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            skin.transform.localScale = Vector3.one;
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * skin.transform.localToWorldMatrix).ToArray();
            skin.sharedMesh = Save(mesh,Root + "/" + mesh.name + ".asset");
            skin.sharedMaterials = materials; skin.bones = bones.ToArray(); skin.rootBone = bones[0];
            skin.localBounds = new Bounds(new Vector3(0,.93f,0),new Vector3(1.25f,2.05f,1.25f));
            skin.updateWhenOffscreen = true;
            EditorUtility.SetDirty(skin);
            if (PrefabUtility.IsPartOfPrefabInstance(skin)) PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
        }

        private static Surface Body()
        {
            var s = new Surface(9);
            // 肩、胸、腰和骨盆由连续截面连接，避免椭球胸腹造成鼓胀的人偶外形。
            s.Loft(new[]
            {
                R(.86f,.178f,.104f),R(.92f,.188f,.111f),R(1.00f,.172f,.103f),
                R(1.10f,.174f,.105f),R(1.21f,.201f,.111f),R(1.32f,.221f,.106f),
                R(1.39f,.221f,.096f),R(1.44f,.168f,.083f),R(1.468f,.065f,.060f)
            },0,p => Blend(0,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.02f,1.24f,p.y))),40);
            s.Loft(new[] { R(.925f,.189f,.113f),R(.952f,.183f,.110f) },2,p=>Weight(0),40);
            s.Box(new Vector3(0,.940f,.081f),new Vector3(.045f,.027f,.011f),6,Weight(0));
            s.Loft(new[] { R(1.445f,.067f,.061f),R(1.466f,.066f,.061f),R(1.474f,.063f,.057f) },1,p=>Weight(1),32);
            // 颈部与下颌搭接，转头时仍有连续的皮肤过渡。
            s.Loft(new[] { new Ring(new Vector3(0,1.446f,-.025f),.054f,.050f),
                new Ring(new Vector3(0,1.515f,-.025f),.048f,.046f),new Ring(new Vector3(0,1.558f,-.020f),.053f,.048f) },
                3,p=>Blend(1,2,Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.445f,1.535f,p.y))),32);
            s.Box(new Vector3(0,1.207f,.079f),new Vector3(.009f,.40f,.006f),2,Weight(1));
            s.Box(new Vector3(-.105f,1.285f,.063f),new Vector3(.105f,.031f,.009f),4,Weight(1));
            s.Box(new Vector3(.102f,1.279f,.065f),new Vector3(.047f,.050f,.010f),5,Weight(1));
            s.Box(new Vector3(-.100f,1.176f,.064f),new Vector3(.113f,.105f,.013f),1,Weight(1));
            s.Box(new Vector3(-.100f,1.226f,.073f),new Vector3(.118f,.023f,.010f),0,Weight(1));
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1:1, x=sign*.112f; int thigh=side==0?9:12, upper=side==0?3:6;
                BoneWeight Leg(Vector3 p)
                {
                    float knee=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.56f,.36f,p.y));
                    return Blend(thigh,thigh+1,knee);
                }
                s.Loft(new[] { new Ring(new(x,.16f,-.025f),.068f,.071f),new Ring(new(x,.30f,-.035f),.075f,.080f),
                    new Ring(new(x,.43f,-.041f),.080f,.083f),new Ring(new(x,.49f,-.043f),.083f,.085f),
                    new Ring(new(x,.63f,-.038f),.090f,.094f),new Ring(new(x,.79f,-.033f),.097f,.103f),
                    new Ring(new(x,.90f,-.032f),.091f,.101f) },0,Leg,32);
                s.Box(new Vector3(sign*.198f,.655f,-.018f),new Vector3(.012f,.137f,.098f),1,Weight(thigh));
                var arm = new[] { new Ring(new(sign*.220f,1.395f,-.040f),.058f,.066f),
                    new Ring(new(sign*.240f,1.338f,-.036f),.064f,.068f),new Ring(new(sign*.257f,1.260f,-.030f),.058f,.061f),
                    new Ring(new(sign*.265f,1.160f,-.020f),.052f,.055f),new Ring(new(sign*.270f,1.060f,.002f),.047f,.052f),
                    new Ring(new(sign*.265f,.944f,.015f),.039f,.041f) };
                s.Loft(arm,0,p=>Blend(upper,upper+1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.245f,1.105f,p.y))),28);
                s.Loft(new[] {new Ring(new(sign*.265f,.936f,.015f),.041f,.043f),new Ring(new(sign*.265f,.965f,.011f),.042f,.044f)},
                    1,p=>Weight(upper+1),28);
                s.Ellipsoid(new(sign*.265f,.883f,.019f),new(.036f,.055f,.022f),3,Weight(upper+2),24,16);
                for(int finger=0;finger<4;finger++)
                {
                    float fx=sign*(.239f+finger*.017f), length=new[]{.059f,.074f,.070f,.054f}[finger];
                    s.Tube(new[]{new Vector3(fx,.850f,.018f),new Vector3(fx,.827f,.021f),new Vector3(fx,.850f-length,.030f)},
                        new[]{.0088f,.0082f,.0062f},3,Weight(upper+2),12);
                }
                s.Tube(new[]{new Vector3(sign*.235f,.900f,.026f),new Vector3(sign*.217f,.876f,.034f),new Vector3(sign*.219f,.848f,.039f)},
                    new[]{.011f,.010f,.0078f},3,Weight(upper+2),12);
                // 靴子保留最后两个材质槽，裤脚自然罩在踝口外面。
                s.Loft(new[]{new Ring(new(x,.008f,.032f),.083f,.140f),new Ring(new(x,.023f,.032f),.092f,.153f),
                    new Ring(new(x,.046f,.032f),.092f,.153f),new Ring(new(x,.058f,.032f),.086f,.146f)},7,p=>Weight(thigh+2),28);
                s.Loft(new[]{new Ring(new(x,.047f,.032f),.087f,.147f),new Ring(new(x,.090f,.029f),.088f,.145f),
                    new Ring(new(x,.140f,.009f),.079f,.117f),new Ring(new(x,.200f,-.015f),.068f,.081f),
                    new Ring(new(x,.245f,-.021f),.068f,.079f)},8,p=>Blend(thigh+2,thigh+1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.13f,.24f,p.y))),28);
            }
            return s;
        }
        private static Ring R(float y,float x,float z) => new(new Vector3(0,y,-.035f),x,z);

        private static readonly float[] HeadY={1.538f,1.551f,1.572f,1.600f,1.631f,1.665f,1.700f,1.741f,1.773f,1.796f,1.807f};
        private static readonly float[] HeadX={.036f,.057f,.075f,.085f,.093f,.094f,.093f,.088f,.072f,.041f,.005f};
        private static readonly float[] HeadZ={.061f,.079f,.092f,.102f,.109f,.112f,.112f,.106f,.087f,.052f,.008f};
        private static float Profile(float y,float[] values)
        {
            for(int i=1;i<HeadY.Length;i++) if(y<=HeadY[i]) return Mathf.Lerp(values[i-1],values[i],Mathf.InverseLerp(HeadY[i-1],HeadY[i],y));
            return values[^1];
        }
        private static float G(float value,float width)=>Mathf.Exp(-value*value/(width*width));
        private static float FaceZ(float x,float y)
        {
            float width=Profile(y,HeadX);
            float z=-.030f+Profile(y,HeadZ)*Mathf.Sqrt(Mathf.Max(0,1-x*x/(width*width)));
            // 连续面上塑出颧骨、眼窝、鼻梁和下唇，不把五官堆成几个独立球体。
            z+=.007f*(G(x-.055f,.027f)+G(x+.055f,.027f))*G(y-1.634f,.024f);
            z-=.008f*(G(x-.039f,.021f)+G(x+.039f,.021f))*G(y-1.665f,.013f);
            z+=.006f*(G(x-.039f,.025f)+G(x+.039f,.025f))*G(y-1.686f,.010f);
            z+=.020f*G(x,.010f)*G(y-1.652f,.031f)+.018f*G(x,.016f)*G(y-1.627f,.013f);
            z+=.003f*G(x,.035f)*G(y-1.592f,.013f);
            return z;
        }

        private static Surface Head()
        {
            var s=new Surface(9); var bone=Weight(2);
            s.Parametric(56,96,(v,u)=>
            {
                float y=Mathf.Lerp(HeadY[0],HeadY[^1],v), angle=u*Mathf.PI*2;
                float x=Profile(y,HeadX)*Mathf.Sin(angle), z=-.030f+Profile(y,HeadZ)*Mathf.Cos(angle);
                if(Mathf.Cos(angle)>0) z=FaceZ(x,y);
                return new Vector3(x,y,z);
            },0,p=>bone);
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1:1, x=sign*.039f, eyeY=1.665f;
                s.Ellipsoid(new(sign*.096f,1.657f,-.026f),new(.014f,.030f,.020f),0,bone,24,20);
                s.Ellipsoid(new(sign*.105f,1.657f,-.013f),new(.006f,.019f,.011f),8,bone,20,16);
                s.Tube(Enumerable.Range(0,21).Select(i=>{float a=i*Mathf.PI*2/20;return new Vector3(sign*(.102f+.004f*Mathf.Sin(a)),1.657f+.025f*Mathf.Sin(a),-.022f+.016f*Mathf.Cos(a));}).ToArray(),
                    Enumerable.Repeat(.0031f,21).ToArray(),1,bone,8);
                float eyeZ=FaceZ(x,eyeY)+.0025f;
                s.Eye(new(x,eyeY,eyeZ),.017f,.0058f,5,bone);
                s.Disc(new(x,eyeY,eyeZ+.0036f),.0056f,6,bone,true);
                s.Disc(new(x,eyeY,eyeZ+.0041f),.0025f,7,bone,true);
                // 肉色眼睑压住眼球边缘，睫线保持细小、低对比。
                foreach(int upper in new[]{-1,1})
                {
                    var points=Enumerable.Range(0,17).Select(i=>{float t=i/16f;float px=x+Mathf.Lerp(-.017f,.017f,t);
                        float py=eyeY+upper*Mathf.Sin(t*Mathf.PI)*.0061f;
                        return new Vector3(px,py,FaceZ(px,py)+.0018f);}).ToArray();
                    s.Tube(points,Enumerable.Repeat(upper>0?.0013f:.0009f,17).ToArray(),upper>0?8:1,bone,7,true,eyeY);
                }
                var brow=Enumerable.Range(0,12).Select(i=>{float px=x+Mathf.Lerp(-.019f,.019f,i/11f);float y=1.686f+.0035f*Mathf.Sin(i*Mathf.PI/11);
                    return new Vector3(px,y,FaceZ(px,y)+.0017f);}).ToArray();
                s.Tube(brow,Enumerable.Range(0,12).Select(i=>.0012f+.001f*Mathf.Sin(i*Mathf.PI/11)).ToArray(),2,bone,8);
                s.Ellipsoid(new(sign*.012f,1.625f,FaceZ(sign*.012f,1.625f)),new(.007f,.005f,.004f),0,bone,20,14);
                s.Ellipsoid(new(sign*.009f,1.620f,FaceZ(sign*.009f,1.620f)+.0007f),new(.0032f,.0015f,.0016f),8,bone,16,10);
            }
            var lip=Enumerable.Range(0,25).Select(i=>{float x=Mathf.Lerp(-.027f,.027f,i/24f);float y=1.592f+.0014f*Mathf.Cos(x/.027f*Mathf.PI);
                return new Vector3(x,y,FaceZ(x,y)+.0014f);}).ToArray();
            s.Tube(lip,Enumerable.Range(0,25).Select(i=>.0009f+.0013f*Mathf.Sin(i*Mathf.PI/24)).ToArray(),4,bone,10);
            var lower=lip.Select(p=>new Vector3(p.x,p.y-.0034f,p.z-.0003f)).ToArray();
            s.Tube(lower,Enumerable.Range(0,25).Select(i=>.0006f+.0015f*Mathf.Sin(i*Mathf.PI/24)).ToArray(),4,bone,10);
            s.Parametric(28,96,(v,u)=>HairPoint(v,u*Mathf.PI*2),2,p=>bone);
            // 短发沿头皮弯曲，发际线在额角后退；细小发束避免整块半球帽子效果。
            for(int strand=0;strand<46;strand++)
            {
                float angle=strand*Mathf.PI*2/46;
                var points=Enumerable.Range(0,18).Select(i=>HairPoint(.025f+i*.91f/17,angle+.16f*Mathf.Sin(i*Mathf.PI/17))+
                    new Vector3(Mathf.Sin(angle),.3f,Mathf.Cos(angle))*.0008f).ToArray();
                s.Tube(points,Enumerable.Range(0,18).Select(i=>.0006f+.0003f*Mathf.Sin(i*Mathf.PI/17)).ToArray(),3,bone,5);
            }
            return s;
        }
        private static Vector3 HairPoint(float v,float angle)
        {
            if(v>=.99999f)return new Vector3(.006f,1.818f,-.034f);
            float front=Mathf.Max(0,Mathf.Cos(angle)),back=Mathf.Max(0,-Mathf.Cos(angle));
            float line=1.685f+.060f*front-.050f*back+.004f*Mathf.Sin(angle*3)*front;
            float y=Mathf.Lerp(line,1.818f,Mathf.Sin(v*Mathf.PI*.5f)), thickness=.004f*Mathf.Sqrt(1-v);
            float py=Mathf.Clamp(y-.011f,HeadY[0],HeadY[^1]);
            return new Vector3((Profile(py,HeadX)+thickness)*Mathf.Sin(angle)+.006f*v,
                y,-.030f+(Profile(py,HeadZ)+thickness)*Mathf.Cos(angle)-.004f*v);
        }

        private static BoneWeight Weight(int bone)=>new(){boneIndex0=bone,weight0=1};
        private static BoneWeight Blend(int first,int second,float mix)=>new(){boneIndex0=first,weight0=1-mix,boneIndex1=second,weight1=mix};
        private readonly struct Ring
        {
            public readonly Vector3 Center; public readonly float X,Z;
            public Ring(Vector3 center,float x,float z){Center=center;X=x;Z=z;}
        }
        private sealed class Surface
        {
            private readonly List<Vector3> vertices=new(),blink=new();
            private readonly List<Vector2> uv=new();
            private readonly List<BoneWeight> weights=new();
            private readonly List<int>[] faces;
            public Surface(int materials){faces=Enumerable.Range(0,materials).Select(_=>new List<int>()).ToArray();}
            private int Vertex(Vector3 p,BoneWeight w,Vector2 tex,bool blinking=false,float eyeY=1.665f)
            {int i=vertices.Count;vertices.Add(p);weights.Add(w);uv.Add(tex);blink.Add(blinking?new Vector3(0,eyeY-p.y,0):Vector3.zero);return i;}
            private void Tri(int mat,int a,int b,int c)=>faces[mat].AddRange(new[]{a,b,c});
            public void Loft(Ring[] rings,int mat,Func<Vector3,BoneWeight> weight,int sides)
            {
                int start=vertices.Count;
                for(int row=0;row<rings.Length;row++)for(int col=0;col<sides;col++)
                {
                    float angle=col*Mathf.PI*2/sides;var r=rings[row];var p=r.Center+new Vector3(Mathf.Cos(angle)*r.X,0,Mathf.Sin(angle)*r.Z);
                    Vertex(p,weight(p),new Vector2((float)col/sides,(float)row/(rings.Length-1)));
                }
                bool ascending=rings[^1].Center.y>rings[0].Center.y;
                for(int row=0;row<rings.Length-1;row++)for(int col=0;col<sides;col++)
                {
                    int a=start+row*sides+col,b=start+row*sides+(col+1)%sides,c=a+sides,d=b+sides;
                    if(ascending){Tri(mat,a,c,b);Tri(mat,b,c,d);}else{Tri(mat,a,b,c);Tri(mat,b,d,c);}
                }
                for(int cap=0;cap<2;cap++)
                {
                    int row=cap==0?0:rings.Length-1,center=Vertex(rings[row].Center,weight(rings[row].Center),Vector2.one*.5f);
                    // 端盖使用独立边圈，鞋底与鞋面的硬边不会混入互相矛盾的法线。
                    int edge=vertices.Count;
                    for(int col=0;col<sides;col++){var p=vertices[start+row*sides+col];Vertex(p,weight(p),Vector2.zero);}
                    for(int col=0;col<sides;col++)
                    {int a=edge+col,b=edge+(col+1)%sides;if((cap==0)==ascending)Tri(mat,center,a,b);else Tri(mat,center,b,a);}
                }
            }
            public void Parametric(int rows,int columns,Func<float,float,Vector3> point,int mat,Func<Vector3,BoneWeight> weight)
            {
                int start=vertices.Count;
                for(int row=0;row<=rows;row++)for(int col=0;col<=columns;col++)
                {var p=point((float)row/rows,(float)col/columns);Vertex(p,weight(p),new Vector2((float)col/columns,(float)row/rows));}
                for(int row=0;row<rows;row++)for(int col=0;col<columns;col++)
                {int a=start+row*(columns+1)+col,b=a+1,c=a+columns+1;Tri(mat,a,b,c);Tri(mat,b,c+1,c);}
            }
            public void Ellipsoid(Vector3 center,Vector3 radius,int mat,BoneWeight weight,int columns=24,int rows=16)
            {
                Parametric(rows,columns,(v,u)=>{float latitude=(v-.5f)*Mathf.PI,longitude=u*Mathf.PI*2;
                    return center+Vector3.Scale(radius,new Vector3(Mathf.Sin(longitude)*Mathf.Cos(latitude),Mathf.Sin(latitude),Mathf.Cos(longitude)*Mathf.Cos(latitude)));},mat,_=>weight);
            }
            public void Box(Vector3 center,Vector3 size,int mat,BoneWeight weight)
            {
                var corners=new[]{new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),
                    new Vector3(-1,-1,1),new Vector3(1,-1,1),new Vector3(1,1,1),new Vector3(-1,1,1)};
                foreach(var face in new[]{new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{3,7,6,2},new[]{0,1,5,4}})
                {int first=vertices.Count;foreach(int index in face)Vertex(center+Vector3.Scale(corners[index],size*.5f),weight,Vector2.zero);Tri(mat,first,first+1,first+2);Tri(mat,first,first+2,first+3);}
            }
            public void Tube(Vector3[] points,float[] radius,int mat,BoneWeight weight,int sides,bool blinking=false,float eyeY=1.665f)
            {
                int start=vertices.Count;
                for(int row=0;row<points.Length;row++)
                {
                    var tangent=(points[Mathf.Min(row+1,points.Length-1)]-points[Mathf.Max(0,row-1)]).normalized;
                    var x=Vector3.Cross(tangent,Mathf.Abs(tangent.z)<.9f?Vector3.forward:Vector3.up).normalized;var z=Vector3.Cross(tangent,x);
                    for(int col=0;col<sides;col++){float a=col*Mathf.PI*2/sides;Vertex(points[row]+(x*Mathf.Cos(a)+z*Mathf.Sin(a))*radius[row],weight,Vector2.zero,blinking,eyeY);}
                }
                for(int row=0;row<points.Length-1;row++)for(int col=0;col<sides;col++)
                {int a=start+row*sides+col,b=start+row*sides+(col+1)%sides,c=a+sides;Tri(mat,a,b,c);Tri(mat,b,b+sides,c);}
            }
            public void Eye(Vector3 center,float width,float height,int mat,BoneWeight weight)
            {
                int first=Vertex(center+Vector3.forward*.003f,weight,Vector2.one*.5f,true);
                for(int i=0;i<=48;i++){float a=i*Mathf.PI*2/48;float x=center.x+Mathf.Cos(a)*width,y=center.y+Mathf.Sin(a)*height;
                    Vertex(new Vector3(x,y,FaceZ(x,y)+.0015f),weight,Vector2.zero,true);if(i>0)Tri(mat,first,first+i,first+i+1);}
            }
            public void Disc(Vector3 center,float radius,int mat,BoneWeight weight,bool blinking)
            {
                int first=Vertex(center,weight,Vector2.zero,blinking);
                for(int i=0;i<=32;i++){float a=i*Mathf.PI*2/32;Vertex(center+new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0),weight,Vector2.zero,blinking);if(i>0)Tri(mat,first,first+i,first+i+1);}
            }
            public Mesh Mesh(string name,List<Transform> bones,bool blendshape=false)
            {
                var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.boneWeights=weights.ToArray();
                mesh.subMeshCount=faces.Length;for(int i=0;i<faces.Length;i++)mesh.SetTriangles(faces[i],i);
                mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.RecalculateTangents();
                if(blendshape)mesh.AddBlendShapeFrame("Blink",100,blink.ToArray(),new Vector3[vertices.Count],new Vector3[vertices.Count]);
                return mesh;
            }
        }
        private static Material Material(string name,Color colour,float smoothness)
        {
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
            mat.SetColor("_BaseColor",colour);mat.SetFloat("_Smoothness",smoothness);
            return Save(mat,Root+"/"+name+".mat");
        }
        private static T Save<T>(T value,string path)where T:Object
        {
            var existing=AssetDatabase.LoadAssetAtPath<T>(path);
            if(existing==null){AssetDatabase.CreateAsset(value,path);return value;}
            EditorUtility.CopySerialized(value,existing);Object.DestroyImmediate(value);EditorUtility.SetDirty(existing);return existing;
        }
    }
}
