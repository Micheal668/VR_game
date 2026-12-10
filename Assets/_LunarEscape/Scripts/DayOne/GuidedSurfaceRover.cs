using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace LunarEscape
{
    // Route vertices live in world XZ. Height, wheel travel and obstacle checks use the saved walkable mesh.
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
        [SerializeField] float speed = 1.65f;
        readonly List<LocomotionProvider> paused = new();
        readonly Collider[] hits = new Collider[96];
        CollisionAwareSimulator simulator;
        CharacterController body;
        LocalizationService language;
        bool bodyEnabled, simulatorWalking, simulatorClick, blocked;
        Vector3 seatedOrigin, lastSafeExit;
        int target = 1;
        float spin;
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
            controls = input; label = display; circuit = path; target = 1;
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
        void Status()
        {
            if (label == null) return;
            if (!Occupied && language!=null) {label.text=language.Format("shift.rover.board");return;}
            var l = language != null ? language.CurrentLanguage : GameLanguage.Russian;
            label.text = l == GameLanguage.English ? (Occupied ? (blocked ? "STOPPED · EXIT" : "STOP / EXIT") : "BOARD · SURVEY LOOP")
                : l == GameLanguage.Chinese ? (Occupied ? (blocked ? "已停车 · 下车" : "停车 / 下车") : "上车 · 月面巡游")
                : Occupied ? (blocked ? "СТОП · ВЫХОД" : "СТОП / ВЫХОД") : "ПОСАДКА · МАРШРУТ";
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
            Occupied = Moving = true; blocked = false; Status(); return true;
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
            if (!FindExit(out var safe)) { blocked=true;Status();return false; }
            LeaveAt(safe); return true;
        }
        void LeaveAt(Vector3 foot)
        {
            Occupied=Moving=false;
            if (player!=null && player.Camera!=null) player.MoveCameraToWorldLocation(foot+Vector3.up*player.CameraInOriginSpaceHeight);
            if(body!=null)body.enabled=bodyEnabled;
            foreach(var b in paused)if(b!=null)b.enabled=true;
            paused.Clear();
            if(simulator!=null){simulator.BodyMovementEnabled=simulatorWalking;simulator.usePointAndClick=simulatorClick;}
            blocked=false;Status();
        }
        void LateUpdate()
        {
            if (!Occupied || !Moving) return;
            Advance(Mathf.Min(Time.deltaTime,.06f));
        }
        public void Advance(float dt)
        {
            if (!Occupied || !Moving || dt<=0) return;
            var old=transform.position; var from=new Vector2(old.x,old.z); var to=circuit[target]; var d=to-from;
            if(d.sqrMagnitude<.00001f){Arrive();return;}
            var desired=Quaternion.LookRotation(new Vector3(d.x,0,d.y));
            // Slow around the ends of the oval so the wheels and chassis remain within the surveyed envelope.
            float corner=Mathf.Clamp01(1-Quaternion.Angle(transform.rotation,desired)/10f);
            var next=Vector2.MoveTowards(from,to,speed*Mathf.Min(dt,.1f)*corner);
            var yaw=Quaternion.RotateTowards(transform.rotation,desired,32*Mathf.Min(dt,.1f));
            if(!Floor(terrain,next,out var at)||at.normal.y<.80f){StopForObstacle();return;}
            var center=at.point;
            // Each wheel must have physical support. The upright cabin keeps the headset horizon level.
            float avg=0;
            for(int i=0;i<wheels.Length;i++)
            {
                var lp=wheels[i].localPosition; var wp=center+yaw*new Vector3(lp.x,0,lp.z);
                if(!Floor(terrain,new(wp.x,wp.z),out var wh)||wh.normal.y<.75f){StopForObstacle();return;}
                avg+=wh.point.y;
            }
            center.y=avg/wheels.Length;
            int n=Physics.OverlapBoxNonAlloc(center+Vector3.up*.90f,new Vector3(.94f,.66f,1.34f),hits,yaw,~0,QueryTriggerInteraction.Ignore);
            if(n>=hits.Length){StopForObstacle();return;}
            for(int i=0;i<n;i++)if(IsObstacle(hits[i])){StopForObstacle();return;}
            var prevYaw=transform.eulerAngles.y;
            transform.SetPositionAndRotation(center,yaw);
            spin+=Vector2.Distance(from,next)*Mathf.Rad2Deg/.30f;
            foreach(var wheel in wheels)
            {
                var wp=wheel.position;
                if(Floor(terrain,new(wp.x,wp.z),out var wh))
                {
                    var normal=wh.normal;float slopeZ=Vector3.Dot(normal,transform.forward)/Mathf.Max(.20f,normal.y);
                    float slopeX=Vector3.Dot(normal,transform.right)/Mathf.Max(.20f,normal.y);
                    float support=.30f*Mathf.Sqrt(1+slopeZ*slopeZ)+.104f*Mathf.Abs(slopeX)-.010f;
                    wheel.position=new Vector3(wp.x,wh.point.y+support,wp.z);
                }
                wheel.localRotation=Quaternion.Euler(spin,0,0);
            }
            var rig=player.Origin.transform;
            rig.rotation=Quaternion.AngleAxis(Mathf.DeltaAngle(prevYaw,yaw.eulerAngles.y),Vector3.up)*rig.rotation;
            rig.position=center+yaw*seatedOrigin;
            if((next-to).sqrMagnitude<.00001f)Arrive();
        }
        void Arrive()
        {
            if(target==0){SurveyCompleted=true;target=1; TryExit();return;}
            target=(target+1)%circuit.Length;
        }
        void StopForObstacle() { Moving=false; blocked=true;Status(); }
    }
}
