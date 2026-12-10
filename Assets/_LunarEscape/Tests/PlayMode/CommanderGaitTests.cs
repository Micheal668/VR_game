using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class CommanderGaitTests
    {
        private GameObject model, floor;
        private CrewSuitRig[] outfits;
        private float captureDelta;

        [UnitySetUp] public IEnumerator Load()
        {
            captureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/60;
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            session.GetComponent<StationExpansionMission>().enabled = false;
            var source = session.GetComponent<CrewMission>().Commander;
            model = Object.Instantiate(source.gameObject,new Vector3(600,0,600),Quaternion.identity);
            model.name = "Commander gait verification";
            outfits = model.GetComponentsInChildren<CrewSuitRig>(true);
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Commander gait support floor";
            floor.transform.position = new Vector3(600,-.06f,600);
            floor.transform.localScale = new Vector3(20,.12f,20);
            Physics.SyncTransforms();
            yield return null;
        }
        [TearDown] public void Cleanup()
        {
            Time.captureDeltaTime = captureDelta;
            if (model != null) Object.Destroy(model);
            if (floor != null) Object.Destroy(floor);
        }

        [Test] public void BothOutfitsHaveLegSkinningAndClosedOutwardFacingBoots()
        {
            Assert.That(outfits.Length,Is.EqualTo(2));
            foreach (var rig in outfits)
            {
                Assert.That(rig.Bones.Length,Is.EqualTo(15),rig.name);
                if (rig.ImportedSkeleton)
                {
                    AssertImportedLegSkin(rig);
                    continue;
                }
                Assert.That(rig.Body.bones.Length,Is.EqualTo(15));
                var mesh = rig.Body.sharedMesh;
                Assert.That(mesh.bindposes.Length,Is.EqualTo(15));
                Assert.That(mesh.boneWeights.Any(w => w.boneIndex0 == 9 && w.weight0 > .5f),Is.True);
                Assert.That(mesh.boneWeights.Any(w => w.boneIndex0 == 12 && w.weight0 > .5f),Is.True);
                var vertices = mesh.vertices; var normals = mesh.normals;
                foreach (int sub in new[] { mesh.subMeshCount-2, mesh.subMeshCount-1 })
                {
                    var faces = mesh.GetTriangles(sub);
                    Assert.That(faces.Length,Is.GreaterThan(400));
                    for (int i = 0; i < faces.Length; i += 3)
                    {
                        int a = faces[i], b = faces[i+1], c = faces[i+2];
                        var normal = Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                        Assert.That(Vector3.Dot(normal,normals[a]+normals[b]+normals[c]),Is.GreaterThan(0),
                            "新增靴面不能法线朝内，导致只能看到内壳。");
                    }
                }
            }
            var player = Object.FindAnyObjectByType<TrackedCrewSuit>();
            Assert.That(player.Suit.Bones.Length,Is.EqualTo(9),"NPC独立蒙皮不能改动玩家追踪骨骼。");
        }

        private static float WeightFor(BoneWeight weight,int bone)
            => (weight.boneIndex0 == bone ? weight.weight0 : 0)
                + (weight.boneIndex1 == bone ? weight.weight1 : 0)
                + (weight.boneIndex2 == bone ? weight.weight2 : 0)
                + (weight.boneIndex3 == bone ? weight.weight3 : 0);

        private static void AssertImportedLegSkin(CrewSuitRig rig)
        {
            var skin = rig.Body;
            var mesh = skin.sharedMesh;
            Assert.That(skin.bones.Length,Is.GreaterThan(rig.Bones.Length),"导入人体保留原始蒙皮骨架，15槽只用于动作语义。");
            Assert.That(mesh.bindposes.Length,Is.EqualTo(skin.bones.Length));
            Assert.That(mesh.boneWeights.Length,Is.EqualTo(mesh.vertexCount));
            Assert.That(mesh.uv.Length,Is.EqualTo(mesh.vertexCount),"照片纹理所需的原始 UV 必须保留。");
            Assert.That(mesh.uv.Max(uv => uv.x)-mesh.uv.Min(uv => uv.x),Is.GreaterThan(.5f));
            Assert.That(mesh.uv.Max(uv => uv.y)-mesh.uv.Min(uv => uv.y),Is.GreaterThan(.5f));
            var weights = mesh.boneWeights;
            foreach (int slot in new[] { 9,10,11,12,13,14 })
            {
                int index = System.Array.IndexOf(skin.bones,rig.Bones[slot]);
                Assert.That(index,Is.GreaterThanOrEqualTo(0),"腿部语义槽必须指向真实蒙皮关节：" + slot);
                Assert.That(weights.Count(weight => WeightFor(weight,index) > .1f),Is.GreaterThan(10),
                    "大腿、膝盖和脚骨都必须实际影响网格：" + rig.Bones[slot].name);
            }
            var bake = new Mesh();
            try
            {
                skin.BakeMesh(bake,useScale: false);
                var posed = bake.vertices;
                foreach (int footSlot in new[] { 11,14 })
                {
                    var foot = rig.Bones[footSlot];
                    var indices = Enumerable.Range(0,skin.bones.Length)
                        .Where(index => skin.bones[index] == foot || skin.bones[index].IsChildOf(foot)).ToArray();
                    var shoe = Enumerable.Range(0,posed.Length)
                        .Where(vertex => indices.Sum(index => WeightFor(weights[vertex],index)) > .5f).ToArray();
                    Assert.That(shoe.Length,Is.GreaterThan(20),"左右鞋子都必须绑定各自的脚与脚趾骨。");
                    foreach (int vertex in shoe)
                        Assert.That(Vector3.Distance(skin.transform.position + skin.transform.rotation * posed[vertex],foot.position),Is.LessThan(.55f),
                            "原始绑定位姿必须一致，鞋子不能因重新映射骨骼飞离脚部。");
                }
            }
            finally { Object.Destroy(bake); }
        }

        [UnityTest] public IEnumerator WalkingMovesVisibleLegMeshesPlantsFeetAndReturnsToRest()
        {
            var rig = outfits.Single(r => !r.name.Contains("Uniform"));
            var restRotations = rig.Bones.Select(b => b.localRotation).ToArray();
            var restPositions = rig.Bones.Select(b => b.localPosition).ToArray();
            var bake = new Mesh();
            try
            {
                rig.Body.BakeMesh(bake);
                var initialVertices = bake.vertices;
                float leftLift = 0,rightLift = 0,leftKnee = 0,rightKnee = 0,visibleChange = 0;
                for (int frame = 0; frame < 48; frame++)
                {
                    model.transform.position += Vector3.forward*(1.7f/60);
                    yield return null;
                    leftLift = Mathf.Max(leftLift,rig.Bones[11].position.y-.105f);
                    rightLift = Mathf.Max(rightLift,rig.Bones[14].position.y-.105f);
                    leftKnee = Mathf.Max(leftKnee,Quaternion.Angle(rig.Bones[10].localRotation,restRotations[10]));
                    rightKnee = Mathf.Max(rightKnee,Quaternion.Angle(rig.Bones[13].localRotation,restRotations[13]));
                    rig.Body.BakeMesh(bake);
                    var current = bake.vertices;
                    var sole = rig.Body.sharedMesh.GetTriangles(rig.Body.sharedMesh.subMeshCount-2);
                    foreach (int index in sole)
                        Assert.That(rig.Body.transform.TransformPoint(current[index]).y,Is.GreaterThan(-.018f),"厚靴底不能穿入支撑地面。");
                    foreach (int index in sole) visibleChange = Mathf.Max(visibleChange,Vector3.Distance(current[index],initialVertices[index]));
                }
                Assert.That(leftLift,Is.GreaterThan(.075f));
                Assert.That(rightLift,Is.GreaterThan(.075f));
                Assert.That(leftKnee,Is.GreaterThan(15));
                Assert.That(rightKnee,Is.GreaterThan(15));
                Assert.That(visibleChange,Is.GreaterThan(.10f),"必须移动蒙皮网格，不能只转动未加权骨骼。");
                for (int frame = 0; frame < 36; frame++) yield return null;
                for (int i = 0; i < rig.Bones.Length; i++)
                {
                    Assert.That(Quaternion.Angle(rig.Bones[i].localRotation,restRotations[i]),Is.LessThan(.1f));
                    Assert.That(Vector3.Distance(rig.Bones[i].localPosition,restPositions[i]),Is.LessThan(.001f));
                }
                Assert.That(model.GetComponent<CrewWalkMotion>().Speed,Is.LessThan(.01f));
            }
            finally { Object.Destroy(bake); }
        }
    }
}
