using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LunarEscape.Editor
{
    public static class ImportEricCommander
    {
        public const string Root = "Assets/_LunarEscape/Art/Commander/Eric001";
        public const string ModelPath = Root + "/rp_eric_rigged_001_u3d.fbx";
        private const string VisualName = "Eric 001 - Imported Visual";
        private const string MaterialPath = Root + "/Eric 001.mat";
        private static readonly string[] JointNames =
        {
            "hip", "spine_02", "head", "upperarm_l", "lowerarm_l", "hand_l",
            "upperarm_r", "lowerarm_r", "hand_r", "upperleg_l", "lowerleg_l", "foot_l",
            "upperleg_r", "lowerleg_r", "foot_r"
        };

        [MenuItem("Lunar Escape/Eric 001/Install Commander (Both Days)")]
        public static void Import()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PrepareResources();
            var scene = EditorSceneManager.OpenScene(BuildLifeSupportScene.ScenePath);
            var crew = Object.FindAnyObjectByType<CrewMission>(FindObjectsInactive.Include);
            if (crew == null || crew.Commander == null) throw new InvalidOperationException("The base commander is missing.");
            InstallStationPolish.AddWalk(crew.Commander);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save the Eric commander in scene 11.");
            AssetDatabase.SaveAssets();
            BuildDayOneScene.Build();
            Debug.Log("ERIC_001_INSTALLED_BOTH_DAYS");
        }

        // 保留原有Uniform根对象和CrewSuitRig组件，任务/服装代码持有的rig引用仍然有效。
        public static void Apply(CrewSuitRig rig)
        {
            if (rig == null) throw new ArgumentNullException(nameof(rig));
            var material = PrepareResources();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var originalChildren = Enumerable.Range(0, rig.transform.childCount)
                .Select(i => rig.transform.GetChild(i).gameObject).ToArray();
            bool visible = rig.Body == null || rig.Body.enabled;
            var visual = Object.Instantiate(source, rig.transform, false);
            visual.name = VisualName;
            bool assigned = false;
            try
            {
                foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
                foreach (var animation in visual.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(animation);
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                visual.transform.localScale = Vector3.one;
                var allBones = visual.GetComponentsInChildren<Transform>(true);
                var joints = JointNames.Select(name => allBones.Single(t => t.name == name)).ToArray();
                var skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins.Length != 1 || skins[0].sharedMesh == null)
                    throw new InvalidDataException("Expected the Eric Unity file's single skinned mesh.");
                var body = skins[0];
                if (body.bones.Any(b => b == null) || body.bones.Length != body.sharedMesh.bindposes.Length)
                    throw new InvalidDataException("Eric's original skin binding is incomplete.");

                // Unity专版是+Y向上、+Z向前的T姿。仅调整骨骼姿态，不改原网格、权重或bindposes。
                RelaxArm(rig.transform, joints[3], joints[4], joints[5], -1);
                RelaxArm(rig.transform, joints[6], joints[7], joints[8], 1);
                RelaxHand(joints[5], "l", -1);
                RelaxHand(joints[8], "r", 1);
                var bounds = BakedBounds(skins, rig.transform);
                var initialBounds = bounds;
                if (bounds.size.y < .1f) throw new InvalidDataException("Eric has invalid mesh dimensions.");
                visual.transform.localScale *= 1.8f / bounds.size.y;
                bounds = BakedBounds(skins, rig.transform);
                var scaledBounds = bounds;
                var feet = rig.transform.InverseTransformPoint((joints[11].position + joints[14].position) * .5f);
                visual.transform.localPosition -= new Vector3(feet.x, bounds.min.y, feet.z);
                bounds = BakedBounds(skins, rig.transform);
                if (Mathf.Abs(bounds.min.y) > .001f || Mathf.Abs(bounds.size.y - 1.8f) > .002f)
                    throw new InvalidDataException("Eric normalization failed: initialMinY=" + initialBounds.min.y.ToString("F6")
                        + " initialHeight=" + initialBounds.size.y.ToString("F6")
                        + " scaledMinY=" + scaledBounds.min.y.ToString("F6") + " scaledHeight=" + scaledBounds.size.y.ToString("F6")
                        + " finalMinY=" + bounds.min.y.ToString("F6") + " finalHeight=" + bounds.size.y.ToString("F6")
                        + " visualScale=" + visual.transform.localScale.ToString("F6")
                        + " bodyLossyScale=" + body.transform.lossyScale.ToString("F6")
                        + " rigLossyScale=" + rig.transform.lossyScale.ToString("F6")
                        + " visualPosition=" + visual.transform.localPosition.ToString("F6"));
                body.sharedMaterials = Enumerable.Repeat(material, body.sharedMesh.subMeshCount).ToArray();
                body.updateWhenOffscreen = true;
                body.enabled = visible;
                var skinBounds = BakedBounds(new[] { body }, body.transform);
                float scale = Mathf.Min(Mathf.Abs(body.transform.lossyScale.x), Mathf.Abs(body.transform.lossyScale.y), Mathf.Abs(body.transform.lossyScale.z));
                skinBounds.Expand(.8f / Mathf.Max(.0001f, scale));
                body.localBounds = skinBounds;

                // 先成功构建新模型再移除旧显示；不删除原rig组件，也不改Commander移动根节点。
                var prefabRoot = PrefabUtility.GetNearestPrefabInstanceRoot(rig.gameObject);
                if (prefabRoot != null)
                    PrefabUtility.UnpackPrefabInstance(prefabRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var child in originalChildren) if (child != null) Object.DestroyImmediate(child);
                // Eric的脸、头发、衣服与鞋都在同一原始网格，两个兼容入口指向同一个renderer。
                rig.Configure(joints, body, body, imported: true);
                assigned = true;
                RefreshWardrobe(rig);
                EditorUtility.SetDirty(rig); EditorUtility.SetDirty(body);
                Debug.Log("ERIC_COMMANDER_APPLIED height=" + bounds.size.y.ToString("F3")
                    + " vertices=" + body.sharedMesh.vertexCount + " skinBones=" + body.bones.Length);
            }
            catch
            {
                if (visual != null && !assigned) Object.DestroyImmediate(visual);
                throw;
            }
        }

        private static void RelaxArm(Transform model, Transform upper, Transform lower, Transform hand, float side)
        {
            var upperDirection = model.TransformDirection(new Vector3(side * (side < 0 ? .10f : .12f), -1, .018f).normalized);
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, upperDirection) * upper.rotation;
            var lowerDirection = model.TransformDirection(new Vector3(side * .045f, -1, side < 0 ? .16f : .14f).normalized);
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, lowerDirection) * lower.rotation;
        }

        private static void RelaxHand(Transform hand, string suffix, float side)
        {
            // 轻微腕部内收和前臂旋转，避免从T姿直接垂下后仍是平直的“手刀”。
            hand.localRotation *= Quaternion.Euler(side < 0 ? 7f : 9f, 0, side < 0 ? -2.5f : -3.5f);
            var palm = hand.TransformDirection(side < 0 ? Vector3.up : Vector3.down);
            string[] fingers = { "index", "middle", "ring", "pinky" };
            float[,] curl = { { 16, 24, 11 }, { 20, 29, 13 }, { 24, 34, 15 }, { 27, 38, 17 } };
            for (int finger = 0; finger < fingers.Length; finger++)
            {
                var joint = RequiredJoint(hand, fingers[finger] + "_01_" + suffix);
                for (int segment = 0; segment < 3; segment++)
                {
                    string nextName = fingers[finger] + (segment == 2 ? "_end_" : "_0" + (segment + 2) + "_") + suffix;
                    var next = RequiredJoint(joint, nextName);
                    CurlTowardPalm(joint, next, palm, curl[finger, segment] + (side > 0 ? 1.5f : 0));
                    joint = next;
                }
            }
            // 拇指的原始局部轴与其他四指不同，从实际指节方向求弯曲轴，不能套用欧拉角。
            var thumb = RequiredJoint(hand, "thumb_01_" + suffix);
            var thumbNext = RequiredJoint(thumb, "thumb_02_" + suffix);
            var index = RequiredJoint(hand, "index_01_" + suffix);
            var thumbDirection = (thumbNext.position - thumb.position).normalized;
            var towardIndex = (index.position - thumb.position).normalized;
            thumb.rotation = Quaternion.FromToRotation(thumbDirection,
                Vector3.Slerp(thumbDirection, towardIndex, .18f)) * thumb.rotation;
            float[] thumbCurl = { 8, 13, 8 };
            for (int segment = 0; segment < 3; segment++)
            {
                var next = RequiredJoint(thumb, "thumb" + (segment == 2 ? "_end_" : "_0" + (segment + 2) + "_") + suffix);
                CurlTowardPalm(thumb, next, palm, thumbCurl[segment]);
                thumb = next;
            }
        }

        private static Transform RequiredJoint(Transform parent, string name)
        {
            var joint = parent.Find(name);
            if (joint == null) throw new InvalidDataException("Eric hand joint is missing: " + name);
            return joint;
        }

        private static void CurlTowardPalm(Transform joint, Transform next, Vector3 palm, float degrees)
        {
            var axis = Vector3.Cross(next.position - joint.position, palm).normalized;
            if (axis.sqrMagnitude < .5f) throw new InvalidDataException("Eric has a degenerate finger: " + joint.name);
            joint.rotation = Quaternion.AngleAxis(degrees, axis) * joint.rotation;
        }

        private static void RefreshWardrobe(CrewSuitRig rig)
        {
            foreach (var wardrobe in Object.FindObjectsByType<CrewWardrobe>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var life = wardrobe.GetComponent<LifeSupportMission>();
                var crew = wardrobe.GetComponent<CrewMission>();
                if (life == null || crew == null || crew.Commander == null || !rig.transform.IsChildOf(crew.Commander)) continue;
                var casual = (wardrobe.CasualRenderers ?? Array.Empty<Renderer>())
                    .Where(renderer => renderer != null && !renderer.transform.IsChildOf(rig.transform))
                    .Concat(rig.Renderers).Distinct().ToArray();
                wardrobe.Configure(life, wardrobe.SuitedRenderers ?? Array.Empty<Renderer>(), casual, wardrobe.HangingSuit);
                EditorUtility.SetDirty(wardrobe);
            }
        }

        private static Bounds BakedBounds(SkinnedMeshRenderer[] skins, Transform space)
        {
            var mesh = new Mesh();
            var bounds = new Bounds();
            bool first = true;
            try
            {
                foreach (var skin in skins)
                {
                    skin.BakeMesh(mesh, useScale: false);
                    // Unity 6此输出已包含祖先缩放；再用TransformPoint会将身高二次缩小。
                    // 烘焙仍去除了renderer的位置和旋转，这里只补回这两项，再转换到量测空间。
                    var bakedToWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                    foreach (var vertex in mesh.vertices)
                    {
                        var point = space.InverseTransformPoint(bakedToWorld.MultiplyPoint3x4(vertex));
                        if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                        else bounds.Encapsulate(point);
                    }
                }
                return bounds;
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        private static Material PrepareResources()
        {
            AssetDatabase.Refresh();
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) throw new FileNotFoundException("Place the licensed Eric Unity FBX in the Eric001 asset folder.", ModelPath);
            if (!importer.isReadable || importer.importAnimation || importer.optimizeGameObjects)
            {
                importer.isReadable = true;
                importer.importAnimation = false;
                importer.optimizeGameObjects = false;
                importer.SaveAndReimport();
            }
            var diffuse = PrepareTexture(Root + "/tex/rp_eric_rigged_001_dif.jpg", false, 4096);
            var normal = PrepareTexture(Root + "/tex/rp_eric_rigged_001_norm.jpg", true, 2048);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Eric 001" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.SetTexture("_BaseMap", diffuse);
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1);
            material.SetFloat("_Metallic", 0);
            material.SetFloat("_Smoothness", .24f);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D PrepareTexture(string path, bool normal, int size)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("Eric texture is missing", path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type || importer.maxTextureSize != size || !importer.mipmapEnabled
                || importer.sRGBTexture == normal || importer.anisoLevel != 4)
            {
                importer.textureType = type;
                importer.maxTextureSize = size;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = !normal;
                importer.anisoLevel = 4;
                importer.filterMode = FilterMode.Trilinear;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [Serializable] private sealed class NodeInfo
        {
            public string path;
            public Vector3 localPosition, localEuler, localScale, position, euler;
        }
        [Serializable] private sealed class MaterialInfo
        {
            public string name, shader, texture;
        }
        [Serializable] private sealed class SkinInfo
        {
            public string path, mesh, rootBone;
            public int vertexCount, subMeshCount, bindPoseCount;
            public bool readable;
            public Bounds bounds;
            public string[] bones;
            public MaterialInfo[] materials;
        }
        [Serializable] private sealed class Inspection
        {
            public string asset;
            public float globalScale;
            public bool useFileScale;
            public string animationType;
            public NodeInfo[] nodes;
            public SkinInfo[] skins;
        }

        [MenuItem("Lunar Escape/Eric 001/Inspect Imported Skeleton")]
        public static void Inspect()
        {
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (source == null) throw new FileNotFoundException("Eric Unity FBX is missing", ModelPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
                var report = new Inspection
                {
                    asset = ModelPath,
                    globalScale = importer != null ? importer.globalScale : 0,
                    useFileScale = importer != null && importer.useFileScale,
                    animationType = importer != null ? importer.animationType.ToString() : "unknown",
                    nodes = instance.GetComponentsInChildren<Transform>(true).Select(t => new NodeInfo
                    {
                        path = RelativePath(t, instance.transform), localPosition = t.localPosition,
                        localEuler = t.localEulerAngles, localScale = t.localScale,
                        position = t.position, euler = t.eulerAngles
                    }).ToArray(),
                    skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(s => new SkinInfo
                    {
                        path = RelativePath(s.transform, instance.transform), mesh = s.sharedMesh.name,
                        rootBone = s.rootBone != null ? RelativePath(s.rootBone, instance.transform) : "",
                        vertexCount = s.sharedMesh.vertexCount, subMeshCount = s.sharedMesh.subMeshCount,
                        bindPoseCount = s.sharedMesh.bindposes.Length, readable = s.sharedMesh.isReadable,
                        bounds = s.bounds,
                        bones = s.bones.Select(b => b != null ? RelativePath(b, instance.transform) : "null").ToArray(),
                        materials = s.sharedMaterials.Select(m => new MaterialInfo
                        {
                            name = m != null ? m.name : "null", shader = m != null && m.shader != null ? m.shader.name : "",
                            texture = m != null ? AssetDatabase.GetAssetPath(m.mainTexture) : ""
                        }).ToArray()
                    }).ToArray()
                };
                Directory.CreateDirectory("Logs/Eric001");
                string output = "Logs/Eric001/inspection.json";
                File.WriteAllText(output, JsonUtility.ToJson(report, true));
                Debug.Log("ERIC_001_INSPECTED " + Path.GetFullPath(output) + " skins=" + report.skins.Length);
            }
            finally { Object.DestroyImmediate(instance); }
        }

        private static string RelativePath(Transform child, Transform root)
        {
            var names = new Stack<string>();
            while (child != null && child != root) { names.Push(child.name); child = child.parent; }
            return string.Join("/", names);
        }
    }
}
