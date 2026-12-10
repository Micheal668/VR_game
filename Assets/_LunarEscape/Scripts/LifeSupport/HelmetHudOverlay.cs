using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 头盔文字避开近处墙面，保持相同视角大小；手穿过显示区时仍可阅读。
    [DefaultExecutionOrder(1000)]
    public sealed class HelmetHudOverlay : MonoBehaviour
    {
        private readonly List<Material> owned=new();
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] overlaps = new Collider[64];
        private readonly Vector3[] corners = new Vector3[4];
        [SerializeField] private Shader imageShader, textShader;
        private Camera viewer;
        private Transform player;
        private RectTransform panel;
        private CanvasGroup visibility;
        private Vector3 restPosition, restScale;
        private bool headMounted, avoidGeometry;
        public void Configure(Shader image, Shader text) { imageShader=image;textShader=text; }
        public void ConfigureGeometry(Camera camera, bool onHelmet)
        {
            viewer = camera;
            headMounted = onHelmet;
            avoidGeometry = true;
        }
        private void Start()
        {
            var canvas=GetComponent<Canvas>();canvas.overrideSorting=true;canvas.sortingOrder=100;
            if (avoidGeometry)
            {
                panel = GetComponent<RectTransform>();
                var origin = viewer != null ? viewer.GetComponentInParent<XROrigin>() : GetComponentInParent<XROrigin>();
                if (viewer == null) viewer = origin != null ? origin.Camera : canvas.worldCamera;
                player = origin != null ? origin.transform : viewer != null ? viewer.transform : null;
                restPosition = transform.localPosition;
                restScale = transform.localScale;
                // 飞行字幕和保护性黑幕不启用此功能，避免靠墙时把安全渐隐一起关闭。
                visibility = gameObject.AddComponent<CanvasGroup>();
            }
            foreach(var graphic in GetComponentsInChildren<Graphic>(true))
            {
                var source=graphic is TMP_Text text ? text.fontSharedMaterial : graphic.material;
                var material=new Material(source);material.name="Visor / "+source.name;
                material.shader=graphic is TMP_Text ? textShader : imageShader;
                material.renderQueue=4000;owned.Add(material);
                if(graphic is TMP_Text label) label.fontSharedMaterial=material;else graphic.material=material;
            }
        }
        private void OnEnable() => Application.onBeforeRender += AvoidWalls;
        private void OnDisable() => Application.onBeforeRender -= AvoidWalls;
        private void LateUpdate() => AvoidWalls();

        [BeforeRenderOrder(11000)]
        private void AvoidWalls()
        {
            if (!avoidGeometry || viewer == null || panel == null || visibility == null) return;
            if (headMounted)
            {
                transform.localPosition = restPosition;
                transform.localScale = restScale;
            }
            var eye = viewer.transform.position;
            var center = transform.position;
            panel.GetWorldCorners(corners);
            float fraction = EyeInsideWall(eye) ? 0 : ClearFraction(eye, center);
            if (fraction > 0)
                foreach (var corner in corners) fraction = Mathf.Min(fraction, ClearFraction(eye, corner));
            if (headMounted)
            {
                // 沿视线等比收近：遇到墙面时任务条仍留在眼前，且不改变字的角大小。
                float depth = Vector3.Dot(center - eye, viewer.transform.forward);
                float minimum = (viewer.nearClipPlane + .008f) / Mathf.Max(.01f, depth);
                bool fits = fraction >= minimum;
                fraction = Mathf.Clamp(fraction, minimum, 1);
                transform.position = eye + (center - eye) * fraction;
                transform.localScale = restScale * fraction;
                visibility.alpha = fits ? 1 : 0;
                visibility.blocksRaycasts = fits;
            }
            else
            {
                // 腕屏属于手上的实体；手伸到墙后不能把控件显示到墙的另一边。
                visibility.alpha = fraction >= .999f ? 1 : 0;
                visibility.blocksRaycasts = visibility.alpha > 0;
            }
        }

        private float ClearFraction(Vector3 eye, Vector3 point)
        {
            var delta = point - eye;
            float distance = delta.magnitude;
            if (distance < .001f) return 1;
            // 球半径覆盖双眼间距，防止单眼刚好越过墙角时另一眼仍穿墙。
            int count = Physics.SphereCastNonAlloc(eye, .035f, delta / distance, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float clear = distance;
            for (int i = 0; i < count; i++)
            {
                if (!BlocksHud(hits[i].collider)) continue;
                clear = Mathf.Min(clear, Mathf.Max(0, hits[i].distance - .015f));
            }
            return clear / distance;
        }

        private bool EyeInsideWall(Vector3 eye)
        {
            // 球投射不会报告起点已在碰撞体内的情况，头显靠入墙面时单独处理。
            int count = Physics.OverlapSphereNonAlloc(eye, .035f, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (BlocksHud(overlaps[i])) return true;
            return false;
        }

        private bool BlocksHud(Collider blocker)
        {
            if (blocker == null || blocker.transform.IsChildOf(transform) || player != null && blocker.transform.IsChildOf(player)) return false;
            var held = blocker.GetComponentInParent<XRGrabInteractable>();
            return held == null || !held.isSelected;
        }
        private void OnDestroy() { foreach(var material in owned)if(material!=null)Destroy(material); }
    }
}
