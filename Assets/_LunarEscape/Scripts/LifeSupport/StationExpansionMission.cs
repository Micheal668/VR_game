using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LunarEscape
{
    // Owns the bedroom incident and independent crew dressing. Resource deductions use
    // LifeSupportMission's actual time steps, so pausing/retrying never leaves a second clock running.
    public sealed class StationExpansionMission : MonoBehaviour
    {
        [SerializeField] private StationMissionSession session;
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private CrewMission crew;
        [SerializeField] private GroundCrewController follower;
        [SerializeField] private HabitatBreaker breaker;
        [SerializeField] private StationPatchPuzzle circuit;
        [SerializeField] private RescueHammer hammer;
        [SerializeField] private Collider doorSeal;
        [SerializeField] private GameObject[] fractures = Array.Empty<GameObject>();
        [SerializeField] private BoxCollider bedroom;
        [SerializeField] private Transform bedroomDoor, sleepingCommander, controlPoint;
        [SerializeField] private Transform[] routeToRack = Array.Empty<Transform>();
        [SerializeField] private Behaviour[] locomotion = Array.Empty<Behaviour>();
        [SerializeField] private Light[] emergencyLights = Array.Empty<Light>();
        [SerializeField] private Image eyeCover;
        [SerializeField] private TMP_Text status;
        private bool[] locomotionBefore;
        private float[] emergencyIntensity;
        private AudioSource audioSource;
        private float introTime, dressingSeconds, commanderHypoxia;
        private const float StandDuration = 1.65f;
        private float standTime;
        private CrewWalkMotion walk;
        private Button unlockButton;
        private LocalizedText unlockLabel;
        private int doorFrame = -1;
        private int waypoint, lastAttempt = -1;
        private bool controlsLocked;
        private Vector3 doorClosed, doorOpen;
        private Vector3 standingOrigin, seatedOrigin;
        private LocalizationService language;
        private BeamBlockade blockade;
        public bool IntroComplete { get; private set; }
        public bool BedroomLocked { get; private set; }
        public bool DoorUnlocked { get; private set; }
        public bool CommanderSuited { get; private set; }
        public StationPatchPuzzle Circuit => circuit;
        public bool ReportSent { get; internal set; }
        public bool Powered => breaker.IsOn && life.BasePower > 0;
        public RescueHammer Hammer => hammer;
        public Transform BedroomDoor => bedroomDoor;
        public int DoorHits { get; private set; }
        public const int RequiredHits = 4;
        public bool CanStrike => IntroComplete && BedroomLocked && !DoorUnlocked && life.IsGroundActive
            && bedroomDoor.localPosition == doorClosed && !life.DoorOpen;
        public BoxCollider Bedroom => bedroom;
        public Transform ControlPoint => controlPoint;

        public (string key, Transform target) GroundObjective()
        {
            if (life.DoorOpen)
            {
                if (blockade != null && !blockade.Cleared && life.Player.transform.position.x < 8.5f)
                {
                    if (!blockade.HasHeldCutter) return ("guide.cutter", blockade.Cutter.transform);
                    foreach (var beam in blockade.Beams)
                        if (!beam.Dropped) return ("guide.beams", beam.transform);
                }
                return ("guide.ship", null);
            }
            if (!BedroomLocked) return ("guide.quarters", bedroomDoor);
            if (!breaker.IsOn && !circuit.IsSolved) return ("guide.wires", circuit.transform);
            if (!breaker.IsOn) return ("guide.breaker", breaker.Lever.transform);
            if (!life.Station.RepairRestored)
            {
                var point = session.Mission.RepairTask.GetComponent<RepairContact>().RepairPoint;
                foreach (var tool in tools)
                    if (tool.IsHeld) return ("guide.flow", point);
                if (tools.Length > 0) return ("guide.flow.tool", tools[0].transform);
                return ("guide.flow", point);
            }
            if (!DoorUnlocked) return hammer.IsHeld ? ("guide.breach", bedroomDoor) : ("guide.hammer", hammer.transform);
            if (!life.SuitWorn) return ("guide.suit", life.SuitRack);
            var repair = life.AirlockRepair;
            if (repair != null && !repair.IsReleased)
            {
                foreach (var fault in repair.Faults)
                {
                    if (fault.IsFixed) continue;
                    if (fault is FuseFault fuse)
                    {
                        if (!fuse.CoverOpen) return ("guide.cover", fuse.Cover.transform);
                        if (fuse.IsSeated(fuse.Burnt)) return ("guide.burnt", fuse.Burnt.transform);
                        return fuse.Spare.Grab.isSelected ? ("guide.insert", fuse.Socket.transform) : ("guide.spare", fuse.Spare.transform);
                    }
                    if (fault is ValveFault valve) return ("guide.valve", valve.Valve.transform);
                    if (fault is LatchFault latch)
                        foreach (var bolt in latch.Bolts)
                            if (!bolt.Released) return BoltObjective(bolt);
                }
                return ("guide.lever", repair.Lever.transform);
            }
            return !CommanderSuited && crew.CommanderHealth > 0 ? ("guide.crew", life.SuitRack) : ("guide.hatch", life.DoorControl);
        }

        private (string key, Transform target) BoltObjective(LatchBolt bolt)
        {
            RepairTool nearest = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var tool in bolt.Tools)
            {
                if (tool == null || !tool.isActiveAndEnabled) continue;
                if (tool.IsHeld && tool.Grab.firstInteractorSelecting is not UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor)
                    return ("guide.bolts", bolt.transform);
                float distance = (tool.transform.position - life.Player.transform.position).sqrMagnitude;
                if (distance < bestDistance) { nearest = tool; bestDistance = distance; }
            }
            return nearest != null ? ("guide.wrench", nearest.transform) : ("guide.bolts", bolt.transform);
        }

        public void Configure(StationMissionSession source, CrewMission team, GroundCrewController walking,
            HabitatBreaker power, StationPatchPuzzle wires, BoxCollider room,
            Transform door, Transform bedPose, Transform console, Transform[] rackRoute, Behaviour[] movement,
            Light[] redLights, Image eyelids, TMP_Text readout)
        {
            session = source; life = source.GetComponent<LifeSupportMission>(); crew = team; follower = walking;
            breaker = power; circuit = wires; bedroom = room; bedroomDoor = door;
            sleepingCommander = bedPose; controlPoint = console; routeToRack = rackRoute;
            locomotion = movement; emergencyLights = redLights; eyeCover = eyelids; status = readout;
        }
        private RepairTool[] tools;
        public void ConfigureRescue(RescueHammer mallet, Collider seal, GameObject[] damage)
        {
            hammer = mallet;
            doorSeal = seal;
            fractures = damage;
        }

        private void Awake()
        {
            language = FindAnyObjectByType<LocalizationService>();
            tools = FindObjectsByType<RepairTool>(FindObjectsSortMode.None);
            blockade = FindAnyObjectByType<BeamBlockade>(FindObjectsInactive.Include);
            audioSource = FeedbackSounds.CreateSource(transform, "Bedroom Incident Audio", 0);
            unlockButton = controlPoint.GetComponentInChildren<Button>(true);
            if (unlockButton != null) unlockLabel = unlockButton.GetComponentInChildren<LocalizedText>(true);
            doorClosed = bedroomDoor.localPosition; doorOpen = doorClosed + Vector3.up * 2.65f;
            emergencyIntensity = new float[emergencyLights.Length];
            for (int i = 0; i < emergencyLights.Length; i++) emergencyIntensity[i] = emergencyLights[i].intensity;
        }
        private void OnEnable()
        {
            if (life == null) return;
            life.GroundTimeAdvanced += Advance;
        }
        private void OnDisable()
        {
            if (life != null) life.GroundTimeAdvanced -= Advance;
            UnlockControls();
            if (eyeCover != null) eyeCover.color = Color.clear;
        }
        private void ResetAttempt()
        {
            lastAttempt = life.AttemptNumber;
            walk=crew.Commander.GetComponent<CrewWalkMotion>();
            walk?.RiseFromBed(null,Vector3.zero,Quaternion.identity,0);
            IntroComplete = BedroomLocked = DoorUnlocked = CommanderSuited = false;
            introTime = dressingSeconds = commanderHypoxia = standTime = 0;
            waypoint = DoorHits = 0;
            ReportSent = false;
            doorSeal.enabled = false;
            foreach (var mark in fractures) mark.SetActive(false);
            hammer.ReturnToRack();
            follower.ResetRoute();
            crew.Commander.SetPositionAndRotation(sleepingCommander.position, sleepingCommander.rotation);
            bedroomDoor.localPosition = doorOpen;
            RefreshDoorControl();
            eyeCover.color = Color.black;
            LockControls();
            standingOrigin = session.Player.transform.position;
            seatedOrigin = standingOrigin + new Vector3(-1.0f, -.42f, 0);
            session.Player.transform.position = seatedOrigin;
            FeedbackSounds.Play(audioSource, FeedbackSound.StationAlarm, .6f);
        }
        private void LockControls()
        {
            if (controlsLocked) return;
            locomotionBefore = new bool[locomotion.Length];
            for (int i = 0; i < locomotion.Length; i++) if (locomotion[i] != null)
            { locomotionBefore[i] = locomotion[i].enabled; locomotion[i].enabled = false; }
            controlsLocked = true;
        }
        private void UnlockControls()
        {
            if (!controlsLocked) return;
            for (int i = 0; i < locomotion.Length; i++) if (locomotion[i] != null) locomotion[i].enabled = locomotionBefore[i];
            controlsLocked = false;
        }
        private void Update()
        {
            if (life == null) return;
            if (lastAttempt != life.AttemptNumber) ResetAttempt();
            if (!IntroComplete && !life.Station.IsTerminal)
            {
                introTime += Time.deltaTime;
                // Animate the origin from the bed edge to the aisle, never the tracked head.
                // Most translation happens while the eyes are still mostly closed.
                session.Player.transform.position = Vector3.Lerp(seatedOrigin, standingOrigin,
                    Mathf.SmoothStep(0, 1, (introTime - 1.5f) / 2f));
                eyeCover.color = new Color(0, 0, 0, 1 - Mathf.SmoothStep(0, 1, (introTime - 1.6f) / 2.2f));
                if (introTime >= 4.2f)
                {
                    IntroComplete = true; eyeCover.color = Color.clear; session.Player.transform.position = standingOrigin; UnlockControls();
                    if (session.Mission.Phase == StationMissionPhase.Briefing) session.BeginMission();
                }
            }
            // 手动推进任务时钟时，两次操作之间仍要让门完成行程。
            if (!session.enabled && doorFrame != Time.frameCount && !life.Station.IsTerminal) MoveDoor(Time.deltaTime);
            RefreshDoorControl();
            for (int i = 0; i < emergencyLights.Length; i++) if (emergencyLights[i] != null)
            {
                emergencyLights[i].enabled = !breaker.IsOn && life.BasePower > 0;
                emergencyLights[i].intensity = emergencyIntensity[i] * (.82f + .18f * Mathf.Sin(Time.time * 1.5f));
            }
            if (status != null) status.text = Message();
        }
        private void RefreshDoorControl()
        {
            if (unlockButton == null) return;
            unlockButton.interactable = false;
            string key = !BedroomLocked || DoorUnlocked ? "expansion.control.open" : "expansion.control.locked";
            if (unlockLabel != null && unlockLabel.Key != key) unlockLabel.SetKey(key);
        }

        private void MoveDoor(float seconds)
        {
            doorFrame = Time.frameCount;
            Vector3 target = BedroomLocked && !DoorUnlocked ? doorClosed : doorOpen;
            bedroomDoor.localPosition = Vector3.MoveTowards(bedroomDoor.localPosition, target, seconds * 7);
        }
        private string Text(string zh, string en, string ru) => language != null && language.CurrentLanguage == GameLanguage.English ? en
            : language != null && language.CurrentLanguage == GameLanguage.Russian ? ru : zh;
        private string Message()
        {
            if (!IntroComplete) return Text("警报 · 正在苏醒", "ALARM · WAKING UP", "ТРЕВОГА · ПРОБУЖДЕНИЕ");
            if (!BedroomLocked) return Text("离开卧室，检查备用电源", "LEAVE QUARTERS · CHECK BACKUP POWER", "ВЫЙДИТЕ И ПРОВЕРЬТЕ ПИТАНИЕ");
            if (!DoorUnlocked) return language.Format("rescue.panel.hits", DoorHits, RequiredHits);
            if (!CommanderSuited) return Text("队友获救，正在前往衣架穿服", "CREW RESCUED · SUITING UP", "ЭКИПАЖ СПАСЕН · НАДЕВАЕТ СКАФАНДР");
            return Text("队友已穿服：修好气闸后撤离", "CREW SUITED · REPAIR AIRLOCK AND EVACUATE", "СКАФАНДР ГОТОВ · ЭВАКУАЦИЯ");
        }
        private void Advance(float seconds)
        {
            if (!IntroComplete || life.Station.IsTerminal) return;
            var playerCenter = life.Player.transform.TransformPoint(life.Player.center);
            // 房间到走廊有方向性。头显探出门不触发，身体、头部都清空门框后立即闭锁。
            if (!BedroomLocked)
            {
                float SignedClearance(Vector3 position) => Vector3.Dot(bedroomDoor.position - position, bedroomDoor.forward);
                if (SignedClearance(playerCenter) >= life.Player.radius + .18f &&
                    SignedClearance(session.Player.Camera.transform.position) >= .18f)
                {
                    BedroomLocked = true;
                    doorSeal.enabled = true;
                    crew.TrapInBedroom();
                    RefreshDoorControl();
                    FeedbackSounds.Play(audioSource, FeedbackSound.Clunk, .9f);
                }
            }
            MoveDoor(seconds);
            if (!CommanderSuited && (life.DoorOpen || life.BaseOxygen <= 0))
            {
                commanderHypoxia += seconds;
                if (commanderHypoxia >= life.Config.SuffocationSeconds) crew.SuffocateUnsuitedCommander();
            }
            else commanderHypoxia = 0;
            if (!DoorUnlocked || CommanderSuited || crew.CommanderHealth <= 0) return;
            // 门完全升起后再起身，不把角色从床上瞬移到门外。
            if (bedroomDoor.localPosition != doorOpen) return;
            if (crew.CommanderState == CrewState.Trapped) crew.ReleaseFromBedroom();
            float remaining = seconds;
            if (standTime < StandDuration && routeToRack.Length > 0)
            {
                // 先挪到床边再落脚，保留解锁瞬间的睡姿，沿同一条路线出门。
                float step = Mathf.Min(remaining, StandDuration - standTime);
                standTime += step; remaining -= step;
                var start = sleepingCommander.position;
                var feet = routeToRack[0].position;
                float t = standTime / StandDuration;
                var position = Vector3.Lerp(start, feet, Mathf.SmoothStep(0, 1, t / .92f));
                position.y = Mathf.Lerp(start.y, feet.y, Mathf.SmoothStep(0, 1, (t - .40f) / .60f));
                var facing = routeToRack.Length > 1 ? Quaternion.LookRotation(routeToRack[1].position - feet) : routeToRack[0].rotation;
                crew.Commander.SetPositionAndRotation(position, Quaternion.Slerp(sleepingCommander.rotation, facing,
                    Mathf.SmoothStep(0, 1, t)));
                walk?.RiseFromBed(sleepingCommander,feet,facing,t);
                if (standTime < StandDuration) return;
                waypoint = 1;
            }
            while (waypoint < routeToRack.Length && remaining > 0)
            {
                var destination = routeToRack[waypoint].position;
                var delta = destination - crew.Commander.position;
                float travel = Mathf.Min(remaining, delta.magnitude / 1.5f);
                crew.Commander.position = Vector3.MoveTowards(crew.Commander.position, destination, travel * 1.5f);
                if (delta.sqrMagnitude > .001f) crew.Commander.rotation = Quaternion.RotateTowards(
                    crew.Commander.rotation, Quaternion.LookRotation(delta, Vector3.up), travel * 270);
                remaining -= travel;
                if (Vector3.Distance(crew.Commander.position, destination) < .005f) waypoint++;
            }
            if (waypoint >= routeToRack.Length)
            {
                dressingSeconds += remaining;
                if (dressingSeconds >= life.Config.DonSeconds)
                { CommanderSuited = true; follower.ResetRoute(); crew.FinishIndependentDressing(); }
            }
        }
        internal bool StrikeDoor(RescueHammer tool, Vector3 contact)
        {
            if (tool != hammer || !tool.IsHeld || !CanStrike) return false;
            Vector3 p = bedroomDoor.InverseTransformPoint(contact);
            var center = life.Player.transform.TransformPoint(life.Player.center);
            if (Mathf.Abs(p.x) > .84f || Mathf.Abs(p.y) > 1.31f || Mathf.Abs(p.z + .1f) > .18f ||
                bedroomDoor.InverseTransformPoint(center).z > -.12f || Vector3.Distance(center, contact) > 2.2f) return false;
            var mark = fractures[DoorHits++];
            mark.transform.localPosition = new Vector3(Mathf.Clamp(p.x, -.44f, .44f), Mathf.Clamp(p.y, -.90f, .90f), -.145f - DoorHits * .001f);
            mark.SetActive(true);
            DoorUnlocked = DoorHits >= RequiredHits;
            FeedbackSounds.Play(audioSource, DoorUnlocked ? FeedbackSound.Clunk : FeedbackSound.Knock, .85f);
            if (DoorUnlocked) { doorSeal.enabled = false; RefreshDoorControl(); }
            return true;
        }
    }
}
