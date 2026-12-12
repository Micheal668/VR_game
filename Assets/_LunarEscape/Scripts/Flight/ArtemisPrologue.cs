using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LunarEscape
{
    // The shot moves the observation frame. Head tracking stays local to that frame.
    [DefaultExecutionOrder(150)]
    public sealed class ArtemisPrologue : MonoBehaviour
    {
        public const string SceneName = "00_ArtemisPrologue";
        public const string DayOneScene = "12_LunarStation_DayOne";
        [SerializeField] private LaunchCinematic timeline;
        [SerializeField] private ArtemisViewRig rig;
        [SerializeField] private LocalizationService language;
        [SerializeField] private TMP_Text title, controls;
        [SerializeField] private CanvasGroup caption;
        [SerializeField] private Image curtain;
        [SerializeField] private TMP_Text transitTitle;
        [SerializeField] private AudioClip[] countdownClips;

        private InputAction skip, changeView;
        private bool showedHeadsetHint;
        private int lastPhase = -1;
        private float captionUntil;
        private bool leaving;
        private AudioSource engine, cabin, countdownVoice;
        public int LastCountdownNumber { get; private set; }
        public int CountdownCuesPlayed { get; private set; }

        public bool CrewPerspective { get; private set; } = true;
        public bool Leaving => leaving;
        public Camera Eye => rig.Eye;
        public LaunchCinematic Timeline => timeline;
        private bool ArrivalView => !CrewPerspective && timeline.InArrivalShot && timeline.ArrivalShot != null;
        public Transform Mount => CrewPerspective ? timeline.CrewView
            : ArrivalView ? timeline.ArrivalShot.Observer : timeline.RocketView;

        // Entering Play from the station should start at the same point as the build.
        // AfterSceneLoad runs only at application startup, so the film can then load Day One.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void PlayOpeningFromDayOne()
        {
            if (SceneManager.GetActiveScene().name == DayOneScene && Application.CanStreamedLevelBeLoaded(SceneName))
                SceneManager.LoadScene(SceneName);
        }

        public void Configure(LaunchCinematic film, ArtemisViewRig view,
            LocalizationService localization, TMP_Text heading, TMP_Text instructions, CanvasGroup captionPanel, Image fade)
        {
            timeline = film;
            rig = view;
            language = localization;
            title = heading;
            controls = instructions;
            caption = captionPanel;
            curtain = fade;
        }

        public void ConfigureJourneyPresentation(TMP_Text transit, AudioClip[] spokenNumbers)
        { transitTitle = transit; countdownClips = spokenNumbers; }

        private void Awake()
        {
            skip = new InputAction("Finish cinematic", InputActionType.Button);
            skip.AddBinding("<XRController>/gripPressed").WithInteraction("hold(duration=1.5)");
            skip.AddBinding("<XRController>/grip").WithInteraction("hold(duration=1.5)");
            skip.AddBinding("<Keyboard>/escape");
            changeView = new InputAction("Switch launch perspective", InputActionType.Button);
            changeView.AddBinding("<Keyboard>/tab");
            changeView.AddBinding("<XRController>/triggerPressed");
            changeView.AddBinding("<XRController>/trigger");
            engine = FeedbackSounds.CreateLoop(transform, "Launch rumble", FeedbackSound.EngineLoop, 0);
            cabin = FeedbackSounds.CreateLoop(transform, "Cabin air", FeedbackSound.VentLoop, 0);
            countdownVoice = gameObject.AddComponent<AudioSource>();
            countdownVoice.playOnAwake = false; countdownVoice.loop = false;
            countdownVoice.spatialBlend = 0; countdownVoice.volume = .85f;
            countdownVoice.bypassListenerEffects = true;
        }

        private void OnEnable()
        {
            skip.performed += Skip;
            skip.Enable();
            changeView.performed += ToggleView;
            changeView.Enable();
            timeline.Completed += Finish;
        }

        private void OnDisable()
        {
            rig.SetIntroPositionLimit(false, false);
            if (timeline.ArrivalShot != null) timeline.ArrivalShot.ApplyCamera(Eye, false);
            changeView.performed -= ToggleView;
            changeView.Disable();
            StopFlightAudio();
            timeline.Completed -= Finish;
            skip.performed -= Skip;
            skip.Disable();
        }

        private void OnDestroy()
        {
            skip?.Dispose();
            changeView?.Dispose();
        }

        private void Start()
        {
            LunarJourneyState.BeginLaunch();
            engine.Play();
            cabin.Play();
            timeline.Play();
            SelectView(true);
        }

        private void Skip(InputAction.CallbackContext input) => Finish();
        private void ToggleView(InputAction.CallbackContext input) => SelectView(!CrewPerspective);

        public void SelectView(bool crew)
        {
            if (leaving) return;
            if (crew != CrewPerspective) rig.ResetDesktopLook();
            CrewPerspective = crew;
            timeline.SetCrewView(crew);
            FollowMount();
            ShowCaption();
        }

        private void FollowMount()
        {
            // 穿过狭窄气密门时锁定平移；入座只允许安全的小幅探身，全程可转头。
            bool seated = CrewPerspective && timeline.Actors[2].Boarded;
            if (timeline.ArrivalShot != null) timeline.ArrivalShot.ApplyCamera(Eye, ArrivalView);
            rig.SetIntroPositionLimit(true, seated);
            rig.SetSeatedView(seated);
            var mount = Mount;
            rig.Follow(mount.position, mount.rotation);
        }

        private void LateUpdate()
        {
            rig.ReadDesktopLook();
            FollowMount();
            if ((int)timeline.Phase != lastPhase || showedHeadsetHint != rig.HasHeadset) ShowCaption();
            caption.alpha = leaving ? 0 : Mathf.Clamp01((captionUntil - Time.unscaledTime) * 2);
            float thrust = timeline.EngineLevel;
            engine.volume = Mathf.MoveTowards(engine.volume, leaving ? 0f : thrust * (CrewPerspective ? .48f : 1), Time.unscaledDeltaTime * .55f);
            cabin.volume = Mathf.MoveTowards(cabin.volume, CrewPerspective && !leaving ? .08f : 0f, Time.unscaledDeltaTime * .22f);
            if (leaving) return;
            rig.SetSceneFade(curtain, new Color(0, 0, 0, timeline.TransferFade));
            if (transitTitle != null)
            {
                transitTitle.gameObject.SetActive(timeline.InArrivalShot && timeline.TransferFade < .05f);
                transitTitle.text = language.Format("prologue.transit.elapsed");
            }
            int number = timeline.CountdownNumber;
            if (number > 0)
            {
                caption.alpha = 1;
                title.text = language.Format("prologue.countdown", number);
            }
            if (number == LastCountdownNumber) return;
            LastCountdownNumber = number;
            if (number < 1 || number > 10 || countdownClips == null || countdownClips.Length < number) return;
            if (countdownClips[number - 1] != null)
            {
                countdownVoice.PlayOneShot(countdownClips[number - 1]);
                CountdownCuesPlayed++;
            }
        }

        private void StopFlightAudio()
        {
            foreach (var source in new[] { engine, cabin, countdownVoice })
                if (source != null) { source.volume = 0; source.Stop(); }
        }

        private void ShowCaption()
        {
            lastPhase = (int)timeline.Phase;
            title.text = timeline.CountdownNumber > 0 ? language.Format("prologue.countdown", timeline.CountdownNumber)
                : language.Format("prologue." + timeline.Phase);
            showedHeadsetHint = rig.HasHeadset;
            controls.text = language.Format(rig.HasHeadset ? "prologue.hands" : "prologue.keys");
            captionUntil = Time.unscaledTime + (timeline.Phase == LaunchPhase.Boarding ? 9f : 3.6f);
        }

        private void Finish()
        {
            if (leaving) return;
            leaving = true;
            StopFlightAudio();
            if (transitTitle != null) transitTitle.gameObject.SetActive(false);
            StartCoroutine(EnterLanding());
        }

        private IEnumerator EnterLanding()
        {
            var load = SceneManager.LoadSceneAsync(ArtemisLanding.SceneName);
            load.allowSceneActivation = false;
            for (float elapsed = 0; elapsed < .55f; elapsed += Time.unscaledDeltaTime)
            {
                rig.SetSceneFade(curtain, new Color(0, 0, 0, Mathf.SmoothStep(0, 1, elapsed / .55f)));
                yield return null;
            }
            rig.SetSceneFade(curtain, Color.black);
            LocalizationService.CarriedLanguage = language.CurrentLanguage;
            load.allowSceneActivation = true;
        }
    }
}
