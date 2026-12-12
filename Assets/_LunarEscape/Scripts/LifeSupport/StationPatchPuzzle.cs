using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    // Both puzzles use real grab objects and XR sockets. The circuit panel has colored
    // cable ends; laboratory modules have different silhouettes and the same connector marks.
    public sealed class StationPatchPuzzle : MonoBehaviour
    {
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private HabitatBreaker requiredPower;
        [SerializeField] private StationPatchSocket[] sockets = Array.Empty<StationPatchSocket>();
        [SerializeField] private StationPatchModule[] modules = Array.Empty<StationPatchModule>();
        [SerializeField] private TMP_Text status;
        [SerializeField] private bool penalizeErrors;
        private int lastAttempt = -1;
        private LocalizationService language;
        private int resetUntilFrame;
        public bool IsResetting { get; private set; }
        public event Action WrongConnection;
        public event Action Changed;
        public bool Active => life != null && lastAttempt == life.AttemptNumber && !IsResetting && life.IsGroundActive && (requiredPower == null || requiredPower.IsOn);
        [SerializeField] private bool equation;
        [SerializeField] private bool online;
        public bool Online => online;
        public bool IsEquation => equation;
        public bool SolvedThisAttempt { get; private set; }
        [SerializeField] private TMP_Text operatorLabel, answerLabel;
        public void SetEquationLabels(TMP_Text sign,TMP_Text answerText) {operatorLabel=sign; answerLabel=answerText;}
        public int Answer { get; private set; }
        public int Operation { get; private set; }
        public int Value(int a,int b) => Operation == 0 ? a+b : Operation == 1 ? a-b : a*b;
        public bool EquationMatches => equation && !IsResetting && sockets.Length==2 && sockets[0].Digit>=0 && sockets[1].Digit>=0 && Value(sockets[0].Digit,sockets[1].Digit)==Answer;
        public void ConfigureEquation(StationPatchSocket[] ports,StationPatchModule[] digits) { sockets=ports; modules=digits; equation=true; }
        // 正常班次保留已经接好的实物，不参与事故计分，也不接受玩家误拔。
        public void ConfigureOnline()
        {
            online = true;
            life = null;
            requiredPower = null;
            foreach (var module in modules)
            {
                module.GetComponent<XRGrabInteractable>().enabled = false;
                module.GetComponent<Rigidbody>().isKinematic = true;
                module.gameObject.SetActive(!equation);
            }
            for (int i = 0; i < sockets.Length; ++i)
            {
                var slot = sockets[i];
                var plug = Array.Find(modules, m => m.Identity == (equation ? i + 2 : slot.Identity));
                slot.Seal(plug);
            }
        }
        public bool IsSolved
        {
            get
            {
                if (IsResetting || sockets.Length == 0) return false;
                foreach (var socket in sockets) if (socket == null || !socket.Correct) return false;
                return true;
            }
        }
        public StationPatchSocket[] Sockets => sockets;
        public StationPatchModule[] Modules => modules;
        public static string Mark(int identity) => identity switch { 0 => "+", 1 => "=", 2 => "X", _ => "?" };
        public void Configure(LifeSupportMission source, HabitatBreaker power, StationPatchSocket[] ports,
            StationPatchModule[] plugs, TMP_Text readout, bool penalties)
        { life = source; requiredPower = power; sockets = ports; modules = plugs; status = readout; penalizeErrors = penalties; }
        private void Awake()
        {
            language = FindAnyObjectByType<LocalizationService>();
            if (online && equation) { Operation = 0; Answer = 5; }
        }
        private string Text(string zh, string en, string ru) => language != null && language.CurrentLanguage == GameLanguage.English ? en
            : language != null && language.CurrentLanguage == GameLanguage.Russian ? ru : zh;

        private void Update()
        {
            if (online)
            {
                status.text = language.Format("prep.station.normal");
                status.color = new Color(.35f, 1, .7f);
                if (equation) { operatorLabel.text = "+"; answerLabel.text = "= 5"; }
                return;
            }
            if (life == null) return;
            if (lastAttempt != life.AttemptNumber) { lastAttempt = life.AttemptNumber; ResetPuzzle(); }
            if (IsResetting && Time.frameCount > resetUntilFrame)
            {
                IsResetting = false;
                foreach (var socket in sockets) socket.Socket.socketActive = true;
            }
            if (status == null) return;
            if(equation) {
                string d(int i) => sockets[i].Digit<0 ? "□" : sockets[i].Digit.ToString();
                string op = Operation==0?"+":Operation==1?"−":"×";
                if(operatorLabel!=null) operatorLabel.text=op;
                if(answerLabel!=null) answerLabel.text="= "+Answer;
                status.text = !Active ? Text("先恢复备用电源", "RESTORE BACKUP POWER", "ВОССТАНОВИТЕ ПИТАНИЕ")
                    : d(0)+"   "+op+"   "+d(1)+"   =   "+Answer;
                status.color = IsSolved ? new Color(.35f,1,.7f) : Color.white;
                return;
            }
            int connected = 0;
            foreach (var socket in sockets) if (socket.Correct) ++connected;
            status.text = requiredPower != null && !requiredPower.IsOn ? Text("先恢复备用电源", "RESTORE BACKUP POWER", "ВОССТАНОВИТЕ ПИТАНИЕ")
                : IsSolved ? "3 / 3  OK\n" + (penalizeErrors ? Text("拉下总闸", "PULL BREAKER", "ВКЛЮЧИТЕ РУБИЛЬНИК") : Text("前往中控解锁", "CONFIRM AT CONTROL", "ПОДТВЕРДИТЕ НА ПУЛЬТЕ"))
                : connected + " / " + sockets.Length + "\n" + (penalizeErrors ? Text("按相同标记接线", "MATCH THE CABLE MARKS", "СОВМЕСТИТЕ МЕТКИ КАБЕЛЕЙ") : Text("按形状插入模块", "MATCH THE MODULE SHAPES", "СОВМЕСТИТЕ ФОРМЫ МОДУЛЕЙ"));
            status.color = IsSolved ? new Color(.35f, 1, .7f) : Color.white;
        }

        internal void Inserted(StationPatchSocket socket)
        {
            if (!Active) return;
            if (IsSolved) SolvedThisAttempt = true;
            if (!socket.Correct && penalizeErrors)
            {
                life.DrainBasePower(5);
                WrongConnection?.Invoke();
            }
            Changed?.Invoke();
        }

        public void ResetPuzzle()
        {
            if (online) return;
            SolvedThisAttempt=false;
            // Keep sockets closed until physics has observed the returned modules.
            // Otherwise their old overlap lists can immediately reinsert a plug.
            if (equation) {
                int previous = Answer, lastOp = Operation;
                do {
                    Operation = UnityEngine.Random.Range(0,3);
                    int a=UnityEngine.Random.Range(1,10), b=(a+UnityEngine.Random.Range(1,10))%10;
                    Answer=Value(Operation==1?Mathf.Max(a,b):a,Operation==1?Mathf.Min(a,b):b);
                } while (previous==Answer && lastOp==Operation);
            }
            IsResetting = true;
            resetUntilFrame = Time.frameCount + 2;
            foreach (var socket in sockets) socket.Socket.socketActive = false;
            foreach (var socket in sockets) socket.Clear();
            foreach (var module in modules)
            {
                module.gameObject.SetActive(true);
                module.GetComponent<ReturnFallenTool>().ResetToStart();
            }
            Physics.SyncTransforms();
            Changed?.Invoke();
        }
    }
}
