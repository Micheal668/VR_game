using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;

namespace LunarEscape
{
    public sealed class ArtemisViewRig : MonoBehaviour
    {
        [SerializeField] private Transform trackingSpace;
        [SerializeField] private Camera eye;
        private XRHMD reference;
        private bool calibrated, trackedLastFrame, recenterRequested, seatedView;
        private Quaternion trackingRotation = Quaternion.identity;
        private Image curtain;
        private Color sceneFade;
        private bool introPositionLimited, allowLean;
        private Vector3 trackingOrigin;
        private float desktopYaw, desktopPitch;
        public Camera Eye => eye;
        public bool HasHeadset => reference != null;
        public float HeadBoundaryFade { get; private set; }

        private void OnEnable() => Application.onBeforeRender += BeforeRender;
        private void OnDisable()
        {
            Application.onBeforeRender -= BeforeRender;

        }

        public void Configure(Transform tracking, Camera camera)
        {
            trackingSpace = tracking;
            eye = camera;
        }

        public void Follow(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            RefreshTracking();
        }

        public void SetSeatedView(bool seated)
        {
            // 从外景进入座舱时消除现实房间内积累的位移，转头角度仍然保留。
            if (seated && !seatedView) recenterRequested = true;
            seatedView = seated;
        }

        public void SetIntroPositionLimit(bool enabled, bool seated)
        { introPositionLimited = enabled; allowLean = seated; }

        public void ResetDesktopLook() => desktopYaw = desktopPitch = 0;

        // 未连接头显时，键鼠也可以环顾座舱。此处没有角色位移输入。
        public void ReadDesktopLook()
        {
            if (!introPositionLimited || InputSystem.GetDevice<XRHMD>() is { } hmd && hmd.isTracked.isPressed) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            Vector2 delta = Vector2.zero;
            if (mouse != null && mouse.rightButton.isPressed) delta = mouse.delta.ReadValue() * .13f;
            if (keyboard != null)
                delta += new Vector2((keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0),
                    (keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.downArrowKey.isPressed ? 1 : 0)) * (90f * Time.unscaledDeltaTime);
            desktopYaw = Mathf.Repeat(desktopYaw + delta.x + 180, 360) - 180;
            desktopPitch = Mathf.Clamp(desktopPitch - delta.y, -80, 80);
        }

        public void SetSceneFade(Image overlay, Color color)
        {
            curtain = overlay;
            sceneFade = color;
            RefreshFade();
        }

        // TrackedPoseDriver 会在渲染前再次更新相机，必须使用这个最终姿态检查座舱边界。
        [BeforeRenderOrder(10000)]
        private void BeforeRender() => RefreshTracking();

        private void RefreshTracking()
        {
            if (trackingSpace == null || eye == null) return;
            var headset = InputSystem.GetDevice<XRHMD>();
            if (headset != reference)
            {
                reference = headset;
                calibrated = trackedLastFrame = false;
                recenterRequested = true;
                if (headset == null)
                {
                    trackingSpace.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    eye.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                }
            }
            bool tracked = headset != null && headset.added && headset.isTracked.isPressed
                && (headset.trackingState.ReadValue() & 3) == 3;
            if (tracked && (!calibrated || !trackedLastFrame || recenterRequested))
            {
                if (!calibrated)
                {
                    var forward = Vector3.ProjectOnPlane(headset.centerEyeRotation.ReadValue() * Vector3.forward, Vector3.up);
                    trackingRotation = forward.sqrMagnitude > .001f
                        ? Quaternion.Inverse(Quaternion.LookRotation(forward)) : Quaternion.identity;
                }
                // 必须同时有有效位置和旋转，不能把设备初始化期间的零位置当成房间原点。
                trackingOrigin = headset.centerEyePosition.ReadValue();
                trackingSpace.SetLocalPositionAndRotation(-(trackingRotation * trackingOrigin), trackingRotation);
                calibrated = true;
                recenterRequested = false;
            }
            trackedLastFrame = tracked;
            HeadBoundaryFade = 0;
            if (introPositionLimited)
            {
                if (tracked)
                {
                    var delta = trackingRotation * (eye.transform.localPosition - trackingOrigin);
                    var lean = allowLean ? Vector3.ClampMagnitude(delta, .10f) : Vector3.zero;
                    trackingSpace.SetLocalPositionAndRotation(lean - trackingRotation * eye.transform.localPosition, trackingRotation);
                }
                else
                {
                    trackingSpace.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    eye.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(desktopPitch, desktopYaw, 0));
                    if (headset != null && (calibrated || headset.isTracked.isPressed)) HeadBoundaryFade = 1;
                }
            }
            else if (seatedView && headset != null)
            {
                if (!tracked) HeadBoundaryFade = 1;
                else
                {
                    // 保留自然探头和蹲伏；靠近相邻乘员、座椅及胸甲前渐隐，越界后完全遮挡。
                    // 不修改相机局部追踪姿态，不把实体头显钉在座椅上。
                    var p = transform.InverseTransformPoint(eye.transform.position);
                    float edge = Mathf.Max(Mathf.InverseLerp(.28f, .40f, Mathf.Abs(p.x)),
                        Mathf.InverseLerp(.24f, .36f, Mathf.Abs(p.y)), Mathf.InverseLerp(.30f, .44f, Mathf.Abs(p.z)));
                    HeadBoundaryFade = Mathf.SmoothStep(0, 1, edge);
                }
            }
            RefreshFade();
        }

        private void RefreshFade()
        {
            if (curtain == null) return;
            var color = Color.Lerp(sceneFade, Color.black, HeadBoundaryFade);
            color.a = Mathf.Max(sceneFade.a, HeadBoundaryFade);
            curtain.color = color;
        }
    }
}
