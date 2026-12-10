using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LunarEscape.Tests
{
    public sealed class SharedCrewCapsuleTests
    {
        private LaunchCinematic film;

        [UnitySetUp] public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync(ArtemisPrologue.SceneName);
            yield return null;
            film = Object.FindAnyObjectByType<LaunchCinematic>();
            film.enabled = false;
            Object.FindAnyObjectByType<ArtemisPrologue>().enabled = false;
            film.Evaluate(0);
        }

        [UnityTest] public IEnumerator LaunchAndReturnUseTheSameSeatsWindowsAndDisplayHousings()
        {
            film.Evaluate(LaunchCinematic.BoardingEnd);
            var model = film.Rocket.CabinModel;
            Assert.That(model, Is.Not.Null);
            var instruments = film.Rocket.Orion.GetComponent<LaunchCabinInstruments>();
            Assert.That(instruments, Is.Not.Null);
            var dashboardPosition = instruments.Dashboard.transform.localPosition;
            var dashboardRotation = instruments.Dashboard.transform.localRotation;
            var monitorPosition = instruments.Monitor.transform.localPosition;
            var monitorRotation = instruments.Monitor.transform.localRotation;
            var names = new[] { "Seat 1 seat pan", "Seat 2 seat pan", "Seat 3 seat pan", "Seat 1 headrest",
                "Window 0 Ceramic", "Window 1 Ceramic", "Central display housing", "Exterior monitor housing", "Thermal shield" };
            var source = names.ToDictionary(name => name, name => model.Find(name).GetComponent<MeshFilter>().sharedMesh);
            Assert.That(film.Rocket.Orion.Find("Orion crew compartment/Flight instruments"), Is.Null);
            Assert.That(Vector3.Distance(film.Rocket.Seat.localPosition, CrewCapsuleLayout.PlayerEye), Is.LessThan(.001f));
            var seats = new[] { CrewCapsuleLayout.CommanderSeat, CrewCapsuleLayout.PilotSeat, CrewCapsuleLayout.PlayerSuitSeat };
            for (int i = 0; i < seats.Length; i++)
                Assert.That(Vector3.Distance(film.Actors[i].Seated.localPosition, seats[i]), Is.LessThan(.001f));
            var service = film.Rocket.Orion.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(service.bounds.max.y, Is.LessThanOrEqualTo(-.179f), "原Orion乘员壳不能套在同款返回舱外面。");
            var tower = film.Rocket.EscapeTower.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(tower.bounds.min.y, Is.GreaterThanOrEqualTo(-3.921f), "旧乘员舱外罩被合并在逃逸塔网格中，同样需要移除。");
            Assert.That(film.Rocket.PayloadLander.OrbiterDockingPort.localPosition.y, Is.EqualTo(4.08f).Within(.001f));
            yield return SceneManager.LoadSceneAsync("11_LunarStation_LifeSupport");
            yield return null;
            var returnView = Object.FindAnyObjectByType<EarthReturnPresenter>();
            var returned = returnView.World.GetComponentsInChildren<MeshFilter>(true);
            foreach (var pair in source)
                Assert.That(returned.Single(item => item.name == pair.Key).sharedMesh, Is.SameAs(pair.Value), pair.Key);
            var cabin = returnView.World.transform;
            var monitor = cabin.parent.Find("Exterior Tracking Monitor");
            Assert.That(Vector3.Distance(dashboardPosition, cabin.InverseTransformPoint(returnView.Dashboard.transform.position)), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(dashboardRotation, Quaternion.Inverse(cabin.rotation) * returnView.Dashboard.transform.rotation), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(monitorPosition, cabin.InverseTransformPoint(monitor.position)), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(monitorRotation, Quaternion.Inverse(cabin.rotation) * monitor.rotation), Is.LessThan(.01f));
        }

        [UnityTest] public IEnumerator LaunchInstrumentsFollowFlightAndReleaseTheLiveExteriorFeed()
        {
            var instruments = film.Rocket.Orion.GetComponent<LaunchCabinInstruments>();
            film.Evaluate(28);
            yield return null;
            Assert.That(instruments.CountdownText.gameObject.activeSelf, Is.True);
            StringAssert.Contains("6", instruments.CountdownText.GetComponent<TMPro.TMP_Text>().text);
            Assert.That(instruments.Feed != null && instruments.Feed.IsCreated(), Is.True);
            Assert.That(instruments.Optics.targetTexture, Is.SameAs(instruments.Feed));
            Assert.That(instruments.Display.texture, Is.SameAs(instruments.Feed));
            Assert.That(instruments.UsesStereo, Is.False);
            Assert.That(instruments.Optics.cullingMask & (1 << 5), Is.Zero);
            film.Evaluate(LaunchCinematic.BoosterReleaseTime + 2);
            yield return null;
            Assert.That(instruments.CountdownText.gameObject.activeSelf, Is.False);
            Assert.That(instruments.EngineLevel, Is.GreaterThan(0));
            StringAssert.Contains(film.AltitudeKm.ToString("F1", System.Globalization.CultureInfo.InvariantCulture), instruments.AltitudeText.text);
            Assert.That(Vector3.Distance(instruments.Optics.transform.position, film.RocketView.position), Is.LessThan(.001f));
            film.Evaluate(LaunchCinematic.UpperReleaseTime + 6);
            yield return null;
            Assert.That(instruments.HasAltitude, Is.False);
            StringAssert.Contains("—", instruments.AltitudeText.text);
            instruments.enabled = false;
            yield return null;
            Assert.That(instruments.Feed, Is.Null);
            Assert.That(instruments.Optics, Is.Null);
            Assert.That(instruments.Display.texture, Is.Null);
        }

        [Test] public void AccessDoorIsARealOpeningAndClosesWithTheOriginalCurvedShell()
        {
            film.Evaluate(0);
            var wall = film.Rocket.CabinModel.Find("Bell pressure shell").gameObject.AddComponent<MeshCollider>();
            wall.sharedMesh = wall.GetComponent<MeshFilter>().sharedMesh;
            var door = film.Rocket.HatchDoor.AddComponent<MeshCollider>();
            door.sharedMesh = door.GetComponent<MeshFilter>().sharedMesh;
            try
            {
                foreach (float height in new[] { .30f, 1.05f, 1.65f, 2.0f })
                {
                    var start = film.Rocket.Orion.TransformPoint(new Vector3(3.1f, height, 1.02f));
                    var ray = new Ray(start, -film.Rocket.Orion.right);
                    Physics.SyncTransforms();
                    Assert.That(wall.Raycast(ray, out _, 2.3f), Is.False, "压力壳挡住登舱通道，y=" + height);
                    Assert.That(door.Raycast(ray, out _, 2.3f), Is.False, "打开的门片仍挡在入口。");
                    film.Evaluate(LaunchCinematic.BoardingEnd);
                    Physics.SyncTransforms();
                    Assert.That(door.Raycast(ray, out _, 2.3f), Is.True, "关门后必须恢复原厚壳，y=" + height);
                    film.Evaluate(0);
                }
            }
            finally { Object.Destroy(wall); Object.Destroy(door); }
        }

        [Test] public void BoardingEyesAndExteriorCameraPassThroughTheDoorWithoutCrossingCabinFurniture()
        {
            var model = film.Rocket.CabinModel;
            var obstacles = new List<MeshCollider>();
            foreach (string name in new[] { "Bell pressure shell", "Central display housing", "Exterior monitor housing", "Exterior monitor arm" })
            {
                var piece = model.Find(name);
                var collider = piece.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = piece.GetComponent<MeshFilter>().sharedMesh;
                obstacles.Add(collider);
            }
            try
            {
                film.Evaluate(14.8f);
                var previousEye = film.CrewView.position;
                var previousCamera = film.RocketView.position;
                Physics.SyncTransforms();
                for (float time = 14.82f; time <= 22f; time += .02f)
                {
                    film.Evaluate(time);
                    Physics.SyncTransforms();
                    foreach (var obstacle in obstacles)
                    {
                        AssertClear(obstacle, previousEye, film.CrewView.position, "玩家视点", time);
                        AssertClear(obstacle, previousCamera, film.RocketView.position, "外景镜头", time);
                    }
                    previousEye = film.CrewView.position;
                    previousCamera = film.RocketView.position;
                }
            }
            finally { foreach (var collider in obstacles) Object.Destroy(collider); }
        }

        private static void AssertClear(MeshCollider obstacle, Vector3 from, Vector3 to, string view, float time)
        {
            var movement = to - from;
            if (movement.sqrMagnitude < .00000001f) return;
            Assert.That(obstacle.Raycast(new Ray(from, movement.normalized), out _, movement.magnitude), Is.False,
                view + "穿过" + obstacle.name + "，时间=" + time);
        }
    }
}
