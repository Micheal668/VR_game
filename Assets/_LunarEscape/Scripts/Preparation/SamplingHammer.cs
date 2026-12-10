using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    public sealed class SamplingHammer : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private LunarFieldScience science;
        private XRGrabInteractable grip;
        private Collider face;
        private Vector3 previous;
        private bool held;
        public Transform Head => head;
        public bool IsHeld => grip != null && grip.firstInteractorSelecting != null && grip.firstInteractorSelecting is not UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor;
        public void Configure(Transform tip, LunarFieldScience owner) { head = tip; science = owner; }
        private void Awake() { grip = GetComponent<XRGrabInteractable>(); face = head.GetComponent<Collider>(); }
        private void OnEnable() { grip.activated.AddListener(Tap); }
        private void OnDisable() { grip.activated.RemoveListener(Tap); held = false; }
        // 手持摆动时检测锤头轨迹。模拟器也可在岩石表面按扳机轻敲。
        private void Tap(ActivateEventArgs _) { if (grip.isSelected) science.Strike(head.position, head.position); }
        private void OnCollisionEnter(Collision collision)
        {
            if (!grip.isSelected || collision.relativeVelocity.sqrMagnitude < .35f * .35f) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.thisCollider == face && science.StrikeDeposit(contact.otherCollider)) break;
            }
        }
        private void FixedUpdate()
        {
            if (!grip.isSelected) { held = false; return; }
            var now = head.position;
            float step = Vector3.Distance(previous, now);
            if (held && step > Time.fixedDeltaTime * .35f && step < .45f) science.Strike(previous, now);
            held = true; previous = now;
        }
    }
}
