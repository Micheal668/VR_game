using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 插入状态时由机械卡扣固定。拔出后按普通物资规则收纳和装船。
    public sealed class ScienceArchiveDrive : MonoBehaviour
    {
        [SerializeField] private StationPreparation preparation;
        private bool detached;
        public bool Docked { get; private set; }
        private readonly Dictionary<CoreSample, string> records = new();
        public int RecordedSamples => records.Count;
        public bool TryRead(CoreSample sample, out string composition) => records.TryGetValue(sample, out composition);
        internal void Dock()
        {
            detached = false;
            Docked = true;
            // 换日和重试时用已恢复的样品进度重建数据，不跨场景持有旧样品对象。
            records.Clear();
            preparation.Research.Chamber.CopyResults(records);
        }
        internal void SaveScan()
        {
            if (!Docked) return;
            preparation.Research.Chamber.CopyResults(records);
            if (records.Count > 0) GetComponent<PreparedCargo>().CompleteResearch();
        }
        public bool ShiftAllowsRemoval => preparation != null && !preparation.IsFirstDay;
        public void Configure(StationPreparation value) => preparation = value;
        private void OnEnable() => GetComponent<XRGrabInteractable>().selectEntered.AddListener(Removed);
        private void OnDisable() => GetComponent<XRGrabInteractable>().selectEntered.RemoveListener(Removed);
        private void Removed(SelectEnterEventArgs args)
        {
            if (!ShiftAllowsRemoval || !GetComponent<PreparedCargo>().ResearchReady) return;
            Docked = false;
            detached = true;
        }
        private void FixedUpdate()
        {
            if (!detached) return;
            var item = GetComponent<CargoItem>();
            if (item.State != CargoState.World || item.Grab.isSelected) return;
            item.Body.isKinematic = false;
            item.Body.useGravity = true;
            detached = false;
        }
    }
}
