using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace LunarEscape
{
    // 官方传送组件停用后仍会保留请求；失败和重试必须主动清理，避免重开后突然补跳。
    public sealed class MissionTeleportationProvider : TeleportationProvider
    {
        public bool CanTeleport { get; set; } = true;

        public override bool QueueTeleportRequest(TeleportRequest request)
        {
            return CanTeleport && isActiveAndEnabled && base.QueueTeleportRequest(request);
        }

        // 仅在返舱按钮触发时启用一次。保留 XR 的传送事件以纠正松手时的投掷速度。
        internal IEnumerator ReturnWithEquipment(Transform rig, Pose landing)
        {
            bool wasEnabled = enabled;
            bool arrived = false;
            Pose before = default;
            void BeginStep(LocomotionProvider _) => before = new Pose(rig.position, rig.rotation);
            void EndStep(LocomotionProvider _)
            {
                MoveEquipment(rig, before);
                arrived = true;
            }

            enabled = true;
            beforeStepLocomotion += BeginStep;
            afterStepLocomotion += EndStep;
            try
            {
                if (QueueTeleportRequest(new TeleportRequest {
                    destinationPosition = landing.position, destinationRotation = landing.rotation,
                    matchOrientation = MatchOrientation.TargetUpAndForward, requestTime = Time.time
                }))
                    for (int i = 0; i < 10 && !arrived; ++i) yield return null;
            }
            finally
            {
                beforeStepLocomotion -= BeginStep;
                afterStepLocomotion -= EndStep;
                CancelPendingTeleport();
                enabled = wasEnabled;
            }
        }

        // 物理抓取的工具不在玩家层级下。只同步玩家当前握持的刚体，不让它们穿过整座基地追赶手柄。
        private static void MoveEquipment(Transform rig, Pose before)
        {
            var turn = rig.rotation * Quaternion.Inverse(before.rotation);
            foreach (var hand in rig.GetComponentsInChildren<XRBaseInteractor>())
            foreach (var item in hand.interactablesSelected)
            {
                if (item is not XRGrabInteractable grab || !ReferenceEquals(grab.firstInteractorSelecting, hand)
                    || grab.transform.IsChildOf(rig) || !grab.TryGetComponent<Rigidbody>(out var body)) continue;
                var pose = grab.GetTargetPose();
                pose.position = rig.position + turn * (pose.position - before.position);
                pose.rotation = turn * pose.rotation;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.position = pose.position;
                body.rotation = pose.rotation;
                grab.transform.SetPositionAndRotation(pose.position, pose.rotation);
                grab.SetTargetPose(pose);
            }
        }

        public void CancelPendingTeleport()
        {
            validRequest = false;
            if (isLocomotionActive) TryEndLocomotion();
        }

        protected override void OnDisable()
        {
            CancelPendingTeleport();
            base.OnDisable();
        }
    }
}
