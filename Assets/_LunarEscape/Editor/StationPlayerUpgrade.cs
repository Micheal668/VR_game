using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    // 玩家双手使用独立材质，未安装本地角色贴图时也能显示。
    public static class StationPlayerUpgrade
    {
        const string Root = "Assets/_LunarEscape/Art/PlayerEquipment";
        public static void Apply()
        {
            var players = Object.FindObjectsByType<TrackedCrewSuit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (players.Length == 0) throw new InvalidOperationException("Station player tracking rig is missing.");
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            var eric = Object.FindObjectsByType<CrewSuitRig>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .First(r => r.ImportedSkeleton && !r.GetComponent<TrackedCrewSuit>());
            Mesh PlayerHand(int side)
            {
                if (eric.Body.sharedMesh != null) return HandMesh(eric, side);
                var name = side == 0 ? "l" : "r";
                return AssetDatabase.LoadAssetAtPath<Mesh>($"{Root}/Player hand {name}.asset")
                    ?? throw new InvalidDataException("缺少已生成的玩家手部网格。");
            }
            var left = PlayerHand(0);
            var right = PlayerHand(1);
            var skin = Surface("Crew hand skin", new Color(.73f, .51f, .39f), .19f);
            var liner = Surface("Wrist liner", new Color(.045f,.063f,.075f), .19f);
            var glove = Surface("EVA glove fabric", new Color(.79f,.80f,.76f), .20f);
            var work = Surface("Crew sleeve", new Color(.19f,.29f,.35f), .22f);
            var shell = Surface("EVA cuff shell", new Color(.69f,.73f,.72f), .32f);
            var metal = Surface("Fastener", new Color(.38f,.41f,.43f), .49f);
            foreach (var driver in players)
            {
                var rig = driver.Suit;
                bool casual = driver.name.Contains("Uniform");
                var old = driver.transform.Find("Tracked hands");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var hands = Child(driver.transform,"Tracked hands");
                var anchors = new Transform[2];
                for (int side = 0; side < 2; side++)
                {
                    var pivot = anchors[side] = Child(hands, side == 0 ? "Left grip" : "Right grip");
                    var palm = Child(pivot, "Hand and fingers");
                    palm.gameObject.AddComponent<MeshFilter>().sharedMesh = side == 0 ? left : right;
                    palm.gameObject.AddComponent<MeshRenderer>().sharedMaterial = casual ? skin : glove;
                    // 袖口搭住手腕切面，向后渐细；不加入碰撞体，避免阻挡手柄和射线。
                    Part(pivot,"Inner cuff",PrimitiveType.Cylinder,new(0,0,-.010f),new(.068f,.011f,.054f),liner,true);
                    Part(pivot,"Wrist band",PrimitiveType.Cylinder,new(0,0,-.024f),new(.073f,.009f,.057f),casual ? work : shell,true);
                    if (!casual) Part(pivot,"Cuff catch",PrimitiveType.Cube,new(0,.028f,-.020f),new(.020f,.010f,.016f),metal);
                    foreach (string part in new[] {"Forearm sleeve","Upper sleeve"})
                    {
                        var segment = Child(pivot,part);
                        segment.gameObject.AddComponent<MeshFilter>().sharedMesh = SleeveMesh(part);
                        segment.gameObject.AddComponent<MeshRenderer>().sharedMaterial = casual ? work : glove;
                    }
                }
                // 原身躯保留于旁观镜头中，只在本地头显隐藏；新手直接跟随各自的手柄。
                rig.Body.gameObject.layer = rig.Helmet.gameObject.layer = LayerMask.NameToLayer("Player Head");
                Save(rig.Body.gameObject); Save(rig.Helmet.gameObject);
                driver.ConfigureFirstPerson(anchors[0], anchors[1]);
                Save(driver);
            }
            foreach (var move in Object.FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var rightPad = move.rightHandMoveInput.inputActionReference;
                if (rightPad == null) throw new InvalidOperationException("Missing right Vive pad action.");
                move.rightHandMoveInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
                move.moveSpeed = GroundCrewController.SurfaceSpeed; move.enableStrafe = true;
                Save(move);
                foreach (var turn in move.transform.root.GetComponentsInChildren<ContinuousTurnProvider>(true))
                {
                    turn.leftHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
                    turn.rightHandTurnInput.inputActionReference = rightPad;
                    turn.rightHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.InputActionReference;
                    turn.turnSpeed = 60; turn.enableTurnAround = false; turn.enableTurnLeftRight = true;
                    turn.gameObject.SetActive(true); turn.enabled = true; Save(turn.gameObject); Save(turn);
                }
            }
            foreach (var sim in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { sim.bodyTranslateMultiplier = GroundCrewController.SurfaceSpeed / sim.translateZSpeed; Save(sim); }
            foreach (var hoop in Object.FindObjectsByType<CrewHoop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                hoop.SetBasketVoice(AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_LunarEscape/Audio/Voice/cmd_basket.wav"));
                hoop.Ball.throwVelocityScale = 1.8f; hoop.Ball.throwSmoothingDuration = .12f; Save(hoop.Ball); Save(hoop);
            }
            foreach (var pack in Object.FindObjectsByType<CargoPackZone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                DressPouch(pack.transform,work,liner,metal);
            foreach(var cargo in Object.FindObjectsByType<PreparedCargo>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                MountCargoReadout(cargo,liner);
            foreach (var door in Object.FindObjectsByType<HatchBoardingController>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if (door.AccessibleButton == null) continue;
                door.UseHelmetScanner(); Save(door);
                var handle = door.Hatch.Find("Boarding latch");
                if (handle == null)
                {
                    handle = Child(door.Hatch, "Boarding latch");
                    handle.localPosition = new Vector3(.35f,-.2f,-.16f);
                    foreach (float y in new[] { -.12f,.12f })
                        Part(handle,"Mount",PrimitiveType.Cube,new(0,y,-.035f),new(.048f,.046f,.075f),metal);
                    Part(handle,"Pull handle",PrimitiveType.Cube,new(0,0,-.076f),new(.042f,.29f,.038f),shell);
                }
                if (!handle.TryGetComponent<BoxCollider>(out var latchCollider)) latchCollider=handle.gameObject.AddComponent<BoxCollider>();
                latchCollider.center=new Vector3(0,0,-.055f);latchCollider.size=new Vector3(.105f,.34f,.09f);
                door.AddLatchCollider(latchCollider);Save(door.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>());
                var hud = Object.FindAnyObjectByType<SuitHudPresenter>(FindObjectsInactive.Include);
                var life = Object.FindAnyObjectByType<LifeSupportMission>(FindObjectsInactive.Include);
                if (hud != null && life != null)
                {
                    var grip=life.SuitRack.parent.Find("Suit Release Grip");
                    var airlock=Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                        .FirstOrDefault(b=>b.name=="Open Habitat Hatch");
                    hud.ConfigureTargetSurfaces(handle,grip,airlock!=null?airlock.transform:null);Save(hud);
                }
                var panel=door.AccessibleButton.GetComponentInParent<Canvas>(true);
                var plate=panel.transform.Find("Panel Background")?.GetComponent<UnityEngine.UI.Image>();
                if(plate!=null)plate.color=new Color(.022f,.085f,.095f,.82f);
                var bg=door.AccessibleButton.GetComponent<UnityEngine.UI.Image>();
                if(bg!=null)bg.color=new Color(.055f,.39f,.42f,.94f);
                foreach(var obsolete in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                    if (obsolete.name is "Boarding Control Post" or "Ladder Approach Sign" or "Boarding Zone Label" or "Boarding Zone Edge")
                    { obsolete.gameObject.SetActive(false); Save(obsolete.gameObject); }
                // 事故班次的头盔在靠近舱门时才显示。同一块屏在普通班次并不参与游戏。
                panel.enabled=true; panel.gameObject.SetActive(false); Save(panel.gameObject);
            }
            var crew=Object.FindAnyObjectByType<CrewMission>(FindObjectsInactive.Include);
            if(crew!=null && crew.Commander!=null) InstallDuty(crew.Commander,crew);
            AssetDatabase.SaveAssets();
        }

        public static void InstallDuty(Transform actor,CrewMission crew=null)
        {
            var motion=actor.GetComponent<CrewWalkMotion>();
            var rigs=actor.GetComponentsInChildren<CrewSuitRig>(true);
            var casual=rigs.FirstOrDefault(r=>r.ImportedSkeleton);
            var suit=rigs.FirstOrDefault(r=>r!=casual);
            if(motion==null || casual==null || suit==null) return;
            casual.ConfigureStandby(AssetDatabase.LoadAssetAtPath<GameObject>(ImportLifeSupportArt.UniformPrefab).GetComponent<CrewSuitRig>());
            Save(casual);
            var old=actor.Find("Crew wrist terminal");
            if(old!=null) Object.DestroyImmediate(old.gameObject);
            var pad=Child(actor,"Crew wrist terminal");
            var casing=Surface("Duty terminal casing",new Color(.060f,.083f,.090f),.25f);
            var rubber=Surface("Duty terminal band",new Color(.12f,.135f,.14f),.14f);
            var screen=Surface("Duty status screen",new Color(.018f,.079f,.084f),.38f);
            var light=Surface("Duty status lamp",new Color(.14f,.87f,.69f),.3f);
            Part(pad,"Band",PrimitiveType.Cylinder,Vector3.zero,new(.077f,.018f,.066f),rubber,true);
            Part(pad,"Touch terminal",PrimitiveType.Cube,new(0,.032f,0),new(.074f,.017f,.064f),casing);
            Part(pad,"Glass",PrimitiveType.Cube,new(0,.041f,0),new(.060f,.002f,.049f),screen);
            var bar=Part(pad,"Status",PrimitiveType.Cube,new(-.004f,.043f,-.006f),new(.041f,.001f,.003f),light);
            Part(pad,"Task",PrimitiveType.Cube,new(-.008f,.043f,.007f),new(.032f,.001f,.003f),light);
            pad.gameObject.SetActive(false);
            var duty=actor.GetComponent<CommanderStationDuty>()??actor.gameObject.AddComponent<CommanderStationDuty>();
            duty.Configure(motion,casual,suit,crew,pad,bar); Save(duty);
        }
        static void DressPouch(Transform pack, Material fabric, Material trim, Material metal)
        {
            var old = pack.Find("Canvas pouch");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = Child(pack,"Canvas pouch");
            var shell = Child(root,"Soft canvas shell");
            shell.gameObject.AddComponent<MeshFilter>().sharedMesh = PouchMesh();
            shell.gameObject.AddComponent<MeshRenderer>().sharedMaterial = fabric;
            foreach(var side in pack.Cast<Transform>().Where(t=>t.name is "Pouch Side" or "Pouch Base"))
                side.GetComponent<MeshRenderer>().enabled=false;
            // 保留上方投物入口和原有触发区域，用品可从袋口落入。
            foreach (float z in new[] { -.255f,.255f })
            {
                Part(root,"Bound top edge",PrimitiveType.Cube,new(0,.049f,z),new(.51f,.020f,.017f),trim);
                foreach (float x in new[] { -.18f,.18f })
                {
                    var web=Part(root,"Webbing",PrimitiveType.Cube,new(x,-.062f,z*.99f),new(.050f,.215f,.014f),trim);
                    web.localRotation=Quaternion.Euler(Mathf.Sign(z)*5.5f,0,0);
                    var buckle=Part(root,"Buckle",PrimitiveType.Cube,new(x,.008f,z*1.03f),new(.063f,.042f,.013f),metal);
                    Part(buckle,"Slot",PrimitiveType.Cube,new(0,0,Mathf.Sign(z)*.52f),new(.68f,.42f,.22f),trim);
                }
            }
            var tag=pack.Find("Pouch Label");
            if(tag!=null)
            {
                tag.SetLocalPositionAndRotation(new Vector3(0,-.059f,-.265f),Quaternion.identity);
                tag.localScale=Vector3.one*.46f;
                Part(root,"Woven label backing",PrimitiveType.Cube,new(0,-.058f,-.257f),new(.263f,.065f,.011f),trim);
                var feedback=pack.GetComponent<CargoPackFeedback>();
                if(feedback!=null)
                {
                    feedback.Configure(pack.GetComponent<CargoPackZone>(),tag.GetComponent<LocalizedText>(),
                        root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Bound top edge").Cast<Renderer>().ToArray());
                    Save(feedback);
                }
            }
        }

        static Mesh SleeveMesh(string name)
        {
            string path=Root+"/"+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh!=null)return mesh;
            mesh=new Mesh{name=name};
            const int n=24,rings=27;
            var vertices=new List<Vector3>();var indices=new List<int>();
            bool forearm=name=="Forearm sleeve";
            for(int j=0;j<rings;j++)
            {
                float t=(float)j/(rings-1);
                for(int i=0;i<n;i++)
                {
                    float a=2*Mathf.PI*i/n;
                    float radius=forearm?Mathf.Lerp(.032f,.058f,Mathf.Sin(t*Mathf.PI*.63f)) : Mathf.Lerp(.055f,.073f,Mathf.Sin(t*Mathf.PI*.60f));
                    float fold=.0022f*Mathf.Sin(t*39f+2.2f*Mathf.Sin(a+.35f));
                    vertices.Add(new Vector3((radius+fold)*Mathf.Cos(a),(.88f*radius+fold)*Mathf.Sin(a),t));
                }
            }
            for(int j=0;j<rings-1;j++)for(int i=0;i<n;i++)
            {
                int a=j*n+i,b=j*n+(i+1)%n;indices.AddRange(new[]{a,b,a+n,b,b+n,a+n});
            }
            // These tubes meet at the wrist, elbow and shoulder. The inner end is left open
            // so looking along one's forearm never exposes a flat cylinder end.
            mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path);return mesh;
        }

        static Mesh PouchMesh()
        {
            string path=Root+"/Waist pouch shell.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh!=null)return mesh;
            mesh=new Mesh{name="Waist pouch shell"};
            const int n=48;
            var vertices=new List<Vector3>();var indices=new List<int>();
            // Rounded rectangular loops form the tapered outer canvas, folded mouth and inner lining.
            foreach(var ring in new[]{new Vector3(.255f,-.20f,.190f),new(.296f,-.173f,.229f),new(.317f,-.065f,.248f),
                new(.315f,.049f,.254f),new(.311f,.061f,.251f),new(.301f,.052f,.244f),new(.289f,-.163f,.214f)})
            {
                for(int i=0;i<n;i++) {float a=2*Mathf.PI*i/n,c=Mathf.Cos(a),s=Mathf.Sin(a);
                    vertices.Add(new Vector3(ring.x*Mathf.Sign(c)*Mathf.Pow(Mathf.Abs(c),.42f),ring.y,ring.z*Mathf.Sign(s)*Mathf.Pow(Mathf.Abs(s),.42f)));}
            }
            for(int r=0;r<6;r++)for(int i=0;i<n;i++) {int a=r*n+i,b=r*n+(i+1)%n;
                indices.AddRange(new[]{a,a+n,b,b,a+n,b+n});}
            for(int i=1;i<n-1;i++){indices.AddRange(new[]{0,i,i+1,6*n,6*n+i+1,6*n+i});}
            mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path);return mesh;
        }

        static void MountCargoReadout(PreparedCargo cargo,Material dark)
        {
            var text=cargo.Readout;
            if(text==null || cargo.GetComponent<ScienceArchiveDrive>()!=null)return;
            var root=cargo.transform;
            if(root.Find("Identification plate")!=null)return;
            var frame=Child(root,"Identification plate");
            var scale=root.lossyScale;frame.localScale=new(1/scale.x,1/scale.y,1/scale.z);
            bool first=true;var bounds=new Bounds();
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(!r.enabled || r.GetComponent<TMPro.TMP_Text>()!=null || !r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh==null) continue;
                var b=filter.sharedMesh.bounds;
                for(int i=0;i<8;i++){var local=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    var point=frame.InverseTransformPoint(r.transform.TransformPoint(local));if(first){bounds=new Bounds(point,Vector3.zero);first=false;}else bounds.Encapsulate(point);}
            }
            if(first){Object.DestroyImmediate(frame.gameObject);return;}
            float width=Mathf.Clamp(bounds.size.x*.62f,.046f,.16f),height=Mathf.Clamp(bounds.size.y*.32f,.026f,.075f);
            var center=new Vector3(bounds.center.x,bounds.center.y,bounds.min.z+.001f);
            Part(frame,"Instrument bezel",PrimitiveType.Cube,center,new(width,height,.008f),dark);
            text.transform.SetParent(frame,false);text.transform.localScale=Vector3.one;
            text.transform.SetLocalPositionAndRotation(center+Vector3.back*.0054f,Quaternion.identity);
            text.rectTransform.sizeDelta=new Vector2(width*.92f,height*.90f);
            text.enableAutoSizing=true;text.fontSizeMin=.025f;text.fontSizeMax=Mathf.Min(.23f,height*3);
            Save(text);Save(text.transform);
        }

        // 截取腕部时，原衬衫袖口也可能带有手骨权重。仅保留与手掌相连的三角形。
        static void ExcludeCuff(bool[] accepted, Vector3[] points, int[] triangles)
        {
            var palm = new bool[points.Length];
            for (int i = 0; i < palm.Length; i++) palm[i] = accepted[i] && points[i].z > .06f;
            bool changed;
            do
            {
                changed = false;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                    if (!accepted[a] || !accepted[b] || !accepted[c]) continue;
                    if (!(palm[a] || palm[b] || palm[c]) || (palm[a] && palm[b] && palm[c])) continue;
                    palm[a] = palm[b] = palm[c] = changed = true;
                }
            } while (changed);
            Array.Copy(palm, accepted, palm.Length);
        }

        // 沿手掌的开边收进腕带，保持手指和手背的原始形状。接缝落在腕带内侧。
        static void JoinWrist(List<Vector3> points, List<Vector3> normals, List<Vector2> uv, List<int> faces)
        {
            var rim = new HashSet<(int a, int b)>();
            void Edge(int a, int b)
            {
                if (points[a].z > .05f || points[b].z > .05f) return;
                if (!rim.Remove((b, a))) rim.Add((a, b));
            }
            for (int i = 0; i < faces.Count; i += 3)
            {
                Edge(faces[i], faces[i+1]); Edge(faces[i+1], faces[i+2]); Edge(faces[i+2], faces[i]);
            }
            if (rim.Count < 6) throw new InvalidDataException("未找到玩家手腕边界。");
            var center = Vector3.zero;
            foreach (var edge in rim) center += points[edge.a];
            center /= rim.Count;
            var inner = new Dictionary<int, int>();
            foreach (var edge in rim)
            {
                var radial = points[edge.a] - center;
                var unit = new Vector2(radial.x / .037f, radial.y / .027f).normalized;
                inner[edge.a] = points.Count;
                points.Add(new Vector3(.030f * unit.x, .023f * unit.y, -.014f));
                normals.Add(new Vector3(unit.x, 1.25f * unit.y, -.18f).normalized);
                uv.Add(uv[edge.a]);
            }
            foreach (var (a,b) in rim)
            {
                faces.Add(b); faces.Add(a); faces.Add(inner[a]);
                faces.Add(b); faces.Add(inner[a]); faces.Add(inner[b]);
            }
        }

        internal static Mesh HandMesh(CrewSuitRig rig, int side)
        {
            string suffix = side == 0 ? "l" : "r";
            var skin = rig.Body;
            var wrist = rig.Bones[5+3*side];
            var knuckle = wrist.Find("middle_01_" + suffix);
            var back = wrist.TransformDirection(side == 0 ? Vector3.down : Vector3.up);
            var frame = Quaternion.LookRotation(knuckle.position-wrist.position, back);
            var wristBones = new HashSet<int>(skin.bones.Select((b,i)=>(b,i)).Where(p=>p.b == wrist || p.b.IsChildOf(wrist)).Select(p=>p.i));
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked,false);
                var points=baked.vertices; var weights=skin.sharedMesh.boneWeights;
                var uv=baked.uv; var normals=baked.normals;
                var accepted = new bool[points.Length]; var remap = new Dictionary<Vector3Int,int>();
                var output=new List<Vector3>(); var shading=new List<Vector3>();
                var coords=new List<Vector2>(); var faces=new List<int>();
                Quaternion local=Quaternion.Inverse(frame)*skin.transform.rotation;
                Vector3 offset=Quaternion.Inverse(frame)*(skin.transform.position-wrist.position);
                for (int i=0;i<points.Length;i++)
                {
                    var w=weights[i]; var p=points[i]=local*points[i]+offset;
                    var weight=(wristBones.Contains(w.boneIndex0)?w.weight0:0)+(wristBones.Contains(w.boneIndex1)?w.weight1:0)
                        +(wristBones.Contains(w.boneIndex2)?w.weight2:0)+(wristBones.Contains(w.boneIndex3)?w.weight3:0);
                    accepted[i]=weight>.20f || (p.z>=-.033f && p.z<.036f && Mathf.Abs(p.x)<.049f && Mathf.Abs(p.y)<.043f);
                }
                int Index(int i)
                {
                    // 合并 UV 缝上的重合点，避免把贴图接缝误当成腕部开边。
                    var key = Vector3Int.RoundToInt(points[i] * 10000f);
                    if (remap.TryGetValue(key, out int n)) return n;
                    remap.Add(key, n=output.Count); output.Add(points[i]); shading.Add(local*normals[i]); coords.Add(uv[i]);
                    return n;
                }
                var tri=baked.triangles;
                ExcludeCuff(accepted, points, tri);
                for(int i=0;i<tri.Length;i+=3)
                    if(accepted[tri[i]] && accepted[tri[i+1]] && accepted[tri[i+2]])
                    {faces.Add(Index(tri[i]));faces.Add(Index(tri[i+1]));faces.Add(Index(tri[i+2]));}
                if(output.Count<100)throw new InvalidDataException("No anatomical hand surface: "+suffix);
                JoinWrist(output, shading, coords, faces);
                string path=Root+"/Player hand "+suffix+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(mesh==null){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}else mesh.Clear();
                mesh.name="Player hand "+suffix;mesh.SetVertices(output);mesh.SetNormals(shading);mesh.SetUVs(0,coords);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
                return mesh;
            } finally{Object.DestroyImmediate(baked);}
        }

        static Material Surface(string name,Color color,float smooth)
        {
            string path=Root+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m==null){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);EditorUtility.SetDirty(m);return m;
        }
        static Transform Child(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static Transform Part(Transform parent,string name,PrimitiveType type,Vector3 at,Vector3 size,Material mat,bool axisZ=false)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;Object.DestroyImmediate(go.GetComponent<Collider>());
            var t=go.transform;t.SetParent(parent,false);t.localPosition=at;t.localScale=size;
            if(axisZ)t.localRotation=Quaternion.Euler(90,0,0);
            go.GetComponent<MeshRenderer>().sharedMaterial=mat;return t;
        }
        static void Save(Object value){EditorUtility.SetDirty(value);if(PrefabUtility.IsPartOfPrefabInstance(value))PrefabUtility.RecordPrefabInstancePropertyModifications(value);}
    }
}
