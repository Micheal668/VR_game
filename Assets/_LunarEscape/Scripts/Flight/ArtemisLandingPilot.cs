using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LunarEscape
{
    [DefaultExecutionOrder(140)]
    public sealed class ArtemisLandingPilot : MonoBehaviour
    {
        [SerializeField] private ArtemisLanding flight;
        [SerializeField] private ArtemisViewRig rig;
        [SerializeField] private GameObject cabin;
        [SerializeField] private LocalizationService language;
        [SerializeField] private TMP_Text guidance, telemetry, controls;
        [SerializeField] private RectTransform plot, blip;
        [SerializeField] private Image curtain;
        [SerializeField] private Transform explosion;
        [SerializeField] private Transform[] fragments;
        private Renderer blastRenderer;
        private MaterialPropertyBlock blastProperties;
        private AudioSource crashSound;
        private float crashAge = -1;
        private InputAction attitude, thrustYaw, stage, engine, view;
        private AudioSource rumble;
        private float nextRefresh;
        private bool loading;
        public bool Cockpit { get; private set; }
        public bool ExplosionVisible => explosion != null && explosion.gameObject.activeSelf;

        public void ConfigureCrash(Transform blast, Transform[] debris)
        {
            explosion = blast;
            fragments = debris;
        }

        public void Configure(ArtemisLanding landing, ArtemisViewRig observer, GameObject cabinInterior, LocalizationService localization,
            TMP_Text instruction, TMP_Text readings, TMP_Text bindings, RectTransform radar, RectTransform dot, Image fade)
        {
            flight = landing;
            rig = observer;
            cabin = cabinInterior;
            language = localization;
            guidance = instruction;
            telemetry = readings;
            controls = bindings;
            plot = radar;
            blip = dot;
            curtain = fade;
        }

        private static InputAction Axis(string name, string hand, string up, string down, string left, string right)
        {
            var action = new InputAction(name, InputActionType.Value, expectedControlType: "Vector2");
            foreach (var control in new[] { "primary2DAxis", "trackpad", "thumbstick" })
                action.AddBinding("<XRController>{" + hand + "}/" + control);
            action.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/" + up)
                .With("Down", "<Keyboard>/" + down).With("Left", "<Keyboard>/" + left).With("Right", "<Keyboard>/" + right);
            return action;
        }

        private static InputAction Button(string name, string hand, string button, string key)
        {
            var action = new InputAction(name, InputActionType.Button);
            action.AddBinding("<XRController>{" + hand + "}/" + button + "Pressed");
            action.AddBinding("<XRController>{" + hand + "}/" + button);
            action.AddBinding("<Keyboard>/" + key);
            return action;
        }

        private void Awake()
        {
            attitude = Axis("Pitch and roll", "LeftHand", "w", "s", "a", "d");
            thrustYaw = Axis("Engine and heading", "RightHand", "upArrow", "downArrow", "leftArrow", "rightArrow");
            stage = Button("Undock or retry", "LeftHand", "grip", "x");
            engine = Button("Engine ignition or cutoff", "RightHand", "trigger", "space");
            view = Button("Change pilot view", "RightHand", "grip", "tab");
            stage.performed += _ => flight.SeparateOrRetry();
            engine.performed += _ => flight.ToggleEngine();
            view.performed += _ => SetCockpit(!Cockpit);
            rumble = FeedbackSounds.CreateLoop(transform, "Lander engine", FeedbackSound.EngineLoop, 0);
            crashSound = FeedbackSounds.CreateSource(transform, "Lander crash", 0);
            if (explosion != null) blastRenderer = explosion.GetComponent<Renderer>();
            blastProperties = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            attitude.Enable();
            thrustYaw.Enable();
            stage.Enable();
            engine.Enable();
            view.Enable();
        }

        private void OnDisable()
        {
            StopEngineAudio();
            if (crashSound != null) crashSound.Stop();
            attitude.Disable();
            thrustYaw.Disable();
            stage.Disable();
            engine.Disable();
            view.Disable();
        }

        private void OnDestroy()
        {
            StopEngineAudio();
            attitude.Dispose();
            thrustYaw.Dispose();
            stage.Dispose();
            engine.Dispose();
            view.Dispose();
        }

        private void Start() => rumble.Play();
        private void StopEngineAudio() { if (rumble != null) { rumble.volume = 0; rumble.Stop(); } }

        public void SetCockpit(bool inside)
        {
            // 坠毁后切换视角不能重新显示完好的飞船；重试时恢复原来的视角。
            if (flight.Phase == LandingPhase.Failed) return;
            Cockpit = inside;
            flight.Model.Exterior.SetActive(!inside);
            cabin.SetActive(inside);
        }

        private void Update()
        {
            flight.Advance(Time.deltaTime, attitude.ReadValue<Vector2>(), thrustYaw.ReadValue<Vector2>());
            rumble.volume = Mathf.MoveTowards(rumble.volume, flight.Thrust * (Cockpit ? .18f : .32f), Time.deltaTime);
            if (flight.Phase == LandingPhase.Landed && flight.PhaseTime >= 3.5f && !loading)
            {
                loading = true;
                LunarJourneyState.RecordLanding(flight);
                StopEngineAudio();
                LocalizationService.CarriedLanguage = language.CurrentLanguage;
                SceneManager.LoadSceneAsync(ArtemisPrologue.DayOneScene);
            }
        }

        private void LateUpdate()
        {
            bool failed = flight.Phase == LandingPhase.Failed;
            bool surface = flight.Phase == LandingPhase.Approach || flight.Phase == LandingPhase.Retry || flight.Phase == LandingPhase.Landed || failed;
            UpdateCrash(failed);
            var craft = flight.Craft;
            rig.SetSeatedView(Cockpit && !failed);
            if (Cockpit && !failed)
                rig.Follow(flight.Model.PilotEye.position, flight.Model.PilotEye.rotation);
            else
            {
                var heading = Quaternion.Euler(0, flight.Heading, 0);
                Vector3 offset = surface ? new Vector3(9, 13, -17) : new Vector3(13, 8, -22);
                var position = craft.position + heading * offset;
                Vector3 target = craft.position + heading * (surface ? new Vector3(1, 2, 4) : new Vector3(0, 5.5f, 1.6f));
                if (!surface)
                {
                    // 分离越远，观察位越缓缓后退并抬高取景中心，两艘船保持在同一画面中。
                    var clearance = flight.Model.OrbiterDockingPort.position - flight.Model.DockingPort.position;
                    float span = clearance.magnitude;
                    position += heading * new Vector3(span * .12f, span * .18f, -span * .75f);
                    target += clearance * .45f;
                }
                rig.Follow(position, Quaternion.LookRotation(target - position));
            }
            if (ExplosionVisible)
                explosion.rotation = Quaternion.LookRotation(explosion.position - rig.Eye.transform.position, Vector3.up);
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + .08f;
                RefreshDisplay();
            }
            float fade = flight.Phase switch
            {
                LandingPhase.Docked => 1f - Mathf.Clamp01(flight.PhaseTime / .55f),
                LandingPhase.DepartureBurn => Mathf.InverseLerp(3.45f, 3.98f, flight.PhaseTime),
                LandingPhase.Approach => 1f - Mathf.Clamp01(flight.PhaseTime / .65f),
                LandingPhase.Landed => Mathf.InverseLerp(2.75f, 3.48f, flight.PhaseTime),
                _ => 0f
            };
            rig.SetSceneFade(curtain, failed
                ? new Color(.35f, .015f, 0, Mathf.Lerp(.35f, .12f, Mathf.Clamp01(crashAge)))
                : new Color(0, 0, 0, fade));
        }

        private void UpdateCrash(bool failed)
        {
            if (!failed)
            {
                if (crashAge >= 0)
                {
                    crashAge = -1;
                    crashSound.Stop();
                    SetCockpit(Cockpit);
                    if (!rumble.isPlaying) rumble.Play();
                    nextRefresh = 0;
                }
                if (explosion != null) explosion.gameObject.SetActive(false);
                if (fragments != null) foreach (var fragment in fragments) fragment.gameObject.SetActive(false);
                return;
            }
            if (crashAge < 0)
            {
                crashAge = 0;
                StopEngineAudio();
                FeedbackSounds.Play(crashSound, FeedbackSound.LanderCrash, .8f);
                flight.Model.Exterior.SetActive(false);
                cabin.SetActive(false);
                nextRefresh = 0;
            }
            else crashAge += Time.deltaTime;
            var center = flight.Craft.position + Vector3.up * 2.5f;
            if (explosion != null)
            {
                explosion.gameObject.SetActive(crashAge < 6);
                explosion.position = center;
                explosion.localScale = Vector3.one * (8 + 4 * crashAge);
                blastProperties.SetFloat("_Age", crashAge);
                blastRenderer.SetPropertyBlock(blastProperties);
            }
            if (fragments == null) return;
            for (int i = 0; i < fragments.Length; i++)
            {
                var fragment = fragments[i];
                fragment.gameObject.SetActive(true);
                float angle = i * 2.39996f;
                var speed = new Vector3(Mathf.Cos(angle) * (3 + i % 3), 3 + i % 4, Mathf.Sin(angle) * (3 + i % 3));
                // 碎片按月球重力散开，落地后停留为残骸。
                float ground = flight.Target.position.y + .18f;
                float lifetime = (speed.y + Mathf.Sqrt(speed.y * speed.y + 3.24f * Mathf.Max(0, center.y - ground))) / 1.62f;
                float t = Mathf.Min(crashAge, lifetime);
                fragment.position = center + speed * t + Vector3.down * (.81f * t * t);
                fragment.rotation = Quaternion.Euler(t * (45 + i * 9), i * 37, t * 53);
            }
        }

        private void RefreshDisplay()
        {
            string context = rig.HasHeadset ? ".vr" : ".keys";
            bool steering = flight.Phase == LandingPhase.Approach;
            plot.gameObject.SetActive(steering);
            string instruction = flight.Phase.ToString();
            if (steering)
            {
                if (flight.FuelPercent <= 0) instruction = "FuelEmpty";
                else if (!flight.EngineOn) instruction = "EngineOff";
                else if (!flight.FeetInsidePad()) instruction = "Align";
                else if (flight.Drift > ArtemisLanding.SafeDrift || flight.Tilt > ArtemisLanding.SafeTilt) instruction = "Level";
                else if (flight.Height < 12 && flight.Velocity.y < -ArtemisLanding.SafeDescent) instruction = "Brake";
            }
            if (flight.Phase == LandingPhase.Retry) instruction = flight.Fault.ToString();
            guidance.text = language.Format("landing." + instruction);
            string input = flight.Phase switch
            {
                LandingPhase.Docked => "undock",
                LandingPhase.Separated => "ignite",
                LandingPhase.Approach => "pilot",
                LandingPhase.Retry => "retry",
                LandingPhase.Failed => "retry",
                _ => "view"
            };
            controls.text = language.Format("landing." + input + context);
            telemetry.text = steering ? language.Format("landing.instruments", Mathf.Max(0, flight.Height), flight.Range,
                flight.Velocity.y, flight.Drift, 100 * flight.Thrust) : language.Format("landing." + flight.Phase + ".status");
            telemetry.text += "   ·   " + language.Format("landing.fuel", flight.FuelPercent);
            if (steering)
            {
                var local = Quaternion.Inverse(Quaternion.Euler(0, flight.Heading, 0)) * flight.OffsetToPad;
                blip.anchoredPosition = Vector2.ClampMagnitude(new Vector2(local.x, local.z) * 1.5f, 52f);
            }
        }
    }
}
