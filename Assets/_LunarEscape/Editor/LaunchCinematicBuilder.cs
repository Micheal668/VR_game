using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static class LaunchCinematicBuilder
    {
        private const string Root = "Assets/_LunarEscape";
        private const string Art = Root + "/Art/ArtemisFilm";

        public static LaunchCinematic Build(Transform root, ArtemisRocketVisual rocket, Transform pad)
        {
            if (!AssetDatabase.IsValidFolder(Art)) AssetDatabase.CreateFolder(Root + "/Art", "ArtemisFilm");
            var film = Child(root, "Artemis flight sequence");
            var start = Required(pad, "Crew Bridge Start");
            var end = Required(pad, "Crew Bridge End");
            var pivot = Required(pad, "Crew Access Arm Pivot");
            BuildAccessElbow(pivot, rocket.Orion);
            var eye = Child(film, "Astronaut eye");
            var mounted = Child(film, "Vehicle camera boom");
            var actors = new LaunchCrewActor[3];
            var suit = Asset<GameObject>(BuildRussianSuit.PrefabPath);
            Mesh boardingBody = null, boardingHelmet = null;
            for (int i = 0; i < actors.Length; i++) actors[i] = CreateCrew(film, rocket, i, suit, ref boardingBody, ref boardingHelmet);

            var sphere = Asset<Mesh>(Root + "/Art/EarthReturn/Earth globe.asset");
            var earth = Globe(film, "Earth", sphere, Root + "/Art/EarthReturn/NASA Earth Equirectangular.jpg", 1);
            var moon = Globe(film, "Moon", sphere, Root + "/Art/Orbit/lroc_color_poles_4k.tif", 0);

            var sky = Material("Atlantic and starfield", "LunarEscape/Earth Sky");
            sky.SetTexture("_StarPhoto", Asset<Texture2D>(Root + "/Art/Orbit/Starfield.png"));
            sky.SetFloat("_HideEarth", 1); sky.SetFloat("_AtmosphereBlend", 1); sky.SetFloat("_StarExposure", .6f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;

            LaunchCinematic.Stage Stage(Transform part, float release, Vector3 drift, Vector3 tumble)
            {
                return new LaunchCinematic.Stage { part = part, release = release,
                    home = rocket.transform.InverseTransformPoint(part.position),
                    facing = Quaternion.Inverse(rocket.transform.rotation) * part.rotation, drift = drift, tumble = tumble };
            }
            var stages = new System.Collections.Generic.List<LaunchCinematic.Stage> {
                Stage(rocket.LeftBooster, LaunchCinematic.BoosterReleaseTime, new Vector3(-2.3f,-2.1f,0), new Vector3(1,4,6)),
                Stage(rocket.RightBooster, LaunchCinematic.BoosterReleaseTime, new Vector3(2.3f,-2.1f,0), new Vector3(-2,-3,-6)),
                Stage(rocket.Core, LaunchCinematic.CoreReleaseTime, new Vector3(0,-3.4f,0), new Vector3(1.2f,3,2)),
                Stage(rocket.EscapeTower, LaunchCinematic.TowerReleaseTime, new Vector3(0,6.9f,0), new Vector3(2,0,-4)),
                Stage(rocket.UpperStage, LaunchCinematic.UpperReleaseTime, new Vector3(0,-2.2f,0), new Vector3(1,1.6f,-2))
            };
            for (int i = 0; i < rocket.PayloadFairings.Length; i++)
            {
                var outward = rocket.transform.InverseTransformDirection(rocket.PayloadFairings[i].forward);
                stages.Add(Stage(rocket.PayloadFairings[i], LaunchCinematic.FairingReleaseTime,
                    outward * 2.5f + Vector3.down * .3f, new Vector3(3, 0, 0)));
            }
            var timeline = film.gameObject.AddComponent<LaunchCinematic>();
            timeline.Configure(rocket, pad, start, end, pivot, eye, mounted, actors, stages.ToArray(), earth, moon,
                CreateExhaust(film, rocket), sky);
            timeline.Evaluate(0);
            return timeline;
        }

        private static void BuildAccessElbow(Transform bridge, Transform cabin)
        {
            var access = Child(bridge, "Capsule access elbow");
            access.SetPositionAndRotation(cabin.position, cabin.rotation);
            // 踏板接到门槛下方，边梁和斜撑跟随廊桥收回，不残留在飞船外壳上。
            GameObject Box(string name, Vector3 position, Vector3 size, string finish)
            {
                var piece = ArtemisRocketBuilder.Box(access, name, position, size, "EX_Trim");
                piece.GetComponent<Renderer>().sharedMaterial = Asset<Material>(
                    Root + "/Art/ArtemisPad/Materials/" + finish + ".mat");
                return piece;
            }
            Box("Access platform structural deck", new Vector3(2.70f, -.10f, .90f), new Vector3(1.90f, .18f, 1.64f), "Steel");
            Box("Access platform non-slip tread", new Vector3(2.70f, -.004f, .90f), new Vector3(1.90f, .012f, 1.64f), "Tread");
            Box("Access platform outer edge beam", new Vector3(2.70f, -.20f, 1.69f), new Vector3(1.90f, .24f, .10f), "Pale steel");
            Box("Access enclosure end post", new Vector3(3.56f, 1.30f, 1.12f), new Vector3(.12f, 2.60f, .16f), "White enamel");
            Box("Access platform toe board", new Vector3(2.95f, .06f, 1.69f), new Vector3(1.36f, .12f, .05f), "Safety rail");
            foreach (float x in new[] { 2.30f, 3.60f })
            {
                Box("Access platform guard post", new Vector3(x, .54f, 1.69f), new Vector3(.055f, 1.08f, .055f), "Safety rail");
                var brace = Box("Access platform diagonal support", new Vector3(x, -.58f, 1.13f),
                    new Vector3(.08f, .08f, 1.42f), "Pale steel");
                brace.transform.localRotation = Quaternion.Euler(-40, 0, 0);
            }
            foreach (float y in new[] { .52f, 1.06f })
                Box("Access platform guard rail", new Vector3(2.95f, y, 1.69f), new Vector3(1.35f, .055f, .055f), "Safety rail");
        }

        private static T Asset<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing film asset " + path);
        private static Transform Required(Transform parent, string name) =>
            parent.Find(name) ?? throw new InvalidOperationException("Pad is missing " + name);

        private static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static Material Material(string name, string shaderName)
        {
            string path = Art + "/" + name + ".mat";
            var shader = Shader.Find(shaderName) ?? throw new InvalidOperationException("Missing shader " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private static Transform Globe(Transform root, string name, Mesh sphere, string image, float air)
        {
            var mat = Material(name + " from space", "LunarEscape/Launch Globe");
            mat.SetTexture("_BaseMap", Asset<Texture2D>(image)); mat.SetFloat("_Air", air);
            EditorUtility.SetDirty(mat);
            var body = Child(root, name);
            body.gameObject.AddComponent<MeshFilter>().sharedMesh = sphere;
            var renderer = body.gameObject.AddComponent<MeshRenderer>(); renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return body;
        }

        private static LaunchCrewActor CreateCrew(Transform film, ArtemisRocketVisual vehicle, int index,
            GameObject suit, ref Mesh boardingBody, ref Mesh boardingHelmet)
        {
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(suit, film);
            PrefabUtility.UnpackPrefabInstance(actor, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            actor.name = "Boarding astronaut " + (index + 1);
            var rig = actor.GetComponent<CrewSuitRig>();
            BuildRussianSuit.ApplyCrewNationality(rig, index == 2);
            var legs = AddLegRig(rig);
            var bones = rig.Body.bones.Concat(legs).ToArray();
            if (boardingBody == null) boardingBody = BoardingBody(rig, bones);
            rig.Body.bones = bones;
            rig.Body.sharedMesh = boardingBody;
            rig.Body.localBounds = boardingBody.bounds;
            if (boardingHelmet == null)
            {
                boardingHelmet = Object.Instantiate(rig.Helmet.sharedMesh);
                boardingHelmet.name = "Boarding Orlan helmet";
                AddSeatShape(boardingHelmet, Asset<Mesh>(BuildRussianSuit.Root + "/Seated Russian Helmet.asset"));
                boardingHelmet = SaveCostumeMesh(boardingHelmet);
            }
            rig.Helmet.sharedMesh = boardingHelmet;
            rig.Helmet.localBounds = boardingHelmet.bounds;
            var seated = Child(vehicle.Orion, "Seated astronaut " + (index + 1));
            seated.localPosition = index == 0 ? CrewCapsuleLayout.CommanderSeat
                : index == 1 ? CrewCapsuleLayout.PilotSeat : CrewCapsuleLayout.PlayerSuitSeat;
            MeshRenderer SeatedPart(string name, Material[] materials)
            {
                var part = Child(seated, name);
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = Asset<Mesh>(BuildRussianSuit.Root + "/Seated Russian " + name + ".asset");
                var view = part.gameObject.AddComponent<MeshRenderer>(); view.sharedMaterials = materials;
                return view;
            }
            var body = SeatedPart("Suit Body", rig.Body.sharedMaterials);
            var helmet = SeatedPart("Helmet", rig.Helmet.sharedMaterials);
            Renderer lap = null;
            if (index == 2)
            {
                var lower = Child(seated, "First-person lap");
                lower.gameObject.AddComponent<MeshFilter>().sharedMesh = FirstPersonLap(body.GetComponent<MeshFilter>().sharedMesh, rig.Body.sharedMesh);
                lap = lower.gameObject.AddComponent<MeshRenderer>();
                lap.sharedMaterials = body.sharedMaterials;
            }
            var performer = actor.AddComponent<LaunchCrewActor>();
            performer.Configure(rig, legs, seated, body, helmet, lap);
            return performer;
        }

        // 第一人称保留能低头看到的腿和前臂，上身和头盔会穿过头显视点。
        private static Mesh FirstPersonLap(Mesh suitedBody, Mesh standingBody)
        {
            var lap = Object.Instantiate(suitedBody);
            lap.name = "Seated Orlan lap";
            // 坐姿已经压低胸甲，不能按变形后的高度裁切，否则留下敞开的胸口和软管。
            // 两个网格保持相同顶点顺序，用站姿识别腿和前臂，输出仍使用完整坐姿坐标。
            var vertices = standingBody.vertices;
            bool IsLap(int index) => vertices[index].y <= .89f
                || (Mathf.Abs(vertices[index].x) >= .30f && vertices[index].y <= 1.20f);
            for (int sub = 0; sub < lap.subMeshCount; sub++)
            {
                var source = lap.GetTriangles(sub);
                var kept = new System.Collections.Generic.List<int>();
                for (int i = 0; i < source.Length; i += 3)
                {
                    if (!IsLap(source[i]) || !IsLap(source[i + 1]) || !IsLap(source[i + 2])) continue;
                    kept.Add(source[i]);
                    kept.Add(source[i + 1]);
                    kept.Add(source[i + 2]);
                }
                lap.SetTriangles(kept, sub);
            }
            MeshUtility.Optimize(lap);
            return SaveCostumeMesh(lap);
        }

        // 乘员过廊桥时用四个额外骨骼驱动腿部，后续关卡仍使用原始宇航服骨骼。
        private static Transform[] AddLegRig(CrewSuitRig rig)
        {
            var limbs = new Transform[4];
            for (int i=0; i<2; i++)
            {
                string side = i == 0 ? "Left" : "Right";
                float x = i == 0 ? -.145f : .145f;
                var hip = Child(rig.Bones[0], side+" thigh");
                hip.position = rig.transform.TransformPoint(new Vector3(x,.89f,-.06f));
                var knee = Child(hip, side+" knee");
                knee.position = rig.transform.TransformPoint(new Vector3(x,.46f,-.07f));
                limbs[2*i] = hip; limbs[2*i+1] = knee;
            }
            return limbs;
        }

        private static Mesh BoardingBody(CrewSuitRig rig, Transform[] bones)
        {
            var mesh = Object.Instantiate(rig.Body.sharedMesh);
            mesh.name = "Boarding Orlan body";
            int originalCount = rig.Body.bones.Length;
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                if (p.y >= .88f || Mathf.Abs(p.x) > .40f) continue;
                int hip = originalCount + (p.x < 0 ? 0 : 2);
                float leg = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.88f,.74f,p.y));
                float shin = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.53f,.38f,p.y));
                weights[i] = new BoneWeight { boneIndex0 = hip, weight0 = leg*(1-shin),
                    boneIndex1 = hip+1, weight1 = leg*shin, boneIndex2 = 0, weight2 = 1-leg };
            }
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * rig.Body.transform.localToWorldMatrix).ToArray();
            mesh.boneWeights = weights;
            AddSeatShape(mesh, Asset<Mesh>(BuildRussianSuit.Root + "/Seated Russian Suit Body.asset"));
            return SaveCostumeMesh(mesh);
        }

        // 坐姿网格保留原顶点顺序，可把站姿连续变为完全相同的座椅姿态。
        private static void AddSeatShape(Mesh mesh, Mesh seated)
        {
            if (mesh.vertexCount != seated.vertexCount) throw new InvalidOperationException("Seat mesh topology differs from boarding suit");
            var from = mesh.vertices; var to = seated.vertices;
            var normals = mesh.normals; var targetNormals = seated.normals;
            var positions = new Vector3[from.Length]; var normalDelta = new Vector3[from.Length];
            for (int i = 0; i < from.Length; i++)
            { positions[i] = to[i] - from[i]; normalDelta[i] = targetNormals[i] - normals[i]; }
            mesh.ClearBlendShapes(); mesh.AddBlendShapeFrame("SeatPose", 100f, positions, normalDelta, null);
            var bounds = mesh.bounds; bounds.Encapsulate(seated.bounds); mesh.bounds = bounds;
        }

        private static Mesh SaveCostumeMesh(Mesh mesh)
        {
            string path = Art + "/" + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static LaunchExhaust CreateExhaust(Transform director, ArtemisRocketVisual rocket)
        {
            var root = Child(director, "Launch plume and pad steam");
            root.SetPositionAndRotation(rocket.transform.position, rocket.transform.rotation);
            var solid = Material("Booster flame", "LunarEscape/Launch Exhaust");
            var core = Material("Core flame", "LunarEscape/Launch Exhaust");
            solid.SetColor("_Hot", new Color(1,.94f,.68f)); solid.SetColor("_Tail", new Color(1,.26f,.045f));
            core.SetColor("_Hot", new Color(.86f,.89f,1)); core.SetColor("_Tail", new Color(.36f,.47f,.98f));
            EditorUtility.SetDirty(solid); EditorUtility.SetDirty(core);
            var mesh = ExhaustMesh();
            LaunchExhaust.Jet Jet(Transform parent, Vector3 relative, Vector3 size, Material mat, float start, float stop)
            {
                var holder = Child(parent, "Exhaust glow");
                holder.SetPositionAndRotation(rocket.transform.TransformPoint(relative), rocket.transform.rotation);
                holder.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = holder.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = mat; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                return new LaunchExhaust.Jet { flame = renderer, size = size, start = start, stop = stop };
            }
            var jets = new System.Collections.Generic.List<LaunchExhaust.Jet>();
            foreach (float x in new[]{-2f,2f}) foreach (float z in new[]{-2f,2f})
                jets.Add(Jet(rocket.Core, new(x * ArtemisRocketBuilder.CoreRadialScale,.25f,z * ArtemisRocketBuilder.CoreRadialScale), new(1.5f,22,1.5f), core,LaunchCinematic.IgnitionTime,LaunchCinematic.MainEngineCutoffTime));
            jets.Add(Jet(rocket.LeftBooster, new(-ArtemisRocketBuilder.BoosterOffset,.25f,0),new(2.1f,32,2.1f),solid,LaunchCinematic.IgnitionTime,LaunchCinematic.BoosterReleaseTime));
            jets.Add(Jet(rocket.RightBooster, new(ArtemisRocketBuilder.BoosterOffset,.25f,0),new(2.1f,32,2.1f),solid,LaunchCinematic.IgnitionTime,LaunchCinematic.BoosterReleaseTime));
            // 芯级分离后先滑行；只保留后续奔月点火，不虚构立即ICPS入轨燃烧。
            jets.Add(Jet(rocket.UpperStage, new(0,51.5f,0),new(1.6f,17,1.6f),core,LaunchCinematic.InjectionTime,LaunchCinematic.InjectionEndTime));
            var smoke = new Renderer[26];
            var vapour = Material("Launch steam", "LunarEscape/Launch Vapour");
            for (int i=0; i<smoke.Length; i++)
            {
                var puff = GameObject.CreatePrimitive(PrimitiveType.Quad);
                puff.name = "Condensation puff"; puff.transform.SetParent(root, false);
                Object.DestroyImmediate(puff.GetComponent<Collider>());
                smoke[i] = puff.GetComponent<Renderer>();
                smoke[i].sharedMaterial = vapour; smoke[i].shadowCastingMode = ShadowCastingMode.Off;
                smoke[i].receiveShadows = false;
            }
            var effects = root.gameObject.AddComponent<LaunchExhaust>();
            effects.Configure(jets.ToArray(), smoke);
            return effects;
        }

        private static Mesh ExhaustMesh()
        {
            string path = Art + "/Exhaust envelope.asset";
            var stored = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (stored != null) return stored;
            const int sides=32;
            float[] radii = { .65f,.80f,.90f,.76f,.50f,.18f,.012f };
            var vertices = new Vector3[(sides+1)*radii.Length];
            var uv = new Vector2[vertices.Length];
            var indices = new System.Collections.Generic.List<int>();
            for (int ring=0; ring<radii.Length; ring++)
                for (int s=0; s<=sides; s++)
                {
                    float y=ring/(radii.Length-1f), x=(float)s/sides, a=2*Mathf.PI*x;
                    int i=ring*(sides+1)+s;
                    vertices[i]=new Vector3(Mathf.Cos(a)*radii[ring], -y, Mathf.Sin(a)*radii[ring]);
                    uv[i]=new Vector2(x,y);
                    if (ring==radii.Length-1 || s==sides) continue;
                    int below=i+sides+1;
                    indices.AddRange(new[]{i,i+1,below,i+1,below+1,below});
                }
            var mesh=new Mesh { name="Exhaust envelope", vertices=vertices, uv=uv, triangles=indices.ToArray() };
            mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh,path);
            return mesh;
        }
    }
}
