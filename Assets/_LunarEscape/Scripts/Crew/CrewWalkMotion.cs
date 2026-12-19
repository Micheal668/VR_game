using System;
using System.Collections.Generic;
using UnityEngine;

namespace LunarEscape
{
    // 速度来自指挥官的实际位移；路线节点负责移动，动画只改变视觉骨骼。
    [DefaultExecutionOrder(500)]
    public sealed class CrewWalkMotion : MonoBehaviour
    {
        [SerializeField] private CrewSuitRig[] rigs = Array.Empty<CrewSuitRig>();
        [SerializeField, Min(.5f)] private float strideMeters = 1.1f;
        [SerializeField, Min(0)] private float bobMeters = .025f;
        [SerializeField, Min(0)] private float armSwingDegrees = 24f;
        private Transform[][] bones;
        private Vector3[][] restPositions;
        private Vector3[][] restScales;
        private Quaternion[][] restRotations;
        private Quaternion[][] restModelRotations;
        private Renderer[][] modelRenderers;
        private bool[] importedSkeletons;
        private int[][] legs;
        private Vector3[][] restFeet;
        private bool[] uniforms;
        private int[] blinkShapes;
        private Lids[] lids;
        private FingerPose[][] fingers;
        private Vector3 lastPosition;
        private float phase, amount, idleTime;
        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        public float Speed { get; private set; }

        // Eric 的眼睑是单独的骨骼，备用模型则使用 Blink 表情。
        private sealed class Lids
        {
            private readonly Transform left,right;
            private readonly Quaternion leftOpen,rightOpen;
            private readonly Vector3 axis;

            public Lids(SkinnedMeshRenderer body)
            {
                var skeleton=body.bones;
                left=Array.Find(skeleton,t=>t!=null && t.name=="eyelid_l");
                right=Array.Find(skeleton,t=>t!=null && t.name=="eyelid_r");
                if (left==null || right==null) return;
                leftOpen=left.localRotation;
                rightOpen=right.localRotation;
                axis=left.parent.InverseTransformDirection(right.position-left.position).normalized;
            }

            public void Set(float weight)
            {
                if (left==null || right==null) return;
                var rotation=Quaternion.AngleAxis(weight*34,axis);
                left.localRotation=rotation*leftOpen;
                right.localRotation=rotation*rightOpen;
            }
        }

        private readonly struct FingerPose
        {
            public readonly Transform Joint;
            public readonly Quaternion Rest;
            public readonly Vector3 CurlAxis;
            public readonly int Side, Finger;
            public readonly float Weight;

            public FingerPose(Transform joint, Vector3 axis, int side, int finger, float weight)
            {
                Joint = joint; Rest = joint.localRotation; CurlAxis = axis;
                Side = side; Finger = finger; Weight = weight;
            }
        }

        public void Configure(CrewSuitRig[] models)
        {
            RestorePose();
            rigs = models;
            RememberPose();
        }
        private void Awake()
        {
            foreach (var rig in rigs) if (rig != null) rig.EnsureVisibleUniform();
            RememberPose();
        }
        private void OnEnable() => lastPosition = transform.position;
        private void OnDisable() { RestorePose(); Speed = amount = 0; }

        private void RememberPose()
        {
            bones = new Transform[rigs.Length][];
            restPositions = new Vector3[rigs.Length][];
            restScales = new Vector3[rigs.Length][];
            restRotations = new Quaternion[rigs.Length][];
            restModelRotations = new Quaternion[rigs.Length][];
            modelRenderers = new Renderer[rigs.Length][];
            importedSkeletons = new bool[rigs.Length];
            legs = new int[rigs.Length][];
            restFeet = new Vector3[rigs.Length][];
            uniforms = new bool[rigs.Length];
            blinkShapes = new int[rigs.Length];
            lids=new Lids[rigs.Length];
            fingers = new FingerPose[rigs.Length][];
            for (int r = 0; r < rigs.Length; r++)
            {
                bones[r] = rigs[r] != null && rigs[r].Bones != null ? rigs[r].Bones : Array.Empty<Transform>();
                restPositions[r] = new Vector3[bones[r].Length];
                restScales[r] = new Vector3[bones[r].Length];
                restRotations[r] = new Quaternion[bones[r].Length];
                restModelRotations[r] = new Quaternion[bones[r].Length];
                importedSkeletons[r] = rigs[r] != null && rigs[r].ImportedSkeleton;
                modelRenderers[r] = importedSkeletons[r] ? rigs[r].Renderers : Array.Empty<Renderer>();
                legs[r] = new int[6];
                restFeet[r] = new Vector3[2];
                uniforms[r] = rigs[r] != null && rigs[r].name.Contains("Uniform");
                blinkShapes[r] = rigs[r] != null && rigs[r].Helmet != null && rigs[r].Helmet.sharedMesh != null
                    ? rigs[r].Helmet.sharedMesh.GetBlendShapeIndex("Blink") : -1;
                if (uniforms[r] && importedSkeletons[r] && rigs[r].Body != null)
                    lids[r]=new Lids(rigs[r].Body);
                string[] names = { "Left Thigh", "Left Shin", "Left Foot", "Right Thigh", "Right Shin", "Right Foot" };
                for (int i = 0; i < 6; i++)
                    legs[r][i] = importedSkeletons[r]
                        ? (bones[r].Length > 9+i && bones[r][9+i] != null ? 9+i : -1)
                        : Array.FindIndex(bones[r], bone => bone != null && bone.name == names[i]);
                for (int i = 0; i < bones[r].Length; i++)
                    if (bones[r][i] != null)
                    {
                        restPositions[r][i] = bones[r][i].localPosition;
                        restScales[r][i] = bones[r][i].localScale;
                        restRotations[r][i] = bones[r][i].localRotation;
                        restModelRotations[r][i] = Quaternion.Inverse(rigs[r].transform.rotation) * bones[r][i].rotation;
                    }
                for (int side = 0; side < 2; side++)
                    if (legs[r][side*3+2] >= 0)
                        restFeet[r][side] = rigs[r].transform.InverseTransformPoint(bones[r][legs[r][side*3+2]].position);
                fingers[r] = RememberFingers(r);
            }
            lastPosition = transform.position;
        }

        private FingerPose[] RememberFingers(int r)
        {
            if (!importedSkeletons[r] || !uniforms[r] || bones[r].Length < 9) return Array.Empty<FingerPose>();
            var result = new List<FingerPose>(30);
            string[] names = { "index", "middle", "ring", "pinky", "thumb" };
            float[] weights = { .7f, 1f, .65f };
            for (int side = 0; side < 2; side++)
            {
                var hand = bones[r][5 + side*3];
                if (hand == null) continue;
                string suffix = side == 0 ? "l" : "r";
                var palm = hand.TransformDirection(side == 0 ? Vector3.up : Vector3.down);
                for (int finger = 0; finger < names.Length; finger++)
                {
                    var joint = hand.Find(names[finger] + "_01_" + suffix);
                    for (int segment = 0; joint != null && segment < 3; segment++)
                    {
                        var next = joint.Find(names[finger] + (segment == 2 ? "_end_" : "_0" + (segment + 2) + "_") + suffix);
                        if (next == null) break;
                        var axis = Vector3.Cross(next.position - joint.position, palm).normalized;
                        if (axis.sqrMagnitude > .5f)
                            result.Add(new FingerPose(joint, joint.InverseTransformDirection(axis), side, finger,
                                weights[segment] * (finger == 4 ? .5f : 1f)));
                        joint = next;
                    }
                }
            }
            return result.ToArray();
        }

        private void RestorePose()
        {
            if (bones == null) return;
            for (int r = 0; r < bones.Length; r++)
            {
                for (int i = 0; i < bones[r].Length; i++)
                    if (bones[r][i] != null)
                    {
                        bones[r][i].SetLocalPositionAndRotation(restPositions[r][i],restRotations[r][i]);
                        bones[r][i].localScale = restScales[r][i];
                    }
                if (blinkShapes[r] >= 0 && rigs[r] != null && rigs[r].Helmet != null)
                    rigs[r].Helmet.SetBlendShapeWeight(blinkShapes[r],0);
                lids[r]?.Set(0);
                foreach (var finger in fingers[r])
                    if (finger.Joint != null) finger.Joint.localRotation = finger.Rest;
            }
        }

        // 任务根节点仍按路线移动。起身时围绕骨盆坐起，双腿转到床外再垂下，最后转向走道。
        private Transform bed;
        private Vector3 standPoint;
        private Quaternion exitFacing;
        private float rise;

        internal void RiseFromBed(Transform from,Vector3 feet,Quaternion facing,float progress)
        {
            bed=from;
            standPoint=feet;
            exitFacing=facing;
            rise=Mathf.Clamp01(progress);
        }

        private void SitAndStand(int r)
        {
            float Step(float a,float b) => Mathf.SmoothStep(0,1,(rise-a)/(b-a));
            var hip=bones[r][0];
            float soleClearance=0;
            var rest=transform.InverseTransformPoint(hip.position);
            var home=bed.TransformPoint(rest);
            var footward=Quaternion.LookRotation(Vector3.ProjectOnPlane(-bed.up,Vector3.up));
            var aisle=Quaternion.LookRotation(Vector3.ProjectOnPlane(standPoint-bed.position,Vector3.up));
            var sitting=Step(0,.44f);
            SetBlink(r,1-Step(0,.11f));
            var swing=Step(.18f,.59f);
            var stand=Step(.66f,.96f);
            var heading=Quaternion.Slerp(Quaternion.Slerp(footward,aisle,swing),exitFacing,Step(.72f,1));
            var seat=home+aisle*Vector3.forward*.545f+footward*Vector3.forward*.34f;
            seat.y=Mathf.Max(home.y,.955f);
            var lean=Step(.45f,.68f)*(1-Step(.72f,.98f));
            var orientation=heading * Quaternion.Slerp(Quaternion.Inverse(footward)*bed.rotation,Quaternion.identity,sitting)
                * Quaternion.Euler(lean*13,0,0);
            var pelvis=Vector3.Lerp(Vector3.Lerp(home,seat,swing),standPoint+exitFacing*rest,stand);
            pelvis.y-=.031f*Step(.16f,.38f)*(1-Step(.45f,.68f))
                +.013f*Step(.42f,.60f)*(1-Step(.68f,.77f))
                +.104f*Step(.71f,.79f)*(1-Step(.79f,.97f));
            hip.SetPositionAndRotation(pelvis,orientation*restModelRotations[r][0]);
            RotateBone(r,1,Quaternion.Euler(9*lean,0,0));
            RotateBone(r,2,Quaternion.Euler(5*(1-stand),13*(1-sitting),-4*(1-sitting)));
            for(int side=0;side<2;side++)
            {
                var joint=3+side*3;
                float sign=side==0?-1:1;
                float brace=Step(.08f,.42f)*(1-stand);
                RotateBone(r,joint,Quaternion.Euler(-14*brace,0,sign*(6*(1-stand)+8*brace)));
                RotateBone(r,joint+1,Quaternion.Euler(-(10+side*4)*(1-stand)-18*brace,0,0));
                var tuck=Step(.04f,.25f)*(1-Step(.43f,.64f));
                var down=Step(.46f+side*.025f,.70f);
                // 保留脚踝和膝盖的绑定偏移，双腿长度始终取自原模型。
                var thigh=legs[r][side*3];
                var shin=legs[r][side*3+1];
                var foot=legs[r][side*3+2];
                Quaternion Pose(float pitch)=>heading*Quaternion.Euler(pitch,0,0);
                float flat=Vector3.SignedAngle(Vector3.up,bed.up,footward*Vector3.right);
                float upper=Mathf.Lerp(flat,-88,sitting)-16*tuck;
                float lower=Mathf.Lerp(flat+10*tuck,0,down);
                bones[r][thigh].rotation=Pose(upper*(1-stand))*restModelRotations[r][thigh];
                bones[r][shin].rotation=Pose(lower)*restModelRotations[r][shin];
                bones[r][foot].rotation=Pose(flat*(1-down))*restModelRotations[r][foot];
                if (down>=1) soleClearance=Mathf.Max(soleClearance,standPoint.y+restFeet[r][side].y-bones[r][foot].position.y);
            }
            hip.position += Vector3.up*soleClearance;
            RelaxedHands(r);
        }

        private void LateUpdate()
        {
            if (bones == null) return;
            var delta = transform.position - lastPosition;
            lastPosition = transform.position;
            float distance = Vector3.ProjectOnPlane(delta,Vector3.up).magnitude;
            float dt = Mathf.Max(.0001f,Time.deltaTime);
            // 读档、苏醒和登船换位立即重置，不能把瞬移当成跨越整张地图的一大步。
            if (distance > 1f || Mathf.Abs(delta.y) > 1f)
            { Speed = amount = phase = 0; RestorePose(); return; }
            float actualSpeed = distance/dt;
            Speed = Mathf.Lerp(Speed,actualSpeed,1-Mathf.Exp(-10*dt));
            amount = Mathf.MoveTowards(amount,actualSpeed > .08f ? 1 : 0,dt*5);
            phase = Mathf.Repeat(phase + distance/Mathf.Max(.5f,strideMeters),1);
            RestorePose();
            if (rise>0 && rise<1 && bed!=null)
            {
                Speed=amount=0;
                for(int r=0;r<bones.Length;r++)
                    if (uniforms[r] && bones[r].Length>=15 && Visible(r) && Array.IndexOf(legs[r],-1)<0)
                        SitAndStand(r);
                return;
            }
            // 卧室睡姿会把整个角色横放；不能把站立的换重心和转头叠在床上的人身上。
            float upright = Vector3.Dot(transform.up,Vector3.up);
            if (upright < .8f)
            {
                Speed = amount = 0;
                float reclined = 1 - Mathf.SmoothStep(0, 1, (upright-.12f)/.65f);
                for (int r = 0; r < bones.Length; r++)
                {
                    if (!uniforms[r] || bones[r].Length < 9 || !Visible(r)) continue;
                    // 放松肩肘并将头微偏向过道。起身过程中淡出，脚落地前不做走路动画。
                    RotateBone(r,2,Quaternion.Euler(5*reclined, 13*reclined, -4*reclined));
                    RotateBone(r,3,Quaternion.Euler(0,0,-6*reclined));
                    RotateBone(r,6,Quaternion.Euler(0,0,6*reclined));
                    RotateBone(r,4,Quaternion.Euler(-10*reclined,0,0));
                    RotateBone(r,7,Quaternion.Euler(-14*reclined,0,0));
                    RelaxedHands(r);
                    SetBlink(r,reclined);
                }
                return;
            }
            idleTime += dt;
            float wave = Mathf.Sin(phase*Mathf.PI*2);
            for (int r = 0; r < bones.Length; r++)
            {
                if (rigs[r] == null || bones[r].Length < 9) continue;
                bool uniform = uniforms[r];
                bool visibleUniform = uniform && Visible(r);
                if (visibleUniform) { UniformIdle(r,1-amount); BlinkEyes(r); RelaxedHands(r); }
                if (amount < .0001f) continue;
                // 低重力轻跑仍有支撑脚，不能像上下漂浮的静态木偶。
                OffsetBone(r,0,Vector3.up*((-.06f + Mathf.Abs(wave)*Mathf.Min(.025f,bobMeters)) * amount));
                RotateBone(r,0,Quaternion.Euler(0,-wave*3*amount,wave*1.3f*amount));
                RotateBone(r,1,Quaternion.Euler((uniform ? 1.2f : 3.5f)*amount,wave*4*amount,-wave*1.2f*amount));
                RotateBone(r,2,Quaternion.Euler(-2.3f*amount,-wave*1.5f*amount,0));
                float swing = uniform ? 17f : armSwingDegrees;
                float elbow = uniform ? 5f : 12f;
                RotateBone(r,3,Quaternion.Euler(wave*swing*amount,0,(uniform ? -1 : -4)*amount));
                RotateBone(r,6,Quaternion.Euler(-wave*swing*amount,0,(uniform ? 1 : 4)*amount));
                RotateBone(r,4,Quaternion.Euler(-elbow*amount-Mathf.Max(0,-wave)*(uniform ? 4 : 9)*amount,0,0));
                RotateBone(r,7,Quaternion.Euler(-elbow*amount-Mathf.Max(0,wave)*(uniform ? 4 : 9)*amount,0,0));
                for (int side = 0; side < 2; side++)
                    if (legs[r][side*3] >= 0 && legs[r][side*3+1] >= 0 && legs[r][side*3+2] >= 0)
                        PlaceFoot(r,side,Mathf.Repeat(phase+side*.5f,1));
            }
        }

        private void RelaxedHands(int r)
        {
            if (!importedSkeletons[r] || fingers[r].Length == 0) return;
            // 手腕稍迟于摆臂；手指仅做一两度的松紧变化，保持自然半屈的轮廓。
            // 每帧都从导入时保存的静止姿态起算，停用、睡觉和换服会完整还原。
            for (int side = 0; side < 2; side++)
            {
                float drift = Mathf.Sin(idleTime*.61f + side*2.4f);
                float lag = Mathf.Sin(phase*Mathf.PI*2 + side*Mathf.PI - .45f);
                float sway = drift*(1-amount) + lag*amount;
                RotateBone(r,5 + side*3,Quaternion.Euler(sway*1.3f,0,sway*(side == 0 ? -.45f : .45f)));
            }
            foreach (var finger in fingers[r])
            {
                if (finger.Joint == null) continue;
                float slow = .65f*Mathf.Sin(idleTime*.73f + finger.Side*2.3f + finger.Finger*.29f)
                    + .35f*Mathf.Sin(idleTime*1.13f + finger.Side*1.7f + finger.Finger*.41f);
                float step = Mathf.Sin(phase*Mathf.PI*2 + finger.Side*Mathf.PI - .45f);
                float curl = (slow*1.25f*(1-amount) + step*2f*amount)*finger.Weight;
                finger.Joint.localRotation = finger.Rest * Quaternion.AngleAxis(curl,finger.CurlAxis);
            }
        }

        private void UniformIdle(int r,float weight)
        {
            if (weight < .0001f) return;
            // 呼吸只改变胸腔几毫米，不把整个人上下弹动。两只脚仍固定在各自的支撑点。
            float breath = Mathf.Sin(idleTime*Mathf.PI*2/4.6f);
            float shift = Mathf.Sin(idleTime*.47f)*.72f + Mathf.Sin(idleTime*.29f+.6f)*.28f;
            OffsetBone(r,0,new Vector3(shift*.006f,-.004f,0)*weight);
            OffsetBone(r,1,new Vector3(-shift*.002f,breath*.0018f,breath*.001f)*weight);
            // 导入胸骨的局部轴未必是人体宽/高/深，避免缩放带动衣服和头部扭曲。
            if (!importedSkeletons[r])
                bones[r][1].localScale = Vector3.Scale(restScales[r][1],
                    new Vector3(1+breath*.003f*weight,1+breath*.0015f*weight,1+breath*.008f*weight));
            RotateBone(r,1,Quaternion.Euler(breath*.28f*weight,-shift*.7f*weight,-shift*.55f*weight));
            float cycle = Mathf.Repeat(idleTime,19f);
            float left = Glance(cycle,2.8f,4.6f,6.6f,8.2f);
            float right = Glance(cycle,10.5f,12.7f,14.1f,16f);
            float yaw = (left*17-right*13+Mathf.Sin(idleTime*.77f)*.55f)*weight;
            float pitch = (-left*2+right*2.5f+breath*.4f)*weight;
            RotateBone(r,2,Quaternion.Euler(pitch,yaw,-shift*.4f*weight));
            RotateBone(r,3,Quaternion.Euler(breath*.4f*weight,0,-.65f*weight));
            RotateBone(r,6,Quaternion.Euler(-breath*.35f*weight,0,.65f*weight));
            RotateBone(r,4,Quaternion.Euler(-2f*weight,0,0));
            RotateBone(r,7,Quaternion.Euler(-2.4f*weight,0,0));
            for (int side = 0; side < 2; side++)
                if (legs[r][side*3] >= 0 && legs[r][side*3+1] >= 0 && legs[r][side*3+2] >= 0)
                    SolveLeg(r,side,rigs[r].transform.TransformPoint(restFeet[r][side]),rigs[r].transform.up,0);
        }

        private bool Visible(int r)
        {
            if (!importedSkeletons[r])
                return rigs[r].Body != null && rigs[r].Body.enabled && rigs[r].Body.gameObject.activeInHierarchy;
            foreach (var renderer in modelRenderers[r])
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy) return true;
            return false;
        }

        private void OffsetBone(int r,int index,Vector3 delta)
        {
            var bone = bones[r][index];
            if (importedSkeletons[r])
            {
                delta = rigs[r].transform.TransformVector(delta);
                if (bone.parent != null) delta = bone.parent.InverseTransformVector(delta);
            }
            bone.localPosition += delta;
        }

        private void RotateBone(int r,int index,Quaternion delta)
        {
            if (importedSkeletons[r])
            {
                var rest = restModelRotations[r][index];
                delta = Quaternion.Inverse(rest) * delta * rest;
            }
            bones[r][index].localRotation *= delta;
        }

        private void BlinkEyes(int r)
        {
            // 快速闭眼、稍慢睁开，长短交替间隔，避免每次转头都机械地同步眨眼。
            float blinkCycle = Mathf.Repeat(idleTime,7.9f);
            float blink = Mathf.Max(Blink(blinkCycle-2.25f),Blink(blinkCycle-5.8f));
            SetBlink(r,blink);
        }

        private void SetBlink(int r,float weight)
        {
            if (blinkShapes[r]>=0 && rigs[r].Helmet.enabled)
                rigs[r].Helmet.SetBlendShapeWeight(blinkShapes[r],weight*100);
            lids[r]?.Set(weight);
        }

        private static float Glance(float t,float start,float arrived,float leave,float end)
        {
            if (t < start || t >= end) return 0;
            if (t < arrived) return Ease((t-start)/(arrived-start));
            return t < leave ? 1 : 1-Ease((t-leave)/(end-leave));
        }
        private static float Ease(float t) => t*t*t*(t*(t*6-15)+10);
        private static float Blink(float t)
            => t < 0 || t > .22f ? 0 : t < .075f ? Ease(t/.075f) : 1-Ease((t-.075f)/.145f);

        private void PlaceFoot(int r,int side,float cycle)
        {
            var model = rigs[r].transform;
            const float supportFraction = .56f;
            float span = Mathf.Min(.62f,strideMeters*supportFraction);
            float stride, lift, pitch;
            if (cycle < supportFraction)
            {
                // 支撑期脚向后退的速度与根节点前进一致，降低脚底滑行。
                stride = span*(.5f-cycle/supportFraction);
                lift = pitch = 0;
            }
            else
            {
                float swing = (cycle-supportFraction)/(1-supportFraction);
                stride = Mathf.Lerp(-span*.5f,span*.5f,Mathf.SmoothStep(0,1,swing));
                lift = Mathf.Sin(swing*Mathf.PI)*.115f;
                pitch = -Mathf.Sin(swing*Mathf.PI)*12f;
            }
            var local = restFeet[r][side] + Vector3.forward*(stride*amount);
            var target = model.TransformPoint(local);
            var up = Vector3.up;
            float floor = GroundHeight(target,model.position.y,out up);
            target.y = Mathf.Lerp(target.y,floor+restFeet[r][side].y+lift+Mathf.Sin(Mathf.Abs(pitch)*Mathf.Deg2Rad)*.19f,amount);
            SolveLeg(r,side,target,up,pitch*amount);
        }

        private void SolveLeg(int r,int side,Vector3 target,Vector3 up,float pitch)
        {
            var model = rigs[r].transform;
            var thigh = bones[r][legs[r][side*3]];
            var shin = bones[r][legs[r][side*3+1]];
            var foot = bones[r][legs[r][side*3+2]];
            var start = thigh.position;
            float upper = Vector3.Distance(start,shin.position), lower = Vector3.Distance(shin.position,foot.position);
            var delta = target-start;
            float reach = Mathf.Clamp(delta.magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.001f);
            var direction = delta.normalized;
            target = start+direction*reach;
            float along = (upper*upper-lower*lower+reach*reach)/(2*reach);
            float bendDistance = Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            var bend = Vector3.ProjectOnPlane(model.forward,direction).normalized;
            var knee = start+direction*along+bend*bendDistance;
            thigh.rotation = Quaternion.FromToRotation(shin.position-start,knee-start)*thigh.rotation;
            shin.rotation = Quaternion.FromToRotation(foot.position-shin.position,target-shin.position)*shin.rotation;
            var forward = Vector3.ProjectOnPlane(model.forward,up);
            if (forward.sqrMagnitude > .01f)
            {
                var facing = Quaternion.LookRotation(forward.normalized,up)*Quaternion.Euler(pitch,0,0);
                if (importedSkeletons[r]) facing *= restModelRotations[r][legs[r][side*3+2]];
                foot.rotation = facing;
            }
        }

        private float GroundHeight(Vector3 point,float fallback,out Vector3 normal)
        {
            normal = Vector3.up;
            int count = Physics.RaycastNonAlloc(point+Vector3.up*.65f,Vector3.down,groundHits,1.4f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity,height = fallback;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < .65f || hit.distance >= nearest) continue;
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic) continue;
                nearest = hit.distance; height = hit.point.y; normal = hit.normal;
            }
            return height;
        }
    }
}
