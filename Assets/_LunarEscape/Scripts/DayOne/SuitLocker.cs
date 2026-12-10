using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // The rack grip and console both pause on release, as they do in the emergency shift.
    // 穿好后：挂着的那套消失，玩家身体换成航天服、肩灯可用。
    public sealed class SuitLocker : MonoBehaviour
    {
        [SerializeField] private XRBaseInteractable handle;
        [SerializeField] private Transform donningPoint;
        [SerializeField] private Renderer[] hanging = new Renderer[0];
        [SerializeField] private Renderer[] playerSuit = new Renderer[0];
        [SerializeField] private Renderer[] playerUniform = new Renderer[0];
        [SerializeField] private GameObject shoulderLamps;
        [SerializeField] private TMPro.TMP_Text progressText;
        [SerializeField] private LocalizedText consoleState, consoleInstructions;
        [SerializeField] private UnityEngine.UI.Image consoleProgress;
        [SerializeField] private LifeSupportConfig configuration;
        private bool consoleHeld;
        public void ConfigureTiming(LifeSupportConfig settings) => configuration = settings;
        public void ConfigureDonningPoint(Transform point) => donningPoint = point;
        public void ConfigureConsole(LocalizedText state, LocalizedText instructions, UnityEngine.UI.Image progress)
        { consoleState = state; consoleInstructions = instructions; consoleProgress = progress; }
        public void HoldConsole(bool held) => consoleHeld = held;
        private readonly HapticRumble rumble = new();
        private AudioSource source;
        [SerializeField] private DayOneMission day;
        [SerializeField] private float oxygenSeconds = 300f, powerSeconds = 2400f;
        private bool waitForRelease;
        public float Oxygen { get; private set; } = 100;
        public float Power { get; private set; } = 100;
        public float OxygenSeconds => Oxygen * oxygenSeconds / 100;
        public float PowerSeconds => Power * powerSeconds / 100;
        public bool HasWorn { get; private set; }
        public bool CanReturn => SuitWorn && day != null && day.PlayerHasAir && !day.PlayerOutside
            && NearRack(1.7f);
        public event Action Changed;
        public void ConfigureDay(DayOneMission mission) => day = mission;

        public bool SuitWorn { get; private set; }
        public float Progress { get; private set; }
        public XRBaseInteractable Handle => handle;
        public event Action<SuitLocker> Donned;

        public void Configure(XRBaseInteractable grip, Renderer[] rackSuit, Renderer[] suit, Renderer[] uniform, GameObject lamps, TMPro.TMP_Text readout)
        { handle = grip; hanging = rackSuit; playerSuit = suit; playerUniform = uniform; shoulderLamps = lamps; progressText = readout; }

        private void Awake()
        {
            source = FeedbackSounds.CreateSource(transform, "Suit Locker Audio", 1f);
            if (consoleInstructions != null)
                consoleInstructions.SetKey("life.suit.instructions", (configuration != null ? configuration.DonSeconds : 4f).ToString("0"));
            Show();
        }

        private void LateUpdate()
        {
            if (consoleState != null)
                consoleState.SetKey(SuitWorn ? "life.suit.ready" : "life.suit.progress", Mathf.FloorToInt(Progress * 100));
            if (consoleProgress != null) consoleProgress.fillAmount = Progress;
            if (consoleInstructions != null && Progress==0) consoleInstructions.SetKey(SuitWorn?"shift.suit.on":"shift.suit.off",Mathf.CeilToInt(Oxygen));
        }

        private void Update()
        {
            if (day != null && (day.Current == DayOneMission.Stage.Working || day.Current == DayOneMission.Stage.Evening))
                Advance(Time.deltaTime, !day.PlayerHasAir);
            bool holding = consoleHeld || handle != null && handle.isSelected;
            if (waitForRelease) { if (!holding) waitForRelease = false; else return; }
            if (SuitWorn && !CanReturn) { Progress = 0; return; }
            if (!NearRack(1.7f)) return;
            float seconds = configuration != null ? configuration.DonSeconds : 4f;
            Progress = holding ? Mathf.Min(1f, Progress + Time.deltaTime / seconds) : Progress;
            if (holding)
            {
                rumble.Drive(HandHaptics.FromInteractor(handle.firstInteractorSelecting), 0.15f + 0.3f * Progress);
                if (Progress >= 1f) { Toggle(); waitForRelease = true; }
            }
            if (progressText != null) progressText.text = Progress > 0f ? Mathf.RoundToInt(Progress * 100f) + "%" : "";
        }

        private bool NearRack(float distance)
        {
            // 两天共用衣架的穿戴点，而非偏在另一侧的实体握把。
            var point = donningPoint != null ? donningPoint : handle != null ? handle.transform : null;
            if (point == null || day == null || day.Player == null || !day.Player.enabled || !point.gameObject.activeInHierarchy) return false;
            var center = day.Player.transform.TransformPoint(day.Player.center);
            return Mathf.Abs(center.y - point.position.y) < 1.7f &&
                Vector2.Distance(new Vector2(center.x, center.z), new Vector2(point.position.x, point.position.z)) <= distance;
        }

        public void Don()
        {
            if (SuitWorn) return;
            SuitWorn = true; HasWorn = true; Progress = 0f; waitForRelease = true;
            FeedbackSounds.Play(source, FeedbackSound.Hiss, 0.7f);
            FeedbackSounds.Play(source, FeedbackSound.Clunk, 0.6f);
            HandHaptics.Pulse(handle != null ? HandHaptics.FromInteractor(handle.firstInteractorSelecting) : null, 0.7f, 0.25f);
            if (progressText != null) progressText.text = "";
            Show();
            Donned?.Invoke(this);
            Changed?.Invoke();
        }

        // 消耗只发生在穿戴期间；回到加压舱后归还，墙上的服装保留余量。
        public void Advance(float seconds, bool vacuum)
        {
            if (!SuitWorn || seconds <= 0 || !float.IsFinite(seconds)) return;
            if (vacuum) Oxygen = Mathf.Max(0, Oxygen - seconds * 100 / oxygenSeconds);
            Power = Mathf.Max(0, Power - seconds * 100 / powerSeconds);
        }
        public void RefillAtRack() { if (day != null && NearRack(1.7f) && day.PlayerHasAir) { Oxygen = 100; Show(); Changed?.Invoke(); } }
        public void StowForSleep() { if (!SuitWorn) return; SuitWorn=false; Progress=0; Show(); Changed?.Invoke(); }
        public void Toggle() { if (SuitWorn) TryReturn(); else Don(); }
        public bool TryReturn()
        {
            if (!CanReturn) return false;
            SuitWorn = false; Progress = 0; waitForRelease = true;
            Show(); Changed?.Invoke();
            FeedbackSounds.Play(source, FeedbackSound.Clunk, .6f);
            return true;
        }

        private void Show()
        {
            foreach (var r in hanging) if (r != null) r.enabled = !SuitWorn;
            foreach (var r in playerSuit) if (r != null) r.enabled = SuitWorn;
            foreach (var r in playerUniform) if (r != null) r.enabled = !SuitWorn;
            if (shoulderLamps != null) shoulderLamps.SetActive(SuitWorn);
        }
    }
}
