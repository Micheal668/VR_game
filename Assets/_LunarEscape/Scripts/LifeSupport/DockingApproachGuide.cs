using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape
{
    // 对接廊道固定在轨道器接口坐标系，飞过的门逐个消失。
    public sealed class DockingApproachGuide : MonoBehaviour
    {
        [SerializeField] private DockingMission docking;
        [SerializeField] private LineRenderer ring;
        private static readonly float[] GateDistances = { 1.8f, 4.5f, 9f, 16f, 24f };
        private readonly LineRenderer[] gates = new LineRenderer[GateDistances.Length];
        private AudioSource source;
        private bool wasAssisting;
        private DockingState previousState;

        public LineRenderer Ring => ring;
        public void Configure(DockingMission controller, LineRenderer indicator) { docking = controller; ring = indicator; }

        private void Awake()
        {
            source = FeedbackSounds.CreateSource(transform, "Docking guidance audio", 0);
            if (ring == null) return;
            SetHexagon(ring, 1.05f);
            for (int i = 0; i < gates.Length; i++)
            {
                float distance = GateDistances[i];
                var gate = new GameObject("Approach gate " + (i + 1));
                gate.layer = ring.gameObject.layer;
                gate.transform.SetParent(ring.transform, false);
                gate.transform.localPosition = Vector3.back * distance;
                var line = gates[i] = gate.AddComponent<LineRenderer>();
                line.sharedMaterial = ring.sharedMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.widthMultiplier = .04f + .004f * distance;
                line.startColor = line.endColor = Color.Lerp(new Color(.16f, .94f, .92f), new Color(.16f, .46f, 1f), i / (float)(gates.Length - 1));
                SetHexagon(line, 1.10f + .06f * distance);
                line.enabled = false;
            }
        }

        private static void SetHexagon(LineRenderer line, float radius)
        {
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 6;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0));
            }
        }

        private void LateUpdate()
        {
            if (docking == null || ring == null) return;
            bool locked = docking.State == DockingState.Capturing || docking.State == DockingState.Docked;
            ring.enabled = docking.Active || locked;
            var tint = locked || docking.AssistanceActive ? new Color(.24f, 1, .58f) : new Color(1, .23f, .13f);
            ring.startColor = ring.endColor = tint;
            ring.widthMultiplier = locked ? .065f : .05f;
            // 以玩家接口到每扇门的轴向距离控制可见性，倒车时会重新显示。
            for (int i = 0; i < gates.Length; i++)
                gates[i].enabled = docking.Active && -docking.Position.z > GateDistances[i] + .55f;
            if (docking.AssistanceActive && !wasAssisting) FeedbackSounds.Play(source, FeedbackSound.Chime, .4f);
            if (docking.State == DockingState.Docked && previousState != DockingState.Docked) FeedbackSounds.Play(source, FeedbackSound.Clunk, .6f);
            wasAssisting = docking.AssistanceActive;
            previousState = docking.State;
        }
    }
}
