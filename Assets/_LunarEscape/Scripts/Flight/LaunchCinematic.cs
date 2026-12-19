using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape
{
    public enum LaunchPhase { Boarding, Liftoff, BoosterSeparation, CoreSeparation, EarthOrbit, LunarTransfer, LunarOrbit,
        Countdown, KarmanLine, Transposition, TransitCoast, MainEngineCutoff }

    // 同一组合体始终在同一坐标系中；高度、空气和分离均由这条时间线驱动。
    // 航程经过时间压缩，几何与飞行流程服务教学，不求解真实轨道力学。
    public sealed class LaunchCinematic : MonoBehaviour
    {
        public const float OutboundFlightSpeed = 10;
        public const float BoardingEnd = 24, IgnitionTime = 34;
        public const float BoardingViewLockStart = 12, BoardingViewLockEnd = 22;
        public const float PitchOverTime = IgnitionTime + ArtemisAscentSchedule.TowerClearSeconds / ArtemisAscentSchedule.Compression;
        public const float MaxQTime = IgnitionTime + ArtemisAscentSchedule.MaxQSeconds / ArtemisAscentSchedule.Compression;
        public const float BoosterReleaseTime = IgnitionTime + ArtemisAscentSchedule.BoosterSeparationSeconds / ArtemisAscentSchedule.Compression;
        public const float TowerReleaseTime = IgnitionTime + ArtemisAscentSchedule.EscapeTowerSeconds / ArtemisAscentSchedule.Compression;
        public const float MainEngineCutoffTime = IgnitionTime + ArtemisAscentSchedule.MainEngineCutoffSeconds / ArtemisAscentSchedule.Compression;
        public const float CoreReleaseTime = IgnitionTime + ArtemisAscentSchedule.CoreSeparationSeconds / ArtemisAscentSchedule.Compression;
        public const float OrbitStartTime = CoreReleaseTime;
        public static readonly float KarmanTime = IgnitionTime + ArtemisAscentSchedule.GameSeconds(ArtemisAscentSchedule.MissionSecondsAtAltitude(100));
        // 发射后的编排保持各自时长，统一以新的初始入轨节点为起点。
        public const float InjectionTime = OrbitStartTime + 16, InjectionEndTime = OrbitStartTime + 28;
        public const float FairingReleaseTime = OrbitStartTime + 30, TranspositionStartTime = FairingReleaseTime;
        public const float TranspositionClearTime = TranspositionStartTime + 4, TranspositionTurnTime = TranspositionStartTime + 9;
        public const float TranspositionEndTime = OrbitStartTime + 44, UpperReleaseTime = OrbitStartTime + 46;
        public const float DepartureClearanceEnd = OrbitStartTime + 49, LunarViewRollStart = OrbitStartTime + 52;
        public const float TransferBlackoutStart = OrbitStartTime + 58, TransferBlackoutEnd = OrbitStartTime + 64;
        public const float TransferFullyBlackStart = OrbitStartTime + 59.5f, TransferFullyBlackEnd = OrbitStartTime + 62.5f;
        // 在黑幕下切换外景，亮起后保留同一个轨道全景，直到交给手动登月。
        public const float ArrivalShotStart = TransferFullyBlackStart;
        public const float InsertionTime = OrbitStartTime + 68, EndTime = OrbitStartTime + 82;
        [Serializable] public struct Stage
        {
            public Transform part;
            public Vector3 home;
            public Quaternion facing;
            public float release;
            public Vector3 drift, tumble;
        }
        [SerializeField] private ArtemisRocketVisual rocket;
        [SerializeField] private Transform pad, bridgeStart, bridgeEnd, bridgePivot;
        [SerializeField] private Transform crewView, rocketView;
        [SerializeField] private LaunchCrewActor[] actors;
        [SerializeField] private Stage[] stages;
        [SerializeField] private Transform earth, moon;
        [SerializeField] private LaunchExhaust exhaust;
        [SerializeField] private Material sky;
        [SerializeField] private Vector3 vehicleStart;
        [SerializeField] private Quaternion vehicleOrientation;
        private static readonly Vector3 EarthCenter = new(0, -4000, 0);
        private static readonly Vector3 MoonCenter = new(33000, 4400, 88000);
        private const float EarthRadius = 4000, EarthOrbitRadius = 5300, MoonRadius = 460, LunarOrbitRadius = 1100;
        private const float DistantMoonDiameter = 1.2f;
        private const float EarthOrbitRate = .34f, LunarOrbitRate = 2.3f, OrbitEntryAngle = 18;
        private bool playing, crewPerspective = true;
        private Material skyInstance, previousSky;
        private MaterialPropertyBlock globeProperties;
        private readonly List<Material> padMaterials = new();
        private readonly List<Color> padColours = new();
        private Renderer[] padRenderers;
        private Renderer cloudVeil;
        private Material cloudMaterial;
        public TransferArrivalShot ArrivalShot { get; private set; }
        public bool InArrivalShot => Elapsed >= ArrivalShotStart;
        public Transform CrewView => crewView;
        public Transform RocketView => rocketView;
        public Transform Earth => earth;
        public Transform Moon => moon;
        public ArtemisRocketVisual Rocket => rocket;
        public LaunchCrewActor[] Actors => actors;
        private double playhead;
        public float Elapsed => (float)playhead;
        public bool Narrating => Elapsed >= TransferFullyBlackStart && Elapsed < TransferFullyBlackEnd;
        public float Duration => EndTime;
        public LaunchPhase Phase { get; private set; }
        public int CountdownNumber => Elapsed >= BoardingEnd && Elapsed < IgnitionTime ? Mathf.CeilToInt(IgnitionTime - Elapsed) : 0;
        public float AltitudeKm => AscentAltitude(Elapsed);
        public float LaunchElapsed => Mathf.Max(0, Elapsed - IgnitionTime);
        public float LaunchMissionSeconds => ArtemisAscentSchedule.MissionSeconds(LaunchElapsed);
        public float CloudDensity => ArtemisAscentSchedule.CloudDensity(AltitudeKm);
        public float AtmosphereAmount => 1 - Ease(25, 110, AltitudeKm);
        // 舱内保持玩家视角，远月到近月的压缩位移完全在遮罩内完成。
        public float TransferFade => Ease(TransferBlackoutStart, TransferFullyBlackStart, Elapsed)
            * (1 - Ease(TransferFullyBlackEnd, TransferBlackoutEnd, Elapsed));
        public float EngineLevel => Elapsed < IgnitionTime ? 0 : Elapsed < BoosterReleaseTime ? .55f
            : Elapsed < MainEngineCutoffTime ? .36f
            : Elapsed >= InjectionTime && Elapsed < InjectionEndTime ? .18f : 0;
        public event Action Completed;

        public void Configure(ArtemisRocketVisual vehicle, Transform scenery, Transform start, Transform end, Transform pivot,
            Transform crewEye, Transform outsideEye, LaunchCrewActor[] team, Stage[] trackedStages,
            Transform earthGlobe, Transform moonGlobe, LaunchExhaust effects, Material skyMaterial)
        {
            rocket = vehicle; pad = scenery; bridgeStart = start; bridgeEnd = end; bridgePivot = pivot;
            crewView = crewEye; rocketView = outsideEye; actors = team; stages = trackedStages;
            earth = earthGlobe; moon = moonGlobe; exhaust = effects; sky = skyMaterial;
            vehicleStart = transform.InverseTransformPoint(vehicle.transform.position);
            vehicleOrientation = Quaternion.Inverse(transform.rotation) * vehicle.transform.rotation;
        }
        public void Play() { Evaluate(0); playing = true; }
        private void Update()
        {
            if (!playing) return;
            Advance(Time.deltaTime);
            if (Elapsed < Duration) return;
            playing = false; Completed?.Invoke();
        }

        public void Advance(float seconds)
        {
            if (seconds <= 0 || !float.IsFinite(seconds)) return;
            // 只在全黑时按字幕时长推进，前后的淡变和飞行仍按十倍速。
            // 双精度累积，避免高刷新率头显在长时间线末尾多出一帧字幕。
            double left = seconds, t = playhead;
            AdvanceTo(IgnitionTime, 1);
            AdvanceTo(TransferFullyBlackStart, OutboundFlightSpeed);
            AdvanceTo(TransferFullyBlackEnd, (TransferFullyBlackEnd - TransferFullyBlackStart) / FlightTransferCaption.HoldSeconds);
            Evaluate(t + left * OutboundFlightSpeed);

            void AdvanceTo(double boundary, double speed)
            {
                if (left <= 0 || t >= boundary) return;
                double span = (boundary - t) / speed;
                if (span <= left) { t = boundary; left -= span; }
                else { t += left * speed; left = 0; }
            }
        }
        public void SetCrewView(bool value)
        {
            crewPerspective = value;
            if (actors != null && actors.Length > 0) actors[^1].SetFirstPerson(value);
        }
        public void Evaluate(double seconds)
        {
            playhead = Math.Clamp(seconds, 0, Duration);
            float t = Elapsed;
            Phase = t < BoardingEnd ? LaunchPhase.Boarding : t < IgnitionTime ? LaunchPhase.Countdown
                : t < BoosterReleaseTime ? LaunchPhase.Liftoff : t < KarmanTime ? LaunchPhase.BoosterSeparation
                : t < MainEngineCutoffTime ? LaunchPhase.KarmanLine : t < CoreReleaseTime ? LaunchPhase.MainEngineCutoff
                : t < CoreReleaseTime + 4 ? LaunchPhase.CoreSeparation : t < InjectionTime ? LaunchPhase.EarthOrbit
                : t < TranspositionStartTime ? LaunchPhase.LunarTransfer
                : t < UpperReleaseTime ? LaunchPhase.Transposition : t < TransferFullyBlackEnd ? LaunchPhase.TransitCoast : LaunchPhase.LunarOrbit;
            rocket.transform.SetPositionAndRotation(FlightPoint(FlightPosition(t)), FlightFrame * FlightAttitude(t));
            rocket.SetTransposition(t);
            pad.gameObject.SetActive(true);
            bridgePivot.localRotation = Quaternion.Euler(0, 72 * Ease(BoardingEnd, IgnitionTime - 1, t), 0);
            foreach (var stage in stages) PlaceStage(stage, t);
            // 保留承力罩直到转位；乘员舱离开并清空周边后才展开太阳翼。
            rocket.SetSolarDeployment(Ease(TranspositionClearTime, TranspositionEndTime, t));
            PlaceCrew(t);
            rocket.SetHatchClosure(Ease(22, BoardingEnd, t));
            PlaceWorlds(t); PlaceExteriorView(t); exhaust.Evaluate(t);
            if (Application.isPlaying && InArrivalShot && ArrivalShot == null)
                ArrivalShot = TransferArrivalShot.Create(transform, rocket.transform,
                    new[] { rocket.Orion, rocket.PayloadLander.transform }, earth, moon, false);
            if (ArrivalShot != null) ArrivalShot.Evaluate(Mathf.InverseLerp(ArrivalShotStart, EndTime, t), InArrivalShot);
            if (Application.isPlaying) PlaceAtmosphere(t);
        }
        private Quaternion FlightFrame => transform.rotation * vehicleOrientation;
        private Vector3 FlightPoint(Vector3 offset) => transform.TransformPoint(vehicleStart + vehicleOrientation * offset);
        private static float AscentAltitude(float t)
            => ArtemisAscentSchedule.AltitudeKm(ArtemisAscentSchedule.MissionSeconds(t - IgnitionTime));
        private static float VisualAltitude(float altitudeKm)
        {
            // 低空保持约一米一单位，让完整箭体清塔；高空平滑压缩到缩小地球的轨道半径。
            // 此映射只影响画面距离，MET、云层、天空及仪表仍使用真实量纲高度。
            const float transitionKm = .17f;
            static float Asinh(float value) => Mathf.Log(value + Mathf.Sqrt(value * value + 1));
            return (EarthOrbitRadius - EarthRadius) * Asinh(altitudeKm / transitionKm)
                / Asinh(ArtemisAscentSchedule.InsertionAltitudeKm / transitionKm);
        }
        private static float AscentOrbitalAngle(float t)
        {
            float duration = OrbitStartTime - PitchOverTime;
            float u = Mathf.InverseLerp(PitchOverTime, OrbitStartTime, t), u2 = u * u, u3 = u2 * u;
            // 在初始轨道入口匹配角度和角速度，不再把末段混回较早的轨道位置。
            return (-2 * u3 + 3 * u2) * OrbitEntryAngle + (u3 - u2) * duration * EarthOrbitRate;
        }
        private static Vector3 EarthOrbit(float t)
        {
            float angle = (OrbitEntryAngle + EarthOrbitRate * (t - OrbitStartTime)) * Mathf.Deg2Rad;
            return EarthCenter + EarthOrbitRadius * new Vector3(0, Mathf.Cos(angle), Mathf.Sin(angle));
        }
        private static Vector3 MoonOrbit(float t)
        {
            float angle = LunarOrbitRate * (t - InsertionTime) * Mathf.Deg2Rad;
            return MoonCenter + LunarOrbitRadius * new Vector3(-Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }
        private static Vector3 FlightPosition(float t)
        {
            if (t < OrbitStartTime)
            {
                float angle = AscentOrbitalAngle(t) * Mathf.Deg2Rad;
                float radius = EarthRadius + VisualAltitude(AscentAltitude(t));
                return EarthCenter + radius * new Vector3(0, Mathf.Cos(angle), Mathf.Sin(angle));
            }
            if (t <= UpperReleaseTime) return EarthOrbit(t);
            if (t >= TransferFullyBlackEnd) return MoonOrbit(t);
            return TransferFlight(t).position;
        }
        private static Vector3 FlightVelocity(float t)
        {
            if (t < OrbitStartTime) return (FlightPosition(t + .025f) - FlightPosition(t - .025f)) / .05f;
            if (t <= UpperReleaseTime)
                return Vector3.Cross(Vector3.right, EarthOrbit(t) - EarthCenter) * (EarthOrbitRate * Mathf.Deg2Rad);
            if (t >= TransferFullyBlackEnd) return MoonVelocity(t);
            return TransferFlight(t).velocity;
        }
        private static Vector3 MoonVelocity(float t)
        {
            float angle = LunarOrbitRate * (t - InsertionTime) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * (LunarOrbitRadius * LunarOrbitRate * Mathf.Deg2Rad);
        }
        private static (Vector3 position, Vector3 velocity) TransferFlight(float t)
        {
            var start = EarthOrbit(UpperReleaseTime);
            var departure = Vector3.Cross(Vector3.right, start - EarthCenter) * (EarthOrbitRate * Mathf.Deg2Rad);
            var departureAcceleration = (EarthCenter - start) * Mathf.Pow(EarthOrbitRate * Mathf.Deg2Rad, 2);
            var direction = (MoonCenter - start).normalized;
            float farDistance = MoonRadius / Mathf.Sin(DistantMoonDiameter * .5f * Mathf.Deg2Rad);
            var distant = MoonCenter - direction * farDistance;
            float visibleDuration = TransferFullyBlackStart - UpperReleaseTime;
            var distantVelocity = direction * (Vector3.Distance(start, distant) * .35f / visibleDuration);
            // 先沿分离纵轴取得净空，再转入被压缩的远月轨迹。
            // 立即向数万单位外的目标弯转会让高于根节点的组合体反扫回上面级。
            float clearance = DepartureClearanceEnd - UpperReleaseTime;
            var clearanceAcceleration = departureAcceleration + departure.normalized * 8;
            float age = t - UpperReleaseTime;
            if (t < DepartureClearanceEnd)
                return (start + departure * age + clearanceAcceleration * (.5f * age * age),
                    departure + clearanceAcceleration * age);
            var cleared = start + departure * clearance + clearanceAcceleration * (.5f * clearance * clearance);
            var clearedVelocity = departure + clearanceAcceleration * clearance;
            // 可见段仍距月球四万多单位，角直径只从约0.6度增至1.2度。
            // 继承离轨的速度与加速度，使主船沿原纵轴平稳离开上面级。
            if (t < TransferFullyBlackStart)
                return SmoothFlight(cleared, clearedVelocity, clearanceAcceleration, distant, distantVelocity, Vector3.zero,
                    visibleDuration - clearance, (t - DepartureClearanceEnd) / (visibleDuration - clearance));
            // 目的地轨道镜头期间跨越剩余空间；切回主船前完成近月轨道接续。
            var finish = MoonOrbit(TransferFullyBlackEnd);
            var arrivalAcceleration = (MoonCenter - finish) * Mathf.Pow(LunarOrbitRate * Mathf.Deg2Rad, 2);
            float hiddenDuration = TransferFullyBlackEnd - TransferFullyBlackStart;
            return SmoothFlight(distant, distantVelocity, Vector3.zero, finish, MoonVelocity(TransferFullyBlackEnd),
                arrivalAcceleration, hiddenDuration, (t - TransferFullyBlackStart) / hiddenDuration);
        }
        private static (Vector3 position, Vector3 velocity) SmoothFlight(Vector3 start, Vector3 departure,
            Vector3 departureAcceleration, Vector3 finish, Vector3 arrival, Vector3 arrivalAcceleration, float duration, float progress)
        {
            // 五次曲线在两端匹配位置、速度、加速度；姿态使用解析速度，避免黑屏结束处差分跨段产生抖动。
            float u = Mathf.Clamp01(progress), v = 1 - u;
            var p1 = start + departure * (duration / 5);
            var p2 = start + departure * (2 * duration / 5) + departureAcceleration * (duration * duration / 20);
            var p3 = finish - arrival * (2 * duration / 5) + arrivalAcceleration * (duration * duration / 20);
            var p4 = finish - arrival * (duration / 5);
            var position = v*v*v*v*v*start + 5*v*v*v*v*u*p1 + 10*v*v*v*u*u*p2
                + 10*v*v*u*u*u*p3 + 5*v*u*u*u*u*p4 + u*u*u*u*u*finish;
            var velocity = (5 / duration) * (v*v*v*v*(p1-start) + 4*v*v*v*u*(p2-p1)
                + 6*v*v*u*u*(p3-p2) + 4*v*u*u*u*(p4-p3) + u*u*u*u*(finish-p4));
            return (position, velocity);
        }
        private static Quaternion FlightAttitude(float t)
        {
            // 模型纵轴与发动机推力均为 +Y，不能用默认 +Z 飞向月球。
            if (t < OrbitStartTime)
                return Quaternion.Euler((90 + OrbitEntryAngle) * Ease(PitchOverTime, OrbitStartTime, t), 0, 0);
            var velocity = FlightVelocity(t);
            if (velocity.sqrMagnitude < .000001f) velocity = Vector3.forward;
            var thrustAxis = velocity.normalized;
            var aligned = Quaternion.FromToRotation(Vector3.up, thrustAxis);
            var radial = Vector3.ProjectOnPlane(MoonCenter - FlightPosition(t), thrustAxis);
            if (radial.sqrMagnitude < .001f) return aligned;
            // 接近月球时绕纵轴缓慢滚转，使原有舷窗朝向月面，而不改变推力轴。
            var lunarView = Quaternion.LookRotation(radial.normalized, thrustAxis);
            return Quaternion.Slerp(aligned, lunarView, Ease(LunarViewRollStart, InsertionTime, t));
        }
        private void PlaceStage(Stage stage, float t)
        {
            var part = stage.part;
            bool released = t >= stage.release;
            float age = Mathf.Max(0, t - stage.release);
            var parent = released ? transform : rocket.transform;
            if (part.parent != parent) part.SetParent(parent, true);
            part.gameObject.SetActive(true);
            if (!released) { part.SetLocalPositionAndRotation(stage.home, stage.facing); return; }
            var releasePosition = FlightPosition(stage.release);
            var attitude = FlightAttitude(stage.release);
            // 分离件位于箭体根节点上方，也携带姿态转动形成的切向速度。
            const float beforeRelease = .01f;
            var angularVelocity = (attitude * stage.home
                - FlightAttitude(stage.release - beforeRelease) * stage.home) / beforeRelease;
            var velocity = FlightVelocity(stage.release) + angularVelocity;
            // 每个脱落级保留自己的惯性参考系；不再跟随正在转向的主船。
            var drift = stage.drift * age * (1 + age * .08f);
            float spinAge = Mathf.Max(0, age - 2);
            var position = releasePosition + velocity * age + attitude * (stage.home + drift);
            part.SetPositionAndRotation(FlightPoint(position), FlightFrame * attitude * stage.facing * Quaternion.Euler(stage.tumble * spinAge));
        }
        private void PlaceCrew(float t)
        {
            var lane = Vector3.ProjectOnPlane(bridgeEnd.position - bridgeStart.position, Vector3.up);
            var forward = lane.normalized; var facing = Quaternion.LookRotation(forward, Vector3.up);
            for (int i = 0; i < actors.Length; i++)
            {
                float lead = (2-i)*1.4f, begin = i*.42f, thresholdTime = 8.5f + i*3.2f;
                float walk = Mathf.InverseLerp(begin, thresholdTime, t);
                float distance = lead + (lane.magnitude - .20f - lead)*walk;
                var feet = bridgeStart.position + forward*distance;
                var seat = actors[i].Seated;
                var cabin = rocket.Orion;
                var outside = cabin.TransformPoint(CrewCapsuleLayout.HatchOutside);
                var inside = cabin.TransformPoint(CrewCapsuleLayout.HatchInside);
                var seatLocal = cabin.InverseTransformPoint(seat.position);
                var aisle = cabin.TransformPoint(new Vector3(seatLocal.x, .03f, CrewCapsuleLayout.AisleForward));
                // 先绕开右舷监视器，再穿真实门洞；从前方过道退入各自座位。
                feet = Vector3.Lerp(feet, outside, Ease(thresholdTime, thresholdTime + .65f, t));
                feet = Vector3.Lerp(feet, inside, Ease(thresholdTime + .65f, thresholdTime + 1.8f, t));
                feet = Vector3.Lerp(feet, aisle, Ease(thresholdTime + 1.8f, thresholdTime + 2.7f, t));
                var rotation = Quaternion.Slerp(facing, seat.rotation, Ease(thresholdTime, thresholdTime + .65f, t));
                float sit = Ease(thresholdTime + 2.7f, thresholdTime + 5.8f, t);
                feet = Vector3.Lerp(feet, seat.position, Ease(thresholdTime + 3.25f, thresholdTime + 5.8f, t));
                // 门槛比甲板高 5 cm；先抬身跨过密封边，再落回舱内地板。
                feet += Vector3.up * (.07f * Ease(thresholdTime + .15f, thresholdTime + .65f, t)
                    * (1-Ease(thresholdTime + 1.8f, thresholdTime + 2.3f, t)));
                // 门内侧移前收步，不能把门口最后一帧的大幅摆臂冻结在窄门中。
                float stride = Mathf.Min(1, Mathf.Max(0,t-begin)*2)
                    * (1-Ease(thresholdTime-.2f,thresholdTime+.65f,t)) * (1-sit);
                actors[i].Place(feet, rotation, distance, stride, sit, i == 2 && crewPerspective);
                if (i != 2)
                {
                    actors[i].ObserveInSeat(t, i);
                    continue;
                }
                var seatedEye = seat.InverseTransformPoint(rocket.Seat.position);
                var eyes = feet + rotation * Vector3.Lerp(new Vector3(0, 1.63f, .11f), seatedEye, sit);
                // 侧身穿门时视线仍看向舱内，跨过门槛后才转向座椅。
                var eyeRotation = Quaternion.Slerp(facing, seat.rotation,
                    Ease(thresholdTime + 1.8f, thresholdTime + 2.7f, t));
                crewView.SetPositionAndRotation(eyes, eyeRotation);
            }
        }
        private void PlaceWorlds(float t)
        {
            earth.SetPositionAndRotation(FlightPoint(EarthCenter), FlightFrame * Quaternion.Euler(8,-68+.22f*t,-23));
            moon.SetPositionAndRotation(FlightPoint(MoonCenter), FlightFrame * Quaternion.Euler(3,18+.025f*t,7));
            earth.localScale = Vector3.one * (EarthRadius*2); moon.localScale = Vector3.one * (MoonRadius*2);
            globeProperties ??= new MaterialPropertyBlock();
            float globe = Ease(ArtemisAscentSchedule.CloudTopKm, 50, AltitudeKm);
            globeProperties.SetFloat("_Visibility",globe); earth.GetComponent<Renderer>().SetPropertyBlock(globeProperties);
            earth.GetComponent<Renderer>().enabled = globe > .001f;
            globeProperties.SetFloat("_Visibility",1-AtmosphereAmount); moon.GetComponent<Renderer>().SetPropertyBlock(globeProperties);
            moon.GetComponent<Renderer>().enabled = true;
        }
        private void PlaceExteriorView(float t)
        {
            var ship = rocket.transform;
            var establishing = ship.TransformPoint(new Vector3(-96,90,-162));
            var establishingAim = ship.TransformPoint(new Vector3(7,40,0));
            var cabin = rocket.Orion;
            var bridgeEye = bridgeEnd.position + FlightFrame * new Vector3(3.05f,1.88f,-2.45f);
            // 廊桥中央跟随，离开末端护栏后再对准门洞；避免镜头沿侧墙和立柱移动。
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(10.2f,1.8f,-1.8f)),Ease(6.4f,8.8f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(9.2f,1.75f,0)),Ease(8.8f,10.2f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(3.15f,1.6f,.85f)),Ease(10.2f,16.6f,t));
            var innerHatchEye = cabin.TransformPoint(new Vector3(.75f,1.6f,1.02f));
            // 最后一名乘员先清空入口，相机再进入，在门内侧观察坐下，不从人身上超车。
            bridgeEye = Vector3.Lerp(bridgeEye,innerHatchEye,Ease(17.1f,18.7f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(0,1.6f,1.38f)),Ease(18.7f,19.6f,t));
            // 最后一人坐稳后原路穿门退出，在舱门开始关闭前留在外侧。
            bridgeEye = Vector3.Lerp(bridgeEye,innerHatchEye,Ease(20.8f,21.3f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(3.15f,1.6f,.85f)),Ease(21.3f,21.95f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(6.4f,2.5f,0)),Ease(22,BoardingEnd,t));
            var bridgeAim = Vector3.Lerp(actors[1].transform.position + Vector3.up*1.2f,
                actors[^1].transform.position + Vector3.up*1.15f,Ease(6.4f,10.5f,t));
            bridgeAim = Vector3.Lerp(bridgeAim,cabin.TransformPoint(new Vector3(-.25f,1.05f,-.45f)),Ease(16.7f,18.7f,t));
            float approach = Ease(2.5f,5,t), widen = Ease(BoardingEnd,IgnitionTime+3,t);
            var position = Vector3.Lerp(establishing,bridgeEye,approach);
            var target = Vector3.Lerp(establishingAim,bridgeAim,approach);
            position = Vector3.Lerp(position,ship.TransformPoint(new Vector3(-50,52,-120)),widen);
            target = Vector3.Lerp(target,ship.TransformPoint(new Vector3(0,48,0)),widen);
            // 上升远景平滑收拢到完整载荷组合体，分离和奔月均保留同一跟拍参照。
            var assembly = rocket.PayloadLander != null ? (rocket.Orion.position + rocket.PayloadLander.transform.position)*.5f : rocket.Orion.position;
            var radial = (earth.position-assembly).normalized;
            var lunar = (moon.position-assembly).normalized;
            // 转位时逐渐绕到月球反方向，离开上面级时便把远处月球纳入同一镜头。
            var viewAxis = Vector3.Slerp(-radial,-lunar,Ease(TranspositionStartTime,UpperReleaseTime,t));
            var side = Vector3.Cross(Vector3.up,viewAxis).normalized;
            if(side.sqrMagnitude<.01f)side=Vector3.right;
            float radius = Mathf.Lerp(48,60,Ease(TranspositionStartTime,TranspositionEndTime,t));
            var orbital = assembly + viewAxis*radius + side*22 + Vector3.up*12;
            float track = Ease(OrbitStartTime - 9, OrbitStartTime + 4, t);
            position = Vector3.Lerp(position,orbital,track); target = Vector3.Lerp(target,assembly,track);
            rocketView.SetPositionAndRotation(position,Quaternion.LookRotation(target-position,Vector3.up));
        }
        private void PlaceAtmosphere(float t)
        {
            if (skyInstance == null)
            {
                previousSky = RenderSettings.skybox; skyInstance = new Material(sky) { name="Launch sky instance" };
                RenderSettings.skybox=skyInstance;
                var copies = new Dictionary<Material,Material>();
                padRenderers = pad.GetComponentsInChildren<Renderer>(true);
                foreach(var renderer in padRenderers)
                {
                    var materials=renderer.sharedMaterials;
                    for(int i=0;i<materials.Length;i++)
                    {
                        var source=materials[i];
                        if(!copies.TryGetValue(source,out var copy))
                        {
                            copy=new Material(source); copies.Add(source,copy);
                            copy.SetFloat("_Surface",1); copy.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha); copy.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                            // 海面与陆地共用网格；淡出仍写深度，避免海面覆盖更近的地面。
                            copy.SetInt("_ZWrite",1); copy.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); copy.renderQueue=3000;
                            padMaterials.Add(copy); padColours.Add(copy.GetColor("_BaseColor"));
                        }
                        materials[i]=copy;
                    }
                    renderer.sharedMaterials=materials;
                }
                var veil=GameObject.CreatePrimitive(PrimitiveType.Quad); veil.name="Passing through launch clouds";
                veil.transform.SetParent(transform,false); Destroy(veil.GetComponent<Collider>());
                cloudVeil=veil.GetComponent<Renderer>(); cloudVeil.shadowCastingMode=ShadowCastingMode.Off;
                cloudMaterial=new Material(Shader.Find("LunarEscape/Launch Cloud Veil")); cloudVeil.sharedMaterial=cloudMaterial;
            }
            skyInstance.SetFloat("_AtmosphereBlend",AtmosphereAmount);
            float land=1-Ease(ArtemisAscentSchedule.CloudTopKm,50,AltitudeKm);
            // 全透明后停止写深度；时间线回放时恢复地面。
            foreach(var renderer in padRenderers) renderer.enabled = land > .001f;
            for(int i=0;i<padMaterials.Count;i++)
            {var colour=padColours[i];colour.a*=land;padMaterials[i].SetColor("_BaseColor",colour);}
            var eye=crewPerspective ? crewView : rocketView;
            cloudVeil.transform.SetPositionAndRotation(eye.position+eye.forward*6,eye.rotation);
            cloudVeil.transform.localScale=new Vector3(30,20,1);
            // 云层由同一高度剖面驱动；起飞初段保持完整地景，离云后才交接球面。
            float cloud=CloudDensity;
            cloudVeil.enabled=cloud>.001f;
            cloudMaterial.SetFloat("_Density",cloud);cloudMaterial.SetFloat("_FilmTime",t);
        }
        private void OnDestroy()
        {
            if(skyInstance!=null)
            {if(RenderSettings.skybox==skyInstance)RenderSettings.skybox=previousSky;Destroy(skyInstance);}
            foreach(var material in padMaterials)if(material!=null)Destroy(material);
            if(cloudMaterial!=null)Destroy(cloudMaterial);
        }
        internal static float Ease(float from,float to,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));
    }
}
