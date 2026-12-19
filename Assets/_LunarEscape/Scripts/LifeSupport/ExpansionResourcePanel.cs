using TMPro;
using UnityEngine;

namespace LunarEscape
{
    public sealed class ExpansionResourcePanel : MonoBehaviour
    {
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private TMP_Text label;
        [SerializeField] private bool oxygen;
        private LocalizationService language;
        public void Configure(LifeSupportMission source, TMP_Text text, bool oxygenPanel) { life=source; label=text; oxygen=oxygenPanel; }
        private void Awake() => language=FindAnyObjectByType<LocalizationService>();
        private float refreshAt;
        private void Update()
        {
            if (life == null || label == null || language == null || Time.unscaledTime < refreshAt) return;
            refreshAt = Time.unscaledTime + .12f;
            string load = (life.BasePowerRate / life.Config.BasePowerRate).ToString("0.#");
            if (!oxygen)
            {
                label.text = language.Format("flow.power", life.BasePower.ToString("0.0"), load);
                return;
            }
            string reserve = life.BaseOxygen.ToString("0.0");
            string loss = (life.BaseOxygenRate * 60).ToString("0.0");
            label.color = life.HighFlow && life.BaseOxygen > 0 ? new Color(.36f,1,.77f) : new Color(1,.74f,.38f);
            if (life.DoorOpen || life.BaseOxygen <= 0) label.text = language.Format("flow.exhausted");
            else if (life.BasePower <= 0) label.text = language.Format("flow.offline", reserve);
            else if (life.HighFlow) label.text = language.Format("flow.raised", reserve, loss, load);
            else label.text = language.Format("flow.normal", reserve, loss, Mathf.RoundToInt(life.Station.RepairTask.Progress*100));
        }
    }
}
