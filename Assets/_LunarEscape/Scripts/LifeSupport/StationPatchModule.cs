using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    [RequireComponent(typeof(XRGrabInteractable), typeof(ReturnFallenTool))]
    public sealed class StationPatchModule : MonoBehaviour
    {
        [SerializeField] private StationPatchPuzzle puzzle;
        [SerializeField] private int identity;
        [SerializeField] private Transform cableAnchor;
        [SerializeField] private LineRenderer cable;
        private XRGrabInteractable grab;
        private int released = -1;
        private Vector3 previousEnd;
        private Quaternion previousRotation;
        private bool hasCurve;
        public StationPatchPuzzle Puzzle => puzzle;
        public int Identity => identity;
        public void Configure(StationPatchPuzzle owner, int id, Transform anchor, LineRenderer wire)
        { puzzle = owner; identity = id; cableAnchor = anchor; cable = wire; }
        private void Awake() => grab = GetComponent<XRGrabInteractable>();
        private void OnEnable()
        {
            hasCurve = false;
            grab.selectExited.AddListener(Released);
        }
        private void OnDisable()
        {
            grab.selectExited.RemoveListener(Released);
            released = -1;
        }
        private void Released(SelectExitEventArgs args)
        {
            // 手放开后先让 XRI 完成物理插接。插槽交接或整局重置不触发二次归位。
            if (args.interactorObject is not XRSocketInteractor && !puzzle.IsResetting)
                released = Time.frameCount;
        }
        private void Settle()
        {
            if (released < 0) return;
            if (grab.isSelected || puzzle.IsResetting) { released = -1; return; }
            if (Time.frameCount <= released + 1) return;
            released = -1;
            XRSocketInteractor nearest = null;
            float best = .215f * .215f;
            if (puzzle.Active)
                foreach (var port in puzzle.Sockets)
                {
                    var socket = port.Socket;
                    if (!socket.isActiveAndEnabled || !socket.socketActive || socket.hasSelection) continue;
                    float d = (socket.attachTransform.position - transform.position).sqrMagnitude;
                    if (d < best) { best = d; nearest = socket; }
                }
            if (nearest != null && grab.interactionManager.IsSelectPossible(nearest, grab))
            {
                var target = nearest.attachTransform;
                var body = GetComponent<Rigidbody>();
                body.position = target.position;
                body.rotation = target.rotation;
                transform.SetPositionAndRotation(body.position, body.rotation);
                Physics.SyncTransforms();
                grab.interactionManager.SelectEnter((IXRSelectInteractor)nearest, (IXRSelectInteractable)grab);
                if (nearest.IsSelecting(grab)) return;
            }
            GetComponent<ReturnFallenTool>().ResetToStart();
        }
        private void LateUpdate()
        {
            Settle();
            if (cable == null || cableAnchor == null) return;
            if (!hasCurve || transform.position != previousEnd || transform.rotation != previousRotation)
                RefreshCable();
        }

        // 线缆的两端固定在出线套和插头尾部。移动插头时弯曲，拉直后余量随之减小。
        public void RefreshCable()
        {
            if (cable == null || cableAnchor == null) return;
            previousEnd = transform.position;
            previousRotation = transform.rotation;
            hasCurve = true;
            const int segments = 24;
            var a = cableAnchor.position;
            var b = transform.TransformPoint(new Vector3(0, -.099f, .013f));
            float span = Vector3.Distance(a, b);
            float slack = Mathf.Lerp(.38f, .09f, Mathf.InverseLerp(.25f, 1.65f, span));
            var forward = cableAnchor.forward;
            var outward = cableAnchor.right * ((identity - 1) * .095f);
            var c = a + forward * .22f + outward - Vector3.up * slack;
            var d = b - transform.up * (slack + .12f) + forward * (.11f + identity * .04f) + outward;
            cable.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float s = 1 - t;
                cable.SetPosition(i, (s*s*s)*a + (3*s*s*t)*c + (3*s*t*t)*d + (t*t*t)*b);
            }
        }
    }
}
