using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace LunarEscape
{
    // 驾驶员自由选择路线。勘测里程沿用原路线全长，轮胎始终按月面高度独立调整。
    [DefaultExecutionOrder(220)]
    public sealed class GuidedSurfaceRover : MonoBehaviour
    {
        [SerializeField] MeshCollider terrain;
        [SerializeField] XROrigin player;
        [SerializeField] Transform seat;
        [SerializeField] Transform[] wheels;
        [SerializeField] XRSimpleInteractable controls;
        [SerializeField] TMP_Text label;
        [SerializeField] Vector2[] circuit;
        // 沿用行走和转向的 VIVE 圆盘输入，按压且追踪有效时才响应。
        const float ForwardSpeed = 6.5f, ReverseSpeed = 4f, TurnRate = 54f;
        readonly List<LocomotionProvider> paused = new();
        readonly Collider[] hits = new Collider[96];
        readonly RaycastHit[] supports = new RaycastHit[4];
        ContinuousMoveProvider walk;
        ContinuousTurnProvider turn;
        CollisionAwareSimulator simulator;
        CharacterController body;
        LocalizationService language;
        bool bodyEnabled, simulatorWalking, simulatorClick, blocked;
        Vector3 seatedOrigin, lastSafeExit;
        float spin, velocity, travel, surveyDistance;
        int previousMetres;
        Pose home;
        Vector3[] wheelHomes;
        AudioSource motor;
        public float SurveyDistance => surveyDistance;
        public float Travel => travel;
        public bool Occupied { get; private set; }
        public bool Moving { get; private set; }
        public bool SurveyCompleted { get; private set; }
        public Transform Seat => seat;
        public Vector2[] Circuit => circuit;
        public XRSimpleInteractable Controls => controls;
        public MeshCollider Terrain => terrain;
        public void Configure(MeshCollider surface, XROrigin origin, Transform passenger, Transform[] tires,
            XRSimpleInteractable input, TMP_Text display, Vector2[] path)
        {
            Unbind(); terrain = surface; player = origin; seat = passenger; wheels = tires;
            controls = input; label = display; circuit = path;
            if (isActiveAndEnabled) Bind();
        }
        void OnEnable() => Bind();
        void OnDisable()
        {
            Unbind();
            if (Occupied && player != null) LeaveAt(lastSafeExit);
        }
        void Bind()
        {
            if (controls != null) controls.selectEntered.AddListener(Press);
            language = FindAnyObjectByType<LocalizationService>();
            if (language != null) language.LanguageChanged += Status;
            Status();
        }
        void Unbind()
        {
            if (controls != null) controls.selectEntered.RemoveListener(Press);
            if (language != null) language.LanguageChanged -= Status;
        }
        void Press(SelectEnterEventArgs _)
        {
            if (Occupied) TryExit(); else TryBoard();
        }
        void Awake()
        {
            home = new Pose(transform.position, transform.rotation);
            wheelHomes = new Vector3[wheels.Length];
            for (int i = 0; i < wheels.Length; ++i) wheelHomes[i] = wheels[i].localPosition;
            for (int i = 0; i < circuit.Length; ++i)
                surveyDistance += Vector2.Distance(circuit[i], circuit[(i+1) % circuit.Length]);
            motor = FeedbackSounds.CreateLoop(transform, "Rover traction motor", FeedbackSound.HumLoop, 0);
            motor.bypassListenerEffects = true;
        }

        void Status()
        {
            if (label == null || language == null) return;
            previousMetres = Mathf.FloorToInt(travel);
            label.text = !Occupied ? language.Format("shift.rover.board")
                : blocked ? language.Format("shift.rover.stop")
                : language.Format("shift.rover.drive", Mathf.Min(previousMetres, Mathf.CeilToInt(surveyDistance)),
                    Mathf.CeilToInt(surveyDistance));
        }
        public static bool Floor(MeshCollider surface, Vector2 xz, out RaycastHit hit)
        {
            hit = default;
            if (surface == null) return false;
            var b = surface.bounds;
            return surface.Raycast(new Ray(new Vector3(xz.x,b.max.y + 2,xz.y), Vector3.down), out hit, b.size.y + 4);
        }
        public bool TryBoard()
        {
            if (Occupied || player == null || !player.isActiveAndEnabled || circuit == null || circuit.Length < 4) return false;
            var eye = player.Camera.transform.position;
            if (Vector3.ProjectOnPlane(eye - seat.position, Vector3.up).magnitude > 2.45f || Mathf.Abs(eye.y - seat.position.y) > 2.2f) return false;
            body = player.GetComponent<CharacterController>();
            if (body == null || !body.enabled || !FindExit(out lastSafeExit)) return false;
            walk = player.GetComponentInChildren<ContinuousMoveProvider>(true);
            turn = player.GetComponentInChildren<ContinuousTurnProvider>(true);
            paused.Clear();
            foreach (var b in player.GetComponentsInChildren<LocomotionProvider>(true))
                if (b.enabled) { paused.Add(b); b.enabled = false; }
            simulator = FindAnyObjectByType<CollisionAwareSimulator>();
            if (simulator != null) { simulatorWalking=simulator.BodyMovementEnabled; simulatorClick=simulator.usePointAndClick;
                simulator.BodyMovementEnabled=false; /* retain point-and-click selection of the exit control */ }
            bodyEnabled = body.enabled; body.enabled = false;
            player.MatchOriginUpCameraForward(Vector3.up,transform.forward);
            player.MoveCameraToWorldLocation(seat.position + Vector3.up * .74f);
            seatedOrigin = Quaternion.Inverse(transform.rotation) * (player.Origin.transform.position - transform.position);
            Occupied = true;
            Moving = blocked = false;
            velocity = 0;
            motor.volume = 0;
            motor.Play();
            Status();
            return true;
        }
        bool IsObstacle(Collider c) => c != null && c != terrain && !c.transform.IsChildOf(transform)
            && (player == null || !c.transform.IsChildOf(player.transform));
        bool FindExit(out Vector3 safe)
        {
            safe = default;
            foreach (var offset in ExitOffsets)
            {
                var p = transform.TransformPoint(offset);
                if (!Floor(terrain, new(p.x,p.z), out var at) || at.normal.y < .82f) continue;
                float r = Mathf.Max(.25f,body.radius), h = Mathf.Max(1.85f, body.height);
                var foot = at.point + Vector3.up * .045f;
                int count = Physics.OverlapCapsuleNonAlloc(foot+Vector3.up*r,foot+Vector3.up*(h-r),r,hits,~0,QueryTriggerInteraction.Ignore);
                bool clear = count < hits.Length;
                for (int i=0;clear && i<count;i++) if (IsObstacle(hits[i])) clear=false;
                if (clear) { safe=foot;return true; }
            }
            return false;
        }
        static readonly Vector3[] ExitOffsets = {new(1.65f,0,0), new(-1.65f,0,0), new(1.65f,0,-.8f),
            new(-1.65f,0,-.8f), new(0,0,-2.05f), new(1.95f,0,.7f),new(-1.95f,0,.7f)};
        public bool TryExit()
        {
            if (!Occupied) return false;
            Moving=false;
            velocity=0;
            if (!FindExit(out var safe)) { blocked=true;Status();return false; }
            LeaveAt(safe); return true;
        }
        void LeaveAt(Vector3 foot)
        {
            Occupied=Moving=false;
            velocity=0;
            if (motor != null) motor.Stop();
            if (player!=null && player.Camera!=null) player.MoveCameraToWorldLocation(foot+Vector3.up*player.CameraInOriginSpaceHeight);
            if(body!=null)body.enabled=bodyEnabled;
            foreach(var b in paused)if(b!=null)b.enabled=true;
            paused.Clear();
            if(simulator!=null){simulator.BodyMovementEnabled=simulatorWalking;simulator.usePointAndClick=simulatorClick;}
            blocked=false;Status();
        }
        // 任务失败与重试前先还原行走组件，避免把驾驶期间的禁用状态保存成重生状态。
        public void EndRide()
        {
            if (Occupied && !TryExit()) LeaveAt(lastSafeExit);
        }

        public void ResetVehicle()
        {
            EndRide();
            transform.SetPositionAndRotation(home.position, home.rotation);
            for (int i = 0; i < wheels.Length; ++i)
                wheels[i].SetLocalPositionAndRotation(wheelHomes[i], Quaternion.identity);
            spin = travel = 0;
            SurveyCompleted = false;
        }

        void LateUpdate()
        {
            if (!Occupied) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame) { TryExit(); return; }
            Vector2 input = walk != null ? walk.leftHandMoveInput.ReadValue() : Vector2.zero;
            if (turn != null)
            {
                float steer = turn.rightHandTurnInput.ReadValue().x;
                if (Mathf.Abs(steer) > Mathf.Abs(input.x)) input.x = steer;
            }
            if (keyboard != null)
                input += new Vector2(keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue(),
                    keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue());
            Advance(Time.deltaTime, input);
        }

        public void Advance(float dt, Vector2 input)
        {
            if (!Occupied || !float.IsFinite(dt) || dt <= 0) return;
            float throttle = Mathf.Clamp(input.y, -1, 1);
            float steer = Mathf.Clamp(input.x, -1, 1);
            float desired = throttle * (throttle < 0 ? ReverseSpeed : ForwardSpeed);
            bool wasBlocked = blocked;
            bool turning = Mathf.Abs(steer) > .01f;
            Moving = false;
            // 每步不到 10 cm，检查轮胎支撑和车厢净空，碰撞后仍能直接倒车或转向。
            for (float left = Mathf.Min(dt, .1f); left > .00001f; )
            {
                float step = Mathf.Min(left, .014f);
                left -= step;
                float acceleration = desired == 0 || velocity * desired < 0 ? 14 : 6;
                velocity = Mathf.MoveTowards(velocity, desired, acceleration * step);
                if (velocity == 0 && !turning) break;
                blocked = !TryStep(velocity * step, steer * TurnRate * step);
                if (blocked) { velocity = 0; break; }
                Moving = true;
            }
            if (wasBlocked != blocked || previousMetres != Mathf.FloorToInt(travel)) Status();
            float effort = Mathf.Abs(velocity) / ForwardSpeed;
            motor.volume = Mathf.MoveTowards(motor.volume, Moving ? .035f + effort * .14f : 0, dt * .9f);
            motor.pitch = .7f + effort * .65f;
        }

        bool TryStep(float distance, float degrees)
        {
            var yaw = Quaternion.AngleAxis(degrees, Vector3.up) * transform.rotation;
            var next = transform.position + yaw * Vector3.forward * distance;
            if (!Floor(terrain, new(next.x, next.z), out var at) || at.normal.y < .8f) return false;
            var center = at.point;
            float average = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                var lp = wheels[i].localPosition;
                var wp = center + yaw * new Vector3(lp.x, 0, lp.z);
                if (!Floor(terrain, new(wp.x, wp.z), out supports[i]) || supports[i].normal.y < .75f
                    || Mathf.Abs(supports[i].point.y - center.y) > .48f) return false;
                average += supports[i].point.y;
            }
            center.y = average / wheels.Length;
            if (Mathf.Abs(center.y - transform.position.y) > .20f) return false;
            int n = Physics.OverlapBoxNonAlloc(center + Vector3.up * .86f, new Vector3(.94f, .69f, 1.34f),
                hits, yaw, ~0, QueryTriggerInteraction.Ignore);
            if (n >= hits.Length) return false;
            for (int i = 0; i < n; ++i) if (IsObstacle(hits[i])) return false;

            // 只绕竖直轴带动观察坐标系，俯仰与侧倾交给车轮悬挂，保留玩家局部追踪。
            transform.SetPositionAndRotation(center, yaw);
            spin = (spin + distance * Mathf.Rad2Deg / .30f) % 360;
            for (int i = 0; i < wheels.Length; ++i)
            {
                var normal = supports[i].normal;
                float slopeZ = Vector3.Dot(normal, transform.forward) / normal.y;
                float slopeX = Vector3.Dot(normal, transform.right) / normal.y;
                float support = .30f * Mathf.Sqrt(1 + slopeZ * slopeZ) + .104f * Mathf.Abs(slopeX) - .010f;
                wheels[i].position = supports[i].point + Vector3.up * support;
                wheels[i].localRotation = Quaternion.Euler(spin, 0, 0);
            }
            var rig = player.Origin.transform;
            rig.SetPositionAndRotation(center + yaw * seatedOrigin, Quaternion.AngleAxis(degrees, Vector3.up) * rig.rotation);
            travel += Mathf.Abs(distance);
            SurveyCompleted = travel >= surveyDistance;
            return true;
        }
    }
}
