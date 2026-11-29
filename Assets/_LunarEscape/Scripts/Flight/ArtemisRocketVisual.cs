using UnityEngine;

namespace LunarEscape
{
    public sealed class ArtemisRocketVisual : MonoBehaviour
    {
        [field: SerializeField] public Transform Core { get; private set; }
        [field: SerializeField] public Transform LeftBooster { get; private set; }
        [field: SerializeField] public Transform RightBooster { get; private set; }
        [field: SerializeField] public Transform UpperStage { get; private set; }
        [field: SerializeField] public Transform Orion { get; private set; }
        [field: SerializeField] public Transform EscapeTower { get; private set; }
        [field: SerializeField] public Transform CrewHatch { get; private set; }
        [field: SerializeField] public GameObject HatchDoor { get; private set; }
        [field: SerializeField] public Transform Seat { get; private set; }
        [field: SerializeField] public Transform ExternalCamera { get; private set; }
        [field: SerializeField] public ArtemisLanderVisual PayloadLander { get; private set; }
        [field: SerializeField] public Transform[] PayloadFairings { get; private set; } = new Transform[0];
        [SerializeField] private Vector3 orionHome;
        [SerializeField] private Quaternion orionFacing;
        [SerializeField] private GameObject orbitalHardware;
        [SerializeField] private Transform[] wingHinges;

        public void Configure(Transform stages, Transform hatch, Transform eye, Transform external)
        {
            Core = stages.Find("Core");
            LeftBooster = stages.Find("LeftBooster");
            RightBooster = stages.Find("RightBooster");
            UpperStage = stages.Find("UpperStage");
            Orion = stages.Find("Orion");
            EscapeTower = stages.Find("EscapeTower");
            CrewHatch = hatch;
            HatchDoor = Orion.Find("Orion crew compartment/Hatch door").gameObject;
            Seat = eye;
            ExternalCamera = external;
        }

        public void ConfigurePayload(ArtemisLanderVisual lander, Transform[] fairings)
        {
            PayloadLander = lander; PayloadFairings = fairings;
            orionHome = Orion.localPosition; orionFacing = Orion.localRotation;
        }

        // 载荷自发射起就在罩内；转位时只移动同一艘乘员舱，不生成替身。
        public void SetTransposition(float t)
        {
            if (PayloadLander == null) return;
            var turn = Quaternion.AngleAxis(180, Vector3.forward) * orionFacing;
            var localContact = Orion.InverseTransformPoint(PayloadLander.OrbiterDockingPort.position);
            var dock = transform.InverseTransformPoint(PayloadLander.DockingPort.position) - turn * localContact;
            var clear = orionHome + Vector3.up * 15;
            Vector3 position; Quaternion rotation;
            if (t < 122)
            {
                position = Vector3.Lerp(orionHome, clear, LaunchCinematic.Ease(118, 122, t));
                rotation = orionFacing;
            }
            else if (t < 127)
            {
                position = clear;
                rotation = Quaternion.Slerp(orionFacing, turn, LaunchCinematic.Ease(122, 127, t));
            }
            else
            {
                position = Vector3.Lerp(clear, dock, LaunchCinematic.Ease(127, LaunchCinematic.TranspositionEndTime, t));
                rotation = turn;
            }
            Orion.SetLocalPositionAndRotation(position, rotation);
        }

        public void ConfigureSolarArrays(GameObject hardware, Transform[] hinges)
        {
            orbitalHardware = hardware;
            wingHinges = hinges;
            SetSolarDeployment(0);
        }

        public void SetSolarDeployment(float amount)
        {
            if (orbitalHardware == null) return;
            float fraction = Mathf.Clamp01(amount);
            orbitalHardware.SetActive(true);
            var pitch = Quaternion.Euler(86f * (1f - fraction), 0, 0);
            foreach (var hinge in wingHinges) hinge.localRotation = pitch;
        }
    }
}
