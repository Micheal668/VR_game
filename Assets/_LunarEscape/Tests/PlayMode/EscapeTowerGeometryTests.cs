using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class EscapeTowerGeometryTests
    {
        private LaunchCinematic film;

        private IEnumerator LoadFrozenLaunch()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            film = prologue.Timeline;
            film.enabled = false;
            prologue.enabled = false;
            film.Evaluate(0);
        }

        [UnityTest] public IEnumerator AdapterJoinsTheActualTowerCutAndFitsTheCapsuleDockingRing()
        {
            yield return LoadFrozenLaunch();
            var cabin = film.Rocket.Orion;
            var upper = film.Rocket.EscapeTower.GetComponent<MeshFilter>();
            var adapter = Adapter(film);
            var captureRing = film.Rocket.CabinModel.Find("Docking capture ring").GetComponent<MeshFilter>();
            var upperBounds = BoundsInFrame(upper, cabin);
            Assert.That(upperBounds.min.y, Is.EqualTo(7.9f).Within(.001f), "不能保留原来宽大的裙罩。");
            Assert.That(upperBounds.max.y, Is.EqualTo(16).Within(.001f), "保留原逃逸塔顶端和总高度。");
            Assert.That(upper.sharedMesh.triangles.Length / 3, Is.GreaterThan(4000), "发动机和塔尖不能退化成替代圆锥。");
            int nozzleVertices = 0;
            float nozzleRadius = 0;
            foreach (var vertex in upper.sharedMesh.vertices)
            {
                var point = cabin.InverseTransformPoint(upper.transform.TransformPoint(vertex));
                if (point.y < 9.4f || point.y > 10.6f) continue;
                nozzleVertices++;
                nozzleRadius = Mathf.Max(nozzleRadius, new Vector2(point.x, point.z).magnitude);
            }
            Assert.That(nozzleVertices, Is.GreaterThan(100), "原喷口高度段必须仍有真实几何。");
            Assert.That(nozzleRadius, Is.GreaterThan(.85f), "原外伸喷口不能随下裙罩一起被裁去。");

            var towerRim = EndRing(upper, cabin, false);
            var adapterTop = EndRing(adapter, cabin, true);
            Assert.That(towerRim.Count, Is.GreaterThan(16));
            Assert.That(adapterTop.Count, Is.GreaterThan(16));
            AssertSameBoundary(towerRim, adapterTop, "上段到连接套");
            AssertSameBoundary(adapterTop, towerRim, "连接套到上段");

            var ringBounds = BoundsInFrame(captureRing, cabin);
            float ringRadius = Mathf.Max(ringBounds.extents.x, ringBounds.extents.z);
            float bottom = BoundsInFrame(adapter, cabin).min.y;
            Assert.That(bottom, Is.EqualTo(4.02f).Within(.001f));
            Assert.That(bottom, Is.InRange(ringBounds.min.y, ringBounds.max.y), "连接套必须接触实际对接环，不能悬空。");
            foreach (var point in EndRing(adapter, cabin, false))
            {
                float radius = new Vector2(point.x, point.z).magnitude;
                if (radius < .1f) continue; // 底盖中心不是下口边缘。
                Assert.That(radius, Is.GreaterThan(ringRadius), "下口必须包住对接环外缘。");
                Assert.That(radius, Is.LessThan(ringRadius + .06f), "不能再次出现悬空的宽裙沿。");
            }
            foreach (var vertex in adapter.sharedMesh.vertices)
            {
                var point = cabin.InverseTransformPoint(adapter.transform.TransformPoint(vertex));
                if (point.y >= 7.5f) continue;
                Assert.That(new Vector2(point.x, point.z).magnitude, Is.LessThanOrEqualTo(ringRadius + .08f),
                    "舱顶连接部分不能藏着第二层宽罩。");
            }
        }

        [UnityTest] public IEnumerator AdapterHasAContinuousOuterSurfaceAndAClosedLowerCap()
        {
            yield return LoadFrozenLaunch();
            var cabin = film.Rocket.Orion;
            var adapter = Adapter(film);
            var bounds = BoundsInFrame(adapter, cabin);
            var collider = adapter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = adapter.sharedMesh;
            try
            {
                Physics.SyncTransforms();
                for (float height = bounds.min.y + .05f; height < bounds.max.y - .01f; height += .2f)
                    for (int angle = 0; angle < 360; angle += 10)
                    {
                        var radial = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                        var start = cabin.TransformPoint(radial * 2.5f + Vector3.up * height);
                        var ray = new Ray(start, cabin.TransformDirection(-radial));
                        Assert.That(collider.Raycast(ray, out _, 3), Is.True,
                            "连接套外壳透光，舱内高度=" + height.ToString("F3") + "，方位=" + angle);
                    }
                foreach (var offset in new[] { new Vector3(.2f, 0, .15f), new Vector3(-.2f, 0, -.15f),
                    new Vector3(.15f, 0, -.2f), new Vector3(-.15f, 0, .2f) })
                {
                    var start = cabin.TransformPoint(offset + Vector3.up * (bounds.min.y - .15f));
                    Assert.That(collider.Raycast(new Ray(start, cabin.up), out var hit, .3f), Is.True,
                        "仅检测连接套自身，底盖不能依赖舱体遮住开口。");
                    Assert.That(cabin.InverseTransformPoint(hit.point).y, Is.EqualTo(bounds.min.y).Within(.0001f));
                }
            }
            finally { Object.Destroy(collider); }
        }

        [UnityTest] public IEnumerator SeparationCarriesTheAdapterAwayAndLeavesTheCapsuleDockingRingIntact()
        {
            yield return LoadFrozenLaunch();
            var tower = film.Rocket.EscapeTower;
            var cabin = film.Rocket.Orion;
            var adapter = Adapter(film);
            var captureRing = film.Rocket.CabinModel.Find("Docking capture ring");
            var ringMesh = captureRing.GetComponent<MeshFilter>().sharedMesh;
            var adapterInTower = tower.worldToLocalMatrix * adapter.transform.localToWorldMatrix;
            var ringInCabin = cabin.worldToLocalMatrix * captureRing.localToWorldMatrix;
            film.Evaluate(LaunchCinematic.TowerReleaseTime - .01f);
            var towerHome = film.Rocket.transform.InverseTransformPoint(tower.position);
            Assert.That(tower.parent, Is.SameAs(film.Rocket.transform));
            foreach (float age in new[] { .01f, .5f, 3f })
            {
                film.Evaluate(LaunchCinematic.TowerReleaseTime + age);
                Assert.That(tower.parent, Is.Not.SameAs(film.Rocket.transform));
                Assert.That(adapter.transform.parent, Is.SameAs(tower), "连接套必须跟随逃逸塔一起分离。");
                AssertMatrix(tower.worldToLocalMatrix * adapter.transform.localToWorldMatrix, adapterInTower, "逃逸塔连接套");
                Assert.That(captureRing.IsChildOf(cabin), Is.True);
                Assert.That(captureRing.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(ringMesh));
                AssertMatrix(cabin.worldToLocalMatrix * captureRing.localToWorldMatrix, ringInCabin, "舱顶对接环");
                if (age < .5f) continue;
                var attachedPoint = film.Rocket.transform.TransformPoint(towerHome);
                Assert.That(Vector3.Dot(tower.position - attachedPoint, film.Rocket.transform.up), Is.GreaterThan(1),
                    "逃逸塔必须从舱顶向外脱离，不能带着连接套留在原位。");
            }
        }

        [UnityTest] public IEnumerator GeneratedMeshesHaveFiniteVerticesAndValidRuntimeTriangleIndices()
        {
            yield return LoadFrozenLaunch();
            var adapter = Adapter(film);
            foreach (var filter in new[] { film.Rocket.EscapeTower.GetComponent<MeshFilter>(), adapter })
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                Assert.That(triangles.Length % 3, Is.Zero);
                foreach (var point in vertices)
                    foreach (float value in new[] { point.x, point.y, point.z })
                        Assert.That(float.IsNaN(value) || float.IsInfinity(value), Is.False, mesh.name + " 包含非法顶点。");
                foreach (int index in triangles)
                    Assert.That(index, Is.InRange(0, vertices.Length - 1), mesh.name + " 索引越界。");
                if (filter != adapter) continue;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    Assert.That(Vector3.Cross(b - a, c - a).sqrMagnitude, Is.GreaterThan(0),
                        "新连接套包含零面积三角形，索引=" + i);
                }
            }
        }

        private static MeshFilter Adapter(LaunchCinematic timeline)
        {
            var adapter = timeline.Rocket.EscapeTower.Find("Escape tower capsule adapter");
            Assert.That(adapter, Is.Not.Null, "需要连接舱顶与原逃逸塔上段的实际几何。");
            return adapter.GetComponent<MeshFilter>();
        }

        private static List<Vector3> EndRing(MeshFilter mesh, Transform frame, bool top)
        {
            float height = top ? mesh.sharedMesh.bounds.max.y : mesh.sharedMesh.bounds.min.y;
            var points = new List<Vector3>();
            var unique = new HashSet<Vector3Int>();
            foreach (var vertex in mesh.sharedMesh.vertices)
            {
                if (Mathf.Abs(vertex.y - height) > .00001f) continue;
                var point = frame.InverseTransformPoint(mesh.transform.TransformPoint(vertex));
                var key = new Vector3Int(Mathf.RoundToInt(point.x * 100000), Mathf.RoundToInt(point.y * 100000),
                    Mathf.RoundToInt(point.z * 100000));
                if (unique.Add(key)) points.Add(point);
            }
            return points;
        }

        private static void AssertSameBoundary(List<Vector3> source, List<Vector3> target, string label)
        {
            foreach (var point in source)
            {
                float gap = float.PositiveInfinity;
                foreach (var candidate in target) gap = Mathf.Min(gap, Vector3.Distance(point, candidate));
                Assert.That(gap, Is.LessThan(.0001f), label + "存在可见接缝，位置=" + point.ToString("F5"));
            }
        }

        private static void AssertMatrix(Matrix4x4 actual, Matrix4x4 expected, string label)
        {
            for (int i = 0; i < 16; i++) Assert.That(actual[i], Is.EqualTo(expected[i]).Within(.001f), label + "相对姿态改变。");
        }

        [UnityTest, Category("PreviewCapture"), Timeout(120000)]
        public IEnumerator CaptureEscapeTowerAndCapsuleConnectionFromSeveralAngles()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            var timeline = prologue.Timeline;
            timeline.enabled = false;
            timeline.Evaluate(0);
            prologue.enabled = false;
            var cabin = timeline.Rocket.Orion;
            var tower = timeline.Rocket.EscapeTower;
            Assert.That(cabin, Is.Not.Null);
            Assert.That(tower, Is.Not.Null);
            string label = System.Environment.GetEnvironmentVariable("ESCAPE_TOWER_CAPTURE_LABEL");
            if (string.IsNullOrWhiteSpace(label)) label = "after";
            Assert.That(label, Does.Match("^[A-Za-z0-9_-]+$"));
            string folder = Path.GetFullPath(Path.Combine("Logs", "EscapeTowerRevision", label));
            Directory.CreateDirectory(folder);
            WriteGeometryReport(timeline, folder);

            var cameraOwner = new GameObject("Escape tower connection inspection camera");
            var inspection = cameraOwner.AddComponent<Camera>();
            inspection.CopyFrom(prologue.Eye);
            inspection.enabled = false;
            inspection.stereoTargetEye = StereoTargetEyeMask.None;
            inspection.cullingMask &= ~(1 << 5);
            inspection.fieldOfView = 46;
            var target = RenderTexture.GetTemporary(1280, 900, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                // 接口附近保留廊桥作参照，四个方位同时暴露悬空、重叠面与底部开口。
                var shots = new[] {
                    (name: "connection-front-left", eye: new Vector3(-9, 5, -10), aim: new Vector3(0, 3.3f, 0)),
                    (name: "connection-rear-right", eye: new Vector3(8, 5, 8), aim: new Vector3(0, 3.3f, 0)),
                    (name: "connection-front", eye: new Vector3(0, 5, -12), aim: new Vector3(0, 3.3f, 0)),
                    (name: "connection-under-edge", eye: new Vector3(-6, 2.4f, -7), aim: new Vector3(0, 4.1f, 0)),
                    (name: "complete-tower-profile", eye: new Vector3(0, 10, -26), aim: new Vector3(0, 6.5f, 0))
                };
                foreach (var shot in shots)
                {
                    var position = cabin.TransformPoint(shot.eye);
                    inspection.transform.SetPositionAndRotation(position,
                        Quaternion.LookRotation(cabin.TransformPoint(shot.aim) - position, cabin.up));
                    Read(inspection, target, pixels);
                    PreviewEvidence.Write(Path.Combine(folder, shot.name + ".png"), pixels.EncodeToPNG());
                }

                // 玩家可以从登船桥外景切回第一人称过门。
                prologue.enabled = true;
                timeline.Evaluate(8);
                prologue.SelectView(false);
                yield return null;
                yield return null;
                Read(prologue.Eye, target, pixels);
                PreviewEvidence.Write(Path.Combine(folder, "boarding-main-08.png"), pixels.EncodeToPNG());
                Assert.That(prologue.CrewPerspective, Is.False);
                prologue.SelectView(true);
                timeline.Evaluate(12);
                yield return null;
                yield return null;
                Assert.That(prologue.CrewPerspective, Is.True);
                Read(prologue.Eye, target, pixels);
                PreviewEvidence.Write(Path.Combine(folder, "boarding-first-person-12.png"), pixels.EncodeToPNG());
                Debug.Log("ESCAPE_TOWER_CONNECTION_PREVIEW " + folder);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(cameraOwner);
            }
        }

        private static void WriteGeometryReport(LaunchCinematic timeline, string folder)
        {
            var cabin = timeline.Rocket.Orion;
            var report = new StringBuilder("All bounds are expressed in the Orion capsule frame.\n");
            report.AppendLine("EscapeTower origin=" + cabin.InverseTransformPoint(timeline.Rocket.EscapeTower.position).ToString("F4"));
            var selected = new HashSet<MeshFilter>(cabin.GetComponentsInChildren<MeshFilter>(true));
            foreach (var mesh in timeline.Rocket.EscapeTower.GetComponentsInChildren<MeshFilter>(true)) selected.Add(mesh);
            foreach (var mesh in selected)
            {
                if (mesh.sharedMesh == null) continue;
                Bounds bounds = BoundsInFrame(mesh, cabin);
                var renderer = mesh.GetComponent<Renderer>();
                report.AppendLine(PathOf(mesh.transform) + " | mesh=" + mesh.sharedMesh.name
                    + " | min=" + bounds.min.ToString("F4") + " max=" + bounds.max.ToString("F4")
                    + " | vertices=" + mesh.sharedMesh.vertexCount + " submeshes=" + mesh.sharedMesh.subMeshCount
                    + " materials=" + (renderer != null ? renderer.sharedMaterials.Length : 0));
            }
            File.WriteAllText(Path.Combine(folder, "geometry-bounds.txt"), report.ToString());
        }

        private static Bounds BoundsInFrame(MeshFilter mesh, Transform frame)
        {
            var local = mesh.sharedMesh.bounds;
            var result = new Bounds(frame.InverseTransformPoint(mesh.transform.TransformPoint(local.center)), Vector3.zero);
            foreach (float x in new[] { local.min.x, local.max.x })
                foreach (float y in new[] { local.min.y, local.max.y })
                    foreach (float z in new[] { local.min.z, local.max.z })
                        result.Encapsulate(frame.InverseTransformPoint(mesh.transform.TransformPoint(new Vector3(x, y, z))));
            return result;
        }

        private static string PathOf(Transform item)
            => item.parent != null ? PathOf(item.parent) + "/" + item.name : item.name;

        private static void Read(Camera camera, RenderTexture target, Texture2D pixels)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
