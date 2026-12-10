using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

namespace LunarEscape.Tests
{
    public sealed class VrHudOcclusionTests
    {
        private readonly List<GameObject> created = new();
        private static readonly Vector3 IsolatedPosition = new(4000, 30, 4000);

        [TearDown]
        public void Cleanup()
        {
            foreach (var item in created) if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        [UnityTest]
        public IEnumerator HelmetStripStaysInFrontOfNearbyWallWithoutChangingItsAngularSize()
        {
            var eye = Viewer();
            var panel = Panel(eye, true);
            yield return null;
            var originalScale = panel.localScale;
            var originalPosition = panel.localPosition;
            var before = ScreenCorners(eye, panel);
            var wall = Block("Cabin wall", eye.transform.position + Vector3.forward * .55f, new Vector3(3, 3, .06f));
            Physics.SyncTransforms();
            yield return null;
            Assert.That(panel.position.z, Is.LessThan(wall.bounds.min.z - .025f), "靠墙时任务条应收回墙前");
            Assert.That(panel.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1), "靠墙不能丢失任务信息");
            var after = ScreenCorners(eye, panel);
            for (int i = 0; i < before.Length; i++) Assert.That(Vector2.Distance(before[i], after[i]), Is.LessThan(.001f));
            var settled = panel.localPosition;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(Vector3.Distance(panel.localPosition, settled), Is.LessThan(.0001f), "连续更新不能每帧再次缩小HUD");
            Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Vector3.Distance(panel.localPosition, originalPosition), Is.LessThan(.0001f));
            Assert.That(Vector3.Distance(panel.localScale, originalScale), Is.LessThan(.00001f));
        }

        [UnityTest]
        public IEnumerator WallAtStripEdgeIsDetectedWhilePlayerHandsAndAirVolumesAreIgnored()
        {
            var eye = Viewer();
            var panel = Panel(eye, true);
            yield return null;
            float readingDepth = panel.localPosition.z;
            var hand = Block("Player hand", eye.transform.position + Vector3.forward * .28f, Vector3.one * .15f);
            hand.transform.SetParent(eye.transform, true);
            var air = Block("Air volume", eye.transform.position + Vector3.forward * .45f, new Vector3(3, 3, .1f));
            air.isTrigger = true;
            Physics.SyncTransforms();
            yield return null;
            Assert.That(panel.localPosition.z, Is.EqualTo(readingDepth).Within(.0001f));

            // 中心射线不碰墙，左侧文字边缘已经进入墙面。
            var wall = Block("Door jamb", eye.transform.position + new Vector3(-.18f, -.16f, .56f), new Vector3(.09f, .4f, .05f));
            wall.gameObject.AddComponent<XRSimpleInteractable>();
            Physics.SyncTransforms();
            yield return null;
            Assert.That(panel.position.z, Is.LessThan(wall.bounds.min.z), "必须检查阅读区域边缘，不能只检查中心射线");
            Assert.That(panel.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator WristControlsBehindWallDoNotDrawOrReceiveClicksThroughIt()
        {
            var eye = Viewer();
            var panel = Panel(eye, false);
            yield return null;
            var position = panel.position;
            var wall = Block("Room wall", eye.transform.position + Vector3.forward * .55f, new Vector3(3, 3, .06f));
            Physics.SyncTransforms();
            yield return null;
            var group = panel.GetComponent<CanvasGroup>();
            Assert.That(group.alpha, Is.Zero);
            Assert.That(group.blocksRaycasts, Is.False);
            Assert.That(panel.position, Is.EqualTo(position), "腕屏不能从墙后的手跳到墙前");
            Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(group.alpha, Is.EqualTo(1));
            Assert.That(group.blocksRaycasts, Is.True);
        }

        [UnityTest]
        public IEnumerator FlightCurtainsKeepTheirOwnVisibilityAndPoseBesideWalls()
        {
            var eye = Viewer();
            var panel = Panel(eye, true, false);
            var fade = panel.gameObject.AddComponent<CanvasGroup>(); fade.alpha = .8f;
            var position = panel.localPosition;
            Block("Cockpit bulkhead", eye.transform.position + Vector3.forward * .15f, new Vector3(3, 3, .05f));
            Physics.SyncTransforms();
            yield return null;
            Assert.That(panel.GetComponents<CanvasGroup>().Length, Is.EqualTo(1));
            Assert.That(fade.alpha, Is.EqualTo(.8f), "防穿模黑幕不能由HUD避墙逻辑隐藏");
            Assert.That(panel.localPosition, Is.EqualTo(position));
        }

        [UnityTest]
        public IEnumerator HudDoesNotReappearWhenTheEyeReachesTheNearClipLimitOrEntersAWall()
        {
            var eye = Viewer();
            var panel = Panel(eye, true);
            yield return null;
            var wall = Block("Close wall", eye.transform.position + Vector3.forward * .09f, new Vector3(3, 3, .05f));
            Physics.SyncTransforms();
            yield return null;
            var group = panel.GetComponent<CanvasGroup>();
            Assert.That(group.alpha, Is.Zero, "墙与近裁剪面之间已容不下HUD，不能将其画到墙后");
            wall.transform.position = eye.transform.position;
            Physics.SyncTransforms();
            yield return null;
            Assert.That(group.alpha, Is.Zero, "球投射的起点在墙内时仍必须隐藏HUD");
            wall.transform.position = eye.transform.position + Vector3.forward * 3;
            Physics.SyncTransforms();
            yield return null;
            Assert.That(group.alpha, Is.EqualTo(1), "退离墙面后恢复任务指引");
        }

        [TestCase(-13f, 5.2f)]
        [TestCase(-15f, -2f)]
        [TestCase(-4.3f, 5f)]
        [TestCase(-16.5f, 1.7f)]
        [TestCase(-7.5f, 8.2f)]
        public void ExteriorDirectionsReachAirlockWithoutCrossingAnyStationRoom(float x, float z)
        {
            var path = new List<Vector3>();
            var gate = new Vector3(9.3f, .065f, 1.7f);
            var walkway = typeof(SuitHudPresenter).Assembly.GetType("LunarEscape.StationWalkway");
            walkway.GetMethod("Build", BindingFlags.Static | BindingFlags.Public).Invoke(null,
                new object[] { path, new Vector3(x, 1.7f, z), false, gate, false });
            Assert.That(path.Count, Is.GreaterThan(2), "墙外指引必须先绕过舱室");
            Assert.That(Vector3.Distance(path[^1], gate), Is.LessThan(.001f));
            // 以真实舱室占地检查整段路线，避免只检查角点而漏掉横穿房间的斜线。
            var rooms = new[]
            {
                Rect.MinMaxRect(-4, -4, 4, 4), Rect.MinMaxRect(4, .6f, 8.1f, 2.8f),
                Rect.MinMaxRect(-11.1f, .5f, -4, 2.9f), Rect.MinMaxRect(-10.8f, 2.9f, -4.8f, 7.6f),
                Rect.MinMaxRect(-10.8f, -4.5f, -4.8f, .5f), Rect.MinMaxRect(-16, -1.25f, -11.1f, 4.65f)
            };
            for (int i = 1; i < path.Count; i++)
            {
                int samples = Mathf.CeilToInt(Vector3.Distance(path[i - 1], path[i]) / .03f);
                for (int step = 0; step <= samples; step++)
                {
                    var p = Vector3.Lerp(path[i - 1], path[i], (float)step / samples);
                    foreach (var room in rooms) Assert.That(room.Contains(new Vector2(p.x, p.z)), Is.False,
                        "路线进入基地墙体或室内：" + p);
                }
            }
        }

        private Camera Viewer()
        {
            var root = new GameObject("HUD test viewer"); created.Add(root);
            root.transform.position = IsolatedPosition;
            var eye = root.AddComponent<Camera>(); eye.enabled = false; eye.nearClipPlane = .05f;
            return eye;
        }

        private RectTransform Panel(Camera eye, bool onHelmet, bool adaptive = true)
        {
            var root = new GameObject("HUD test panel", typeof(RectTransform), typeof(Canvas)); created.Add(root);
            var panel = root.GetComponent<RectTransform>();
            if (onHelmet) panel.SetParent(eye.transform, false);
            panel.position = eye.transform.position + new Vector3(0, -.33f, 1.15f);
            panel.localScale = Vector3.one * .00065f;
            panel.sizeDelta = new Vector2(1120, 110);
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = eye;
            var image = new GameObject("Task strip", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            image.SetParent(panel, false); image.sizeDelta = panel.sizeDelta;
            var overlay = root.AddComponent<HelmetHudOverlay>();
            overlay.Configure(Shader.Find("LunarEscape/Visor UI Overlay"), Shader.Find("TextMeshPro/Mobile/Distance Field Overlay"));
            if (adaptive) overlay.ConfigureGeometry(eye, onHelmet);
            return panel;
        }

        private BoxCollider Block(string name, Vector3 position, Vector3 size)
        {
            var root = new GameObject(name); created.Add(root); root.transform.position = position;
            var collider = root.AddComponent<BoxCollider>(); collider.size = size;
            return collider;
        }

        private static Vector2[] ScreenCorners(Camera eye, RectTransform panel)
        {
            var points = new Vector3[4]; panel.GetWorldCorners(points);
            var result = new Vector2[4];
            for (int i = 0; i < points.Length; i++) result[i] = eye.WorldToViewportPoint(points[i]);
            return result;
        }
    }
}
