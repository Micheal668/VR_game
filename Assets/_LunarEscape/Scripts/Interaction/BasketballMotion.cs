using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 普通手高的月球落球速度低于项目统一的弹跳阈值；只为篮球补回被阈值吞掉的弹性。
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider), typeof(XRGrabInteractable))]
    public sealed class BasketballMotion : MonoBehaviour
    {
        private Rigidbody body;
        private SphereCollider shell;
        private XRGrabInteractable grab;
        private AudioSource sound;
        private AudioClip bounce;
        private bool ownsBounce;
        private float nextSound;
        private Vector3 incomingVelocity;
        public float LastImpactSpeed { get; private set; }
        public int CorrectedBounceCount { get; private set; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            shell = GetComponent<SphereCollider>();
            grab = GetComponent<XRGrabInteractable>();
            sound = FeedbackSounds.CreateSource(transform, "Basketball bounce", 1);
            sound.maxDistance = 8;
            bounce = Resources.Load<AudioClip>("SoundOverrides/BasketballBounce");
            ownsBounce = bounce == null;
            if (ownsBounce) bounce = MakeBounce();
            nextSound = Time.time + .4f;
        }

        private void FixedUpdate() => incomingVelocity = body.linearVelocity;

        private void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            var normal = collision.GetContact(0).normal;
            // 回调发生在求解之后；用进入物理步前的速度判断是否真正朝墙面运动。
            var surfaceVelocity = collision.rigidbody != null
                ? collision.rigidbody.GetPointVelocity(collision.GetContact(0).point) : Vector3.zero;
            float impact = Mathf.Max(0, -Vector3.Dot(incomingVelocity - surfaceVelocity, normal));
            LastImpactSpeed = impact;
            if (!grab.isSelected && (collision.rigidbody == null || collision.rigidbody.isKinematic)
                && impact > .22f && impact < Physics.bounceThreshold && shell.sharedMaterial != null)
            {
                float outgoing = Vector3.Dot(body.linearVelocity, normal);
                float target = impact * shell.sharedMaterial.bounciness;
                // 已经由求解器反弹的碰撞不重复加速；极慢的接触自然停稳。
                if (outgoing < target * .5f)
                {
                    body.linearVelocity += normal * (target - outgoing);
                    CorrectedBounceCount++;
                }
            }
            if (impact < .22f || Time.time < nextSound) return;
            nextSound = Time.time + .08f;
            sound.pitch = Mathf.Lerp(.88f, 1.05f, Mathf.Clamp01(impact / 3));
            sound.PlayOneShot(bounce, Mathf.Clamp(impact * .2f, .08f, .60f));
        }

        private static AudioClip MakeBounce()
        {
            const int rate = 22050, count = 5512;
            var samples = new float[count];
            var noise = new System.Random(917);
            float phase = 0;
            for (int i = 0; i < count; i++)
            {
                float time = (float)i / rate;
                phase += Mathf.PI * 2 * Mathf.Lerp(145, 78, Mathf.Clamp01(time * 12)) / rate;
                float thud = Mathf.Sin(phase) * Mathf.Exp(-time * 29);
                float contact = ((float)noise.NextDouble() * 2 - 1) * Mathf.Exp(-time * 140);
                samples[i] = (thud * .7f + contact * .20f) * Mathf.Min(1, time * 2000);
            }
            var clip = AudioClip.Create("Leather basketball impact", count, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy() { if (ownsBounce && bounce != null) Destroy(bounce); }
    }
}
