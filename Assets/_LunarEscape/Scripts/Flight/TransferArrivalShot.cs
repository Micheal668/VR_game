using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape
{
    // 固定在目的地轨道的压缩航程镜头。只复制可见网格，任务与交互仍使用原飞船。
    public sealed class TransferArrivalShot : MonoBehaviour
    {
        public const int PresentationLayer = 30;
        public Transform Observer { get; private set; }
        public Transform Ship { get; private set; }
        public Transform Destination { get; private set; }
        public Transform OriginGlobe { get; private set; }
        private Transform content;
        // 座舱监视器和玩家外景同时工作，各自保存进入抵达镜头前的裁剪设置。
        private readonly System.Collections.Generic.Dictionary<Camera, (int mask, float near, float far)> cameras = new();

        public static TransferArrivalShot Create(Transform owner, Transform reference, Transform[] parts,
            Transform origin, Transform destination, bool returning)
        {
            var root = new GameObject(returning ? "Arrival above Earth" : "Arrival above Moon");
            root.transform.SetParent(owner, false);
            root.transform.SetPositionAndRotation(new Vector3(-40000, 30000, -40000), Quaternion.identity);
            var shot = root.AddComponent<TransferArrivalShot>();
            shot.Observer = Child(root.transform, "Fixed orbital observer");
            shot.content = Child(root.transform, "Transfer scenery");
            shot.Ship = Child(shot.content, "Approaching spacecraft");
            var visual = Child(shot.Ship, "Spacecraft meshes");
            var bounds = new Bounds();
            bool hasBounds = false;
            foreach (var part in parts)
            {
                if (part == null) continue;
                foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                    var copy = CopyMesh(renderer, visual);
                    copy.localPosition = reference.InverseTransformPoint(renderer.transform.position);
                    copy.localRotation = Quaternion.Inverse(reference.rotation) * renderer.transform.rotation;
                    copy.localScale = renderer.transform.lossyScale;
                    var box = filter.sharedMesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        var point = box.center + Vector3.Scale(box.extents,
                            new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                        point = reference.InverseTransformPoint(renderer.transform.TransformPoint(point));
                        if (!hasBounds) { bounds = new Bounds(point, Vector3.zero); hasBounds = true; }
                        else bounds.Encapsulate(point);
                    }
                }
            }
            visual.localPosition = -bounds.center;
            shot.Ship.localScale = Vector3.one * (18 / Mathf.Max(1, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z))));
            shot.OriginGlobe = CopyMesh(origin.GetComponent<MeshRenderer>(), shot.content);
            shot.OriginGlobe.localPosition = new Vector3(-9600, 6000, 20000);
            shot.OriginGlobe.localRotation = origin.rotation;
            shot.OriginGlobe.localScale = Vector3.one * (returning ? 650 : 1500);
            shot.Destination = CopyMesh(destination.GetComponent<MeshRenderer>(), shot.content);
            // 去程全景给月球完整的轮廓，左侧留出飞船的航迹，上方留给日期。
            shot.Destination.localPosition = returning ? new Vector3(200, -230, 330) : new Vector3(165, -80, 775);
            shot.Destination.localRotation = destination.rotation;
            shot.Destination.localScale = Vector3.one * 600;
            var visible = new MaterialPropertyBlock();
            visible.SetFloat("_Visibility", 1);
            shot.OriginGlobe.GetComponent<Renderer>().SetPropertyBlock(visible);
            shot.Destination.GetComponent<Renderer>().SetPropertyBlock(visible);
            shot.Evaluate(0, false);
            return shot;
        }

        private static Transform Child(Transform parent, string label)
        {
            var child = new GameObject(label).transform;
            child.SetParent(parent, false);
            child.gameObject.layer = PresentationLayer;
            return child;
        }

        private static Transform CopyMesh(MeshRenderer source, Transform parent)
        {
            var copy = Child(parent, source.name);
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var renderer = copy.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return copy;
        }

        private static Vector3 FlightPoint(float progress)
        {
            float u = Mathf.Clamp01(progress);
            // 以角尺寸安排接近速度，飞船从开场起就可辨认，不在镜头末尾突然放大。
            float z = 1 / Mathf.Lerp(1f / 260, 1f / 48, Mathf.SmoothStep(0, 1, u));
            return new Vector3(z * Mathf.Lerp(-.36f, -.24f, u) - 5 * Mathf.Sin(u * Mathf.PI),
                z * Mathf.Lerp(.14f, .025f, u), z);
        }

        public void Evaluate(float progress, bool visible)
        {
            content.gameObject.SetActive(visible);
            Ship.localPosition = FlightPoint(progress);
            // 缓入缓出端点的瞬时速度趋零，使用稳定航向，避免差分方向使舱体突然翻转。
            Ship.localRotation = Quaternion.FromToRotation(Vector3.up, new Vector3(.62f, .48f, -.62f).normalized)
                * Quaternion.Euler(0, Mathf.Lerp(22, 36, Mathf.SmoothStep(0, 1, progress)), 0);
        }

        public void ApplyCamera(Camera camera, bool visible)
        {
            if (camera == null) return;
            if (!visible)
            {
                if (cameras.Remove(camera, out var saved))
                {
                    camera.cullingMask = saved.mask;
                    camera.nearClipPlane = saved.near;
                    camera.farClipPlane = saved.far;
                }
                return;
            }
            if (cameras.ContainsKey(camera)) return;
            cameras.Add(camera, (camera.cullingMask, camera.nearClipPlane, camera.farClipPlane));
            // 保留头显淡出球、追踪手与 UI 射线；原场景在此镜头的远裁剪面之外。
            camera.cullingMask |= 1 << PresentationLayer;
            camera.nearClipPlane = .15f; camera.farClipPlane = 30000;
        }

        private void OnDisable()
        {
            foreach (var camera in new System.Collections.Generic.List<Camera>(cameras.Keys))
                ApplyCamera(camera, false);
            cameras.Clear();
        }
    }
}
