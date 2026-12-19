using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Unity.XR.CoreUtils;

namespace LunarEscape
{
    // 双面控制的滑门和独立冲洗键。舱内生活设施不改变任务阶段或消耗任务物资。
    public sealed class HygieneCompartment : MonoBehaviour
    {
        [SerializeField] private Transform leaf, swirl, pushPlate;
        [SerializeField] private XRSimpleInteractable outside, inside, flush;
        [SerializeField] private TMP_Text[] captions;
        [SerializeField] private CockpitLamp lamp;
        [SerializeField] private Vector3 closed, buttonHome;
        private Transform eye;
        private CharacterController player;
        private LocalizationService language;
        private AudioSource water, motor;
        private float slide, flushTime, nextPress;
        public bool IsOpen { get; private set; }
        public bool Flushing => flushTime > 0;
        public Transform Leaf => leaf;
        public XRSimpleInteractable Outside => outside;
        public XRSimpleInteractable Inside => inside;
        public XRSimpleInteractable Flush => flush;
        public const float CycleSeconds = 2.25f;

        public void Configure(Transform door,XRSimpleInteractable entry,XRSimpleInteractable exit,
            XRSimpleInteractable button,Transform plate,Transform waterEffect,CockpitLamp indicator,TMP_Text[] labels)
        {
            leaf = door; outside = entry; inside = exit; flush = button;
            captions = labels; lamp = indicator; pushPlate = plate; swirl = waterEffect;
            closed = door.localPosition;
            buttonHome = plate.localPosition;
        }

        private void Awake()
        {
            var origin = FindAnyObjectByType<XROrigin>();
            eye = origin.Camera.transform;
            player = origin.GetComponent<CharacterController>();
            language = FindAnyObjectByType<LocalizationService>();
            water = FeedbackSounds.CreateSource(flush.transform,"Vacuum rinse",1);
            motor = FeedbackSounds.CreateSource(leaf,"Privacy door",1);
        }

        private void OnEnable()
        {
            outside.selectEntered.AddListener(ToggleDoor);
            inside.selectEntered.AddListener(ToggleDoor);
            flush.selectEntered.AddListener(Rinse);
            language.LanguageChanged += Labels;
            Labels();
        }

        private void OnDisable()
        {
            outside.selectEntered.RemoveListener(ToggleDoor);
            inside.selectEntered.RemoveListener(ToggleDoor);
            flush.selectEntered.RemoveListener(Rinse);
            if (language != null) language.LanguageChanged -= Labels;
            if (water != null) water.Stop();
            flushTime=0;
            swirl.gameObject.SetActive(false);
            pushPlate.localPosition=buttonHome;
        }

        private void Labels()
        {
            foreach (var sign in captions)
                sign.text = language.Format(IsOpen ? "wc.close" : "wc.open");
        }

        private void ToggleDoor(SelectEnterEventArgs _)
        {
            if (Time.time<nextPress) return;
            nextPress=Time.time+.24f;
            if (IsOpen && Occupied()) { FeedbackSounds.Play(motor,FeedbackSound.Deny,.4f); return; }
            IsOpen=!IsOpen;
            FeedbackSounds.Play(motor,FeedbackSound.Click,.5f);
            Labels();
        }

        // 探头或站在门槛上时不允许夹住头显、角色胶囊，也不强推玩家。
        private bool Occupied()
        {
            bool Between(Vector3 world,float padding)
            {
                var point = transform.InverseTransformPoint(world) - closed;
                return Mathf.Abs(point.x)<.51f+padding && Mathf.Abs(point.z)<.06f+padding;
            }
            return Between(eye.position,.19f) ||
                player != null && Between(player.transform.TransformPoint(player.center),player.radius+.10f);
        }

        private void Rinse(SelectEnterEventArgs _)
        {
            if (Flushing) return;
            flushTime=CycleSeconds;
            swirl.gameObject.SetActive(true);
            FeedbackSounds.Play(water,FeedbackSound.VacuumRinse,.68f);
        }

        private void Update()
        {
            if (!IsOpen && slide>0 && Occupied())
            {
                IsOpen=true;
                Labels();
            }
            float target=IsOpen ? 1 : 0;
            if (slide!=target)
            {
                slide=Mathf.MoveTowards(slide,target,Time.deltaTime*1.35f);
                leaf.localPosition=closed+Vector3.left*(1.025f*Mathf.SmoothStep(0,1,slide));
                if (slide==target) FeedbackSounds.Play(motor,FeedbackSound.Clunk,.32f);
            }
            lamp.State=Flushing ? LampState.Next : LampState.Done;
            if (!Flushing) return;
            flushTime=Mathf.Max(0,flushTime-Time.deltaTime);
            var t=1-flushTime/CycleSeconds;
            float press=Mathf.Clamp01(1-Mathf.Abs(t-.065f)/.065f);
            pushPlate.localPosition=buttonHome+Vector3.forward*(.014f*press);
            swirl.localRotation=Quaternion.Euler(0,990*t,0);
            float strength=Mathf.SmoothStep(0,1,Mathf.Min(t*7,(1-t)*4));
            swirl.localScale=new(strength,1,strength);
            if (!Flushing) swirl.gameObject.SetActive(false);
        }
    }
}
