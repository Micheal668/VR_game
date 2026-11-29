using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LunarEscape
{
    public enum LaunchPhase { Boarding, Liftoff, BoosterSeparation, CoreSeparation, EarthOrbit, LunarTransfer, LunarOrbit,
        Countdown, KarmanLine, Transposition, TransitCoast }

    // 同一组合体始终在同一坐标系中；高度、空气和分离均由这条时间线驱动。
    // 航程经过时间压缩，几何与飞行流程服务教学，不求解真实轨道力学。
    public sealed class LaunchCinematic : MonoBehaviour
    {
        public const float BoardingEnd = 24, IgnitionTime = 34, BoosterReleaseTime = 58, TowerReleaseTime = 66;
        public const float PitchOverTime = IgnitionTime + 5;
        public const float KarmanTime = 68, CoreReleaseTime = 76, OrbitStartTime = 88, FairingReleaseTime = 118;
        public const float InjectionTime = 104, InjectionEndTime = 116, TranspositionStartTime = 118;
        public const float TranspositionEndTime = 132, UpperReleaseTime = 134;
        public const float TransferBlackoutStart = 146, TransferBlackoutEnd = 152, InsertionTime = 156, EndTime = 170;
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
        private static readonly Vector3 MoonCenter = new(6000, 800, 16000);
        private const float EarthRadius = 4000, EarthOrbitRadius = 5300, LunarOrbitRadius = 1100;
        private const float EarthOrbitRate = .34f, LunarOrbitRate = 2.3f;
        private bool playing, firstPerson;
        private Material skyInstance, previousSky;
        private MaterialPropertyBlock globeProperties;
        private readonly List<Material> padMaterials = new();
        private readonly List<Color> padColours = new();
        private Renderer[] padRenderers;
        private Renderer cloudVeil;
        private Material cloudMaterial;
        public Transform CrewView => crewView;
        public Transform RocketView => rocketView;
        public Transform Earth => earth;
        public Transform Moon => moon;
        public ArtemisRocketVisual Rocket => rocket;
        public LaunchCrewActor[] Actors => actors;
        public float Elapsed { get; private set; }
        public float Duration => EndTime;
        public LaunchPhase Phase { get; private set; }
        public int CountdownNumber => Elapsed >= BoardingEnd && Elapsed < IgnitionTime ? Mathf.CeilToInt(IgnitionTime - Elapsed) : 0;
        public float AltitudeKm => AscentAltitude(Elapsed);
        public float AtmosphereAmount => 1 - Ease(25, 110, AltitudeKm);
        public float TransferFade => Ease(TransferBlackoutStart, TransferBlackoutStart + 1.5f, Elapsed)
            * (1 - Ease(TransferBlackoutEnd - 1.5f, TransferBlackoutEnd, Elapsed));
        public float EngineLevel => Elapsed < IgnitionTime ? 0 : Elapsed < BoosterReleaseTime ? .55f
            : Elapsed < CoreReleaseTime ? .36f : Elapsed < OrbitStartTime - 1 ? .16f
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
            Evaluate(Elapsed + Time.deltaTime);
            if (Elapsed < Duration) return;
            playing = false; Completed?.Invoke();
        }
        public void SetCrewView(bool value)
        {
            firstPerson = value;
            if (actors != null && actors.Length > 0) actors[^1].SetFirstPerson(value);
        }
        public void Evaluate(float seconds)
        {
            Elapsed = Mathf.Clamp(seconds, 0, Duration);
            float t = Elapsed;
            Phase = t < BoardingEnd ? LaunchPhase.Boarding : t < IgnitionTime ? LaunchPhase.Countdown
                : t < BoosterReleaseTime ? LaunchPhase.Liftoff : t < KarmanTime ? LaunchPhase.BoosterSeparation
                : t < CoreReleaseTime ? LaunchPhase.KarmanLine : t < OrbitStartTime ? LaunchPhase.CoreSeparation
                : t < InjectionTime ? LaunchPhase.EarthOrbit : t < TranspositionStartTime ? LaunchPhase.LunarTransfer
                : t < UpperReleaseTime ? LaunchPhase.Transposition : t < InsertionTime ? LaunchPhase.TransitCoast : LaunchPhase.LunarOrbit;
            rocket.transform.SetPositionAndRotation(FlightPoint(FlightPosition(t)), FlightFrame * FlightAttitude(t));
            rocket.SetTransposition(t);
            pad.gameObject.SetActive(true);
            bridgePivot.localRotation = Quaternion.Euler(0, 72 * Ease(BoardingEnd, IgnitionTime - 1, t), 0);
            foreach (var stage in stages) PlaceStage(stage, t);
            // 保留承力罩直到转位；乘员舱离开并清空周边后才展开太阳翼。
            rocket.SetSolarDeployment(Ease(TranspositionStartTime + 4, TranspositionEndTime, t));
            PlaceCrew(t);
            if (rocket.HatchDoor != null)
            {
                rocket.HatchDoor.SetActive(t >= 22);
                float close = Ease(22, BoardingEnd, t);
                rocket.HatchDoor.transform.localPosition = Vector3.Lerp(new Vector3(1.95f, 1.03f, 2), new Vector3(1.95f, 1.03f, 0), close);
            }
            PlaceWorlds(t); PlaceExteriorView(t); exhaust.Evaluate(t);
            if (Application.isPlaying) PlaceAtmosphere(t);
        }
        private Quaternion FlightFrame => transform.rotation * vehicleOrientation;
        private Vector3 FlightPoint(Vector3 offset) => transform.TransformPoint(vehicleStart + vehicleOrientation * offset);
        private static float AscentAltitude(float t)
        {
            if (t <= BoosterReleaseTime) return 50 * Ease(IgnitionTime, BoosterReleaseTime, t);
            if (t <= KarmanTime) return Mathf.Lerp(50, 100, Ease(BoosterReleaseTime, KarmanTime, t));
            if (t <= CoreReleaseTime) return Mathf.Lerp(100, 160, Ease(KarmanTime, CoreReleaseTime, t));
            return Mathf.Lerp(160, 200, Ease(CoreReleaseTime, OrbitStartTime, t));
        }
        private static Vector3 EarthOrbit(float t)
        {
            float angle = (18 + EarthOrbitRate * (t - OrbitStartTime)) * Mathf.Deg2Rad;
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
                float angle = 18 * Ease(PitchOverTime, OrbitStartTime, t) * Mathf.Deg2Rad;
                float radius = EarthRadius + AscentAltitude(t) * 6.5f;
                var climb = EarthCenter + radius * new Vector3(0, Mathf.Cos(angle), Mathf.Sin(angle));
                return Vector3.Lerp(climb, EarthOrbit(t), Ease(OrbitStartTime - 5, OrbitStartTime, t));
            }
            if (t <= UpperReleaseTime) return EarthOrbit(t);
            if (t >= InsertionTime) return MoonOrbit(t);
            float duration = InsertionTime - UpperReleaseTime, u = (t - UpperReleaseTime) / duration, v = 1 - u;
            var start = EarthOrbit(UpperReleaseTime); var finish = MoonOrbit(InsertionTime);
            var departure = Vector3.Cross(Vector3.right, start - EarthCenter) * (EarthOrbitRate * Mathf.Deg2Rad);
            var arrival = Vector3.forward * (LunarOrbitRadius * LunarOrbitRate * Mathf.Deg2Rad);
            // 位置、速度、加速度均连续，避免级间释放瞬间骤转并将接口扫回脱落级。
            var departureAcceleration = (EarthCenter - start) * Mathf.Pow(EarthOrbitRate * Mathf.Deg2Rad, 2);
            var arrivalAcceleration = (MoonCenter - finish) * Mathf.Pow(LunarOrbitRate * Mathf.Deg2Rad, 2);
            var p1 = start + departure * (duration / 5);
            var p2 = start + departure * (2 * duration / 5) + departureAcceleration * (duration * duration / 20);
            var p3 = finish - arrival * (2 * duration / 5) + arrivalAcceleration * (duration * duration / 20);
            var p4 = finish - arrival * (duration / 5);
            return v*v*v*v*v*start + 5*v*v*v*v*u*p1 + 10*v*v*v*u*u*p2
                + 10*v*v*u*u*u*p3 + 5*v*u*u*u*u*p4 + u*u*u*u*u*finish;
        }
        private static Quaternion FlightAttitude(float t)
        {
            // 模型纵轴与发动机推力均为 +Y，不能用默认 +Z 飞向月球。
            if (t < OrbitStartTime)
                return Quaternion.Euler(108 * Ease(PitchOverTime, OrbitStartTime, t), 0, 0);
            var velocity = FlightPosition(t + .025f) - FlightPosition(t - .025f);
            if (velocity.sqrMagnitude < .000001f) velocity = Vector3.forward;
            var thrustAxis = velocity.normalized;
            var aligned = Quaternion.FromToRotation(Vector3.up, thrustAxis);
            var radial = Vector3.ProjectOnPlane(MoonCenter - FlightPosition(t), thrustAxis);
            if (radial.sqrMagnitude < .001f) return aligned;
            // 接近月球时绕纵轴缓慢滚转，使原有舷窗朝向月面，而不改变推力轴。
            var lunarView = Quaternion.LookRotation(radial.normalized, thrustAxis);
            return Quaternion.Slerp(aligned, lunarView, Ease(140, InsertionTime, t));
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
            var velocity = (FlightPosition(stage.release + .025f) - FlightPosition(stage.release - .025f)) / .05f;
            var attitude = FlightAttitude(stage.release);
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
                float lead = (2-i)*1.4f, begin = i*.42f, thresholdTime = 11.7f + i*1.6f;
                float walk = Mathf.InverseLerp(begin, thresholdTime, t);
                float distance = lead + (lane.magnitude + .55f - lead)*walk;
                var threshold = bridgeEnd.position + forward*.55f;
                var feet = bridgeStart.position + forward*distance;
                float inside = Ease(thresholdTime, thresholdTime + 2.2f, t);
                var seat = actors[i].Seated;
                var stand = seat.position + seat.up * .08f;
                feet = Vector3.Lerp(feet, stand, inside);
                var rotation = Quaternion.Slerp(facing, seat.rotation, Ease(thresholdTime + .8f, thresholdTime + 2.8f, t));
                float sit = Ease(thresholdTime + 2.8f, thresholdTime + 5.8f, t);
                feet = Vector3.Lerp(feet, seat.position, sit);
                float stride = Mathf.Min(1, Mathf.Max(0,t-begin)*2)*(1-inside);
                actors[i].Place(feet, rotation, distance, stride, sit, firstPerson && i == 2);
                if (i != 2) continue;
                var eyes = feet + rotation*new Vector3(0,1.63f,.11f);
                crewView.SetPositionAndRotation(Vector3.Lerp(eyes, rocket.Seat.position, sit), Quaternion.Slerp(rotation, rocket.Seat.rotation, sit));
            }
        }
        private void PlaceWorlds(float t)
        {
            earth.SetPositionAndRotation(FlightPoint(EarthCenter), FlightFrame * Quaternion.Euler(8,-68+.22f*t,-23));
            moon.SetPositionAndRotation(FlightPoint(MoonCenter), FlightFrame * Quaternion.Euler(3,18+.025f*t,7));
            earth.localScale = Vector3.one * (EarthRadius*2); moon.localScale = Vector3.one * 920;
            globeProperties ??= new MaterialPropertyBlock();
            float globe = Ease(5, 35, AltitudeKm);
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
            // 从廊桥侧面移到最后一名乘员身后，经真实舱口进入；舱内回看座椅才能看清连续坐下。
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(7.4f,1.75f,0)),Ease(6.4f,10.5f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(3.15f,1.6f,0)),Ease(10.5f,15.6f,t));
            var innerHatchEye = cabin.TransformPoint(new Vector3(1.55f,1.6f,0));
            bridgeEye = Vector3.Lerp(bridgeEye,innerHatchEye,Ease(15.6f,16.35f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(.95f,1.6f,1.2f)),Ease(16.35f,17.25f,t));
            // 最后一人坐稳后原路穿门退出，在舱门开始关闭前留在外侧。
            bridgeEye = Vector3.Lerp(bridgeEye,innerHatchEye,Ease(20.8f,21.4f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(3.15f,1.6f,0)),Ease(21.4f,21.95f,t));
            bridgeEye = Vector3.Lerp(bridgeEye,cabin.TransformPoint(new Vector3(6.4f,2.5f,0)),Ease(22,BoardingEnd,t));
            var bridgeAim = Vector3.Lerp(actors[1].transform.position + Vector3.up*1.2f,
                actors[^1].transform.position + Vector3.up*1.15f,Ease(6.4f,10.5f,t));
            bridgeAim = Vector3.Lerp(bridgeAim,cabin.TransformPoint(new Vector3(0,.8f,.12f)),Ease(15.6f,17.25f,t));
            float approach = Ease(2.5f,5,t), widen = Ease(BoardingEnd,IgnitionTime+3,t);
            var position = Vector3.Lerp(establishing,bridgeEye,approach);
            var target = Vector3.Lerp(establishingAim,bridgeAim,approach);
            position = Vector3.Lerp(position,ship.TransformPoint(new Vector3(-50,52,-120)),widen);
            target = Vector3.Lerp(target,ship.TransformPoint(new Vector3(0,48,0)),widen);
            // 上升远景平滑收拢到完整载荷组合体，分离和奔月均保留同一跟拍参照。
            var assembly = rocket.PayloadLander != null ? (rocket.Orion.position + rocket.PayloadLander.transform.position)*.5f : rocket.Orion.position;
            var radial = (earth.position-assembly).normalized;
            var lunar = (moon.position-assembly).normalized;
            var viewAxis = Vector3.Slerp(-radial,-lunar,Ease(UpperReleaseTime-5,TransferBlackoutStart,t));
            var side = Vector3.Cross(Vector3.up,viewAxis).normalized;
            if(side.sqrMagnitude<.01f)side=Vector3.right;
            float radius = Mathf.Lerp(48,60,Ease(TranspositionStartTime,TranspositionEndTime,t));
            var orbital = assembly + viewAxis*radius + side*22 + Vector3.up*12;
            float track = Ease(CoreReleaseTime+3,OrbitStartTime+4,t);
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
            float land=1-Ease(5,28,AltitudeKm);
            // 全透明后停止写深度；时间线回放时恢复地面。
            foreach(var renderer in padRenderers) renderer.enabled = land > .001f;
            for(int i=0;i<padMaterials.Count;i++)
            {var colour=padColours[i];colour.a*=land;padMaterials[i].SetColor("_BaseColor",colour);}
            var eye=firstPerson?crewView:rocketView;
            cloudVeil.transform.SetPositionAndRotation(eye.position+eye.forward*6,eye.rotation);
            cloudVeil.transform.localScale=new Vector3(30,20,1);
            // 先完整展示五秒垂直起飞，再随程序转弯平滑进入云层。
            float cloud=Ease(5,9,AltitudeKm)*(1-Ease(14,22,AltitudeKm))
                * Ease(PitchOverTime + 1, PitchOverTime + 3, t);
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
