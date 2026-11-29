using UnityEngine;
using UnityEngine.UI;

namespace LunarEscape
{
    // 白框是上升器光轴，目标框跟随真实的轨道器接口，右侧横线单独指示滚转。
    [RequireComponent(typeof(CanvasRenderer))]
    [DefaultExecutionOrder(100)]
    public sealed class DockingReticle : Graphic
    {
        [SerializeField] private Camera optics;
        [SerializeField] private OrbiterView orbiter;
        [SerializeField] private DockingMission docking;
        private static readonly Color Reference = new(1f, .97f, .84f);
        private static readonly Color Port = new(1f, .25f, .15f);
        private static readonly Color Locked = new(.3f, 1f, .62f);
        private static readonly Color Outline = new(.015f, .025f, .05f, .9f);
        private Vector3 originalOpticsPosition;
        private Vector3 portRight;
        private bool showing;

        public Vector2 TargetViewport { get; private set; }
        public bool TargetVisible { get; private set; }

        public void Configure(Camera camera, OrbiterView view, DockingMission controller)
        {
            optics = camera;
            orbiter = view;
            docking = controller;
            originalOpticsPosition = camera.transform.localPosition;
            raycastTarget = false;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (optics != null) originalOpticsPosition = optics.transform.localPosition;
        }

        protected override void OnDisable()
        {
            if (optics != null) optics.transform.localPosition = originalOpticsPosition;
            showing = TargetVisible = false;
            base.OnDisable();
        }

        private void LateUpdate()
        {
            if (optics == null || orbiter == null || orbiter.Target == null || docking == null) return;
            bool active = docking.Active || docking.State == DockingState.Capturing || docking.State == DockingState.Docked;
            if (!active && !showing) return;
            showing = active;
            // 相机装在接口后方，让最后几十厘米仍看得到完整舱口。
            optics.transform.localPosition = active ? orbiter.PlayerPort + Vector3.back * 2.6f : originalOpticsPosition;
            var point = optics.WorldToViewportPoint(orbiter.Target.position);
            TargetViewport = point;
            TargetVisible = active && orbiter.Target.gameObject.activeInHierarchy && point.z > 0
                && point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1;
            if (point.z < 0) TargetViewport = Vector2.one - TargetViewport;
            portRight = optics.transform.InverseTransformDirection(orbiter.Target.right);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!showing) return;
            Rect screen = rectTransform.rect;
            float h = screen.height;
            float radius = h * .215f;
            Vector2 centre = screen.center;
            Vector2 aim = Vector2.Scale(TargetViewport - Vector2.one * .5f, screen.size);
            bool locked = docking.State == DockingState.Capturing || docking.State == DockingState.Docked;
            Color tint = locked ? Locked : Port;
            Vector2 portAxis = new Vector2(portRight.x, portRight.y).normalized;
            if (portAxis.sqrMagnitude < .001f) portAxis = Vector2.right;
            float stroke = Mathf.Max(2, h * .008f);

            void Line(Vector2 a, Vector2 b, float width, Color ink)
            {
                AddLine(mesh, a, b, width + 2, Outline);
                AddLine(mesh, a, b, width, ink);
            }
            void Sight(Vector2 origin, Vector2 x, float r, Color ink)
            {
                Vector2 y = new(-x.y, x.x);
                Vector2 previous = origin + r * x;
                for (int i = 1; i <= 6; i++)
                {
                    float angle = i * Mathf.PI / 3;
                    Vector2 next = origin + r * (Mathf.Cos(angle) * x + Mathf.Sin(angle) * y);
                    Line(previous, next, stroke, ink);
                    previous = next;
                }
                // 在上方标定唯一方向，避免六边形旋转 60 度后被误认成已对齐。
                Line(origin + y * (r * .86f), origin + y * (r * .62f), stroke, ink);
            }

            Sight(centre, Vector2.right, radius, Reference);
            Line(centre - Vector2.right * h * .024f, centre + Vector2.right * h * .024f, stroke * .65f, Reference);
            Line(centre - Vector2.up * h * .024f, centre + Vector2.up * h * .024f, stroke * .65f, Reference);

            float r = radius * 1.08f;
            if (TargetVisible && Mathf.Abs(aim.x) + r < screen.width / 2 && Mathf.Abs(aim.y) + r < h / 2)
                Sight(centre + aim, portAxis, r, tint);
            else
            {
                // 边缘箭头指向视野外的接口，完整目标框只在其真实投影位置出现。
                Vector2 dir = aim.sqrMagnitude > .0001f ? aim.normalized : Vector2.up;
                float edge = Mathf.Min((screen.width / 2 - stroke * 3) / Mathf.Max(.001f, Mathf.Abs(dir.x)),
                    (h / 2 - stroke * 3) / Mathf.Max(.001f, Mathf.Abs(dir.y)));
                Vector2 point = centre + dir * edge;
                Vector2 wing = new Vector2(-dir.y, dir.x) * h * .026f;
                Line(point, point - dir * h * .044f + wing, stroke, tint);
                Line(point, point - dir * h * .044f - wing, stroke, tint);
            }

            // 白线是本机水平，红线是目标接口水平。
            Vector2 level = centre + Vector2.right * (screen.width * .36f);
            float span = h * .115f;
            Line(level - Vector2.right * span, level + Vector2.right * span, stroke, Reference);
            Line(level - portAxis * span * .77f, level + portAxis * span * .77f, stroke, tint);
            Line(level, level + new Vector2(-portAxis.y, portAxis.x) * span * .45f, stroke, tint);
        }

        private static void AddLine(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            var normal = new Vector2(a.y - b.y, b.x - a.x).normalized * (width * .5f);
            int i = mesh.currentVertCount;
            mesh.AddVert(a - normal, tint, Vector2.zero);
            mesh.AddVert(a + normal, tint, Vector2.zero);
            mesh.AddVert(b + normal, tint, Vector2.zero);
            mesh.AddVert(b - normal, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
