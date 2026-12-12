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
            if (!available || motion.Speed>.12f)
            { clock=InspectWeight=0; if(terminal!=null) terminal.gameObject.SetActive(false);return; }
            clock+=Time.deltaTime;
            float cycle=Mathf.Repeat(clock,15);
            // 站好几秒后抬起腕机，扫视读数并确认，再自然放下。
            float w=InspectWeight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,5.6f,cycle))
                *(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(9.4f,11.1f,cycle)));
            var b=rig.Bones;
            var arm=b[3]; var fore=b[4];var hand=b[5];
            var wristGoal=rig.transform.TransformPoint(new Vector3(-.095f,1.23f,.24f));
            Arm(arm,fore,hand,wristGoal,transform.TransformDirection(new Vector3(-1,-.45f,-.40f)),w);
            if(terminal==null)return;
            terminal.gameObject.SetActive(true);
            Vector3 axis=(hand.position-fore.position).normalized;
            var normal=Vector3.ProjectOnPlane(Vector3.Lerp(-transform.right,transform.up,w),axis).normalized;
            if(normal.sqrMagnitude<.01f) normal=Vector3.ProjectOnPlane(transform.forward,axis).normalized;
            terminal.SetPositionAndRotation(Vector3.Lerp(fore.position,hand.position,.77f),Quaternion.LookRotation(axis,normal));
            // 备用站服有较厚的袖口。加宽表带、抬高表面，避免屏幕藏进袖子里。
            bool thickCuff = !dressed && !rig.ImportedSkeleton;
            terminal.localScale = thickCuff ? new Vector3(1.18f,2.45f,1.15f) : Vector3.one*(dressed?1.23f:1);
            if (band != null) band.localScale = thickCuff ? new Vector3(bandSize.x*1.8f,bandSize.y,bandSize.z) : bandSize;
            if(w>.001f)
            {
                var tip=rightIndex;
                var rhs=b[8];
                Vector3 towards=transform.TransformDirection(new Vector3(-.75f,-.61f,.18f)).normalized;
                float tap=Mathf.Pow(Mathf.Max(0,Mathf.Sin((cycle-5.8f)*4.0f)),5);
                var surface=terminal.TransformPoint(new Vector3(.004f,.052f,0));
                float fingerLength=rig==uniform && tip!=null ? (tip.position-rhs.position).magnitude : .10f;
                var target=surface+normal*(.025f*(1-tap)+.010f)-towards*fingerLength;
                Arm(b[6],b[7],rhs,target,transform.TransformDirection(new Vector3(1,-.50f,-.35f)),w);
                if(rig==uniform && tip!=null)
                {
                    var delta=Quaternion.FromToRotation(tip.position-rhs.position,towards);
                    rhs.rotation=Quaternion.Slerp(Quaternion.identity,delta,w)*rhs.rotation;
                }
                b[2].rotation=Quaternion.AngleAxis(w*6,transform.right)*b[2].rotation;
                if(activityLight!=null)activityLight.localScale=new Vector3(.041f*(.45f+.55f*tap),.001f,.003f);
            }
        }
        Transform rightIndex, band;
        Vector3 bandSize;
        void Awake()
        {
            if (uniform != null) rightIndex=uniform.Bones[8].Find("index_01_r/index_02_r/index_03_r/index_end_r");
            if (terminal != null) band = terminal.Find("Band");
            if (band != null) bandSize = band.localScale;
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
        void OnDisable(){if(terminal!=null)terminal.gameObject.SetActive(false);InspectWeight=0;clock=0;}
    }
}
