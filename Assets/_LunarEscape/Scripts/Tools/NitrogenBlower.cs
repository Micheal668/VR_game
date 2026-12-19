using UnityEngine;

namespace LunarEscape
{
    // 压缩氮气除尘枪：扳机越深，气流越强、越远、越宽，吹尘越快，但耗气也越快。
    // 扳机松开后，将喷嘴靠近室外接口补气，也可放回气闸工具架。
    public sealed class NitrogenBlower : TriggerTool
    {
        [SerializeField] private ParticleSystem jet;
        [SerializeField] private ParticleSystem dustPuff;
        [Tooltip("气瓶读数（世界空间小字）。")]
        [SerializeField] private TMPro.TMP_Text gauge;
        public const float FullTankSeconds = 15f;
        [SerializeField, Min(0f)] private float refillPerSecond = 0.25f;
        [SerializeField, Min(0.1f)] private float maxRange = 1.8f;
        [SerializeField, Range(1f, 30f)] private float maxConeDegrees = 12f;
        [SerializeField, Min(0f)] private float cleanRate = 2.6f;
        [SerializeField, Range(1, 16)] private int raysPerFrame = 7;
        private bool emptyWarned;

        [SerializeField] private Renderer[] chargeBars;
        [SerializeField] private ToolHolster rack;
        [SerializeField] private Transform fieldPort;
        [SerializeField] private CockpitLamp fieldLamp, rackLamp;
        [SerializeField] private TMPro.TMP_Text fieldDisplay, rackDisplay;
        private LocalizationService language;
        public Transform FieldPort => fieldPort;
        public bool Refilling { get; private set; }
        public void ConfigureDisplay(Renderer[] bars, ToolHolster socket, Transform port,
            CockpitLamp pumpLight, CockpitLamp dockLight, TMPro.TMP_Text pumpText, TMPro.TMP_Text dockText)
        {
            chargeBars = bars; rack = socket; fieldPort = port; fieldLamp = pumpLight; rackLamp = dockLight;
            fieldDisplay = pumpText; rackDisplay = dockText;
        }
        public float Tank { get; private set; } = 1f;
        public bool Docked => rack != null && grab != null && rack.Socket.IsSelecting(grab);
        public float Range => Mathf.Lerp(0.45f, maxRange, Trigger);
        public event System.Action Emptied;
        protected override bool CanWork => Tank > 0f;
        protected override FeedbackSound LoopSound => FeedbackSound.ThrusterLoop;

        public void Configure(Transform nozzle, ParticleSystem gas, ParticleSystem puff, TMPro.TMP_Text tankGauge)
        { muzzle = nozzle; jet = gas; dustPuff = puff; gauge = tankGauge; }

        protected override void Awake()
        {
            base.Awake();
            language = FindAnyObjectByType<LocalizationService>();
        }

        protected override void Update()
        {
            base.Update();
            bool atPump = IsHeld && Trigger <= 0f && fieldPort != null && fieldPort.gameObject.activeInHierarchy
                && (Muzzle.position - fieldPort.position).sqrMagnitude <= .26f * .26f;
            bool atRack = Docked;
            Refilling = (atRack || atPump) && Tank < 1;
            if (Refilling)
            {
                Tank = Mathf.Min(1f, Tank + refillPerSecond * Time.deltaTime);
                if (Tank >= 1)
                {
                    Refilling = false;
                    FeedbackSounds.Play(oneShot, FeedbackSound.Click, .7f);
                    HandHaptics.Pulse(HoldingHand, .4f, .12f);
                }
            }
            Display(atPump, fieldLamp, fieldDisplay, "guide.nitrogen.port");
            Display(atRack, rackLamp, rackDisplay, "guide.nitrogen.rack");
            if (Tank > 0.05f) emptyWarned = false;
            if(chargeBars!=null) for(int i=0;i<chargeBars.Length;i++) chargeBars[i].enabled=Tank>(float)i/chargeBars.Length;
            if (gauge != null) gauge.text = "N2 " + Mathf.RoundToInt(Tank * 100f) + "%";
        }

        private void Display(bool connected, CockpitLamp lamp, TMPro.TMP_Text text, string idle)
        {
            if (lamp == null || text == null) return;
            lamp.State = !connected ? LampState.Next : Refilling ? LampState.Busy : LampState.Done;
            text.text = connected ? "N2   " + Mathf.FloorToInt(Tank * 100f) + "%" : language.Format(idle);
        }

        protected override float Work(float power, float deltaTime)
        {
            var emission = jet != null ? jet.emission : default;
            if (jet != null)
            {
                emission.rateOverTime = power * 260f;
                var main = jet.main;
                main.startSpeed = Mathf.Lerp(1.2f, 5.5f, power);
                var shape = jet.shape;
                shape.angle = Mathf.Lerp(3f, maxConeDegrees, power);
            }
            if (power <= 0f) return 0f;
            float sprayTime = Mathf.Min(deltaTime, Tank * FullTankSeconds / power);
            Tank = Mathf.Max(0f, Tank - power * deltaTime / FullTankSeconds);
            if (Tank <= 0f && !emptyWarned)
            {
                emptyWarned = true;
                FeedbackSounds.Play(oneShot, FeedbackSound.Deny, 0.7f);
                Emptied?.Invoke();
            }
            BlowDust(power, sprayTime);
            return power;
        }

        // 在喷射锥内随机打几条射线：近处、正对喷口的位置吹得最狠。
        private void BlowDust(float power, float deltaTime)
        {
            var nozzle = Muzzle;
            float range = Range, cone = Mathf.Lerp(3f, maxConeDegrees, power);
            for (int i = 0; i < raysPerFrame; i++)
            {
                var offset = Random.insideUnitCircle * Mathf.Tan(cone * Mathf.Deg2Rad);
                var direction = (nozzle.forward + nozzle.right * offset.x + nozzle.up * offset.y).normalized;
                if (!Physics.Raycast(nozzle.position, direction, out var hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                var panel = hit.collider.GetComponentInParent<DustyPanel>();
                if (panel == null) continue;
                float falloff = 1f - hit.distance / range;
                float radius = Mathf.Lerp(0.05f, 0.11f, power) + hit.distance * Mathf.Tan(cone * Mathf.Deg2Rad);
                float removed = panel.Blow(hit.point, radius, cleanRate * power * falloff * deltaTime * 3f / raysPerFrame);
                if (removed > 0f && dustPuff != null)
                {
                    dustPuff.transform.position = hit.point;
                    dustPuff.Emit(1 + Mathf.RoundToInt(removed * 12f));
                }
            }
        }

        protected override float LoopVolume(float effort) => 0.2f + 0.5f * effort;
        protected override float LoopPitch(float effort) => 0.8f + 0.5f * effort;
        protected override float RumbleAmplitude(float effort) => 0.08f + 0.3f * effort;

        public override void ResetTool() { base.ResetTool(); Tank = 1f; emptyWarned = false; }
    }
}
