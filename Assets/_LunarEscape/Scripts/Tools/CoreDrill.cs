using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace LunarEscape
{
    // 手持取芯钻：把钻头竖直顶在取芯点的孔底，扳机控制转速。
    //   · 转速落在当前地层的合适区间（指示灯绿）钻得最快、几乎不发热；
    //   · 太慢（琥珀）钻头打滑、几乎不进；太快（红）钻得稍快但迅速发热，过热会卡钻，需松开扳机冷却；
    //   · 越往下越硬：区间上移、发热更快。
    // 手持姿态：钻像挂在把手上的重物一样始终竖直，只跟随手的朝向（绕竖直轴），手腕怎么转都不会把钻拧歪；
    // 靠近取芯点（定位环附近）时自动落进导向套、竖直插进孔里，之后只需扣扳机，钻随孔深自动下沉；
    // 手离开孔位或明显抬起就脱开。键鼠模拟器和 VR 用同一套规则。
    public sealed class CoreDrill : TriggerTool
    {
        [SerializeField] private CockpitLamp zoneLamp;
        [Tooltip("转速条：按扳机深度缩放、按区间着色。")]
        [SerializeField] private Renderer rpmBar;
        [SerializeField] private TMPro.TMP_Text depthReadout;
        [SerializeField] private Transform bit;
        [SerializeField, Min(0.01f)] private float metersPerSecond = 0.09f;
        [SerializeField, Range(0f, 60f)] private float maxTiltDegrees = 35f;
        [Tooltip("钻头离定位环中心多近（水平）时落进导向套。")]
        [SerializeField, Min(0.05f)] private float captureRadius = 0.45f;
        [Tooltip("钻头离地面多高以内才会落进导向套。")]
        [SerializeField, Min(0.05f)] private float captureHeight = 0.7f;
        [Tooltip("手离开孔位（水平）超过此距离就脱开。")]
        [SerializeField, Min(0.1f)] private float releaseDistance = 0.8f;
        [Tooltip("握把下方受保护的电机长度；只有更下方的钻杆可以进入指定月面。")]
        [SerializeField, Min(0.05f)] private float motorDepthBelowGrip = .3f;
        private bool savedSeatState, trackPosition, trackRotation, wasKinematic;
        private CollisionDetectionMode collisionMode;
        private Rigidbody body;
        private Collider[] bodyColliders;
        private LunarTerrainLayout terrainLayout;
        private XRGeneralGrabTransformer generalTransformer;
        private UprightGrabTransformer uprightTransformer;
        private Transform hand;
        private float seatedYaw, lowestGrip;
        private DrillSite withdrawnFrom;
        private float withdrawalHeight;
        private AudioSource grind;
        private MaterialPropertyBlock block;
        private float contactHeat;
        private float spin;

        public DrillSite Site { get; private set; }
        // 当前插在其导向套里的取芯点；没插时为空。
        public DrillSite Seated { get; private set; }
        public bool InContact { get; private set; }
        // -1 太慢，0 合适，1 太快；没顶在孔底时为 -2。
        public int Zone { get; private set; } = -2;
        public event Action<CoreDrill> Jammed;
        protected override FeedbackSound LoopSound => FeedbackSound.DrillLoop;

        public void Configure(Transform tip, Transform spinningBit, CockpitLamp lamp, Renderer bar, TMPro.TMP_Text readout)
        { muzzle = tip; bit = spinningBit; zoneLamp = lamp; rpmBar = bar; depthReadout = readout; }

        protected override void Awake()
        {
            base.Awake();
            body = GetComponent<Rigidbody>();
            bodyColliders = GetComponentsInChildren<Collider>(true);
            terrainLayout = FindAnyObjectByType<LunarTerrainLayout>();
            generalTransformer = GetComponent<XRGeneralGrabTransformer>();
            if (generalTransformer == null) generalTransformer = gameObject.AddComponent<XRGeneralGrabTransformer>();
            uprightTransformer = new UprightGrabTransformer(this);
            grind = FeedbackSounds.CreateLoop(Muzzle, "Drill Grind", FeedbackSound.GrindLoop, 1f);
            grind.bypassListenerEffects = true;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            // 保留官方变换器处理插座；手持时只在其结果上施加竖直姿态，不直接挪动刚体。
            grab.AddSingleGrabTransformer(generalTransformer);
            grab.AddSingleGrabTransformer(uprightTransformer);
            if (!grind.isPlaying) grind.Play();
            grab.selectEntered.AddListener(OnHandGrab);
            grab.selectExited.AddListener(OnHandRelease);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            grind.volume = 0f;
            grab.selectEntered.RemoveListener(OnHandGrab);
            grab.selectExited.RemoveListener(OnHandRelease);
            LeaveSeat();
            hand = null;
            grab.RemoveSingleGrabTransformer(uprightTransformer);
        }

        // 自由握持仍由 XRI 的物理跟随驱动，竖直姿态由 grab transformer 计算。
        private void OnHandGrab(SelectEnterEventArgs args)
        {
            if (args.interactorObject is XRSocketInteractor) return;
            LeaveSeat();
            withdrawnFrom = null;
            hand = args.interactorObject.GetAttachTransform(grab);
        }

        private void OnHandRelease(SelectExitEventArgs args)
        {
            if (args.interactorObject is XRSocketInteractor) return;
            LeaveSeat();
            hand = null;
        }

        private void LeaveSeat()
        {
            var site = Seated;
            Seated = null;
            if (!savedSeatState) return;
            // 先沿已钻出的孔收回钻杆，再恢复碰撞。否则整个长碰撞盒埋在月面内，
            // 松手或横向移动时会被地形卡住，甚至把新出的岩芯弹飞。
            if (site != null)
            {
                var pose = SeatPose(site, seatedYaw);
                pose.position.y += site.Depth + .10f;
                body.position = pose.position;
                body.rotation = pose.rotation;
                withdrawnFrom = site;
                withdrawalHeight = hand != null ? hand.position.y : pose.position.y;
            }
            savedSeatState = false;
            grab.trackPosition = trackPosition;
            grab.trackRotation = trackRotation;
            // 退出手持事件可能与插座接管发生在同一帧，不能把插座正在使用的刚体改回动态。
            bool inSocket = grab.isSelected && grab.firstInteractorSelecting is XRSocketInteractor;
            if (!inSocket) body.isKinematic = wasKinematic;
            body.collisionDetectionMode = body.isKinematic && collisionMode == CollisionDetectionMode.ContinuousDynamic
                ? CollisionDetectionMode.ContinuousSpeculative : collisionMode;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            if (grab.isSelected && !inSocket) grab.SetTargetPose(new Pose(body.position, body.rotation));
        }

        protected override void Update()
        {
            if (hand != null && IsHeld) UpdateSeating();
            else if (savedSeatState) LeaveSeat();
            base.Update();
        }

        public override void ResetTool()
        {
            LeaveSeat();
            withdrawnFrom = null;
            contactHeat = 0f;
            base.ResetTool();
        }

        private Vector3 TipOffset => Quaternion.Inverse(transform.rotation) * (Muzzle.position - transform.position);

        private Pose HandPose()
        {
            var attach = grab.attachTransform != null ? grab.attachTransform : transform;
            var forward = Vector3.ProjectOnPlane(hand.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            var attachRotation = Quaternion.Inverse(transform.rotation) * attach.rotation;
            var rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Inverse(attachRotation);
            var attachOffset = Quaternion.Inverse(transform.rotation) * (attach.position - transform.position);
            return new Pose(hand.position - rotation * attachOffset, rotation);
        }

        private Pose SeatPose(DrillSite site, float yaw)
        {
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            return new Pose(new Vector3(site.Surface.x, site.Bottom, site.Surface.z) - rotation * TipOffset, rotation);
        }

        private void UpdateSeating()
        {
            if (Seated != null)
            {
                var flat = new Vector2(hand.position.x - Seated.Surface.x, hand.position.z - Seated.Surface.z);
                lowestGrip = Mathf.Min(lowestGrip, hand.position.y);
                bool lifted = hand.position.y - lowestGrip > .18f;
                if (Seated.Completed || flat.magnitude > releaseDistance || lifted) { LeaveSeat(); return; }
                ApplySeatedPose();
                return;
            }
            // 提起后防止下一帧又吸回同一导向套。离开孔位或明确再次下压才重新捕获。
            if (withdrawnFrom != null)
            {
                withdrawalHeight = Mathf.Max(withdrawalHeight, hand.position.y);
                var offset = Vector3.ProjectOnPlane(Muzzle.position - withdrawnFrom.Surface, Vector3.up);
                if (offset.sqrMagnitude > captureRadius * captureRadius || withdrawalHeight - hand.position.y > .12f)
                    withdrawnFrom = null;
            }
            // 只依据实际到达孔边的钻头捕获，不能依据墙另一侧的手柄目标捕获。
            // 等物理旋转基本竖直后再插孔，避免吸附额外扫过一大段旋转空间。
            if (Vector3.Angle(transform.up, Vector3.up) > 10f) return;
            var tip = Muzzle.position;
            foreach (var site in DrillSite.All)
            {
                if (site == null || site.Completed || site == withdrawnFrom) continue;
                var d = new Vector2(tip.x - site.Surface.x, tip.z - site.Surface.z);
                if (d.magnitude > captureRadius || tip.y > site.Surface.y + captureHeight || tip.y < site.Surface.y - .08f) continue;
                var handDistance = new Vector2(hand.position.x - site.Surface.x, hand.position.z - site.Surface.z);
                if (handDistance.magnitude > releaseDistance || hand.position.y > site.Surface.y - TipOffset.y + .8f) continue;
                float yaw = HandPose().rotation.eulerAngles.y;
                var pose = SeatPose(site, yaw);
                if (!HasClearSeatPath(site, pose)) continue;
                EnterSeat(site, yaw);
                FeedbackSounds.Play(oneShot, FeedbackSound.Clunk, 0.7f);
                HandHaptics.Pulse(HoldingHand, 0.6f, 0.15f);
                return;
            }
        }

        private void EnterSeat(DrillSite site, float yaw)
        {
            trackPosition = grab.trackPosition; trackRotation = grab.trackRotation;
            wasKinematic = body.isKinematic; collisionMode = body.collisionDetectionMode;
            savedSeatState = true;
            grab.trackPosition = grab.trackRotation = false;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
            Seated = site; seatedYaw = yaw; lowestGrip = hand.position.y;
            ApplySeatedPose();
        }

        private void ApplySeatedPose()
        {
            // 只有已确认无遮挡、锁在导向套内的钻机才精确定位，以允许钻头进入实体月壤。
            var pose = SeatPose(Seated, seatedYaw);
            body.position = pose.position;
            body.rotation = pose.rotation;
            grab.SetTargetPose(pose);
        }

        private bool HasClearSeatPath(DrillSite site, Pose target)
        {
            var bounds = new Bounds(body.position, Vector3.zero);
            bool found = false;
            foreach (var collider in bodyColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger || collider.attachedRigidbody != body) continue;
                if (!found) { bounds = collider.bounds; found = true; }
                else bounds.Encapsulate(collider.bounds);
            }
            if (!found) return false;

            float radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude + .01f;
            var movement = target.position - body.position;
            // 电机与横把没有钻进例外，包含向下入孔的完整三维路径也必须避开月面、岩石和墙。
            float motorBottom = body.position.y - motorDepthBelowGrip + radius;
            var motorLower = new Vector3(bounds.center.x, motorBottom, bounds.center.z);
            var motorUpper = new Vector3(bounds.center.x, Mathf.Max(motorBottom, bounds.max.y - radius), bounds.center.z);
            if (!ClearCapsulePath(motorLower, motorUpper, radius, movement, null)) return false;

            // 坡地在孔中心两侧高度不同。钻杆允许进入站点下方的指定月面，但墙与岩石仍阻挡。
            float bottom = site.Surface.y + .04f + radius;
            float top = Mathf.Max(bottom, bounds.max.y + Mathf.Max(0f, movement.y) - radius);
            var lower = new Vector3(bounds.center.x, bottom, bounds.center.z);
            var upper = new Vector3(bounds.center.x, top, bounds.center.z);
            return ClearCapsulePath(lower, upper, radius, Vector3.ProjectOnPlane(movement, Vector3.up), DrillableGround(site));
        }

        private Collider DrillableGround(DrillSite site)
        {
            if (terrainLayout == null) return null;
            var terrain = terrainLayout.WalkableSurface;
            if (terrain == null || !terrain.enabled || !terrain.gameObject.activeInHierarchy) return null;
            var ray = new Ray(site.Surface + Vector3.up * .1f, Vector3.down);
            // 只接受真实站点正下方的向上地面；不能把同一碰撞体的侧壁视为可钻入表面。
            return terrain.Raycast(ray, out var hit, .2f) && Mathf.Abs(hit.point.y - site.Surface.y) < .03f
                && Vector3.Dot(hit.normal, Vector3.up) > .6f ? terrain : null;
        }

        private bool ClearCapsulePath(Vector3 lower, Vector3 upper, float radius, Vector3 delta, Collider drillableGround)
        {
            // 起点/终点重叠单独检查，因为 shape cast 不报告从重叠体内部出发的碰撞。
            foreach (var collider in Physics.OverlapCapsule(lower, upper, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                if (BlocksSeat(collider, drillableGround)) return false;
            foreach (var collider in Physics.OverlapCapsule(lower + delta, upper + delta, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                if (BlocksSeat(collider, drillableGround)) return false;
            if (delta.sqrMagnitude > .000001f)
                foreach (var hit in Physics.CapsuleCastAll(lower, upper, radius, delta.normalized, delta.magnitude,
                             Physics.AllLayers, QueryTriggerInteraction.Ignore))
                    if (BlocksSeat(hit.collider, drillableGround)) return false;
            return true;
        }

        private bool BlocksSeat(Collider obstacle, Collider drillableGround)
        {
            if (obstacle == null || obstacle.attachedRigidbody == body || obstacle == drillableGround) return false;
            foreach (var collider in bodyColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger || collider.attachedRigidbody != body) continue;
                if (!Physics.GetIgnoreLayerCollision(collider.gameObject.layer, obstacle.gameObject.layer)
                    && !Physics.GetIgnoreCollision(collider, obstacle)) return true;
            }
            return false;
        }

        private sealed class UprightGrabTransformer : IXRGrabTransformer
        {
            private readonly CoreDrill drill;
            public UprightGrabTransformer(CoreDrill drill) => this.drill = drill;
            public bool canProcess => drill != null && drill.isActiveAndEnabled && drill.IsHeld && drill.hand != null;
            public void OnLink(XRGrabInteractable grabInteractable) { }
            public void OnGrab(XRGrabInteractable grabInteractable) { }
            public void OnGrabCountChanged(XRGrabInteractable grabInteractable, Pose targetPose, Vector3 localScale) { }
            public void OnUnlink(XRGrabInteractable grabInteractable) { }
            public void Process(XRGrabInteractable grabInteractable, XRInteractionUpdateOrder.UpdatePhase updatePhase,
                ref Pose targetPose, ref Vector3 localScale)
                => targetPose = drill.Seated != null ? drill.SeatPose(drill.Seated, drill.seatedYaw) : drill.HandPose();
        }

        protected override float HeatPerSecond(float power) => contactHeat;

        protected override float Work(float power, float deltaTime)
        {
            var tip = Muzzle;
            Site = Seated != null ? Seated : Nearest(tip.position);
            bool upright = Vector3.Angle(tip.forward, Vector3.down) <= maxTiltDegrees;
            InContact = Site != null && Site != withdrawnFrom && upright && Site.Touches(tip.position);
            contactHeat = 0f;
            Zone = -2;
            if (InContact && power > 0f)
            {
                var band = Site.Band;
                Zone = power < band.x ? -1 : power > band.y ? 1 : 0;
                float efficiency = Zone == 0 ? 1f : Zone < 0 ? 0.15f : 0.6f;
                Site.Advance(metersPerSecond * efficiency / Site.Hardness * deltaTime);
                contactHeat = Zone == 0 ? 0.05f * Site.Hardness
                    : Zone > 0 ? (0.35f + 0.9f * (power - band.y) / Mathf.Max(0.05f, 1f - band.y)) * Site.Hardness : 0f;
            }
            grind.volume = Mathf.MoveTowards(grind.volume, InContact && power > 0f ? 0.25f + 0.35f * power : 0f, deltaTime * 6f);
            spin += power * 1400f * deltaTime;
            if (bit != null) bit.localRotation = Quaternion.Euler(0f, spin, 0f);
            ShowZone(power);
            return power;
        }

        // 冲击钻声音偏低沉：转速只把音高从 0.75 推到 1.1，响度更大。
        protected override float LoopPitch(float effort) => 0.75f + 0.35f * effort;
        protected override float LoopVolume(float effort) => 0.35f + 0.5f * effort;

        // 顶在孔底时震动更重，并按地层硬度加一点颗粒感。
        protected override float RumbleAmplitude(float effort)
            => InContact ? Mathf.Clamp01(0.25f + 0.4f * effort * (Site != null ? Site.Hardness : 1f) * UnityEngine.Random.Range(0.8f, 1.2f)) : 0.08f + 0.15f * effort;

        protected override void OnOverheat()
        {
            base.OnOverheat();
            FeedbackSounds.Play(oneShot, FeedbackSound.Clunk, 0.8f);
            Jammed?.Invoke(this);
        }

        private static DrillSite Nearest(Vector3 tip)
        {
            DrillSite best = null; float bestDistance = 0.6f;
            foreach (var site in DrillSite.All)
            {
                if (site == null || site.Completed) continue;
                float d = Vector2.Distance(new Vector2(tip.x, tip.z), new Vector2(site.Surface.x, site.Surface.z));
                if (d < bestDistance) { bestDistance = d; best = site; }
            }
            return best;
        }

        private void ShowZone(float power)
        {
            if (zoneLamp != null)
                zoneLamp.State = Overheated ? LampState.Fault : !InContact ? LampState.Off : Zone == 0 ? LampState.Done : Zone > 0 ? LampState.Fault : LampState.Next;
            if (rpmBar != null)
            {
                rpmBar.transform.localScale = new Vector3(rpmBar.transform.localScale.x, Mathf.Max(0.001f, power) * 0.08f, rpmBar.transform.localScale.z);
                block ??= new MaterialPropertyBlock();
                var color = Overheated ? new Color(1f, 0.1f, 0.05f) : Zone == 0 ? new Color(0.2f, 1f, 0.45f) : Zone > 0 ? new Color(1f, 0.25f, 0.1f) : new Color(1f, 0.7f, 0.15f);
                rpmBar.GetPropertyBlock(block);
                block.SetColor("_BaseColor", color);
                block.SetColor("_EmissionColor", color * 1.5f);
                rpmBar.SetPropertyBlock(block);
            }
            if (depthReadout != null)
                depthReadout.text = Site != null ? Mathf.RoundToInt(Site.Depth * 100f) + " / " + Mathf.RoundToInt(Site.TargetDepth * 100f) + " cm" : "-- cm";
        }
    }
}
