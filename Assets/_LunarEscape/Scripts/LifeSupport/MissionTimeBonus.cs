using System.Collections;
using TMPro;
using UnityEngine;

namespace LunarEscape
{
    // 关键行动的时间奖励：恢复照明、完成气闸抢修、救出指挥官各奖励一次（每轮任务）。
    // 奖励同时延长任务倒计时与可呼吸空气（舱门关着补基地空气，开门后补航天服氧气），
    // 奖励秒数显示在面罩提示条下沿。
    public sealed class MissionTimeBonus : MonoBehaviour
    {
        [SerializeField] private StationMission mission;
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private HabitatBreaker breaker;
        [SerializeField] private AirlockRepair airlock;
        [SerializeField] private CrewMission crew;
        [SerializeField] private Transform head;
        [SerializeField] private TMP_Text popup;
        [SerializeField, Min(0f)] private float lightsSeconds = 30f;
        [SerializeField, Min(0f)] private float airlockSeconds = 45f;
        [SerializeField, Min(0f)] private float rescueSeconds = 45f;
        private bool lightsGiven, airlockGiven, rescueGiven;
        private AudioSource source;
        private Coroutine showing;

        public float LightsSeconds => lightsSeconds;
        public float AirlockSeconds => airlockSeconds;
        public float RescueSeconds => rescueSeconds;
        public float TotalGranted { get; private set; }

        public void Configure(StationMission task, LifeSupportMission support, HabitatBreaker mainBreaker, AirlockRepair repair,
            CrewMission commander, Transform viewer, TMP_Text text)
        { mission = task; life = support; breaker = mainBreaker; airlock = repair; crew = commander; head = viewer; popup = text; }

        private void Awake()
        {
            source = FeedbackSounds.CreateSource(transform, "Bonus Audio", 0f);
            if (popup == null) return;
            popup.gameObject.SetActive(false);
            var visor=GetComponent<SuitHudPresenter>()?.Hud;
            if(visor==null){popup=null;return;}
            var field=new GameObject("Earned time",typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            field.transform.SetParent(visor.transform,false);
            field.rectTransform.anchoredPosition=new Vector2(-430,-78);
            field.rectTransform.sizeDelta=new Vector2(220,48);
            field.font=popup.font;field.color=new Color(.49f,1,.75f);
            field.fontSize=34;field.alignment=TextAlignmentOptions.Left;field.raycastTarget=false;
            field.gameObject.SetActive(false);popup=field;
        }

        private void OnEnable()
        {
            if (mission != null) mission.PhaseChanged += OnPhaseChanged;
            if (breaker != null) breaker.SwitchedOn += OnLights;
            if (airlock != null) airlock.Changed += OnAirlock;
            if (crew != null) crew.RescueCompleted += OnRescue;
        }

        private void OnDisable()
        {
            if (mission != null) mission.PhaseChanged -= OnPhaseChanged;
            if (breaker != null) breaker.SwitchedOn -= OnLights;
            if (airlock != null) airlock.Changed -= OnAirlock;
            if (crew != null) crew.RescueCompleted -= OnRescue;
            if(showing!=null){StopCoroutine(showing);showing=null;}
            if(popup!=null)popup.gameObject.SetActive(false);
        }

        private void OnPhaseChanged(StationMissionPhase phase)
        {
            if (phase != StationMissionPhase.Briefing) return;
            lightsGiven = airlockGiven = rescueGiven = false;
            TotalGranted = 0f;
        }

        private void OnLights() { if (!lightsGiven) lightsGiven = Grant(lightsSeconds); }
        private void OnAirlock() { if (!airlockGiven && airlock.IsReleased) airlockGiven = Grant(airlockSeconds); }
        private void OnRescue() { if (!rescueGiven) rescueGiven = Grant(rescueSeconds); }

        private bool Grant(float seconds)
        {
            if (seconds <= 0f || mission == null || !mission.AddBonusTime(seconds)) return false;
            if (life != null) life.AddAirSeconds(seconds);
            TotalGranted += seconds;
            FeedbackSounds.Play(source, FeedbackSound.Chime, 0.6f);
            if (popup != null && isActiveAndEnabled)
            {
                if (showing != null) StopCoroutine(showing);
                showing = StartCoroutine(Show(seconds));
            }
            return true;
        }

        // 在同一条面罩显示上淡出，奖励数字不会留在玩家刚经过的位置。
        private IEnumerator Show(float seconds)
        {
            popup.text = "+" + Mathf.RoundToInt(seconds) + " s";
            popup.gameObject.SetActive(true);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.2f)
            {
                popup.alpha = t < 0.7f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.7f) / 0.3f);
                yield return null;
            }
            popup.gameObject.SetActive(false);
            showing = null;
        }
    }
}
