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
        public Transform CabinModel
        {
            get
            {
                var compartment = Orion.Find("Orion crew compartment");
                if (compartment == null) return null;
                foreach (Transform child in compartment)
                    if (child.Find("Bell pressure shell") != null) return child;
                return null;
            }
        }
        [field: SerializeField] public ArtemisLanderVisual PayloadLander { get; private set; }
        [field: SerializeField] public Transform[] PayloadFairings { get; private set; } = new Transform[0];
        [SerializeField] private Vector3 orionHome;
        [SerializeField] private Quaternion orionFacing;
        [SerializeField] private GameObject orbitalHardware;
        [SerializeField] private Transform[] wingHinges;
        [SerializeField] private Transform[] boardingMonitorParts;
        [SerializeField] private Vector3[] boardingMonitorHomes;

        private void Awake()
        {
            // Existing serialized prologues use the same eye box as newly built capsules.
            if (Seat != null && Seat.parent == Orion) Seat.localPosition = CrewCapsuleLayout.PlayerEye;
        }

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

        public void SetHatchClosure(float fraction)
        {
            if (HatchDoor == null) return;
            HatchDoor.SetActive(true);
            fraction = Mathf.Clamp01(fraction);
            HatchDoor.transform.localPosition = Vector3.Lerp(CrewCapsuleLayout.OpenHatchOffset, Vector3.zero, fraction);
            // 登舱时侧屏连同支架沿滑轨后退，让开背包；关门后回到共同的飞行布局。
            if (boardingMonitorParts == null || boardingMonitorHomes == null) return;
            for (int i = 0; i < boardingMonitorParts.Length; i++)
                if (boardingMonitorParts[i] != null)
                    boardingMonitorParts[i].localPosition = boardingMonitorHomes[i] + Vector3.back * (.36f * (1-fraction));
        }

        public void ConfigureBoardingMonitor(Transform[] parts)
        {
            boardingMonitorParts = parts;
            boardingMonitorHomes = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) boardingMonitorHomes[i] = parts[i].localPosition;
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
            if (t < LaunchCinematic.TranspositionClearTime)
            {
                position = Vector3.Lerp(orionHome, clear, LaunchCinematic.Ease(LaunchCinematic.TranspositionStartTime, LaunchCinematic.TranspositionClearTime, t));
                rotation = orionFacing;
            }
            else if (t < LaunchCinematic.TranspositionTurnTime)
            {
                position = clear;
                rotation = Quaternion.Slerp(orionFacing, turn, LaunchCinematic.Ease(LaunchCinematic.TranspositionClearTime, LaunchCinematic.TranspositionTurnTime, t));
            }
            else
            {
                position = Vector3.Lerp(clear, dock, LaunchCinematic.Ease(LaunchCinematic.TranspositionTurnTime, LaunchCinematic.TranspositionEndTime, t));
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
