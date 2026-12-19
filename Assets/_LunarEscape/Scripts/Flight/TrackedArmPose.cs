using UnityEngine;

namespace LunarEscape
{
    // 每侧独立保存上一帧的视觉姿势。手柄仍由 XR 驱动，抓取、射线和物理工具不使用滤波值。
    internal struct TrackedArmPose
    {
        private bool hasPose;
        private float lostTime;
        private Vector3 palm;
        private Quaternion orientation;
        private Vector3 elbowBend;
        private bool hasTwist;
        private float wristTwist;
        public Vector3 ForearmUp, UpperArmUp;

        // 在 XR 原点下滤波。行走、传送或转向时不把上一帧的世界坐标拖到身后。
        public void Sample(Transform origin, bool tracked, ref Vector3 position, ref Quaternion rotation, float dt)
        {
            var next = origin.InverseTransformPoint(position);
            var aim = Quaternion.Inverse(origin.rotation) * rotation;
            if (hasPose)
            {
                if (tracked)
                {
                    // 掌心误差最多 1 mm。快速抬手时立即跟随，静止时抑制亚度级来回抖动。
                    next = Vector3.MoveTowards(next, palm, .001f);
                    float rate = Mathf.Lerp(18f, 115f, Mathf.InverseLerp(.8f, 8f, Quaternion.Angle(orientation, aim)));
                    aim = Quaternion.Slerp(orientation, aim, 1f - Mathf.Exp(-rate * dt));
                }
                else
                {
                    lostTime += dt;
                    // 单帧遮挡保持原姿势。持续丢失才收回到腕骨，防止反复弹到身侧。
                    float step = lostTime <= .08f ? 0f : dt;
                    next = Vector3.MoveTowards(palm, next, step * 3f);
                    aim = Quaternion.RotateTowards(orientation, aim, step * 420f);
                }
            }
            if (tracked) { hasPose = true; lostTime = 0f; }
            palm = next;
            orientation = aim;
            position = origin.TransformPoint(next);
            rotation = origin.rotation * aim;
        }

        // 输入和输出均为人物局部坐标。按肩到掌心求解，肘部不随手柄原地翻转画圈。
        public Quaternion Solve(Vector3 shoulderToPalm, Quaternion aim, float side, float dt, out Vector3 elbow)
        {
            const float upper = .31f, lower = .385f;
            float distance = shoulderToPalm.magnitude;
            Vector3 axis = distance > .001f ? shoulderToPalm / distance : Vector3.forward;
            var hint = new Vector3(side * .70f, -.90f, -.40f);
            var bend = StableNormal(axis, hint, ref elbowBend, dt);
            // 手收至肩边时适当缩短掌心到肘部的投影，避免除零和反向折叠。
            float along = .5f * (distance + (upper * upper - lower * lower) / Mathf.Max(.24f, distance));
            float height = Mathf.Sqrt(Mathf.Max(.035f * .035f, upper * upper - along * along));
            elbow = axis * along + bend * height;

            // 用前臂轴和肘部弯曲平面区分屈腕与旋腕，分别限幅。
            Vector3 forearm = (shoulderToPalm - elbow).normalized;
            var neutral = Quaternion.LookRotation(forearm, Vector3.Cross(axis, bend) * side);
            var relative = Quaternion.Inverse(neutral) * aim;
            var forward = relative * Vector3.forward;
            float angle = Vector3.Angle(Vector3.forward, forward);
            float roll = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(relative.z, relative.w) * Mathf.Rad2Deg);
            // 接近反向时旋转轴不再唯一。逐渐收回到中立位，跨过 ±180° 时不会左右突跳。
            float bendLimit = Mathf.Min(42f, (180f - angle) * .65f);
            var swing = Quaternion.AngleAxis(Mathf.Min(bendLimit, angle), Vector3.Cross(Vector3.forward, forward));
            float rollLimit = Mathf.Min(106f, (180f - Mathf.Abs(roll)) * 1.25f);
            float twist = Mathf.Clamp(roll, -rollLimit, rollLimit) * Mathf.InverseLerp(180f, 130f, angle);
            wristTwist = hasTwist ? Mathf.MoveTowards(wristTwist, twist, 440f * dt) : twist;
            hasTwist = true;
            return neutral * swing * Quaternion.AngleAxis(wristTwist, Vector3.forward);
        }

        // 投影长度趋近于零时保留上一次的弯曲平面。恢复时限速绕轴旋转，避免法线翻面。
        public static Vector3 StableNormal(Vector3 axis, Vector3 hint, ref Vector3 previous, float dt)
        {
            var target = Vector3.ProjectOnPlane(hint.normalized, axis);
            var normal = Vector3.ProjectOnPlane(previous, axis);
            if (normal.sqrMagnitude < .0001f)
            {
                normal = target.sqrMagnitude > .0025f ? target :
                    Vector3.ProjectOnPlane(Mathf.Abs(axis.z) < .9f ? Vector3.forward : Vector3.up, axis);
            }
            else if (target.sqrMagnitude > .0025f)
            {
                float angle = Vector3.SignedAngle(normal, target, axis);
                float step = 320f * dt * Mathf.InverseLerp(.05f, .32f, target.magnitude);
                normal = Quaternion.AngleAxis(Mathf.Clamp(angle, -step, step), axis) * normal;
            }
            previous = normal.normalized;
            return previous;
        }
    }
}
