using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class CommanderUniformMotionTests
    {
        private float captureDelta;
        private GameObject model, floor;

        [SetUp] public void Timing()
        {
            captureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/60;
        }

        [TearDown] public void Cleanup()
        {
            Time.captureDeltaTime = captureDelta;
            if (model != null) Object.Destroy(model);
            if (floor != null) Object.Destroy(floor);
        }

        [UnityTest] public IEnumerator BaseUniformBreathesAndLooksAroundWithoutMovingItsFeet()
        {
            yield return LoadDay();
            var motion = Object.FindAnyObjectByType<CrewWalkMotion>();
            var rig = Uniform(motion.gameObject);
            Assert.That(rig.Body.enabled && rig.Helmet.enabled,Is.True,"基地普通班次必须显示站服身体和头部。");
            motion.enabled = false;
            var rootPosition = motion.transform.position;
            var rootRotation = motion.transform.rotation;
            var leftFoot = rig.Bones[11].position;
            var rightFoot = rig.Bones[14].position;
            var headRest = rig.Bones[2].localRotation;
            var chestRest = rig.Bones[1].localPosition;
            float chestMin = float.PositiveInfinity,chestMax = float.NegativeInfinity,headTurn = 0;
            float maxFootDrift = 0,maxBlink = 0;
            int blink = rig.Helmet.sharedMesh.GetBlendShapeIndex("Blink");
            if (!rig.ImportedSkeleton)
                Assert.That(blink,Is.GreaterThanOrEqualTo(0),"程序站服头部应有真实眼睑闭合，而不是缩放整只眼球。");
            motion.enabled = true;
            for (int frame = 0; frame < 720; frame++)
            {
                yield return null;
                // 导入胸骨的局部 Y 不一定朝上，按实际人体竖直方向测量毫米级呼吸。
                var chestOffset = rig.Bones[1].parent.TransformVector(rig.Bones[1].localPosition - chestRest);
                float chestHeight = Vector3.Dot(chestOffset, rig.transform.up);
                chestMin = Mathf.Min(chestMin,chestHeight);
                chestMax = Mathf.Max(chestMax,chestHeight);
                headTurn = Mathf.Max(headTurn,Quaternion.Angle(headRest,rig.Bones[2].localRotation));
                maxFootDrift = Mathf.Max(maxFootDrift,Vector3.Distance(leftFoot,rig.Bones[11].position),
                    Vector3.Distance(rightFoot,rig.Bones[14].position));
                if (blink >= 0) maxBlink = Mathf.Max(maxBlink,rig.Helmet.GetBlendShapeWeight(blink));
                Assert.That(motion.transform.position,Is.EqualTo(rootPosition));
                Assert.That(Quaternion.Angle(motion.transform.rotation,rootRotation),Is.LessThan(.001f));
            }
            Assert.That(chestMax-chestMin,Is.InRange(.0025f,.008f),"呼吸应是胸腔毫米级起伏。");
            Assert.That(headTurn,Is.InRange(10f,24f),"应该有缓慢转头观察，不能夸张扭转颈部。");
            Assert.That(maxFootDrift,Is.LessThan(.0025f),"待机换重心时鞋底不能在地面滑行。");
            if (blink >= 0) Assert.That(maxBlink,Is.GreaterThan(85),"带眼睑形态的站服在实际待机过程中必须眨眼。");
        }

        [UnityTest] public IEnumerator UniformWalkingMovesTheSkinnedLegsAndSuitSwitchStopsIdle()
        {
            yield return LoadDay();
            var original = Object.FindAnyObjectByType<CrewWalkMotion>();
            model = Object.Instantiate(original.gameObject,new Vector3(600,0,600),Quaternion.identity);
            model.name = "Commander walking verification";
            var motion = model.GetComponent<CrewWalkMotion>();
            var uniform = Uniform(model);
            var suit = model.GetComponentsInChildren<CrewSuitRig>(true).Single(r => !r.name.Contains("Uniform"));
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(600,-.06f,600);
            floor.transform.localScale = new Vector3(20,.12f,20);
            Physics.SyncTransforms();
            motion.enabled = false;
            var kneeRest = new[] { uniform.Bones[10].localRotation,uniform.Bones[13].localRotation };
            var ankleRest = new[] { uniform.Bones[11].position.y,uniform.Bones[14].position.y };
            var uniformRest = uniform.Bones.Select(b => b.localRotation).ToArray();
            var suitRest = suit.Bones.Select(b => b.localRotation).ToArray();
            var bake = new Mesh();
            try
            {
                uniform.Body.BakeMesh(bake,useScale: false);
                var start = bake.vertices;
                // 从实际鞋底选择顶点，适用于原程序网格和单材质的 Eric FBX。
                float soleY = start.Min(vertex => BakedWorldPoint(uniform,vertex).y);
                var soleVertices = Enumerable.Range(0,start.Length)
                    .Where(index => BakedWorldPoint(uniform,start[index]).y <= soleY + .018f).ToArray();
                Assert.That(soleVertices.Length,Is.GreaterThan(8),"必须用实际鞋底网格检查支撑，而不只检查脚骨位置。");
                float[] lift = { 0,0 },bend = { 0,0 };
                float meshMotion = 0;
                motion.enabled = true;
                for (int frame = 0; frame < 96; frame++)
                {
                    model.transform.position += Vector3.forward*(1.5f/60);
                    yield return null;
                    for (int side = 0; side < 2; side++)
                    {
                        lift[side] = Mathf.Max(lift[side],uniform.Bones[11+side*3].position.y-ankleRest[side]);
                        bend[side] = Mathf.Max(bend[side],Quaternion.Angle(kneeRest[side],uniform.Bones[10+side*3].localRotation));
                    }
                    uniform.Body.BakeMesh(bake,useScale: false);
                    var current = bake.vertices;
                    foreach (int index in soleVertices)
                    {
                        var delta = current[index]-start[index];
                        meshMotion = Mathf.Max(meshMotion,(uniform.ImportedSkeleton ? uniform.Body.transform.rotation * delta
                            : uniform.Body.transform.TransformVector(delta)).magnitude);
                        Assert.That(BakedWorldPoint(uniform,current[index]).y,Is.GreaterThan(-.018f),
                            "站服鞋底也必须保持在支撑面上方。");
                    }
                }
                Assert.That(lift.Min(),Is.GreaterThan(.07f),"两条腿都必须实际抬起。");
                Assert.That(bend.Min(),Is.GreaterThan(15f));
                Assert.That(meshMotion,Is.GreaterThan(.1f),"实际蒙皮必须跟随骨骼运动。");
                foreach (var renderer in uniform.Renderers) renderer.enabled = false;
                foreach (var renderer in suit.Renderers) renderer.enabled = true;
                for (int frame = 0; frame < 90; frame++) yield return null;
                for (int i = 0; i < suit.Bones.Length; i++)
                {
                    Assert.That(Quaternion.Angle(suitRest[i],suit.Bones[i].localRotation),Is.LessThan(.1f),"宇航服停步姿态保持原规则。");
                    Assert.That(Quaternion.Angle(uniformRest[i],uniform.Bones[i].localRotation),Is.LessThan(.1f),"隐藏的站服不能继续转头。");
                }
                int blink = uniform.Helmet.sharedMesh.GetBlendShapeIndex("Blink");
                if (blink >= 0) Assert.That(uniform.Helmet.GetBlendShapeWeight(blink),Is.Zero);
            }
            finally { Object.Destroy(bake); }
        }

        [UnityTest] public IEnumerator SleepingCommanderDoesNotUseStandingIdleMovements()
        {
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            PreparationTestSteps.DisableSimulator();
            yield return null;
            var session = Object.FindAnyObjectByType<StationMissionSession>();
            session.enabled = false;
            session.GetComponent<StationExpansionMission>().enabled = false;
            var commander = session.GetComponent<CrewMission>().Commander;
            var motion = commander.GetComponent<CrewWalkMotion>();
            var rig = Uniform(commander.gameObject);
            Assert.That(Vector3.Dot(commander.up,Vector3.up),Is.LessThan(.2f),"验证真实床上睡姿。");
            motion.enabled = false;
            var neutralHead = rig.Bones[2].localRotation;
            motion.enabled = true;
            // 停用时会还原模型绑定姿势。让 LateUpdate 先摆好枕头上的睡姿，再检验是否抖动。
            yield return null;
            var positions = rig.Bones.Select(b => b.localPosition).ToArray();
            var rotations = rig.Bones.Select(b => b.localRotation).ToArray();
            Assert.That(Quaternion.Angle(neutralHead,rotations[2]),Is.InRange(10f,20f),"头应稍偏向过道。");
            var rootPosition = commander.position;
            for (int frame = 0; frame < 240; frame++)
            {
                yield return null;
                Assert.That(commander.position,Is.EqualTo(rootPosition));
                for (int i = 0; i < rig.Bones.Length; i++)
                {
                    Assert.That(Vector3.Distance(positions[i],rig.Bones[i].localPosition),Is.LessThan(.0001f));
                    Assert.That(Quaternion.Angle(rotations[i],rig.Bones[i].localRotation),Is.LessThan(.01f));
                }
            }
        }

        private static CrewSuitRig Uniform(GameObject actor)
            => actor.GetComponentsInChildren<CrewSuitRig>(true).Single(r => r.name.Contains("Uniform"));

        private static Vector3 BakedWorldPoint(CrewSuitRig rig,Vector3 vertex)
            // Unity 6 的导入蒙皮烘焙已包含祖先 visual 缩放，世界转换不能再次乘该缩放。
            => rig.ImportedSkeleton ? rig.Body.transform.position + rig.Body.transform.rotation * vertex
                : rig.Body.transform.TransformPoint(vertex);

        [UnityTest] public IEnumerator BothDaysUseEricWithTheFullImportedSkinAndTexturedMaterials()
        {
            foreach (string scene in new[] { "11_LunarStation_LifeSupport", "12_LunarStation_DayOne" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                PreparationTestSteps.DisableSimulator();
                yield return null;
                var motion = Object.FindAnyObjectByType<CrewWalkMotion>();
                Assert.That(motion,Is.Not.Null,scene);
                var rig = Uniform(motion.gameObject);
                Assert.That(rig.ImportedSkeleton,Is.True,scene + " 必须使用 Eric 原骨架。");
                Assert.That(rig.Bones.Length,Is.EqualTo(15));
                Assert.That(rig.Bones.All(bone => bone != null),Is.True);
                Assert.That(rig.Bones.Distinct().Count(),Is.EqualTo(15),"语义槽不能重复映射同一关节。");
                Assert.That(rig.Body,Is.Not.Null); Assert.That(rig.Helmet,Is.Not.Null);
                var skins = rig.Renderers.OfType<SkinnedMeshRenderer>().ToArray();
                Assert.That(skins.Length,Is.GreaterThan(0));
                foreach (var skin in skins)
                {
                    Assert.That(skin.sharedMesh,Is.Not.Null);
                    Assert.That(skin.bones.Length,Is.GreaterThan(15),"动画的15语义槽不能截断原始手指等蒙皮骨。");
                    Assert.That(skin.bones.All(bone => bone != null),Is.True);
                    Assert.That(skin.sharedMesh.bindposes.Length,Is.EqualTo(skin.bones.Length));
                    Assert.That(skin.sharedMesh.vertexCount,Is.GreaterThan(3000),"必须保留导入人物的实际网格。");
#if UNITY_EDITOR
                    Assert.That(UnityEditor.AssetDatabase.GetAssetPath(skin.sharedMesh),Does.Contain("/Eric001/"),"网格必须来自本次导入的人物资产。");
#endif
                    foreach (var material in skin.sharedMaterials)
                    {
                        Assert.That(material,Is.Not.Null);
                        Assert.That(material.shader.name,Is.EqualTo("Universal Render Pipeline/Lit"));
                        Assert.That(material.GetTexture("_BaseMap"),Is.Not.Null);
                        Assert.That(material.GetTexture("_BaseMap").name,Does.Contain("eric").And.Contain("dif"));
                        Assert.That(material.GetTexture("_BumpMap"),Is.Not.Null);
                        Assert.That(material.GetTexture("_BumpMap").name,Does.Contain("eric").And.Contain("norm"));
                    }
                }
                var suit = motion.GetComponentsInChildren<CrewSuitRig>(true).Single(candidate => !candidate.name.Contains("Uniform"));
                Assert.That(suit.ImportedSkeleton,Is.False,"基地服替换不得把撤离使用的宇航服改为 Eric。");
            }
        }

        private static IEnumerator LoadDay()
        {
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            PreparationTestSteps.DisableSimulator();
            yield return null;
        }
    }
}
