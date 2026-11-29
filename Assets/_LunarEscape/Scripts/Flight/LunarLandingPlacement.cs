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
            if (routeEntry == null || outdoorRoute == null || outdoorRoute.Length < 3) return;
            var destination = lander.TransformPoint(routeEndOffset);
            var center = new Vector3(lander.position.x, routeEntry.position.y, lander.position.z);
            var entryDirection = Vector3.ProjectOnPlane(routeEntry.position - center, Vector3.up).normalized;
            var endDirection = Vector3.ProjectOnPlane(destination - center, Vector3.up).normalized;
            float angle = Vector3.SignedAngle(entryDirection, endDirection, Vector3.up);
            // 从固定气闸到梯子绕过支腿；沿外圈分段，避免转过航向后指挥官穿过着陆器。
            for (int i = 0; i < outdoorRoute.Length - 1; i++)
                if (outdoorRoute[i] != null)
                    outdoorRoute[i].position = center + Quaternion.AngleAxis(angle * i / (outdoorRoute.Length - 2), Vector3.up) * entryDirection * 14f;
            if (outdoorRoute[^1] != null) outdoorRoute[^1].position = new Vector3(destination.x, center.y, destination.z);
        }
    }
}
