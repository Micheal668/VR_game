using UnityEngine;

namespace LunarEscape
{
    [DefaultExecutionOrder(-500)]
    public sealed class LunarLandingPlacement : MonoBehaviour
    {
        [SerializeField] private Transform lander;
        [SerializeField] private Transform[] following;
        [SerializeField] private Vector3[] offsets;
        [SerializeField] private Quaternion[] rotations;
        [SerializeField] private Vector3 launchOffset;
        [SerializeField] private Transform routeEntry;
        [SerializeField] private Transform[] outdoorRoute;
        [SerializeField] private Vector3 routeEndOffset;
        [SerializeField] private LunarViewLayout layout;
        [SerializeField] private LunarWindowAnimation window;
        public Transform Lander => lander;
        public bool Restored { get; private set; }
        public void Configure(Transform ship, Transform[] attached, LunarViewLayout view, LunarWindowAnimation animation,
            Transform entry, Transform[] route)
        {
            lander = ship; following = attached; layout = view; window = animation;
            routeEntry = entry; outdoorRoute = route;
            if (route.Length > 0) routeEndOffset = ship.InverseTransformPoint(route[^1].position);
            offsets = new Vector3[attached.Length]; rotations = new Quaternion[attached.Length];
            for (int i = 0; i < attached.Length; i++)
            {
                offsets[i] = ship.InverseTransformPoint(attached[i].position);
                rotations[i] = Quaternion.Inverse(ship.rotation) * attached[i].rotation;
            }
            launchOffset = ship.InverseTransformPoint(view.LaunchPosition);
        }
        private void Awake()
        {
            if (!LunarJourneyState.HasLanding || lander == null) return;
            lander.SetPositionAndRotation(LunarJourneyState.LandedPosition, LunarJourneyState.LandedRotation);
            for (int i = 0; i < following.Length; i++)
                if (following[i] != null)
                    following[i].SetPositionAndRotation(lander.TransformPoint(offsets[i]), lander.rotation * rotations[i]);
            var launch = lander.TransformPoint(launchOffset);
            if (layout != null) layout.RestoreLaunchPosition(launch);
            // 外观前方为 -Z，固定飞行舱的观察前方为 +Z，不能直接使用外观根节点的朝向。
            if (window != null) window.RestoreLaunchPose(launch, lander.rotation * Quaternion.Euler(0, 180, 0));
            RestoreOutdoorRoute();
            Physics.SyncTransforms();
            Restored = true;
        }
        private void RestoreOutdoorRoute()
        {
            if (routeEntry == null || outdoorRoute == null || outdoorRoute.Length < 4) return;
            var destination = lander.TransformPoint(routeEndOffset);
            var center = new Vector3(lander.position.x, routeEntry.position.y, lander.position.z);
            // 沿平坦的撤离通道走到着陆区边缘，再转向实际落点。直接从气闸斜切会撞上坑壁。
            Vector3 gate = Vector3.MoveTowards(LunarJourneyState.LandingSiteOrigin, routeEntry.position, 20f);
            outdoorRoute[0].position = gate;
            var entryDirection = Vector3.ProjectOnPlane(gate - center, Vector3.up).normalized;
            var endDirection = Vector3.ProjectOnPlane(destination - center, Vector3.up).normalized;
            float angle = Vector3.SignedAngle(entryDirection, endDirection, Vector3.up);
            // 登舱点距舱心约 7.72 米。即使绕行半周，每段弦到舱心仍有 6.68 米，
            // 足以避开支腿和梯子，并让不同朝向的终点保持在同一片着陆平地上。
            float approachRadius = Vector3.ProjectOnPlane(destination - center, Vector3.up).magnitude;
            for (int i = 1; i < outdoorRoute.Length - 1; i++)
                if (outdoorRoute[i] != null)
                    outdoorRoute[i].position = center + Quaternion.AngleAxis(angle * (i - 1) / (outdoorRoute.Length - 2), Vector3.up) * entryDirection * approachRadius;
            if (outdoorRoute[^1] != null) outdoorRoute[^1].position = new Vector3(destination.x, center.y, destination.z);
        }
    }
}
