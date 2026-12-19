using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    // 救援锤只认手持锤头从走廊向门的行程。放在门上、空按键或扔出去不会连续破门。
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public sealed class RescueHammer : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private Vector3 restPosition;
        [SerializeField] private Quaternion restRotation;
        private StationExpansionMission incident;
        private XRGrabInteractable grab;
        private Rigidbody body;
        private Vector3 previous;
        private bool sampling, armed;
        private float nextStrike;
        public Transform Head => head;
        public bool IsHeld => grab != null && grab.firstInteractorSelecting != null && grab.firstInteractorSelecting is not XRSocketInteractor;

        public void Configure(Transform strikingHead)
        {
            head = strikingHead;
            restPosition = transform.localPosition;
            restRotation = transform.localRotation;
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
            incident = FindAnyObjectByType<StationExpansionMission>();
        }

        private void OnEnable() => grab.activated.AddListener(Tap);
        private void OnDisable()
        {
            grab.activated.RemoveListener(Tap);
            sampling = armed = false;
        }

        public void ReturnToRack()
        {
            if (grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            body.position = transform.parent.TransformPoint(restPosition);
            body.rotation = transform.parent.rotation * restRotation;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            sampling = armed = false;
            nextStrike = 0;
        }

        // 模拟器也可用扳机敲击，但仍须将锤头贴到门上并在每击后收回。
        private void Tap(ActivateEventArgs _) => Impact(head.position);

        private void OnCollisionEnter(Collision collision)
        {
            if (!armed || !IsHeld || incident == null || !incident.CanStrike ||
                Mathf.Abs(Vector3.Dot(collision.relativeVelocity, incident.BedroomDoor.forward)) < .42f) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.thisCollider.transform.IsChildOf(head) && contact.otherCollider.transform == incident.BedroomDoor)
                { Impact(contact.point); return; }
            }
        }

        private void FixedUpdate()
        {
            if (incident == null || !IsHeld || !incident.CanStrike) { sampling = armed = false; return; }
            var door = incident.BedroomDoor;
            Vector3 current = door.InverseTransformPoint(head.position);
            if (current.z < -.38f) armed = true;
            if (sampling && armed && previous.z < -.215f && current.z >= -.215f)
            {
                Vector3 travel = current - previous;
                if (travel.z > .42f * Time.fixedDeltaTime && travel.sqrMagnitude < .45f * .45f)
                    Impact(door.TransformPoint(Vector3.Lerp(previous, current, (-.215f - previous.z) / travel.z)));
            }
            sampling = true;
            previous = current;
        }

        private void Impact(Vector3 contact)
        {
            if (!armed || !IsHeld || incident == null || Time.time < nextStrike || !incident.StrikeDoor(this, contact)) return;
            armed = false;
            nextStrike = Time.time + .23f;
            HandHaptics.Pulse(HandHaptics.FromGrab(grab), incident.DoorUnlocked ? .9f : .58f, .08f);
        }
    }
}
