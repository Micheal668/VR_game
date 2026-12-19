using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    // 电缆端头与插槽通过控制器实体交互，插错只扣基地电量。
    public sealed class StationPatchPuzzle : MonoBehaviour
    {
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private StationPatchSocket[] sockets = Array.Empty<StationPatchSocket>();
        [SerializeField] private StationPatchModule[] modules = Array.Empty<StationPatchModule>();
        [SerializeField] private TMP_Text status;
        private int lastAttempt = -1;
        private LocalizationService language;
        private HabitatBreaker circuitBreaker;
        private int resetUntilFrame;
        public bool IsResetting { get; private set; }
        public event Action WrongConnection;
        public event Action Changed;
        public bool Active => life != null && lastAttempt == life.AttemptNumber && !IsResetting && life.IsGroundActive;
        [SerializeField] private bool online;
        public bool Online => online;
        public bool SolvedThisAttempt { get; private set; }
        // 正常班次保留已经接好的实物，不参与事故计分，也不接受玩家误拔。
        public void ConfigureOnline()
        {
            online = true;
            life = null;
            foreach (var module in modules)
            {
                module.GetComponent<XRGrabInteractable>().enabled = false;
                module.GetComponent<Rigidbody>().isKinematic = true;
                module.gameObject.SetActive(true);
            }
            for (int i = 0; i < sockets.Length; ++i)
            {
                var slot = sockets[i];
                var plug = Array.Find(modules, m => m.Identity == slot.Identity);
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
        public void Configure(LifeSupportMission source, StationPatchSocket[] ports,
            StationPatchModule[] plugs, TMP_Text readout)
        { life = source; sockets = ports; modules = plugs; status = readout; }
        private void Awake()
        {
            language = FindAnyObjectByType<LocalizationService>();
            if (!online) circuitBreaker = FindAnyObjectByType<HabitatBreaker>();
        }

        private void Update()
        {
            if (online || (circuitBreaker != null && circuitBreaker.IsOn && IsSolved))
            {
                bool powered = online || life.BasePower > 0;
                status.text = language.Format(online ? "prep.station.normal" : powered ? "wire.restored" : "life.base.no_power");
                status.color = powered ? new Color(.35f, 1, .7f) : new Color(1, .7f, .34f);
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
            int connected = 0;
            foreach (var socket in sockets) if (socket.Correct) ++connected;
            status.text = connected + " / " + sockets.Length + "\n" +
                language.Format(IsSolved ? "wire.switch" : "shift.wire.match");
            status.color = IsSolved ? new Color(.35f, 1, .7f) : Color.white;
        }

        internal void Inserted(StationPatchSocket socket)
        {
            if (!Active) return;
            if (IsSolved) SolvedThisAttempt = true;
            if (!socket.Correct)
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
