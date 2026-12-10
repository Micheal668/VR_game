using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    // 两天共用同一台实验设备。样品状态与普通工作站一起存档，事故重试只还原入睡时的成果。
    public sealed class LunarFieldScience : MonoBehaviour, IXRSelectFilter
    {
        [SerializeField] private StationPreparation prep;
        [SerializeField] private XRSimpleInteractable connector, reset, doorHandle;
        [SerializeField] private Transform hinge, driveDock;
        [SerializeField] private SamplingHammer hammer;
        [SerializeField] private Collider[] deposits;
        [SerializeField] private CoreSample[] chips;
        [SerializeField] private CockpitLamp signalLamp;
        [SerializeField] private TMP_Text signalText;
        private bool connected, open;
        private float doorAngle;
        private int targetMask, collectedMask;
        private float[] scans;
        private LocalizationService lang;
        private AudioSource audioFx;
        private Light[] suitLights;
        private float[] outdoorIntensity;
        public bool SignalRepaired { get; private set; }
        public bool DoorOpen => open;
        public bool ChamberClosed => !open && doorAngle < 1;
        public int RockTargetCount => Count(targetMask);
        public int RockCollectedCount => Count(collectedMask);
        public int AnalysisCount => prep.Research.Completed + (scans?.Count(p => p >= 1) ?? 0);
        private PreparedCargo Drive => prep.Research.Data[0];
        public bool DriveRecovered => Drive.Item.State == CargoState.Packed || Drive.Item.State == CargoState.Loaded;
        public Transform SignalTarget => connected ? reset.transform : connector.transform;
        public Transform RockTarget => deposits.Where((_,i) => (targetMask & ~collectedMask & (1 << i)) != 0).FirstOrDefault()?.transform ?? hammer.transform;
        public Transform AnalyzerTarget => doorHandle.transform;
        public Transform DriveTarget => Drive.transform;
        public CoreSample[] Chips => chips;
        public SamplingHammer Hammer => hammer;
        public event Action Changed;
        public bool canProcess => isActiveAndEnabled;
        [Serializable] public sealed class Save
        {
            public int targets, collected; public bool connected, repaired, open;
            public float[] scans; public Vector3[] positions; public Quaternion[] rotations; public int[] slots;
        }
        public void Configure(StationPreparation owner, XRSimpleInteractable plug, XRSimpleInteractable reboot, CockpitLamp lamp,
            TMP_Text screen, Transform door, XRSimpleInteractable handle, Transform port, Collider[] rocks, CoreSample[] samples, SamplingHammer tool)
        { prep = owner; connector = plug; reset = reboot; signalLamp = lamp; signalText = screen; hinge = door; doorHandle = handle; driveDock = port; deposits = rocks; chips = samples; hammer = tool; }
        private static int Count(int mask) { int n = 0; for (; mask != 0; mask >>= 1) n += mask & 1; return n; }
        private void Awake()
        {
            lang = FindAnyObjectByType<LocalizationService>(); scans = new float[chips.Length];
            audioFx = FeedbackSounds.CreateSource(transform,"Field science feedback", .75f);
            suitLights = FindObjectsByType<Light>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .Where(l=>l.name=="Forward illumination" && l.transform.parent?.parent?.name=="Suit Shoulder Lamps").ToArray();
            outdoorIntensity = suitLights.Select(l=>l.intensity).ToArray();
        }
        private void OnEnable()
        {
            connector.selectEntered.AddListener(Reseat); reset.selectEntered.AddListener(Reboot); doorHandle.selectEntered.AddListener(Door);
            foreach (var slot in prep.Research.Rack.Slots) slot.selectFilters.Add(this);
            foreach (var core in prep.Research.Cores.Concat(chips)) core.Grab.selectFilters.Add(this);
        }
        private void OnDisable()
        {
            if(suitLights!=null) for(int i=0;i<suitLights.Length;i++) if(suitLights[i]!=null) suitLights[i].intensity=outdoorIntensity[i];
            if (connector==null || reset==null || doorHandle==null || prep==null || prep.Research==null || prep.Research.Rack==null) return;
            connector.selectEntered.RemoveListener(Reseat); reset.selectEntered.RemoveListener(Reboot); doorHandle.selectEntered.RemoveListener(Door);
            foreach (var slot in prep.Research.Rack.Slots) if(slot != null) slot.selectFilters.Remove(this);
            foreach (var core in prep.Research.Cores.Concat(chips)) if(core != null) core.Grab.selectFilters.Remove(this);
        }
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable item)
        {
            if (doorAngle >= 75 || interactor == null) return true;
            foreach (var slot in prep.Research.Rack.Slots)
                if (slot == (interactor as XRSocketInteractor) || slot.IsSelecting(item)) return slot == (interactor as XRSocketInteractor) && slot.IsSelecting(item);
            return true;
        }
        private void Reseat(SelectEnterEventArgs _) => OperateSignal(false);
        private void Reboot(SelectEnterEventArgs _) => OperateSignal(true);
        private void Door(SelectEnterEventArgs _) { if(prep.CanWork) SetDoor(!open); }
        public void SetDoor(bool opened) { open = opened; FeedbackSounds.Play(audioFx, FeedbackSound.Click, .55f); Changed?.Invoke(); }
        public bool OperateSignal(bool reboot)
        {
            if (!prep.CanWork || !prep.IsFirstDay || SignalRepaired) return false;
            if (reboot && !connected) { signalLamp.Flash(); return false; }
            if (reboot) SignalRepaired = true; else connected = true;
            SignalVisual(); FeedbackSounds.Play(audioFx, FeedbackSound.Click, .65f); Changed?.Invoke(); return true;
        }
        private void SignalVisual()
        {
            connector.transform.localRotation = Quaternion.Euler(0,0,connected ? 0 : 35);
            signalLamp.State = SignalRepaired ? LampState.Done : LampState.Next;
            signalText.text = SignalRepaired ? T("无线电在线","LINK ONLINE","СВЯЗЬ ЕСТЬ") : connected ? T("按复位键","PRESS RESET","НАЖМИТЕ СБРОС") : T("旋紧插头  ·  复位","SEAT PLUG  ·  RESET","ЗАКРЕПИТЕ ШТЕКЕР  ·  СБРОС");
        }
        private string T(string zh,string en,string ru) => lang != null && lang.CurrentLanguage == GameLanguage.Russian ? ru : lang != null && lang.CurrentLanguage == GameLanguage.English ? en : zh;
        public bool Strike(Vector3 start, Vector3 end)
        {
            if (!prep.IsFirstDay || !prep.CanWork) return false;
            var delta = end-start;
            for (int i = 0; i < deposits.Length; i++)
            {
                int bit = 1 << i; if ((targetMask & ~collectedMask & bit) == 0) continue;
                var c = deposits[i]; var close = delta.sqrMagnitude > 0 ? start+delta*Mathf.Clamp01(Vector3.Dot(c.bounds.center-start,delta)/delta.sqrMagnitude) : end;
                if ((c.ClosestPoint(close)-close).sqrMagnitude > .065f*.065f) continue;
                return StrikeDeposit(c);
            }
            return false;
        }
        internal bool StrikeDeposit(Collider deposit)
        {
            int i = Array.IndexOf(deposits, deposit);
            if (!prep.IsFirstDay || !prep.CanWork || i < 0 || (targetMask & ~collectedMask & (1 << i)) == 0) return false;
            collectedMask |= 1 << i;
            var chip = chips[i]; chip.gameObject.SetActive(true);
            var drop = deposit.bounds.center + Vector3.up * (deposit.bounds.extents.y + .085f);
            chip.transform.position = chip.Body.position = drop; chip.Body.isKinematic = false; chip.Body.WakeUp();
            FeedbackSounds.Play(audioFx, FeedbackSound.Click, .9f); Changed?.Invoke(); return true;
        }
        public void NewShift()
        {
            var random = new System.Random(Guid.NewGuid().GetHashCode());
            targetMask = 0; collectedMask = 0; connected = SignalRepaired = false; open = false; doorAngle = 0;
            if (prep.IsFirstDay) foreach (int i in Enumerable.Range(0,chips.Length).OrderBy(_ => random.Next()).Take(random.Next(1,4))) targetMask |= 1 << i;
            for (int i = 0; i < chips.Length; ++i) { chips[i].gameObject.SetActive(false); deposits[i].gameObject.SetActive((targetMask & (1<<i))!=0); scans[i]=0; }
            SeatDrive(); SignalVisual();
        }
        private void SeatDrive()
        {
            Drive.gameObject.SetActive(true);
            Drive.GetComponent<ScienceArchiveDrive>().Dock();
            Drive.transform.SetPositionAndRotation(driveDock.position, driveDock.rotation);
            Drive.Item.Body.position = driveDock.position; Drive.Item.Body.rotation = driveDock.rotation;
            Drive.Item.Body.useGravity=false; Drive.Item.Body.isKinematic = true;
        }
        private int SlotOf(CoreSample core) => Array.FindIndex(prep.Research.Rack.Slots, slot => slot.IsSelecting(core.Grab));
        public Save Capture() => new Save { targets=targetMask, collected=collectedMask, connected=connected, repaired=SignalRepaired, open=open,
            scans=(float[])scans.Clone(),positions=chips.Select(c=>c.transform.position).ToArray(),rotations=chips.Select(c=>c.transform.rotation).ToArray(),slots=chips.Select(SlotOf).ToArray() };
        public void Restore(Save save)
        {
            if(save==null) return;
            targetMask=save.targets; collectedMask=save.collected; connected=save.connected; SignalRepaired=save.repaired; open=save.open; doorAngle=open?105:0;
            scans=(float[])save.scans.Clone(); hinge.localRotation=Quaternion.Euler(0,-doorAngle,0);
            for(int i=0;i<chips.Length;i++)
            {
                var c=chips[i]; if(c.Grab.isSelected) c.Grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)c.Grab);
                deposits[i].gameObject.SetActive((targetMask & (1<<i))!=0); c.gameObject.SetActive((collectedMask & (1<<i))!=0);
                c.transform.SetPositionAndRotation(save.positions[i],save.rotations[i]); c.Body.position=save.positions[i]; c.Body.rotation=save.rotations[i];
                if(!c.Body.isKinematic) {c.Body.linearVelocity=Vector3.zero;c.Body.angularVelocity=Vector3.zero;}
                if(save.slots[i]>=0) RestoreSlot(prep.Research.Rack.Slots[save.slots[i]], c);
            }
            SeatDrive(); SignalVisual(); Changed?.Invoke();
        }
        // The player-facing door filter must not reject an item that was already sealed inside at bedtime.
        internal void RestoreSlot(XRSocketInteractor slot, CoreSample sample)
        {
            slot.selectFilters.Remove(this); sample.Grab.selectFilters.Remove(this);
            try { slot.interactionManager.SelectEnter((IXRSelectInteractor)slot, (IXRSelectInteractable)sample.Grab); }
            finally { sample.Grab.selectFilters.Add(this); slot.selectFilters.Add(this); }
        }
        private void Update()
        {
            float next=Mathf.MoveTowards(doorAngle,open?105:0,Time.deltaTime*270);
            if(next!=doorAngle) {doorAngle=next; hinge.localRotation=Quaternion.Euler(0,-next,0);}
            AdvanceRocks(Time.deltaTime);
            if(lang!=null && lang.CurrentLanguage!=lastLanguage) {lastLanguage=lang.CurrentLanguage; SignalVisual();}
        }
        private GameLanguage lastLanguage;
        private void LateUpdate()
        {
            // Exterior beams are much too bright at arm's length. Use the close-work setting near the analyzer.
            for(int i=0;i<suitLights.Length;i++)
            {
                var lamp=suitLights[i]; if(lamp==null) continue;
                float distance=Vector3.Distance(lamp.transform.position,driveDock.position);
                var proportion=prep.HasPower?Mathf.SmoothStep(.016f,1f,Mathf.InverseLerp(1.35f,3.8f,distance)):1f;
                lamp.intensity=outdoorIntensity[i]*proportion;
            }
        }
        public void AdvanceRocks(float seconds)
        {
            if(!prep.CanWork || !prep.HasPower || !ChamberClosed || seconds<=0 || !float.IsFinite(seconds)) return;
            for(int i=0;i<chips.Length;i++) if(scans[i]<1 && chips[i].gameObject.activeSelf && SlotOf(chips[i])>=0)
            { scans[i]=Mathf.Min(1,scans[i]+seconds/9); if(scans[i]>=1) { Drive.CompleteResearch(); Changed?.Invoke(); } }
        }
        public string ChamberReadout()
        {
            string title=T("月样成分分析","SAMPLE SPECTROMETER","СПЕКТРОМЕТР ПРОБ");
            string state=T("打开舱门，放入样品","Open door and load sample","Откройте дверцу и внесите пробу");
            for (int i=0;i<chips.Length;i++) if (SlotOf(chips[i])>=0) { state=ScanLine(scans[i],i+1); break; }
            for (int i=0;i<prep.Research.Cores.Length;i++) if (prep.Research.SlotFor(i)>=0) {state=ScanLine(prep.Research.GetProgress(i),i); break;}
            string usb=prep.IsFirstDay ? T("USB 已锁定 · 撤离时取出","USB locked until evacuation","USB заперт до эвакуации") : Drive.ResearchReady ? T("USB 数据就绪","USB archive ready","Данные USB готовы") : T("USB 无数据","USB empty","USB пуст");
            return title+"\n"+state+"\n"+usb;
        }
        private string ScanLine(float p,int kind) => !ChamberClosed ? T("关门开始分析","Close door to scan","Закройте дверцу") : p<1 ? (prep.HasPower ? T("分析中 ","Scanning ","Анализ ")+Mathf.RoundToInt(p*100)+"%" : T("需要供电","Power required","Нет питания")) : new[]{"SiO2 47%   Al2O3 28%   FeO 8%","SiO2 45%   FeO 18%   MgO 12%","SiO2 48%   CaO 12%   Al2O3 22%"}[kind%3]+(lang!=null?lang.Format("shift.science.sim"):" (sim.)");
    }
}
