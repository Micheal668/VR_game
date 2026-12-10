using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    // 指挥官专用网格；玩家、挂架和电影乘员继续使用自己的服装资源。
    public static class BuildNpcLocomotion
    {
        public const string Root = "Assets/_LunarEscape/Art/Commander";

        [MenuItem("Lunar Escape/Improve Commander Model and Walking (Both Days)")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            InstallStationPolish.AddWalk(Object.FindAnyObjectByType<CrewMission>().Commander);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            BuildDayOneScene.Build();
            Debug.Log("COMMANDER_MODEL_AND_GAIT_INSTALLED");
        }

        public static void Apply(Transform commander)
        {
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            foreach (var rig in commander.GetComponentsInChildren<CrewSuitRig>(true))
            {
                bool uniform = rig.name.Contains("Uniform");
                if (uniform)
                {
                    ImportEricCommander.Apply(rig);
                    continue;
                }
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(uniform
                    ? ImportLifeSupportArt.UniformPrefab : BuildRussianSuit.PrefabPath).GetComponent<CrewSuitRig>();
                var joints = rig.Bones.Take(9).ToList();
                for (int side = 0; side < 2; side++)
                {
                    string label = side == 0 ? "Left" : "Right";
                    float x = side == 0 ? -.145f : .145f;
                    var thigh = Joint(joints[0], rig.transform, label + " Thigh", new Vector3(x, .90f, -.06f));
                    var shin = Joint(thigh, rig.transform, label + " Shin", new Vector3(x, .46f, -.06f));
                    var foot = Joint(shin, rig.transform, label + " Foot", new Vector3(x, .105f, -.035f));
                    joints.Add(thigh); joints.Add(shin); joints.Add(foot);
                }
                var materials = source.Body.sharedMaterials.Concat(new[]
                {
                    Material("Commander Boot Rubber", new Color(.035f,.045f,.055f), .16f),
                    Material(uniform ? "Commander Uniform Boots" : "Commander Thermal Boots",
                        uniform ? new Color(.055f,.075f,.095f) : new Color(.78f,.80f,.76f), .13f)
                }).ToArray();
                var mesh = ArticulatedBody(source.Body.sharedMesh, source.Body.sharedMaterials, joints.ToArray(), rig.Body.transform, uniform);
                rig.Body.sharedMesh = Save(mesh, Root + "/" + mesh.name + ".asset");
                rig.Body.sharedMaterials = materials;
                rig.Body.bones = joints.ToArray();
                rig.Body.localBounds = new Bounds(new Vector3(0,.92f,0), new Vector3(1.3f,2.05f,1.45f));
                rig.Body.updateWhenOffscreen = true;
                rig.Configure(joints.ToArray(), rig.Body, rig.Helmet);
                EditorUtility.SetDirty(rig); EditorUtility.SetDirty(rig.Body);
                if (PrefabUtility.IsPartOfPrefabInstance(rig))
                { PrefabUtility.RecordPrefabInstancePropertyModifications(rig); PrefabUtility.RecordPrefabInstancePropertyModifications(rig.Body); }
            }
        }

        private static Transform Joint(Transform parent, Transform model, string name, Vector3 position)
        {
            var joint = parent.Find(name);
            if (joint == null) { joint = new GameObject(name).transform; joint.SetParent(parent, false); }
            joint.SetPositionAndRotation(model.TransformPoint(position), model.rotation);
            joint.localScale = Vector3.one;
            return joint;
        }

        private static Mesh ArticulatedBody(Mesh source, Material[] materials, Transform[] bones, Transform skin, bool uniform)
        {
            var vertices = source.vertices.ToList();
            var normals = source.normals.ToList();
            var uv = source.uv.Length == vertices.Count ? source.uv.ToList() : Enumerable.Repeat(Vector2.zero, vertices.Count).ToList();
            var weights = source.boneWeights.ToList();
            var triangles = new List<int>[source.subMeshCount + 2];
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                triangles[sub] = new List<int>();
                var faces = source.GetTriangles(sub);
                for (int i = 0; i < faces.Length; i += 3)
                {
                    // 用闭合的厚底靴替换原来的薄鞋，踝口在裤脚内部搭接。
                    if (vertices[faces[i]].y < .18f && vertices[faces[i+1]].y < .18f && vertices[faces[i+2]].y < .18f) continue;
                    triangles[sub].Add(faces[i]); triangles[sub].Add(faces[i+1]); triangles[sub].Add(faces[i+2]);
                }
                string name = materials[sub].name;
                if (name.Contains("Cloth") || name.Contains("Fabric") || name is "Orlan Base 0" or "Orlan Base 9" or "Orlan Base 13")
                    SmoothFabric(vertices, normals, triangles[sub]);
            }
            for (int i = 0; i < vertices.Count; i++)
            {
                var p = vertices[i];
                if (p.y >= .90f || Mathf.Abs(p.x) > .40f || weights[i].boneIndex0 >= 3) continue;
                int thigh = p.x < 0 ? 9 : 12;
                float leg = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.90f, .74f, p.y));
                float shin = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, .36f, p.y));
                float ankle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.23f, .10f, p.y));
                weights[i] = new BoneWeight { boneIndex0 = thigh, weight0 = leg * (1-shin),
                    boneIndex1 = thigh+1, weight1 = leg*shin*(1-ankle), boneIndex2 = thigh+2, weight2 = leg*shin*ankle,
                    boneIndex3 = 0, weight3 = 1-leg };
            }
            triangles[^2] = new List<int>(); triangles[^1] = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -.145f : .145f;
                int foot = side == 0 ? 11 : 14;
                Boot(new[] { (.008f,.098f,.166f,.025f), (.023f,.108f,.182f,.025f), (.052f,.108f,.182f,.025f), (.064f,.101f,.174f,.025f) }, triangles[^2]);
                Boot(new[] { (.052f,.102f,.174f,.025f), (.095f,.103f,.170f,.023f), (.145f,.095f,.137f,.002f),
                    (.205f,.085f,.105f,-.035f), (.285f,.086f,.103f,-.045f) }, triangles[^1]);

                void Boot((float y, float rx, float rz, float z)[] rings, List<int> faces)
                {
                    const int sides = 24;
                    int first = vertices.Count;
                    for (int row = 0; row < rings.Length; row++)
                    {
                        var ring = rings[row];
                        for (int step = 0; step < sides; step++)
                        {
                            float angle = step * Mathf.PI * 2 / sides;
                            vertices.Add(new Vector3(x + Mathf.Cos(angle)*ring.rx, ring.y, ring.z + Mathf.Sin(angle)*ring.rz));
                            normals.Add(new Vector3(Mathf.Cos(angle)/ring.rx, .12f, Mathf.Sin(angle)/ring.rz).normalized);
                            uv.Add(new Vector2((float)step/sides, (float)row/(rings.Length-1)));
                            float ankle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.23f,.11f,ring.y));
                            weights.Add(new BoneWeight { boneIndex0 = foot, weight0 = ankle, boneIndex1 = foot-1, weight1 = 1-ankle });
                            if (row == rings.Length-1) continue;
                            int a = first + row*sides+step, b = first + row*sides+(step+1)%sides;
                            faces.AddRange(new[] { a,a+sides,b,b,a+sides,b+sides });
                        }
                    }
                    for (int cap = 0; cap < 2; cap++)
                    {
                        int row = cap == 0 ? 0 : rings.Length-1;
                        var ring = rings[row]; int center = vertices.Count;
                        vertices.Add(new Vector3(x,ring.y,ring.z)); normals.Add(cap == 0 ? Vector3.down : Vector3.up); uv.Add(Vector2.one*.5f);
                        weights.Add(weights[first + row*sides]);
                        for (int step = 0; step < sides; step++)
                        {
                            int a = first + row*sides+step, b = first + row*sides+(step+1)%sides;
                            faces.AddRange(cap == 0 ? new[] { center,a,b } : new[] { center,b,a });
                        }
                    }
                }
            }
            var mesh = new Mesh { name = uniform ? "Commander Uniform Body" : "Commander Orlan Body", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * skin.localToWorldMatrix).ToArray();
            mesh.subMeshCount = triangles.Length;
            for (int sub = 0; sub < triangles.Length; sub++) mesh.SetTriangles(triangles[sub],sub);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }

        private static void SmoothFabric(List<Vector3> vertices, List<Vector3> normals, List<int> indices)
        {
            var groups = new Dictionary<Vector3Int,List<int>>();
            foreach (int i in indices.Distinct())
            {
                var p = vertices[i]*10000;
                var key = new Vector3Int(Mathf.RoundToInt(p.x),Mathf.RoundToInt(p.y),Mathf.RoundToInt(p.z));
                if (!groups.TryGetValue(key,out var group)) groups.Add(key,group = new List<int>());
                group.Add(i);
            }
            foreach (var group in groups.Values)
            {
                var old = group.Select(i => normals[i]).ToArray();
                for (int i = 0; i < group.Count; i++)
                {
                    Vector3 sum = Vector3.zero;
                    for (int j = 0; j < group.Count; j++) if (Vector3.Dot(old[i],old[j]) > .45f) sum += old[j];
                    normals[group[i]] = sum.normalized;
                }
            }
        }

        private static Material Material(string name, Color colour, float smoothness)
        {
            var value = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            value.SetColor("_BaseColor",colour); value.SetFloat("_Smoothness",smoothness);
            return Save(value,Root + "/" + name + ".mat");
        }
        private static T Save<T>(T value,string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null) { AssetDatabase.CreateAsset(value,path); return value; }
            EditorUtility.CopySerialized(value,existing); Object.DestroyImmediate(value); EditorUtility.SetDirty(existing); return existing;
        }
    }
}
