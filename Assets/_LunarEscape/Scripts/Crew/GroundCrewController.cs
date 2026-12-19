using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 将实体救援操作和既定撤离通路连接到乘员规则。只接受任务发出的实际时间步。
    public sealed class GroundCrewController : MonoBehaviour
    {
        [SerializeField] private CrewMission crew;
        [SerializeField] private Transform commander, medicalPort;
        [SerializeField] private Transform[] waypoints = Array.Empty<Transform>();
        [SerializeField] private GameObject restraint, flightCommander;
        [SerializeField] private CrewRescueHandle rescueHandle;
        [SerializeField, Min(.1f)] private float walkingSpeed = 1.7f;
        public const float SurfaceSpeed = 3.45f;
        private readonly HashSet<CrewRescueHandle> heldHandles = new();
        private readonly List<XRGrabInteractable> medicalItems = new();
        private readonly RaycastHit[] groundHits = new RaycastHit[48];
        private readonly RaycastHit[] obstacleHits = new RaycastHit[48];
        private readonly Collider[] overlaps = new Collider[48];
        private const float BodyRadius = .35f, BodyHeight = 1.85f, StepHeight = .28f;
        private bool listening;
        private bool autonomousStarted;
        private float distanceAlongRoute, currentSpeed;
        private float[] segmentStarts;
        private float routeLength;
        public Transform CommanderTransform => commander;
        public Transform MedicalPort => medicalPort;
        public CrewRescueHandle RescueHandle => rescueHandle;
        public IReadOnlyList<Transform> Waypoints => waypoints;
        public bool ReachedBoarding => routeLength > 0 && (Expanded
            ? crew.IsCommanderAtBoardingPoint && distanceAlongRoute >= routeLength - crew.Config.BoardingDistance
            : distanceAlongRoute >= routeLength - .15f);
        public bool ApproachingShip => Expanded && crew.CommanderRescued && crew.CommanderHealth > 0
            && crew.CommanderState == CrewState.Following && !ReachedBoarding;
        public float RouteProgress => distanceAlongRoute;
        public bool WaitingAtShip => Expanded && distanceAlongRoute >= routeLength - .001f && routeLength > 0;
        public Collider BlockingCollider { get; private set; }
        public bool RouteBlocked { get; private set; }

        public void Configure(CrewMission task, Transform model, Transform aidPort, Transform[] route,
            GameObject securingBar, GameObject cabinModel, CrewRescueHandle handle)
        {
            Unsubscribe();
            crew = task; commander = model; medicalPort = aidPort; waypoints = route;
            restraint = securingBar; flightCommander = cabinModel; rescueHandle = handle;
            BuildRoute();
            if (isActiveAndEnabled) Subscribe();
            ResetPresentation(); Refresh();
        }

        private void OnEnable()
        {
            if (crew == null) return;
            BuildRoute(); Subscribe();
            if (crew.Station.Phase == StationMissionPhase.Briefing && !Expanded) ResetPresentation();
            Refresh();
        }
        private void OnDisable() { Unsubscribe(); heldHandles.Clear(); crew?.SetRescueHeld(false); }
        private void Subscribe()
        {
            if (listening || crew == null) return;
            crew.ConfigureProbes(HasHeldHandle, () => ReachedBoarding);
            crew.Changed += Refresh;
            crew.FollowingTimeAdvanced += AdvanceFollowing;
            crew.Station.Changed += StationChanged;
            foreach (var item in crew.Inventory.Items)
                if (item != null && item.Kind == CargoKind.MedicalKit)
                { medicalItems.Add(item.Grab); item.Grab.activated.AddListener(UseMedical); }
            listening = true;
        }
        private void Unsubscribe()
        {
            if (!listening) return;
            crew.Changed -= Refresh; crew.FollowingTimeAdvanced -= AdvanceFollowing;
            crew.Station.Changed -= StationChanged;
            crew.ConfigureProbes(null, null);
            foreach (var item in medicalItems) if (item != null) item.activated.RemoveListener(UseMedical);
            medicalItems.Clear(); listening = false;
        }
        private bool HasHeldHandle()
        {
            heldHandles.RemoveWhere(handle => handle == null || !handle.isActiveAndEnabled);
            return heldHandles.Count > 0;
        }
        public void SetHandleHeld(CrewRescueHandle source, bool held)
        {
            if (source == null || crew == null) return;
            if (held && source.isActiveAndEnabled) heldHandles.Add(source); else heldHandles.Remove(source);
            crew.SetRescueHeld(HasHeldHandle());
        }
        private void UseMedical(ActivateEventArgs args)
        {
            if (args.interactableObject is not XRGrabInteractable grab || !grab.TryGetComponent<CargoItem>(out var item)) return;
            // 接口有明确的小范围，规则层还会复核真抓取、楼层、生命状态及消费权限。
            if (Vector3.Distance(item.transform.position, medicalPort.position) <= .48f)
                crew.TryTreatCommander(item);
        }
        public bool TryTreatHeldMedical()
        {
            if (crew == null || medicalPort == null) return false;
            foreach (var item in crew.Inventory.Items)
                if (item != null && item.Kind == CargoKind.MedicalKit &&
                    Vector3.Distance(item.transform.position, medicalPort.position) <= .48f && crew.TryTreatCommander(item)) return true;
            return false;
        }
        public void TreatHeldMedical() => TryTreatHeldMedical();
        public void UseLoadedMedicalOnCommander() => crew.TryUseLoadedMedicalOnCommander();
        private void BuildRoute()
        {
            if (waypoints == null || waypoints.Length < 2) return;
            segmentStarts = new float[waypoints.Length]; routeLength = 0;
            for (int i = 1; i < waypoints.Length; i++)
            {
                var delta = waypoints[i].position - waypoints[i - 1].position;
                if (Expanded) delta.y = 0;
                routeLength += delta.magnitude; segmentStarts[i] = routeLength;
            }
        }
        private void StationChanged()
        {
            if (crew.Station.Phase == StationMissionPhase.Briefing && !Expanded) ResetPresentation();
            Refresh();
        }
        private bool Expanded => crew != null && crew.Station.LifeSupport != null && crew.Station.LifeSupport.ExpandedStation;
        public void ResetRoute() => ResetPresentation();
        private void ResetPresentation()
        {
            BuildRoute();
            distanceAlongRoute = currentSpeed = 0; heldHandles.Clear(); autonomousStarted = false;
            RouteBlocked = false; BlockingCollider = null;
            if (commander != null && waypoints.Length > 0)
                commander.SetPositionAndRotation(waypoints[0].position, waypoints[0].rotation);
        }
        private void AdvanceFollowing(float seconds)
        {
            if (crew.CommanderState != CrewState.Following || seconds <= 0 || segmentStarts == null) return;
            if (Expanded)
            {
                AdvanceEvacuation(seconds);
                return;
            }
            // 沿同一条气闸和月面折线跟随；玩家未走过的路段不提前穿越，也不直线追踪穿墙。
            Vector3 player = crew.Player.transform.TransformPoint(crew.Player.center); player.y = 0;
            float closest = float.PositiveInfinity, playerProgress = 0;
            for (int i = 1; i < waypoints.Length; i++)
            {
                Vector3 a = waypoints[i - 1].position, b = waypoints[i].position;
                Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(player - a, ab) / Mathf.Max(.0001f, ab.sqrMagnitude));
                float sqr = (player - (a + ab * t)).sqrMagnitude;
                if (sqr < closest) { closest = sqr; playerProgress = segmentStarts[i - 1] + ab.magnitude * t; }
            }
            float allowed = playerProgress >= routeLength - 1.6f ? routeLength : Mathf.Max(0, playerProgress - .8f);
            distanceAlongRoute = Mathf.Min(routeLength, Mathf.MoveTowards(distanceAlongRoute, Mathf.Max(distanceAlongRoute, allowed), walkingSpeed * seconds));
            for (int i = 1; i < waypoints.Length; i++)
            {
                if (distanceAlongRoute > segmentStarts[i] && i < waypoints.Length - 1) continue;
                var a = waypoints[i - 1].position; var direction = waypoints[i].position - a;
                float t = Mathf.InverseLerp(segmentStarts[i - 1], segmentStarts[i], distanceAlongRoute);
                commander.position = Vector3.Lerp(a, waypoints[i].position, t);
                if (direction.sqrMagnitude > .001f) commander.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
                break;
            }
        }

        private void AdvanceEvacuation(float seconds)
        {
            // 扩建基地的队友在开气闸后独立撤离；玩家停留、绕路或回头都不影响他的路线。
            if (!crew.Station.LifeSupport.DoorOpen || WaitingAtShip) return;
            if (!autonomousStarted)
            {
                // 着陆位置可在 Awake 中改变路径点，出发时重新读取最终路线。
                BuildRoute(); autonomousStarted = true;
            }
            RouteBlocked = false; BlockingCollider = null;
            // 与玩家共用巡航速度。起跑和清障后逐渐加速，靠近梯子时收步。
            const float acceleration = 4f;
            float maximum = Mathf.Min(SurfaceSpeed, Mathf.Sqrt(2 * acceleration * (routeLength - distanceAlongRoute)));
            maximum = Mathf.Max(.65f, maximum);
            float speed = Mathf.MoveTowards(currentSpeed, maximum, acceleration * seconds);
            float ramp = Mathf.Abs(speed - currentSpeed) / acceleration;
            float travel = (currentSpeed + speed) * .5f * ramp + speed * (seconds - ramp);
            currentSpeed = speed;
            Physics.SyncTransforms();
            while (travel > .0001f && distanceAlongRoute < routeLength - .0001f)
            {
                int segment = 1;
                while (segment < segmentStarts.Length - 1 && distanceAlongRoute >= segmentStarts[segment] - .0001f) segment++;
                // 固定小步且在每个拐角结束，不能用一次大时间步斜切墙角或越过障碍。
                float step = Mathf.Min(travel, Mathf.Min(.10f, segmentStarts[segment] - distanceAlongRoute));
                if (step <= .00001f) break;
                float nextDistance = distanceAlongRoute + step;
                float t = Mathf.InverseLerp(segmentStarts[segment - 1], segmentStarts[segment], nextDistance);
                var target = Vector3.Lerp(waypoints[segment - 1].position, waypoints[segment].position, t);
                if (!TryGroundedStep(target, out var feet)) { RouteBlocked = true; currentSpeed = 0; break; }
                var direction = feet - commander.position; direction.y = 0;
                commander.position = feet;
                if (direction.sqrMagnitude > .00001f)
                    commander.rotation = Quaternion.RotateTowards(commander.rotation, Quaternion.LookRotation(direction), 360 * step / SurfaceSpeed);
                distanceAlongRoute = nextDistance;
                travel -= step;
            }
            if (WaitingAtShip)
            {
                var lander = GetComponent<LunarViewLayout>()?.Lander;
                var direction = (lander != null ? lander.position : crew.BoardingAnchor.position) - commander.position;
                direction.y = 0;
                if (direction.sqrMagnitude > .01f) commander.rotation = Quaternion.LookRotation(direction);
            }
        }

        private bool TryGroundedStep(Vector3 target, out Vector3 feet)
        {
            feet = commander.position;
            // 身体前缘会先碰到上坡。检查整片脚底，不用整个月面网格的包围盒判断局部高度。
            // 中心必须有支撑，周边只抬高当前脚步，不能用边缘支撑跨过洞口或大落差。
            if (!TrySupportHeight(target, feet.y, out float supportHeight)) return false;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                var probe = target + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * BodyRadius;
                if (TrySupportHeight(probe, feet.y, out float height)) supportHeight = Mathf.Max(supportHeight, height);
            }
            target.y = supportHeight + .005f;
            // 周边斜坡可能已把脚底抬到中心地面之上；允许探针看到更低的中心地面，
            // 但真正落脚的整片支撑仍不能一次下降超过步高。
            if (feet.y - target.y > StepHeight) return false;
            // 踏上矮台阶时先检查抬升空间，再前进；斜着投射会在鞋尖尚未抬起时误撞台阶立面。
            var raised = feet; raised.y = Mathf.Max(feet.y, target.y);
            if (!ClearBodySweep(feet, raised) || !ClearBodySweep(raised, target)) return false;
            // 起点已重叠时投射不一定报告命中。这里只放过真正低于步高的矮物体，
            // 不能因为某个网格提供了脚底支撑，就忽略它的其他陡坡或高墙。
            int count = Physics.OverlapCapsuleNonAlloc(target + Vector3.up * (BodyRadius + .04f),
                target + Vector3.up * (BodyHeight - BodyRadius), BodyRadius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Ignored(overlaps[i]) || BelowStep(overlaps[i], feet, target)) continue;
                BlockingCollider = overlaps[i]; return false;
            }
            feet = target;
            return true;
        }

        private bool TrySupportHeight(Vector3 point, float previousHeight, out float height)
        {
            var ray = new Vector3(point.x, previousHeight + StepHeight + .04f, point.z);
            int count = Physics.RaycastNonAlloc(ray, Vector3.down, groundHits, StepHeight * 2 + BodyRadius + .08f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            height = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (Ignored(hit.collider) || hit.normal.y < .70f || hit.point.y > previousHeight + StepHeight) continue;
                height = Mathf.Max(height, hit.point.y);
            }
            return !float.IsNegativeInfinity(height);
        }

        private bool ClearBodySweep(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance > .00001f)
            {
                int count = Physics.CapsuleCastNonAlloc(from + Vector3.up * (BodyRadius + .04f),
                    from + Vector3.up * (BodyHeight - BodyRadius), BodyRadius, delta / distance,
                    obstacleHits, distance + .015f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = obstacleHits[i];
                    if (Ignored(hit.collider) || BelowStep(hit.collider, from, to) || hit.normal.y >= .70f) continue;
                    BlockingCollider = hit.collider; return false;
                }
            }
            return true;
        }

        private static bool BelowStep(Collider collider, Vector3 from, Vector3 to)
            // 胶囊前后缘跨越矮台阶时，脚底中心仍按射线贴地；允许踏过完整的台阶高度，
            // 否则离开气闸甲板后，身后的低甲板会被误判成墙。高于步高的实体仍会阻挡。
            => collider.bounds.max.y <= Mathf.Max(from.y, to.y) + StepHeight + .015f;

        private bool Ignored(Collider collider)
        {
            if (collider == null || collider.transform.IsChildOf(commander) || collider.transform.IsChildOf(crew.Player.transform)) return true;
            // 胶囊查询不继承玩家的 IgnoreCollision；碎梁完成落下后共用相同的通行规则。
            var beam = collider.GetComponentInParent<CutBeam>();
            if (beam != null && beam.PassageCleared) return true;
            var grabbed = collider.GetComponentInParent<XRGrabInteractable>();
            return grabbed != null && grabbed.isSelected;
        }
        private void Refresh()
        {
            if (crew == null || commander == null) return;
            bool groundVisible = crew.Station.Phase != StationMissionPhase.Completed && !crew.IsOutcomeResolved && crew.CommanderState != CrewState.Dead;
            commander.gameObject.SetActive(groundVisible);
            if (restraint != null) restraint.SetActive(!Expanded && groundVisible && crew.CommanderState == CrewState.Trapped);
            if (flightCommander != null) flightCommander.SetActive(crew.CommanderBoarded && crew.CommanderState != CrewState.Dead);
            if (crew.CommanderState != CrewState.Trapped) heldHandles.Clear();
        }
    }
}
