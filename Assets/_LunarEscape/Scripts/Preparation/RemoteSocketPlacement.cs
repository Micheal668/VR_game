using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    // 空手指向远处物品，按住扳机抓取，松开时放置。侧握拿起的物品仍用扳机确认放置。
    [RequireComponent(typeof(XRBaseInputInteractor))]
    public sealed class RemoteSocketPlacement : MonoBehaviour, IXRSelectFilter, IXRInputButtonReader
    {
        [SerializeField] private LineRenderer guide;
        [SerializeField] private TMP_Text hint;
        [SerializeField] private float maxDistance = 4.5f;
        private XRBaseInputInteractor hand;
        private XRSocketInteractor[] sockets;
        private bool pressed, placing;
        private XRGrabInteractable remote;
        private int requestedFrame;
        private bool restoreActivate;
        public bool CarryingByTrigger => remote != null;
        private XRGrabInteractable transferring;
        private XRSocketInteractor destination;
        private bool originalThrow;
        private bool hasSurface;
        private RaycastHit surface;
        private readonly List<IXRSelectFilter> filters = new();
        public XRSocketInteractor Target { get; private set; }
        public bool IsPlacing => placing;
        internal Material GuideMaterial => guide != null ? guide.sharedMaterial : null;
        public bool HasSurfaceTarget => hasSurface;
        public bool canProcess => isActiveAndEnabled;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable item)
        {
            if (placing) return interactor == (IXRSelectInteractor)destination;
            return remote == null || item == (IXRSelectInteractable)remote;
        }
        public void Configure(LineRenderer line, TMP_Text text) { guide = line; hint = text; }
        private void Awake() { hand = GetComponent<XRBaseInputInteractor>(); if(hint!=null) hint.gameObject.SetActive(false); }
        private void Start() => sockets = FindObjectsByType<XRSocketInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        private Transform Aim => hand is NearFarInteractor near && near.farInteractionCaster != null ? near.farInteractionCaster.castOrigin
            : hand is XRRayInteractor ray && ray.rayOriginTransform != null ? ray.rayOriginTransform : hand.transform;
        private bool Portable(XRGrabInteractable item) => item != null && (item == remote || item.GetComponent<CargoItem>() != null
            || item.GetComponent<CoreSample>() != null || item.GetComponent<AirlockFuse>() != null
            || item.GetComponent<StationPatchModule>() != null || item.GetComponent<TriggerTool>() != null);

        // 仅本次远抓临时接管 Select。仍由 XRI 检查交互层、目标过滤、插槽移交和刚体碰撞。
        bool IXRInputButtonReader.ReadIsPerformed() => CarryingByTrigger;
        bool IXRInputButtonReader.ReadWasPerformedThisFrame() => CarryingByTrigger && !hand.hasSelection;
        bool IXRInputButtonReader.ReadWasCompletedThisFrame() => !CarryingByTrigger;
        float IXRInputValueReader<float>.ReadValue() => CarryingByTrigger ? 1f : 0f;
        bool IXRInputValueReader<float>.TryReadValue(out float value)
        { value = CarryingByTrigger ? 1f : 0f; return true; }

        private void BeginRemoteGrab()
        {
            if (hand.hasSelection || hand.selectInput.bypass != null || hand.selectInput.ReadIsPerformed()
                || hand.interactablesHovered.Count == 0 || hand.interactablesHovered[0] is not XRGrabInteractable item
                || item.isSelected && item.firstInteractorSelecting is not XRSocketInteractor) return;
            var delta = item.transform.position - Aim.position;
            if (delta.magnitude < .25f || delta.magnitude > maxDistance || Vector3.Dot(Aim.forward, delta) <= 0 ||
                !hand.interactionManager.IsSelectPossible(hand, item)) return;
            if (hand is NearFarInteractor near && near.TryGetCurrentUIRaycastResult(out var ui) && ui.distance < delta.magnitude) return;
            if (hand is XRRayInteractor ray && ray.TryGetCurrentUIRaycastResult(out var hit) && hit.distance < delta.magnitude) return;
            foreach (var obstacle in Physics.RaycastAll(Aim.position, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!obstacle.collider.transform.IsChildOf(item.transform) && !obstacle.collider.transform.IsChildOf(hand.transform.root)) return;
            remote = item;
            requestedFrame = Time.frameCount;
            restoreActivate = hand.allowActivate;
            hand.allowActivate = false;
            hand.selectFilters.Add(this);
            hand.selectInput.bypass = this;
        }

        private void EndRemoteGrab()
        {
            if (hand == null || hand.selectInput.bypass != (IXRInputButtonReader)this) return;
            // StateChange 只有收到松开边沿才会结束。侧握从未按下，放空时需显式释放这只手。
            if (!placing && remote != null && hand.IsSelecting(remote) && hand.interactionManager != null)
                hand.interactionManager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)remote);
            hand.selectInput.bypass = null;
            hand.allowActivate = restoreActivate;
            hand.selectFilters.Remove(this);
            remote = null;
        }
        public bool Accepts(XRSocketInteractor socket, XRGrabInteractable item)
        {
            if (!Portable(item) || socket == null || socket is CargoRetrievalSocket || !socket.isActiveAndEnabled || !socket.socketActive || socket.hasSelection
                || (socket.interactionLayers.value & item.interactionLayers.value) == 0) return false;
            if (item.TryGetComponent<TriggerTool>(out var tool) &&
                (!socket.TryGetComponent<ToolHolster>(out var holster) || holster.Tool != tool)) return false;
            if (item.TryGetComponent<StationPatchModule>(out _) && !socket.TryGetComponent<StationPatchSocket>(out _)) return false;
            socket.selectFilters.GetAll(filters);
            foreach (var filter in filters) if (filter.canProcess && !filter.Process(socket, item)) return false;
            item.selectFilters.GetAll(filters);
            foreach (var filter in filters) if (filter.canProcess && !filter.Process(socket, item)) return false;
            return true;
        }
        public bool HasClearPath(XRSocketInteractor socket, XRGrabInteractable item)
        {
            Vector3 start = Aim.position, end = socket.attachTransform != null ? socket.attachTransform.position : socket.transform.position;
            float distance = Vector3.Distance(start, end);
            if (distance > maxDistance || distance < .08f) return false;
            foreach (var hit in Physics.RaycastAll(start, (end - start).normalized, Mathf.Max(0, distance - .10f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(item.transform) || hit.transform.IsChildOf(hand.transform.root)
                    || hit.transform.IsChildOf(socket.transform)) continue;
                return false;
            }
            return true;
        }
        public bool HasPlacementTarget(XRGrabInteractable item)
        {
            Target = null; hasSurface = false;
            if (placing || !Portable(item) || sockets == null) return false;
            {
                float best = float.PositiveInfinity;
                foreach (var socket in sockets)
                {
                    if (!Accepts(socket, item)) continue;
                    Vector3 point = socket.attachTransform != null ? socket.attachTransform.position : socket.transform.position;
                    Vector3 delta = point - Aim.position;
                    float ahead = Vector3.Dot(Aim.forward, delta);
                    float error = Vector3.Cross(Aim.forward, delta).magnitude;
                    if (ahead <= .08f || ahead > maxDistance || error > Mathf.Min(.22f, .09f + ahead * .035f) || !HasClearPath(socket, item)) continue;
                    float score = error + ahead * .002f;
                    if (score < best) { best = score; Target = socket; }
                }
            }
            hasSurface = Target == null && !item.TryGetComponent<StationPatchModule>(out _)
                && (CarryingByTrigger || !item.TryGetComponent<TriggerTool>(out _)) && TrySurface(item, out surface);
            return Target != null || hasSurface;
        }
        private bool TrySurface(XRGrabInteractable item, out RaycastHit result)
        {
            result = default;
            var hits = Physics.RaycastAll(Aim.position, Aim.forward, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(item.transform) || hit.transform.IsChildOf(hand.transform.root)) continue;
                if (hit.distance < .25f || hit.normal.y < .70f || hit.rigidbody != null) return false;
                result = hit; return true;
            }
            return false;
        }
        private void Update()
        {
            var item = hand.firstInteractableSelected as XRGrabInteractable;
            bool trigger = hand.activateInput.ReadValue() > (pressed ? .35f : .55f) || hand.activateInput.ReadIsPerformed();
            if (!placing && !pressed && trigger && !hand.hasSelection) BeginRemoteGrab();
            bool carrying = CarryingByTrigger;
            bool available = HasPlacementTarget(item);
            bool confirm = carrying ? !trigger && pressed && item == remote : trigger && !pressed;
            if (confirm && available)
            {
                if (Target != null) TryPlace(Target);
                else StartCoroutine(PlaceOnSurface(item, surface));
            }
            if (hand.selectInput.bypass == (IXRInputButtonReader)this &&
                (!trigger || !carrying || (Time.frameCount > requestedFrame && item != remote))) EndRemoteGrab();
            pressed = trigger;
            if (guide != null)
            {
                guide.enabled = available && !placing;
                if (guide.enabled) { guide.positionCount = 2; guide.SetPosition(0, Aim.position); guide.SetPosition(1, Target != null ? Target.attachTransform.position : surface.point); }
            }
        }
        public bool TryPlace(XRSocketInteractor socket)
        {
            var item = hand.firstInteractableSelected as XRGrabInteractable;
            if (placing || !Accepts(socket, item) || !HasClearPath(socket, item)) return false;
            StartCoroutine(Place(socket, item)); return true;
        }
        private IEnumerator Place(XRSocketInteractor socket, XRGrabInteractable item)
        {
            placing = true;
            transferring = item; destination = socket; originalThrow = item.throwOnDetach;
            item.throwOnDetach = false; item.selectFilters.Add(this);
            // 取消握持不会被腰包误认为主动收纳；等 XRI 完成本帧释放后再对接。
            hand.interactionManager.CancelInteractableSelection((IXRSelectInteractable)item);
            yield return null;
            if (item != null && Accepts(socket, item))
            {
                var attach = item.GetAttachTransform(socket);
                Quaternion rotation = socket.attachTransform.rotation * Quaternion.Inverse(Quaternion.Inverse(item.transform.rotation) * attach.rotation);
                Vector3 offset = Quaternion.Inverse(item.transform.rotation) * (attach.position - item.transform.position);
                Vector3 position = socket.attachTransform.position - rotation * offset;
                item.transform.SetPositionAndRotation(position, rotation);
                var body = item.GetComponent<Rigidbody>(); body.position = position; body.rotation = rotation;
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                Physics.SyncTransforms();
                socket.interactionManager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)item);
                HandHaptics.Pulse(HandHaptics.FromInteractor(hand), .45f, .08f);
            }
            if (item != null) { item.throwOnDetach = originalThrow; item.selectFilters.Remove(this); }
            transferring = null; destination = null;
            placing = false;
        }
        private IEnumerator PlaceOnSurface(XRGrabInteractable item, RaycastHit hit)
        {
            placing = true; transferring = item; destination = null; originalThrow = item.throwOnDetach;
            item.throwOnDetach = false; item.selectFilters.Add(this);
            hand.interactionManager.CancelInteractableSelection((IXRSelectInteractable)item);
            yield return null;
            if (item != null && hit.collider != null && hit.collider.enabled)
            {
                item.transform.rotation = Quaternion.Euler(0, Aim.eulerAngles.y + 180, 0);
                var renderers = item.GetComponentsInChildren<MeshRenderer>().Where(r => r.GetComponent<TMP_Text>() == null).ToArray();
                var bounds = renderers.Length > 0 ? renderers[0].bounds : item.GetComponent<Collider>().bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                var position = item.transform.position + hit.point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) + Vector3.up * .015f;
                item.transform.position = position;
                var body = item.GetComponent<Rigidbody>(); body.position = position; body.rotation = item.transform.rotation;
                if (!body.isKinematic) item.SetTargetPose(new Pose(position, item.transform.rotation));
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                Physics.SyncTransforms(); HandHaptics.Pulse(HandHaptics.FromInteractor(hand), .35f, .06f);
            }
            if (item != null) { item.throwOnDetach = originalThrow; item.selectFilters.Remove(this); }
            transferring = null; placing = false;
        }
        private void OnDisable()
        {
            EndRemoteGrab();
            pressed = false;
            StopAllCoroutines();
            if (guide != null) guide.enabled = false;
            if (hint != null) hint.gameObject.SetActive(false);
            if (transferring != null) { transferring.throwOnDetach = originalThrow; transferring.selectFilters.Remove(this); }
            transferring = null; destination = null; placing = false;
            Target = null;
        }
    }
}
