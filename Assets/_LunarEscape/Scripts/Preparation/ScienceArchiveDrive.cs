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
        internal void Dock() => detached = false;
        public bool ShiftAllowsRemoval => preparation != null && !preparation.IsFirstDay;
        public void Configure(StationPreparation value) => preparation = value;
        private void OnEnable() => GetComponent<XRGrabInteractable>().selectEntered.AddListener(Removed);
        private void OnDisable() => GetComponent<XRGrabInteractable>().selectEntered.RemoveListener(Removed);
        private void Removed(SelectEnterEventArgs args)
        {
            if (!ShiftAllowsRemoval || !GetComponent<PreparedCargo>().ResearchReady) return;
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
