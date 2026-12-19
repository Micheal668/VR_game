using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace LunarEscape
{
    // 仪表随同一乘员舱运动；外景画面直接拍摄当前时间线中的真实组合体。
    [DefaultExecutionOrder(200)]
    public sealed class LaunchCabinInstruments : MonoBehaviour
    {
        [SerializeField] private LaunchCinematic timeline;
        [SerializeField] private LocalizationService localization;
        [SerializeField] private GameObject dashboard, monitor;
        [SerializeField] private LocalizedText phase, countdown, engine, monitorPhase;
        [SerializeField] private TMP_Text altitude, missionClock;
        [SerializeField] private Image engineBar, progress;
        [SerializeField] private RawImage display;
        private Camera optics;
        private RenderTexture feed;

        public LaunchCinematic Timeline => timeline;
        public GameObject Dashboard => dashboard;
        public GameObject Monitor => monitor;
        public Camera Optics => optics;
        public RenderTexture Feed => feed;
        public RawImage Display => display;
        public LocalizedText PhaseText => phase;
        public LocalizedText CountdownText => countdown;
        public LocalizedText EngineText => engine;
        public TMP_Text AltitudeText => altitude;
        public TMP_Text MissionClockText => missionClock;
        public bool HasAltitude => timeline != null && timeline.Elapsed <= LaunchCinematic.UpperReleaseTime;
        public float EngineLevel => timeline != null ? timeline.EngineLevel : 0;
        public bool UsesStereo => optics != null && optics.GetUniversalAdditionalCameraData().allowXRRendering;

        public void Configure(LaunchCinematic source, LocalizationService language, GameObject mainPanel,
            GameObject sidePanel, LocalizedText stage, LocalizedText count, LocalizedText thrust,
            TMP_Text height, Image thrustBar, Image journeyProgress, RawImage exterior, LocalizedText exteriorStage,
            TMP_Text flightClock = null)
        {
            if (localization != null) localization.LanguageChanged -= Refresh;
            Release();
            timeline = source; localization = language; dashboard = mainPanel; monitor = sidePanel;
            phase = stage; countdown = count; engine = thrust; altitude = height; missionClock = flightClock;
            engineBar = thrustBar; progress = journeyProgress; display = exterior; monitorPhase = exteriorStage;
            if (isActiveAndEnabled && localization != null) localization.LanguageChanged += Refresh;
            Refresh();
        }

        private void OnEnable()
        {
            if (localization != null) localization.LanguageChanged += Refresh;
            Refresh();
        }

        private void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (timeline == null || localization == null || dashboard == null || monitor == null) return;
            phase.SetKey("prologue." + timeline.Phase);
            monitorPhase.SetKey("prologue." + timeline.Phase);
            countdown.gameObject.SetActive(timeline.CountdownNumber > 0);
            countdown.SetKey("prologue.countdown", timeline.CountdownNumber);
            engine.SetKey("landing.panel.thrust", timeline.EngineLevel * 100);
            engineBar.fillAmount = Mathf.Clamp01(timeline.EngineLevel);
            progress.fillAmount = Mathf.Clamp01(timeline.Elapsed / timeline.Duration);

            // 时间线的 AltitudeKm 只描述发射上升，离开近地轨道后不能继续把末次上升高度当作实时高度。
            string value = HasAltitude ? timeline.AltitudeKm.ToString("F1", CultureInfo.InvariantCulture) : "—";
            altitude.text = localization.CurrentLanguage switch
            {
                GameLanguage.Chinese => "高度 " + value + " km",
                GameLanguage.Russian => "Высота " + value + " км",
                _ => "Altitude " + value + " km"
            };
            if (missionClock != null)
            {
                // 计时屏显示任务时间相对真实秒数的倍率，叠加时间线压缩和去程播放速度。
                bool ascent = timeline.Elapsed >= LaunchCinematic.IgnitionTime
                    && timeline.Elapsed <= LaunchCinematic.CoreReleaseTime;
                missionClock.gameObject.SetActive(ascent);
                if (ascent)
                {
                    int seconds = Mathf.FloorToInt(ArtemisAscentSchedule.MissionSeconds(
                        timeline.Elapsed - LaunchCinematic.IgnitionTime));
                    string label = localization.CurrentLanguage switch
                    {
                        GameLanguage.Chinese => "发射计时",
                        GameLanguage.Russian => "Время полёта",
                        _ => "Launch MET"
                    };
                    missionClock.text = string.Format(CultureInfo.InvariantCulture, "{0}  T+ {1:00}:{2:00} · {3:0.##}×",
                        label, seconds / 60, seconds % 60, ArtemisAscentSchedule.Compression * LaunchCinematic.OutboundFlightSpeed);
                }
            }
            if (!Application.isPlaying || !isActiveAndEnabled || timeline.RocketView == null) return;
            EnsureFeed();
            bool arrival = timeline.InArrivalShot && timeline.ArrivalShot != null;
            Transform source = arrival ? timeline.ArrivalShot.Observer : timeline.RocketView;
            timeline.ArrivalShot?.ApplyCamera(optics, arrival);
            optics.transform.SetPositionAndRotation(source.position, source.rotation);
        }

        private void EnsureFeed()
        {
            if (optics != null) return;
            feed = new RenderTexture(768, 432, 24)
            {
                name = "Launch exterior live feed", antiAliasing = 1,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            feed.Create();
            var cameraObject = new GameObject("Launch exterior tracking camera");
            // The arrival observer is fixed in world coordinates. Parenting its feed to a moving craft
            // converts a long world-space offset to float local coordinates and makes a stationary shot drift.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, gameObject.scene);
            optics = cameraObject.AddComponent<Camera>();
            optics.targetTexture = feed;
            optics.nearClipPlane = .1f; optics.farClipPlane = 150000; optics.fieldOfView = 50;
            optics.clearFlags = CameraClearFlags.Skybox;
            optics.cullingMask = ~((1 << 5) | (1 << TransferArrivalShot.PresentationLayer));
            optics.stereoTargetEye = StereoTargetEyeMask.None;
            var data = optics.GetUniversalAdditionalCameraData();
            data.allowXRRendering = false; data.renderPostProcessing = false;
            display.texture = feed;
        }

        private void OnDisable()
        {
            if (localization != null) localization.LanguageChanged -= Refresh;
            Release();
        }

        private void OnDestroy() => Release();

        private void Release()
        {
            if (optics != null)
            {
                optics.enabled = false; optics.targetTexture = null;
                Destroy(optics.gameObject); optics = null;
            }
            if (display != null) display.texture = null;
            if (feed == null) return;
            feed.Release(); Destroy(feed); feed = null;
        }
    }
}
