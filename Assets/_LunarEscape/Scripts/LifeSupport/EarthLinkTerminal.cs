using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 由天线的跨班次存档决定链路，独立使用备用电源。求救与地面指导均不锁住其他维修操作。
    public sealed class EarthLinkTerminal : MonoBehaviour
    {
        [SerializeField] private XRSimpleInteractable transmit;
        [SerializeField] private TMP_Text channel, message, action;
        [SerializeField] private CockpitLamp lamp;
        private StationPreparation prep;
        private LunarFieldScience science;
        private LifeSupportMission life;
        private StationExpansionMission incident;
        private LocalizationService language;
        private MissionVoice voice;
        private Transform eye;
        private AudioSource click;
        private int attempt = -1;
        // 换班只保存塔的维修成果，室内终端不沿用前一天的开机状态。
        private bool startedToday;
        private DayOneMission day;
        private float refreshAt, nextVoice;
        private int previous, praise, praised, suggested;
        private const int Power = 1, Flow = 2, Quarters = 4, Suit = 8, Fuse = 16, Valve = 32, Latches = 64,
            Release = 128, Open = 256, Faults = Fuse | Valve | Latches;
        private static readonly string[] Calls = { "earth_power", "earth_flow", "earth_quarters", "earth_suit",
            "earth_fuse", "earth_valve", "earth_latches", "earth_release", "earth_open" };

        public XRSimpleInteractable Transmit => transmit;
        public bool CanConnect => prep != null && prep.Initialized && science != null && science.SignalRepaired
            && (prep.IsFirstDay || life != null && life.BasePower > 0);
        public bool Online => CanConnect && (prep.IsFirstDay ? startedToday : ReportSent);
        public bool NeedsRestart => CanConnect && !prep.IsFirstDay && !ReportSent;
        public bool ReportSent => incident != null && incident.ReportSent;
        public string ScreenMessage => message.text;
        public void Configure(XRSimpleInteractable button, TMP_Text line, TMP_Text body, TMP_Text caption, CockpitLamp led)
        { transmit = button; channel = line; message = body; action = caption; lamp = led; }

        private void Awake()
        {
            prep = FindAnyObjectByType<StationPreparation>();
            day = FindAnyObjectByType<DayOneMission>();
            science = FindAnyObjectByType<LunarFieldScience>();
            life = FindAnyObjectByType<LifeSupportMission>();
            incident = FindAnyObjectByType<StationExpansionMission>();
            voice = FindAnyObjectByType<MissionVoice>();
            language = FindAnyObjectByType<LocalizationService>();
            eye = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera.transform;
            click = FeedbackSounds.CreateSource(transform, "Transmit key", 1f);
        }

        private void OnEnable() => transmit.selectEntered.AddListener(Select);
        private void OnDisable() => transmit.selectEntered.RemoveListener(Select);
        private void Select(SelectEnterEventArgs _) => TryTransmit();

        public bool TryTransmit()
        {
            if (!CanConnect || Online || !prep.CanWork || (eye.position - transmit.transform.position).sqrMagnitude > 2.6f * 2.6f
                || Vector3.Dot(eye.position - transform.position, transform.forward) >= 0) return false;
            if (prep.IsFirstDay)
            {
                if (day == null || day.PlayerOutside) return false;
                startedToday = true;
                if (day.SelectedTask == 5) day.SelectTask(0);
                voice.Say("earth_welcome", VoicePriority.Urgent, () => Online && prep.CanWork);
            }
            else
            {
                // 用备用电源重启故障终端并发送求救。确认后才开始读遥测，不要求前一班通话。
                if (incident == null || life.DoorOpen || !incident.IntroComplete) return false;
                incident.ReportSent = true;
                previous = Completed();
                praise = praised = suggested = 0;
                voice.Say("earth_copy", VoicePriority.Urgent, () => ReportSent && Online && !life.Station.IsTerminal);
                nextVoice = Time.time + 1;
            }
            FeedbackSounds.Play(click, FeedbackSound.Chime, .55f);
            Refresh();
            return true;
        }

        private int Completed()
        {
            int bits = (incident.Powered ? Power : 0) | (life.Station.RepairRestored ? Flow : 0)
                | (incident.DoorUnlocked ? Quarters : 0) | (life.SuitWorn ? Suit : 0)
                | (life.AirlockRepair.IsReleased ? Release : 0) | (life.DoorOpen ? Open : 0);
            foreach (var fault in life.AirlockRepair.Faults)
                if (fault.IsFixed) bits |= fault is FuseFault ? Fuse : fault is ValveFault ? Valve : Latches;
            return bits;
        }

        private void Update()
        {
            if (prep == null || !prep.Initialized) return;
            if (life != null && attempt != life.AttemptNumber)
            {
                attempt = life.AttemptNumber;
                refreshAt = 0;
            }
            if (Time.unscaledTime >= refreshAt) Refresh();
            if (!ReportSent || !Online || !life.IsGroundActive || voice == null) return;
            int done = Completed();
            // 换了顺序也会收到回应。未播出的旧步骤在下一次空闲时按最新遥测重新选择。
            praise = (praise | (done & ~previous)) & done & ~praised;
            previous = done;
            if (voice.IsSpeaking || voice.QueuedCount > 0 || voice.IdleSeconds < .4f) return;
            if ((done & Open) != 0) praise &= Open;
            if (praise != 0)
            {
                int bit = praise & -praise;
                if (voice.Say(Call(bit) + "_ok"))
                {
                    praised |= bit;
                    praise &= ~bit;
                    nextVoice = Time.time + 5;
                }
                return;
            }
            if (life.DoorOpen || Time.time < nextVoice) return;
            int choices = (Power | Flow | Quarters | Suit | Faults) & ~done & ~suggested;
            if ((done & Release) != 0) choices &= ~Faults;
            if ((done & Faults) == Faults && (done & Release) == 0) choices |= Release & ~suggested;
            if ((done & Release) != 0 && life.SuitWorn && incident.CommanderSuited) choices |= Open & ~suggested;
            if (choices == 0) return;
            int hint = choices & -choices;
            if (voice.Say(Call(hint)))
            {
                suggested |= hint;
                nextVoice = Time.time + 13;
            }
        }

        private static string Call(int bit)
        {
            int n = 0;
            while ((bit >>= 1) != 0) ++n;
            return Calls[n];
        }

        private void Refresh()
        {
            refreshAt = Time.unscaledTime + .25f;
            bool normal = prep.IsFirstDay;
            bool ready = CanConnect;
            bool online = Online;
            channel.text = language.Format(!ready ? "radio.offline" : online ? "radio.online" : normal ? "radio.idle" : "radio.fault");
            channel.color = online ? new Color(.32f, 1, .77f) : NeedsRestart ? new Color(1, .47f, .34f) : new Color(1, .76f, .38f);
            lamp.State = online ? LampState.Done : ready && normal ? LampState.Next : LampState.Fault;
            message.text = language.Format(!normal && life.BasePower <= 0 ? "radio.no_power"
                : !ready ? normal ? "radio.repair" : "radio.lost"
                : normal ? online ? "radio.welcome" : "radio.ready"
                : online ? "radio.ack" : "radio.sos", ShiftRecord.ContactBonus);
            action.text = language.Format(!ready ? "radio.no_link"
                : normal ? online ? "radio.connected" : "radio.start"
                : online ? "radio.sent" : "radio.restart");
        }
    }
}
