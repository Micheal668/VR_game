using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;

namespace LunarEscape
{
    // One hinge can serve a fridge door or a fold-up vacuum toilet seat.
    public sealed class HabitatAppliance : MonoBehaviour
    {
        [SerializeField] Transform hinge;
        [SerializeField] XRSimpleInteractable handle;
        [SerializeField] Vector3 openAngles;
        [SerializeField] Quaternion closed;
        public bool IsOpen { get; private set; }
        public Transform Hinge => hinge;
        public XRSimpleInteractable Handle => handle;
        public void Configure(Transform pivot, XRSimpleInteractable grip, Vector3 angles)
        {
            Unbind();
            hinge = pivot; handle = grip; openAngles = angles; closed = pivot.localRotation;
            if (isActiveAndEnabled) Bind();
        }
        void Bind() { if (handle != null) handle.selectEntered.AddListener(Select); }
        void Unbind() { if (handle != null) handle.selectEntered.RemoveListener(Select); }
        void OnEnable() => Bind();
        void OnDisable() => Unbind();
        void Select(SelectEnterEventArgs _) => Toggle();
        public void Toggle() => IsOpen = !IsOpen;
        void Update()
        {
            if (hinge != null) hinge.localRotation = Quaternion.RotateTowards(hinge.localRotation,
                IsOpen ? closed * Quaternion.Euler(openAngles) : closed, 132f * Time.deltaTime);
        }
    }
}
