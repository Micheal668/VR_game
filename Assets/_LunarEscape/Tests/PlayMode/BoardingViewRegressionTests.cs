using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace LunarEscape.Tests
{
    public sealed class BoardingViewRegressionTests
    {
        private LaunchCinematic film;

        private IEnumerator LoadFrozenBoarding()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
            film = prologue.Timeline;
            film.enabled = false;
            prologue.SelectView(false);
            prologue.enabled = false;
        }

        [UnityTest] public IEnumerator ExteriorCameraHasClearanceFromBridgeCabinWindowsAndClosingHatch()
        {
            yield return LoadFrozenBoarding();
            var obstacles = new List<MeshCollider>();
            var temporary = new List<MeshCollider>();
            var selected = new HashSet<MeshFilter>();
            foreach (var mesh in film.Rocket.CabinModel.GetComponentsInChildren<MeshFilter>(true))
                if (mesh.name == "Bell pressure shell" || mesh.name.StartsWith("Window")
                    || mesh.name.Contains("display") || mesh.name.Contains("monitor")) selected.Add(mesh);
            foreach (var mesh in film.Rocket.HatchDoor.GetComponentsInChildren<MeshFilter>(true)) selected.Add(mesh);
            foreach (var mesh in film.Rocket.Orion.GetComponentsInChildren<MeshFilter>(true))
                if (mesh.name.StartsWith("Hatch")) selected.Add(mesh);
            var bridge = GameObject.Find("Crew Access Arm Pivot");
            Assert.That(bridge, Is.Not.Null, "登舱廊桥必须参与镜头净空检测。");
            foreach (var mesh in bridge.GetComponentsInChildren<MeshFilter>(true)) selected.Add(mesh);
            Assert.That(selected.Count, Is.GreaterThan(10), "必须包含压力壳、门片、舷窗和桥体，而非只测门洞中心线。");
            try
            {
                foreach (var mesh in selected)
                {
                    if (mesh.sharedMesh == null) continue;
                    var collider = mesh.GetComponent<MeshCollider>();
                    if (collider == null)
                    {
                        collider = mesh.gameObject.AddComponent<MeshCollider>();
                        collider.sharedMesh = mesh.sharedMesh;
                        temporary.Add(collider);
                    }
                    obstacles.Add(collider);
                }
                // 六个方向保留 8 cm 的近裁面净空；相机转向时也扫过这些偏移点。
                var offsets = new[] { Vector3.zero, Vector3.right * .08f, Vector3.left * .08f,
                    Vector3.up * .08f, Vector3.down * .08f, Vector3.forward * .08f, Vector3.back * .08f };
                var previous = new Vector3[obstacles.Count, offsets.Length];
                film.Evaluate(5);
                for (int index = 0; index < obstacles.Count; index++)
                    for (int point = 0; point < offsets.Length; point++)
                        previous[index, point] = obstacles[index].transform.InverseTransformPoint(
                            film.RocketView.TransformPoint(offsets[point]));
                for (int step = 0; step <= 760; step++)
                {
                    float time = 5 + step * .025f;
                    film.Evaluate(time);
                    Physics.SyncTransforms();
                    for (int index = 0; index < obstacles.Count; index++)
                    {
                        var obstacle = obstacles[index];
                        for (int point = 0; point < offsets.Length; point++)
                        {
                            var current = film.RocketView.TransformPoint(offsets[point]);
                            // 前一采样点保存在障碍物局部空间，关门运动也计入相对扫掠。
                            var before = obstacle.transform.TransformPoint(previous[index, point]);
                            AssertNoSurfaceCrossing(obstacle, before, current, time, "移动路径", point);
                            AssertNoSurfaceCrossing(obstacle, film.RocketView.position, current, time, "近裁面净空", point);
                            previous[index, point] = obstacle.transform.InverseTransformPoint(current);
                        }
                    }
                }
            }
            finally { foreach (var collider in temporary) Object.Destroy(collider); }
        }

        [UnityTest] public IEnumerator ExteriorCameraNeverOvertakesAnUnseatedAstronautHelmet()
        {
            yield return LoadFrozenBoarding();
            var baked = new Mesh();
            try
            {
                for (int step = 0; step <= 760; step++)
                {
                    float time = 5 + step * .025f;
                    film.Evaluate(time);
                    foreach (var actor in film.Actors)
                    {
                        if (actor.Boarded) continue;
                        var helmet = actor.GetComponent<CrewSuitRig>().Helmet;
                        helmet.BakeMesh(baked);
                        baked.RecalculateBounds();
                        // 测量当前蒙皮和坐姿变形后的真实头盔，避免只检查人物根节点。
                        var head = helmet.transform.TransformPoint(baked.bounds.center);
                        float clearance = Vector3.Distance(film.RocketView.position, head);
                        Assert.That(clearance, Is.GreaterThan(.44f), actor.name + " 的头盔被外景相机追穿，时间="
                            + time.ToString("F3", CultureInfo.InvariantCulture) + "，距离=" + clearance.ToString("F3"));
                    }
                }
            }
            finally { Object.Destroy(baked); }
        }

        [UnityTest] public IEnumerator BoardingCameraPositionAndLookDirectionRemainContinuousAtShotBoundaries()
        {
            yield return LoadFrozenBoarding();
            foreach (float boundary in new[] { 17.1f, 18.7f, 20.8f, 21.4f, 21.95f, 22f, 24f })
            {
                film.Evaluate(boundary - .001f);
                var position = film.RocketView.position;
                var rotation = film.RocketView.rotation;
                film.Evaluate(boundary + .001f);
                Assert.That(Vector3.Distance(position, film.RocketView.position), Is.LessThan(.04f),
                    "镜头在阶段边界发生位置跳变，时间=" + boundary);
                Assert.That(Quaternion.Angle(rotation, film.RocketView.rotation), Is.LessThan(1f),
                    "镜头在阶段边界突然转向，时间=" + boundary);
            }
        }

        [UnityTest] public IEnumerator BoardingMonitorMovesAsOneAssemblyAndRestoresTheSharedFlightLayout()
        {
            yield return LoadFrozenBoarding();
            var cabin = film.Rocket.Orion;
            var instruments = cabin.GetComponent<LaunchCabinInstruments>();
            var names = new[] { "Exterior monitor housing", "Exterior monitor arm" };
            var parts = new[] { film.Rocket.CabinModel.Find(names[0]), film.Rocket.CabinModel.Find(names[1]),
                instruments.Monitor.transform };
            var closed = new Vector3[parts.Length];
            var open = new Vector3[parts.Length];
            film.Evaluate(LaunchCinematic.BoardingEnd);
            for (int i = 0; i < parts.Length; i++) closed[i] = cabin.InverseTransformPoint(parts[i].position);
            Assert.That(Vector3.Distance(closed[2], CrewCapsuleLayout.MonitorPosition), Is.LessThan(.001f));
            film.Evaluate(0);
            for (int i = 0; i < parts.Length; i++) open[i] = cabin.InverseTransformPoint(parts[i].position);
            var clearanceMove = open[0] - closed[0];
            Assert.That(clearanceMove.z, Is.LessThan(-.25f), "登舱时监视器必须实际后退，为乘员背包留出空间。");
            for (int i = 1; i < parts.Length; i++)
                Assert.That(Vector3.Distance(open[i] - closed[i], clearanceMove), Is.LessThan(.001f),
                    parts[i].name + " 必须与壳体一起移动，不能留下悬空屏幕或支臂。");
            film.Evaluate(23);
            var partialMove = cabin.InverseTransformPoint(parts[0].position) - closed[0];
            Assert.That(partialMove.magnitude, Is.InRange(.02f, clearanceMove.magnitude - .02f), "关门过程中平滑复位。");
            for (int i = 1; i < parts.Length; i++)
                Assert.That(Vector3.Distance(cabin.InverseTransformPoint(parts[i].position) - closed[i], partialMove),
                    Is.LessThan(.001f));
            foreach (bool rewind in new[] { false, true, false })
            {
                film.Evaluate(rewind ? 0 : LaunchCinematic.BoardingEnd);
                for (int i = 0; i < parts.Length; i++)
                    Assert.That(Vector3.Distance(cabin.InverseTransformPoint(parts[i].position), rewind ? open[i] : closed[i]),
                        Is.LessThan(.001f), parts[i].name + " 重播后不能累积位移。");
            }
            // 以独立返回舱场景为基准，避免把错误的发射舱起点当作正确复位位置。
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            yield return null;
            var returnView = Object.FindAnyObjectByType<EarthReturnPresenter>();
            var returnCabin = returnView.World.transform;
            foreach (var mesh in returnCabin.GetComponentsInChildren<MeshFilter>(true))
                for (int i = 0; i < names.Length; i++)
                    if (mesh.name == names[i])
                        Assert.That(Vector3.Distance(returnCabin.InverseTransformPoint(mesh.transform.position), closed[i]),
                            Is.LessThan(.001f), names[i] + " 关闭后必须回到返回舱的共享模型位置。");
            var returnMonitor = returnCabin.parent.Find("Exterior Tracking Monitor");
            Assert.That(returnMonitor, Is.Not.Null);
            Assert.That(Vector3.Distance(returnCabin.InverseTransformPoint(returnMonitor.position), closed[2]), Is.LessThan(.001f));
        }

        [UnityTest] public IEnumerator SuitedCrewPassTheRealHatchAndRetractedMonitorWithoutMeshPenetration()
        {
            yield return LoadFrozenBoarding();
            var shellFilter = film.Rocket.CabinModel.Find("Bell pressure shell").GetComponent<MeshFilter>();
            var shell = shellFilter.gameObject.AddComponent<MeshCollider>();
            shell.sharedMesh = shellFilter.sharedMesh;
            var monitor = film.Rocket.CabinModel.Find("Exterior monitor housing").GetComponent<MeshFilter>();
            var monitorInterior = monitor.sharedMesh.bounds;
            monitorInterior.Expand(-.002f);
            var baked = new Mesh();
            var vertices = new List<Vector3>();
            try
            {
                for (int actorIndex = 0; actorIndex < film.Actors.Length; actorIndex++)
                {
                    var actor = film.Actors[actorIndex];
                    var rig = actor.GetComponent<CrewSuitRig>();
                    // 只用时序选择穿门区间，碰撞结论来自当前实际蒙皮和舱壳网格。
                    float start = 8.5f + actorIndex * 3.2f + .65f;
                    for (int step = 0; step <= 23; step++)
                    {
                        float time = start + step * .05f;
                        film.Evaluate(time);
                        Physics.SyncTransforms();
                        foreach (var skin in new[] { rig.Body, rig.Helmet })
                        {
                            skin.BakeMesh(baked);
                            baked.GetVertices(vertices);
                            int insideMonitor = 0;
                            for (int vertex = 0; vertex < vertices.Count; vertex++)
                            {
                                var point = skin.transform.TransformPoint(vertices[vertex]);
                                if (monitorInterior.Contains(monitor.transform.InverseTransformPoint(point))) insideMonitor++;
                                // 横向从身体中轴扫到真实表面，检查肩、背包及头盔是否穿过门洞侧缘。
                                if (vertex % 16 != 0) continue;
                                var axis = new Vector3(actor.transform.position.x, point.y, actor.transform.position.z);
                                AssertNoSurfaceCrossing(shell, axis, point, time, actor.name + " " + skin.name + " 门缘", vertex);
                            }
                            Assert.That(insideMonitor, Is.Zero, actor.name + " " + skin.name + " 有 " + insideMonitor
                                + " 个顶点进入监视器壳体，时间=" + time.ToString("F3", CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            finally { Object.Destroy(shell); Object.Destroy(baked); }
        }

        private static void AssertNoSurfaceCrossing(MeshCollider obstacle, Vector3 from, Vector3 to,
            float time, string check, int sample)
        {
            var travel = to - from;
            float length = travel.magnitude;
            if (length < .000001f) return;
            // 同时从两个方向检测，不能因壳体三角形背面而漏掉穿墙。
            bool hit = obstacle.Raycast(new Ray(from, travel / length), out _, length)
                || obstacle.Raycast(new Ray(to, -travel / length), out _, length);
            if (hit) Assert.Fail(check + "穿过 " + obstacle.name + "，时间="
                + time.ToString("F3", CultureInfo.InvariantCulture) + "，采样点=" + sample
                + "，局部起点=" + obstacle.transform.InverseTransformPoint(from).ToString("F3")
                + "，局部终点=" + obstacle.transform.InverseTransformPoint(to).ToString("F3"));
        }

#if UNITY_EDITOR
        [UnityTest, Category("PreviewCapture"), Timeout(300000)]
        public IEnumerator CaptureBoardingThroughTheActualMainCamera()
        {
            const int width = 960, height = 540, fps = 30;
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / fps;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
                yield return null;
                var prologue = Object.FindAnyObjectByType<ArtemisPrologue>();
                var timeline = prologue.Timeline;
                // 只接管时间轴；实际主相机、视角切换与字幕仍由序幕控制器驱动。
                timeline.enabled = false;
                prologue.SelectView(false);
                target = RenderTexture.GetTemporary(width, height, 24);
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                string label = System.Environment.GetEnvironmentVariable("BOARDING_CAPTURE_LABEL");
                if (string.IsNullOrWhiteSpace(label)) label = "after";
                Assert.That(label, Does.Match("^[A-Za-z0-9_-]+$"), "录屏标签仅用于当前 Logs 目录下的子目录。");
                string folder = Path.GetFullPath(Path.Combine("Logs", "BoardingRevision", label));
                Directory.CreateDirectory(folder);
                var keyframes = new HashSet<int>();
                var times = new[] { 5f, 10f, 12f, 13f, 14f, 15f, 15.5f, 16f, 16.5f,
                    17f, 18f, 20f, 21f, 21.5f, 22f, 23f, 24f };
                foreach (float seconds in times) keyframes.Add(Mathf.RoundToInt(seconds * fps));
                var track = new VideoTrackAttributes { width = width, height = height,
                    frameRate = new MediaRational(fps), includeAlpha = false };
                string movie = Path.Combine(folder, "boarding-main-camera.mp4");
                using (var encoder = new MediaEncoder(movie, track))
                {
                    for (int frame = 0; frame <= 26 * fps; frame++)
                    {
                        float seconds = frame / (float)fps;
                        timeline.Evaluate(seconds);
                        yield return null;
                        Read(prologue.Eye, target, pixels);
                        Assert.That(encoder.AddFrame(pixels), Is.True, "无法写入登舱录屏帧 " + frame);
                        if (keyframes.Contains(frame)) Save(folder, "exterior", seconds, pixels);
                    }
                }
                Assert.That(new FileInfo(movie).Length, Is.GreaterThan(100000));
                prologue.SelectView(true);
                foreach (float seconds in times)
                {
                    if (seconds < 12 || seconds > 23) continue;
                    timeline.Evaluate(seconds);
                    yield return null;
                    Read(prologue.Eye, target, pixels);
                    Save(folder, "crew", seconds, pixels);
                }
                Debug.Log("BOARDING_MAIN_CAMERA_VIDEO " + movie);
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (pixels != null) Object.Destroy(pixels);
            }
        }

        private static void Save(string folder, string view, float seconds, Texture2D pixels)
            => PreviewEvidence.Write(Path.Combine(folder, view + "-" + seconds.ToString("00.00", CultureInfo.InvariantCulture)
                + ".png"), pixels.EncodeToPNG());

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
#endif
    }
}
