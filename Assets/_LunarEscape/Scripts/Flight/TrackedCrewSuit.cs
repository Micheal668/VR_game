using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;

namespace LunarEscape
{
    // 仅驱动视觉骨骼，绝不移动头显、手柄、碰撞体或交互射线。
    // 三点追踪估算身体及双肘；没有腿部传感器时保留站姿，不伪称全身追踪。
    [DefaultExecutionOrder(10010)]
    public sealed class TrackedCrewSuit : MonoBehaviour
    {
        [SerializeField] private XROrigin player;
        [SerializeField] private Transform leftController, rightController;
        [SerializeField] private CrewSuitRig suit;
        [SerializeField] private Vector3 gripOffset = new(0, -.025f, -.035f);
        [SerializeField] private Vector3 handRotationOffset = new(-72, 0, 0);
        private Quaternion[] restRotations;
        private Vector3[] restPositions;
        private Quaternion[] previousArmRotations;
        private readonly TrackedArmPose[] grips = new TrackedArmPose[2], previousGrips = new TrackedArmPose[2];
        private readonly Vector3[] armBends = new Vector3[2];
        [SerializeField, Min(1)] private float armSmoothing = 18;
        [SerializeField, Range(0, 120)] private float wristRotationLimit = 80;
        [SerializeField, Range(.04f, .2f)] private float bodyBehindEyes = .06f;
        private float heightScale = 1;
        private bool calibrated;
        private bool headWasTracked;
        private XRHMD headset;
        [SerializeField] private Transform leftGrip, rightGrip;
        private readonly Transform[] forearmSleeves=new Transform[2], upperSleeves=new Transform[2];
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public float AvatarScale => heightScale;
        public void ConfigureFirstPerson(Transform left, Transform right)
        { leftGrip = left; rightGrip = right; }
        public CrewSuitRig Suit => suit;
        public Transform LeftController => leftController;
        public Transform RightController => rightController;

        public void Configure(XROrigin origin, Transform left, Transform right, CrewSuitRig model)
        { player = origin; leftController = left; rightController = right; suit = model; }
        // 厚胸甲需要比软服更多的视点间距；只后移视觉身体，不移动头显、控制器或碰撞体。
        public void ConfigureChestClearance(float distance) { bodyBehindEyes = Mathf.Clamp(distance, .04f, .2f); }
        private void Start()
        {
            if (suit == null || player == null) { enabled = false; return; }
            var bones = suit.Bones;
            restRotations = new Quaternion[bones.Length];restPositions = new Vector3[bones.Length];
            previousArmRotations = new Quaternion[bones.Length];
            for (int i=0;i<bones.Length;i++) { restRotations[i]=bones[i].localRotation;restPositions[i]=bones[i].localPosition; }
            System.Array.Copy(restRotations, previousArmRotations, bones.Length);
            for(int i=0;i<2;i++)
            {
                var grip=i==0?leftGrip:rightGrip;
                if(grip==null) continue;
                forearmSleeves[i]=grip.Find("Forearm sleeve");upperSleeves[i]=grip.Find("Upper sleeve");
            }
            if(leftGrip!=null && rightGrip!=null) SetHandLighting();
        }
        private void SetHandLighting()
        {
            // These 12 m shoulder beams are only centimetres from a raised glove. Keep the
            // beams on the scene; light the wearer with the same room and daylight as the crew.
            const uint hands=1u<<7;
            foreach(var grip in new[]{leftGrip,rightGrip})
                foreach(var renderer in grip.GetComponentsInChildren<Renderer>(true)) renderer.renderingLayerMask=hands;
            foreach(var lamp in FindObjectsByType<Light>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(lamp.gameObject.scene!=gameObject.scene || lamp.transform.IsChildOf(player.transform)) continue;
                var data=lamp.GetUniversalAdditionalLightData();
                uint layers=data.renderingLayers;
                if((layers&1u)!=0 && (layers&hands)==0) data.renderingLayers=layers|hands;
            }
        }
        private void LateUpdate()
        {
            if (restRotations == null) return;
            var head = player.Camera.transform;
            // 重戴时先丢掉旧参考系的姿势。蹲下或把头显搁在桌上时不重新缩小人物。
            var current = InputSystem.GetDevice<XRHMD>();
            bool tracked = HasPose(current);
            if (current != headset || tracked != headWasTracked)
            {
                headset = current;
                headWasTracked = tracked;
                // 保留上一帧的局部旋转，短暂遮挡不经过一次绑定姿势。
                if (tracked) calibrated = false;
            }
            float eyes = player.CameraInOriginSpaceHeight;
            if (!calibrated && (current == null || tracked) && Time.timeSinceLevelLoad > .4f && eyes >= 1.25f && eyes <= 2.15f)
            { heightScale = Mathf.Clamp(eyes / 1.64f, .85f, 1.18f); calibrated = true; }
            var up=player.Origin.transform.up;
            // 低头钻孔时视线可能越过正下方。用双眼连线估计水平朝向，避免肩膀突然掉转 180°。
            var forward = Vector3.ProjectOnPlane(head.forward, up);
            var horizontal = Vector3.Cross(head.right, up);
            forward = Vector3.Lerp(forward, horizontal, Mathf.InverseLerp(.45f, .20f, forward.magnitude));
            if (forward.sqrMagnitude < .01f) forward = Vector3.ProjectOnPlane(suit.transform.forward, up);
            var yaw=Quaternion.LookRotation(forward.normalized,up);
            var floor=player.Origin.transform.position;
            var feet=head.position-up*Vector3.Dot(head.position-floor,up)-yaw*Vector3.forward*bodyBehindEyes;
            suit.transform.SetPositionAndRotation(feet,yaw);suit.transform.localScale=Vector3.one*heightScale;
            var bones=suit.Bones;
            for(int i=0;i<bones.Length;i++){bones[i].localRotation=restRotations[i];bones[i].localPosition=restPositions[i];}
            // 头盔只供旁观视角与阴影使用；本地相机通过独立层隐藏它。
            bones[2].SetPositionAndRotation(head.position-head.forward*.04f,head.rotation);
            // 丢失位置或旋转追踪时使用自然站姿，不能把残留坐标当成有效手腕位置。
            // 骨骼解算本身会限制臂长，仍可对着伸远的手柄。只有独立手套需要拒绝异常坐标。
            if (Tracked(XRController.leftHand)) SolveArm(3,leftController,-1);
            if (Tracked(XRController.rightHand)) SolveArm(6,rightController,1);
            float blend = 1 - Mathf.Exp(-armSmoothing * Time.deltaTime);
            for (int i = 3; i < bones.Length; i++)
            {
                bones[i].localRotation = Quaternion.Slerp(previousArmRotations[i], bones[i].localRotation, blend);
                previousArmRotations[i] = bones[i].localRotation;
            }
            previousGrips[0] = grips[0];
            previousGrips[1] = grips[1];
            RefreshGrips();
        }

        private void OnEnable() => Application.onBeforeRender += RefreshGrips;
        private void OnDisable()
        {
            Application.onBeforeRender -= RefreshGrips;
            grips[0] = grips[1] = previousGrips[0] = previousGrips[1] = default;
            armBends[0] = armBends[1] = Vector3.zero;
        }

        // The pose driver samples the controllers again immediately before stereo rendering.
        // Keep the glove on the same palm point as the final interaction pose for this frame.
        [BeforeRenderOrder(11001)]
        private void RefreshGrips()
        {
            if (restRotations == null) return;
            RenderHand(leftGrip,leftController,XRController.leftHand,suit.Bones[5],-1);
            RenderHand(rightGrip,rightController,XRController.rightHand,suit.Bones[8],1);
        }

        private void RenderHand(Transform grip,Transform controller,TrackedDevice device,Transform wrist,float side)
        {
            if (grip == null) return;
            if (grip.gameObject.activeSelf != suit.Body.enabled) grip.gameObject.SetActive(suit.Body.enabled);
            int i = side < 0 ? 0 : 1;
            if (!suit.Body.enabled) { grips[i] = default; return; }
            // 模型原点在腕部，手柄追踪中心在掌心。独立手套跟随掌心，不拉长上臂骨骼。
            var joint = suit.Bones[3 + i * 3];
            var frame = suit.transform;
            // 同一帧 LateUpdate 和 onBeforeRender 都从同一份历史姿势出发，只积分一次。
            var pose = previousGrips[i];
            float dt = Mathf.Min(.05f, Time.deltaTime);
            bool tracked = ValidPalm(device, controller, joint);
            Quaternion aim = tracked
                ? controller.rotation * Quaternion.Euler(-22f, -side * 10f, side * 34f)
                : frame.rotation * Quaternion.Euler(82f, side * 15f, side * 68f);
            Vector3 palm = tracked ? controller.position : wrist.position + aim * Vector3.forward * (.056f * heightScale);
            pose.Sample(player.Origin.transform, tracked, ref palm, ref aim, dt);
            // 重戴头显或改变房间原点时不保留已经超出臂长的历史位置。
            if (!tracked && (palm - joint.position).sqrMagnitude > 1.25f * 1.25f)
            {
                pose = default;
                palm = wrist.position;
                aim = frame.rotation * Quaternion.Euler(82f, side * 15f, side * 68f);
            }
            var rotation = frame.rotation * pose.Solve(frame.InverseTransformVector(palm - joint.position),
                Quaternion.Inverse(frame.rotation) * aim, side, dt, out var elbowOffset);
            grip.rotation = rotation;
            grip.position = palm - grip.TransformVector(Vector3.forward * .056f);
            if (forearmSleeves[i] != null && upperSleeves[i] != null)
            {
                var elbow = joint.position + frame.TransformVector(elbowOffset);
                Vector3 cuff = grip.TransformPoint(Vector3.back * .019f);
                PlaceSleeve(forearmSleeves[i], cuff, elbow, ref pose.ForearmUp, dt);
                PlaceSleeve(upperSleeves[i], elbow, joint.position, ref pose.UpperArmUp, dt);
            }
            grips[i] = pose;
        }

        private void PlaceSleeve(Transform sleeve, Vector3 start, Vector3 end, ref Vector3 previousUp, float dt)
        {
            Vector3 axis = end - start;
            if (axis.sqrMagnitude < .000001f) return;
            var direction = suit.transform.InverseTransformDirection(axis).normalized;
            var up = TrackedArmPose.StableNormal(direction, Vector3.up, ref previousUp, dt);
            sleeve.SetPositionAndRotation(start, Quaternion.LookRotation(axis, suit.transform.TransformDirection(up)));
            float scale = Mathf.Max(.01f, sleeve.parent.lossyScale.x);
            sleeve.localScale = new Vector3(heightScale / scale, heightScale / scale, (axis.magnitude + .008f * heightScale) / scale);
        }

        private bool Tracked(TrackedDevice device) => HasPose(device) && (headset == null || HasPose(headset));

        private bool ValidPalm(TrackedDevice device, Transform palm, Transform shoulder)
        {
            if (palm == null || !Tracked(device)) return false;
            // VIVE 恢复跟踪的首帧可能仍报告上一个房间原点。超出人体可达范围时回到腕骨，
            // 不沿错误向量拉长袖子，也不改动控制器、射线或持有物的物理位置。
            // 低视点可能来自坐姿，不能按眼高等比缩短玩家实际可以伸到的距离。
            float limit = Mathf.Max(1.06f, 1.02f * heightScale);
            return (palm.position - shoulder.position).sqrMagnitude <= limit * limit;
        }

        private static bool HasPose(TrackedDevice device) => device != null && device.added
            && device.isTracked.isPressed && (device.trackingState.ReadValue() & 3) == 3;
        private void SolveArm(int start,Transform controller,float side)
        {
            if(controller==null)return;
            var upper=suit.Bones[start];var fore=suit.Bones[start+1];var hand=suit.Bones[start+2];
            var shoulder=upper.position;var elbow=fore.position;var wrist=hand.position;
            float lengthA=Vector3.Distance(shoulder,elbow),lengthB=Vector3.Distance(elbow,wrist);
            var target=controller.TransformPoint(gripOffset);
            var delta=target-shoulder;float distance=delta.magnitude;
            if(distance<.001f)return;
            var direction=delta/distance;
            float reach=Mathf.Clamp(distance,Mathf.Abs(lengthA-lengthB)+.001f,lengthA+lengthB-.001f);
            // 超出臂长时只限制视觉手腕，不再拉长骨骼或袖口；真实交互位置保持不变。
            target = shoulder + direction * reach;
            float along=(lengthA*lengthA-lengthB*lengthB+reach*reach)/(2*reach);
            float outward=Mathf.Sqrt(Mathf.Max(0,lengthA*lengthA-along*along));
            // 肘部提示主要朝外和向后，避免手臂自然下垂时提示向量与手臂平行而翻肘。
            var localBend = TrackedArmPose.StableNormal(suit.transform.InverseTransformDirection(direction),
                new Vector3(side * .85f, -.15f, -1), ref armBends[side < 0 ? 0 : 1], Time.deltaTime);
            var bend = suit.transform.TransformDirection(localBend);
            var elbowTarget=shoulder+direction*along+bend*outward;
            upper.rotation=Quaternion.FromToRotation(elbow-shoulder,elbowTarget-shoulder)*upper.rotation;
            fore.rotation=Quaternion.FromToRotation(hand.position-fore.position,target-fore.position)*fore.rotation;
            // 限制手腕相对前臂的扭角，避免不同手柄握姿让手掌反拧。保持绑定骨骼长度。
            var neutral = fore.rotation * restRotations[start + 2];
            var aim = controller.rotation * Quaternion.Euler(handRotationOffset);
            // 在四元数最短路径改变方向之前逐渐减小手腕扭角。
            float remaining = 180f - Quaternion.Angle(neutral, aim);
            hand.rotation = Quaternion.RotateTowards(neutral, aim, Mathf.Min(wristRotationLimit, 2f * remaining));
        }
    }
}
