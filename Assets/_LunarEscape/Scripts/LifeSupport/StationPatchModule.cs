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
        public StationPatchPuzzle Puzzle => puzzle;
        public int Identity => identity;
        public void Configure(StationPatchPuzzle owner, int id, Transform anchor, LineRenderer wire)
        { puzzle = owner; identity = id; cableAnchor = anchor; cable = wire; }
        private void Awake() => grab = GetComponent<XRGrabInteractable>();
        private void OnEnable() => grab.selectExited.AddListener(Released);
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
            cable.positionCount = 17;
            var a = cableAnchor.position; var b = transform.position;
            for (int i = 0; i < 17; i++)
            {
                float t = i / 16f;
                cable.SetPosition(i, Vector3.Lerp(a, b, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * .2f));
            }
        }
    }
}
