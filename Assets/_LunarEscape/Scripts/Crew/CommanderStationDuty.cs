using UnityEngine;

namespace LunarEscape
{
    // 在步行动画之后完成值班查表动作。路线、身体根节点和脚底完全由原有任务控制。
    [DefaultExecutionOrder(560)]
    public sealed class CommanderStationDuty : MonoBehaviour
    {
        [SerializeField] CrewWalkMotion motion;
        [SerializeField] CrewSuitRig uniform, suit;
        [SerializeField] CrewMission emergency;
        [SerializeField] Transform terminal, activityLight;
        private float clock;
        private const float LowerDuration = .42f;
        private readonly Quaternion[] lastPose = new Quaternion[7];
        private CrewSuitRig inspecting;
        private float lowering;
        public float InspectWeight { get; private set; }
        public Transform Terminal => terminal;

        public void Configure(CrewWalkMotion walking,CrewSuitRig clothing,CrewSuitRig protective,CrewMission crew,Transform pad,Transform light)
        { motion=walking; uniform=clothing; suit=protective; emergency=crew; terminal=pad; activityLight=light; }

        void LateUpdate()
        {
            var rig = uniform != null && uniform.Body.enabled ? uniform : suit;
            bool dressed=rig!=uniform;
            bool available = motion!=null && motion.isActiveAndEnabled && rig!=null && rig.Body.enabled
                && rig.Body.sharedMesh != null && !rig.Body.forceRenderingOff
                && Vector3.Dot(transform.up,Vector3.up)>.83f;
            if (emergency!=null)
                available &= emergency.CommanderRescued && emergency.CommanderHealth>0 && !emergency.IsOutcomeResolved
                    && emergency.Station?.LifeSupport!=null && !emergency.Station.LifeSupport.DoorOpen;
            else available &= !dressed;
            if (!available || motion.Speed > .12f || lowering > 0f)
            {
                if (terminal != null) terminal.gameObject.SetActive(false);
                if (InspectWeight > 0f) lowering = LowerDuration;
                clock = InspectWeight = 0;
                // 起步时立刻停止操作，再从最后的抬腕姿势平滑交还给行走骨骼。
                if (lowering > 0f && inspecting == rig && motion != null && motion.isActiveAndEnabled)
                {
                    lowering = Mathf.Max(0, lowering - Time.deltaTime);
                    float blend = Mathf.SmoothStep(0f, 1f, lowering / LowerDuration);
                    for (int i = 0; i < lastPose.Length; i++)
                    {
                        var joint = rig.Bones[2 + i];
                        joint.localRotation = Quaternion.Slerp(joint.localRotation, lastPose[i], blend);
                    }
                }
                else lowering = 0f;
                return;
            }
            clock+=Time.deltaTime;
            float cycle=Mathf.Repeat(clock,15);
            // 站好几秒后抬起腕机，扫视读数并确认，再自然放下。
            float w=InspectWeight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,5.6f,cycle))
                *(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(9.4f,11.1f,cycle)));
            var b=rig.Bones;
            var arm=b[3]; var fore=b[4];var hand=b[5];
            bool shirt = !dressed && rig.ImportedSkeleton;
            var wristGoal=rig.transform.TransformPoint(shirt ? new Vector3(-.075f,1.30f,.30f) : new Vector3(-.095f,1.23f,.24f));
            Arm(arm,fore,hand,wristGoal,transform.TransformDirection(new Vector3(-1,-.45f,-.40f)),w);
            if(terminal==null)return;
            terminal.gameObject.SetActive(true);
            Vector3 axis=(hand.position-fore.position).normalized;
            var normal=Vector3.ProjectOnPlane(Vector3.Lerp(-transform.right,transform.up,w),axis).normalized;
            if(normal.sqrMagnitude<.01f) normal=Vector3.ProjectOnPlane(transform.forward,axis).normalized;
            // Eric 的衬衫袖口比手腕宽，表带靠近腕骨，表面留在褶皱之外。
            var center = Vector3.Lerp(fore.position,hand.position,shirt ? .84f : .77f);
            terminal.SetPositionAndRotation(center,Quaternion.LookRotation(axis,normal));
            if (shirt) FitTerminal(new Vector3(1,1.32f,1), new Vector3(1.34f,1,1.18f));
            else if (dressed) FitTerminal(Vector3.one*1.23f, Vector3.one);
            else FitTerminal(new Vector3(1.18f,2.45f,1.15f), new Vector3(1.8f,1,1));
            if(w>.001f)
            {
                var tip=rightIndex;
                var rhs=b[8];
                Vector3 towards=transform.TransformDirection(new Vector3(-.94f,-.28f,.10f)).normalized;
                float tap=Mathf.Pow(Mathf.Max(0,Mathf.Sin((cycle-5.8f)*4.0f)),5);
                float screenHeight = shirt && activityLight != null ? activityLight.localPosition.y : .052f;
                var surface=terminal.TransformPoint(new Vector3(.004f,screenHeight,0));
                float fingerLength=rig==uniform && tip!=null ? (tip.position-rhs.position).magnitude : .10f;
                var target=surface+normal*(.025f*(1-tap)+(shirt ? .003f : .010f))-towards*fingerLength;
                Arm(b[6],b[7],rhs,target,transform.TransformDirection(new Vector3(1,-.12f,-.42f)),w);
                if(rig==uniform && tip!=null)
                {
                    var delta=Quaternion.FromToRotation(tip.position-rhs.position,towards);
                    rhs.rotation=Quaternion.Slerp(Quaternion.identity,delta,w)*rhs.rotation;
                }
                // 查表时覆盖来回张望的动作，放下手后再交还给待机动画。
                b[2].rotation = shirt
                    ? Quaternion.Slerp(b[2].rotation,transform.rotation*Quaternion.Euler(20,-6,0)*restHead,w)
                    : Quaternion.AngleAxis(w*6,transform.right)*b[2].rotation;
                if(activityLight!=null)activityLight.localScale=new Vector3(.041f*(.45f+.55f*tap),.001f,.003f);
            }
            if (w > 0f)
            {
                inspecting = rig;
                for (int i = 0; i < lastPose.Length; i++) lastPose[i] = b[2+i].localRotation;
            }
        }
        Transform rightIndex, band;
        Vector3 bandSize;
        Quaternion restHead;
        void Awake()
        {
            if (uniform != null)
            {
                rightIndex=uniform.Bones[8].Find("index_01_r/index_02_r/index_03_r/index_end_r");
                restHead=Quaternion.Inverse(transform.rotation)*uniform.Bones[2].rotation;
            }
            if (terminal != null) band = terminal.Find("Band");
            if (band != null) bandSize = band.localScale;
        }
        void FitTerminal(Vector3 casingScale, Vector3 strapScale)
        {
            terminal.localScale = casingScale;
            if (band != null) band.localScale = Vector3.Scale(bandSize, strapScale);
        }
        static void Arm(Transform upper,Transform elbow,Transform wrist,Vector3 goal,Vector3 pole,float w)
        {
            if(w<=.0001f)return;
            float a=(elbow.position-upper.position).magnitude,b=(wrist.position-elbow.position).magnitude;
            Vector3 delta=Vector3.Lerp(wrist.position,goal,w)-upper.position;
            float reach=Mathf.Clamp(delta.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);var dir=delta.normalized;
            float along=(a*a-b*b+reach*reach)/(2*reach);
            var bend=Vector3.ProjectOnPlane(pole,dir).normalized;
            var desired=dir*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            // 混合肘部朝向，避免抬腕动作刚开始时肘部跳变。
            var target=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(elbow.position-upper.position,desired),w);
            upper.rotation=target*upper.rotation;
            elbow.rotation=Quaternion.FromToRotation(wrist.position-elbow.position,upper.position+dir*reach-elbow.position)*elbow.rotation;
        }
        void OnDisable(){if(terminal!=null)terminal.gameObject.SetActive(false);InspectWeight=lowering=clock=0; inspecting=null;}
    }
}
