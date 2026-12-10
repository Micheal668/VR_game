using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    public sealed class CrewHoop : MonoBehaviour
    {
        [SerializeField] private XRGrabInteractable ball;
        [SerializeField] private Transform rim;
        [SerializeField] private TMP_Text scoreboard;
        [SerializeField] private AudioClip basketVoice;
        public AudioClip BasketVoice => basketVoice;
        public event System.Action BasketMade;
        public void SetBasketVoice(AudioClip praise) => basketVoice = praise;
        // Rim radius minus ball radius and rim thickness.
        [SerializeField] private float scoringRadius = .18f;
        private Rigidbody body;
        private AudioSource chime;
        private Vector3 home, previous;
        private bool awaitingReturn, canScore;
        private float returnAt;

        public int Score { get; private set; }
        public XRGrabInteractable Ball => ball;
        public Transform Rim => rim;

        public void Configure(XRGrabInteractable gameBall, Transform hoop, TMP_Text display, float openingRadius = .288f)
        {
            ball = gameBall;
            rim = hoop;
            scoreboard = display;
            // 只有整个球都能穿过篮圈的中心轨迹才计分，换球尺寸时一起更新净空。
            var shell = ball.GetComponent<SphereCollider>();
            if (shell != null) scoringRadius = Mathf.Max(.01f, openingRadius - shell.radius * Mathf.Abs(shell.transform.lossyScale.x));
        }

        private void Awake()
        {
            body = ball.GetComponent<Rigidbody>();
            home = body.position;
            chime = FeedbackSounds.CreateSource(rim, "Basket Chime", 1f);
        }

        private void OnEnable() => ball.selectExited.AddListener(Release);
        private void OnDisable() => ball.selectExited.RemoveListener(Release);

        private void Release(SelectExitEventArgs args)
        {
            if (ball.isSelected) return;
            canScore = !args.isCanceled;
            awaitingReturn = true;
            returnAt = Time.time + 8f;
            previous = body.position;
        }

        private void FixedUpdate()
        {
            if (ball.isSelected) return;
            var point = body.position;
            float distanceHomeSquared = (point - home).sqrMagnitude;
            if (!awaitingReturn)
            {
                // Another prop can knock the ball off its shelf before anyone grabs it.
                if (distanceHomeSquared < .15f * .15f) return;
                awaitingReturn = true;
                returnAt = Time.time + 8f;
            }
            var center = rim.position;
            if (canScore && previous.y > center.y && point.y <= center.y)
            {
                float fraction = (previous.y - center.y) / (previous.y - point.y);
                var crossing = Vector3.Lerp(previous, point, fraction) - center;
                if (crossing.sqrMagnitude <= scoringRadius * scoringRadius)
                {
                    canScore = false;
                    Score++;
                    scoreboard.text = Score.ToString("00");
                    if (basketVoice != null) chime.PlayOneShot(basketVoice, .95f);
                    else FeedbackSounds.Play(chime, FeedbackSound.Chime, .5f);
                    BasketMade?.Invoke();
                }
            }
            previous = point;

            // Return missed shots, including balls stranded on furniture.
            if (Time.time < returnAt && point.y > -.5f && distanceHomeSquared < 36f) return;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = home;
            body.rotation = Quaternion.identity;
            ball.SetTargetPose(new Pose(home, Quaternion.identity));
            awaitingReturn = canScore = false;
        }
    }
}
