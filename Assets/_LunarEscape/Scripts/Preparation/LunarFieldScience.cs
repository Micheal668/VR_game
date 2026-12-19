using System;
using System.Collections.Generic;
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
        [SerializeField] private XRSimpleInteractable returnToBase;
        [SerializeField] private TMP_Text returnLabel;
        public XRSimpleInteractable ReturnToBase => returnToBase;
        public void ConfigureReturn(XRSimpleInteractable button, TMP_Text caption)
        { returnToBase = button; returnLabel = caption; }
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
        public int AnalysisCount
        {
            get
            {
                int count = prep.Research.Completed;
                if (scans != null) foreach (var progress in scans) if (progress >= 1) ++count;
                return count;
            }
        }
        public CoreSample CollectedRock => collectedMask == 0 ? null : Array.Find(chips, chip => chip.gameObject.activeSelf);
        public bool RockLoaded => CollectedRock is CoreSample rock && SlotOf(rock) >= 0;
        private ScienceArchiveDrive archive;
        public ScienceArchiveDrive Archive => archive != null ? archive : archive = Drive.GetComponent<ScienceArchiveDrive>();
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
            public float[] scans; public Vector3[] positions; public Quaternion[] rotations; public int[] slots, pockets;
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
            connector.enabled = reset.enabled = prep.IsFirstDay;
            if (returnToBase != null)
            {
                returnLabel.text = lang.Format("guide.mast_home");
                returnToBase.gameObject.SetActive(prep.IsFirstDay && SignalRepaired);
            }
            if (!prep.IsFirstDay && !SignalRepaired)
            {
                signalLamp.State = LampState.Fault;
                signalText.text = T("天线离线","ANTENNA OFFLINE","НЕТ СВЯЗИ");
                return;
            }
            signalLamp.State = SignalRepaired ? LampState.Done : LampState.Next;
            signalText.text = SignalRepaired ? T("通信塔就绪","MAST READY","АНТЕННА ГОТОВА") : connected ? T("按复位键","PRESS RESET","НАЖМИТЕ СБРОС") : T("旋紧插头  ·  复位","SEAT PLUG  ·  RESET","ЗАКРЕПИТЕ ШТЕКЕР  ·  СБРОС");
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
            // 三个候选露头每班随机标出一个，正好和两根钻芯一起装进三格腰包。
            if (prep.IsFirstDay && chips.Length > 0) targetMask = 1 << random.Next(chips.Length);
            for (int i = 0; i < chips.Length; ++i) { chips[i].gameObject.SetActive(false); deposits[i].gameObject.SetActive((targetMask & (1<<i))!=0); scans[i]=0; }
            SeatDrive(); SignalVisual();
        }
        private void SeatDrive()
        {
            Drive.gameObject.SetActive(true);
            Archive.Dock();
            Drive.transform.SetPositionAndRotation(driveDock.position, driveDock.rotation);
            Drive.Item.Body.position = driveDock.position; Drive.Item.Body.rotation = driveDock.rotation;
            Drive.Item.Body.useGravity=false; Drive.Item.Body.isKinematic = true;
        }
        private int SlotOf(CoreSample core)
        {
            var slots = prep.Research.Rack.Slots;
            for (int i = 0; i < slots.Length; ++i) if (slots[i].IsSelecting(core.Grab)) return i;
            return -1;
        }
        public Save Capture(SamplePocket pocket) => new Save { targets=targetMask, collected=collectedMask, connected=connected, repaired=SignalRepaired, open=open,
            scans=(float[])scans.Clone(),positions=chips.Select(c=>c.transform.position).ToArray(),rotations=chips.Select(c=>c.transform.rotation).ToArray(),slots=chips.Select(SlotOf).ToArray(),
            pockets=chips.Select(chip => pocket != null ? pocket.SlotFor(chip) : -1).ToArray() };
        public void Restore(Save save, SamplePocket pocket)
        {
            if(save==null) return;
            targetMask=save.targets; collectedMask=save.collected; connected=save.connected; SignalRepaired=save.repaired; open=save.open; doorAngle=open?105:0;
            scans=(float[])save.scans.Clone(); hinge.localRotation=Quaternion.Euler(0,-doorAngle,0);
            for(int i=0;i<chips.Length;i++)
            {
                var c=chips[i]; if(c.Grab.isSelected) c.Grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)c.Grab);
                deposits[i].gameObject.SetActive((targetMask & (1<<i))!=0); c.gameObject.SetActive((collectedMask & (1<<i))!=0);
                c.transform.SetPositionAndRotation(save.positions[i],save.rotations[i]); c.Body.position=save.positions[i]; c.Body.rotation=save.rotations[i];
                if (!c.gameObject.activeSelf) continue;
                c.Body.isKinematic = false;
                c.Body.linearVelocity = c.Body.angularVelocity = Vector3.zero;
                if(save.slots[i]>=0) RestoreSlot(prep.Research.Rack.Slots[save.slots[i]], c);
                else if (pocket != null) pocket.RestoreSlot(save.pockets[i], c);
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
            { scans[i]=Mathf.Min(1,scans[i]+seconds/9); if(scans[i]>=1) { Archive.SaveScan(); Changed?.Invoke(); } }
        }
        private static readonly string[] Compositions =
        {
            "SiO2 47%   Al2O3 28%   FeO 8%",
            "SiO2 45%   FeO 18%   MgO 12%",
            "SiO2 48%   CaO 12%   Al2O3 22%"
        };
        private static string Composition(int index) => Compositions[index % Compositions.Length];
        internal void CopyResults(Dictionary<CoreSample, string> records)
        {
            var research = prep.Research;
            for (int i = 0; i < research.Cores.Length; ++i)
                if (research.GetProgress(i) >= 1) records[research.Cores[i]] = Composition(i);
            for (int i = 0; i < chips.Length; ++i)
                if (scans[i] >= 1) records[chips[i]] = Composition(research.Cores.Length + i);
        }
        public string ChamberReadout()
        {
            string title=T("月样成分分析","SAMPLE SPECTROMETER","СПЕКТРОМЕТР ПРОБ");
            string state=T("打开舱门，放入样品","Open door and load sample","Откройте дверцу и внесите пробу");
            int loaded = 0, kind = 0;
            float slowest = 1;
            void Include(float progress, int type)
            {
                if (loaded == 0 || progress < slowest) { slowest = progress; kind = type; }
                ++loaded;
            }
            for (int i = 0; i < chips.Length; ++i) if (SlotOf(chips[i]) >= 0) Include(scans[i], prep.Research.Cores.Length + i);
            for (int i = 0; i < prep.Research.Cores.Length; ++i)
                if (prep.Research.SlotFor(i) >= 0) Include(prep.Research.GetProgress(i), i);
            if (loaded > 0) state = ScanLine(slowest, kind);
            title += $"   {loaded}/{prep.Research.Rack.Capacity}";
            string key = !Archive.Docked ? DriveRecovered ? "shift.usb.packed" : "shift.usb.removed"
                : !Drive.ResearchReady ? "shift.usb.empty"
                : prep.IsFirstDay ? "shift.usb.saved" : "shift.usb.take";
            string usb = lang == null ? "USB" : key == "shift.usb.saved"
                ? lang.Format(key, Archive.RecordedSamples) : lang.Format(key);
            return title+"\n"+state+"\n"+usb;
        }
        private string ScanLine(float progress, int kind)
        {
            if (!ChamberClosed) return T("关门开始分析","Close door to scan","Закройте дверцу");
            if (progress >= 1) return Composition(kind) + (lang != null ? lang.Format("shift.science.sim") : " (sim.)");
            if (!prep.HasPower) return T("需要供电","Power required","Нет питания");
            return T("分析中 ","Scanning ","Анализ ") + Mathf.FloorToInt(progress * 100) + "%";
        }
    }
}
