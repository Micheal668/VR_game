using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LunarEscape
{
    public sealed class SuitHudPresenter : MonoBehaviour
    {
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private AscentMission flight;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private GameObject hud, wristControls;
        [SerializeField] private ResourceReadout oxygen, power;
        [SerializeField] private LocalizedText temperature, routeText, warning;
        [SerializeField] private RectTransform routeArrow;
        [SerializeField] private LineRenderer routeLine;
        [SerializeField] private Transform[] waypoints;
        [SerializeField] private Button[] oxygenButtons, batteryButtons;
        [SerializeField] private DayOneMission day;
        [SerializeField] private Transform boardingHandle, suitHandle, airlockButton, bedSurface;
        public Transform HighlightedSurface => marked;
        public Transform ObjectiveSurface { get; private set; }
        [SerializeField, Min(.1f)] private float highlightDistance = 4;
        public float TargetDistance { get; private set; }
        public RectTransform CompassArrow => routeArrow;
        public void ConfigureTargetSurfaces(Transform hatch, Transform grip, Transform airlock)
        { boardingHandle = hatch; suitHandle = grip; airlockButton = airlock; }
        public void ConfigureBedSurface(Transform surface) => bedSurface = surface;
        private StationExpansionMission expansion;
        private RouteChevronGuide chevrons;
        private readonly List<Vector3> path = new();
        private float nextRouteUpdate;
        private Vector3 routeOrigin;
        private string previousInstruction;
        private Transform previousTarget;
        private Vector3 nextPoint;
        private bool pointing;
        public GameObject Hud => hud;
        public GameObject WristControls => wristControls;
        public LineRenderer RouteLine => routeLine;
        public RouteChevronGuide RouteGuide => chevrons != null ? chevrons : chevrons = routeLine != null ? routeLine.GetComponent<RouteChevronGuide>() : null;
        public ResourceReadout Oxygen => oxygen;
        public ResourceReadout Power => power;

        public void ConfigureDayOne(DayOneMission mission, GameObject tasks)
        {
            Unsubscribe(); life = null; flight = null; day = mission; wristControls = tasks;
            foreach (var button in oxygenButtons) if (button != null) button.gameObject.SetActive(false);
            foreach (var button in batteryButtons) if (button != null) button.gameObject.SetActive(false);
            oxygenButtons = batteryButtons = System.Array.Empty<Button>();
        }

        public void Configure(LifeSupportMission source, AscentMission ascent, Camera camera, GameObject display, GameObject wrist,
            ResourceReadout o2, ResourceReadout battery, LocalizedText thermal, LocalizedText route, LocalizedText alert,
            RectTransform arrow, LineRenderer line, Transform[] points, Button[] useOxygen, Button[] useBattery)
        {
            Unsubscribe(); life = source; flight = ascent; playerCamera = camera; hud = display; wristControls = wrist;
            oxygen = o2; power = battery; temperature = thermal; routeText = route; warning = alert; routeArrow = arrow;
            routeLine = line; waypoints = points; oxygenButtons = useOxygen; batteryButtons = useBattery;
            if (isActiveAndEnabled) Subscribe();
        }

        private void Awake()
        {
            expansion = GetComponent<StationExpansionMission>();
            if (hud == null) return;
            hud.GetComponent<HelmetHudOverlay>()?.ConfigureGeometry(playerCamera, true);
            if (wristControls != null) wristControls.GetComponent<HelmetHudOverlay>()?.ConfigureGeometry(playerCamera, false);
            // The compass carries one instruction. Keep refill controls on the actual wrist.
            oxygen.gameObject.SetActive(false);
            power.gameObject.SetActive(false);
            foreach (var button in hud.GetComponentsInChildren<Button>(true)) button.gameObject.SetActive(false);
            var background = hud.transform.Find("Panel Background").GetComponent<Image>();
            var size = new Vector2(1120, 110);
            hud.GetComponent<RectTransform>().sizeDelta = background.rectTransform.sizeDelta = size;
            background.color = new Color(.014f, .027f, .038f, .86f);
            Layout(warning, new Vector2(-94, 0), new Vector2(870, 96), 45);
            warning.GetComponent<TMP_Text>().color = Color.white;
            Layout(routeText, new Vector2(439, -18), new Vector2(186, 50), 35);
            Layout(temperature, new Vector2(0, 90), new Vector2(1080, 58), 32);
            temperature.GetComponent<TMP_Text>().color = new Color(1, .7f, .28f);
            routeArrow.anchoredPosition = new Vector2(439, 24);
            routeArrow.localScale = Vector3.one * .8f;
            routeLine.enabled = false;
        }

        private static void Layout(LocalizedText binding, Vector2 position, Vector2 size, int fontSize)
        {
            var label = binding.GetComponent<TMP_Text>();
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * .76f;
            label.fontSizeMax = label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
        }

        private void OnEnable() { Subscribe(); Refresh(); nextRouteUpdate = 0; }
        private void OnDisable()
        {
            Unsubscribe();
            if (hud != null) hud.SetActive(false);
            if (routeLine != null) routeLine.enabled = false;
            RouteGuide?.Hide();
            MarkTarget(null);
        }

        private void Subscribe()
        {
            if (life == null) return;
            life.Changed -= Refresh; life.Changed += Refresh;
            life.Station.Changed -= Refresh; life.Station.Changed += Refresh;
            life.Inventory.Changed -= Refresh; life.Inventory.Changed += Refresh;
            flight.Changed -= Refresh; flight.Changed += Refresh;
        }

        private void Unsubscribe()
        {
            if (life == null) return;
            life.Changed -= Refresh;
            life.Station.Changed -= Refresh;
            life.Inventory.Changed -= Refresh;
            flight.Changed -= Refresh;
        }

        private void Refresh()
        {
            if (hud == null) return;
            bool active;
            if (day != null)
            {
                active = day.Current == DayOneMission.Stage.Working || day.Current == DayOneMission.Stage.Evening;
                temperature.gameObject.SetActive(false);
            }
            else
            {
                if (life == null || flight == null) return;
                bool ground = !flight.IsLocked && !life.Station.IsTerminal;
                active = ground && life.IsGroundActive && (!life.SuitWorn || life.HudPowered);
                wristControls.SetActive(ground && life.SuitWorn);
                foreach (var button in oxygenButtons) if (button != null) button.interactable = life.CanUseSupply(CargoKind.Oxygen);
                foreach (var button in batteryButtons) if (button != null) button.interactable = life.CanUseSupply(CargoKind.Battery);
                bool alert = !life.CanBreathe || life.SuitWorn && (life.SuitOxygen < 25 || life.SuitPower < 15);
                temperature.gameObject.SetActive(alert);
                if (alert) temperature.SetKey(!life.CanBreathe ? "life.hud.hypoxia" : life.SuitOxygen < 25 ? "life.hud.oxygen" : "life.hud.battery", ResourceReadout.Clock(life.SuffocationRemaining));
            }
            if (hud.activeSelf != active) nextRouteUpdate = 0;
            hud.SetActive(active);
            if (!active) MarkTarget(null);
        }

        private void LateUpdate()
        {
            if (day != null) Refresh();
            if (hud == null || !hud.activeSelf || playerCamera == null) return;
            var eye = playerCamera.transform;
            var objective = day != null ? day.Guidance() : expansion != null ? expansion.GroundObjective()
                : life.DoorOpen ? ("guide.ship", (Transform)null) : ("guide.hatch", life.DoorControl);
            if (Time.unscaledTime >= nextRouteUpdate || (eye.position - routeOrigin).sqrMagnitude > .09f
                || objective.Item1 != previousInstruction || objective.Item2 != previousTarget)
            {
                nextRouteUpdate = Time.unscaledTime + .12f;
                routeOrigin = eye.position;
                previousInstruction = objective.Item1;
                previousTarget = objective.Item2;
                if (objective.Item2 == null) BuildLanderPath(eye.position);
                else
                {
                    var goal = objective.Item2.position;
                    StationWalkway.Build(path, eye.position, Inside(eye.position), goal, Inside(goal));
                }
                warning.SetKey(objective.Item1);
                var target = objective.Item2;
                if (target == null) target = boardingHandle != null ? boardingHandle : waypoints?.Length > 0 ? waypoints[^1] : null;
                var surface = TargetSurface(target);
                nextPoint = surface != null ? surface.position : target != null ? target.position : eye.position;
                TargetDistance = Vector3.Distance(eye.position,nextPoint);
                routeText.SetKey("guide.distance", Mathf.CeilToInt(TargetDistance));
                // Keep the walkable route for diagnostics only. The visor shows a direct bearing and distance.
                routeLine.positionCount = path.Count;
                for (int i = 0; i < path.Count; i++) routeLine.SetPosition(i, path[i]);
                ObjectiveSurface = surface;
                MarkTarget(TargetDistance <= highlightDistance ? surface : null);
                pointing = target != null && Vector3.ProjectOnPlane(nextPoint-eye.position, Vector3.up).sqrMagnitude > .025f;
                routeArrow.gameObject.SetActive(pointing);
            }
            if (pointing)
            {
                var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                if (forward.sqrMagnitude < .0001f) forward = Vector3.Cross(eye.right, Vector3.up);
                var direction = Vector3.ProjectOnPlane(nextPoint - eye.position, Vector3.up);
                routeArrow.localRotation = Quaternion.Euler(0, 0, -Vector3.SignedAngle(forward, direction, Vector3.up));
            }
        }

        private Transform TargetSurface(Transform target)
        {
            if (target == null) return null;
            if (day != null && day.Bed != null && target == day.Bed.transform && bedSurface != null) return bedSurface;
            if (day != null && target == day.Airlock.transform) return day.Airlock.CycleControl;
            if (previousInstruction=="guide.crew" && suitHandle != null)
            {
                var crewRack = suitHandle.parent.parent.Find("Commander Suit Rack/Hanger bar");
                if (crewRack != null) return crewRack;
            }
            if (life != null && target == life.SuitRack && suitHandle != null) return suitHandle;
            if (life != null && target == life.DoorControl && airlockButton != null) return airlockButton;
            if (target.TryGetComponent<SupplyChargingDock>(out _))
            {
                Transform nearest=null;float best=float.PositiveInfinity;
                foreach(Transform part in target.parent)
                    if(part.name=="Dock Base")
                    {
                        float delta=(part.position-target.position).sqrMagnitude;
                        if(delta<best){best=delta;nearest=part;}
                    }
                if(nearest!=null)return nearest;
            }
            // Preserve the wire and socket colours the player needs to solve the puzzle.
            if (target.TryGetComponent<StationPatchPuzzle>(out _)) return target.Find("Patch Panel Face") ?? target;
            if (target.TryGetComponent<Canvas>(out var canvas))
            {
                var button = canvas.GetComponentInChildren<Button>();
                if (button != null) return button.transform;
            }
            return target;
        }

        private Transform marked;
        private Image markedImage;
        private Color oldImageColor;
        private Renderer[] marks=System.Array.Empty<Renderer>();
        private MaterialPropertyBlock[] previousBlocks=System.Array.Empty<MaterialPropertyBlock>();
        private void MarkTarget(Transform target)
        {
            if (marked==target) return;
            if (markedImage != null) { markedImage.color = oldImageColor; markedImage = null; }
            for(int i=0;i<marks.Length;i++) if(marks[i]!=null) marks[i].SetPropertyBlock(previousBlocks[i]);
            marked=target;marks=System.Array.Empty<Renderer>(); if(target==null)return;
            if (target.TryGetComponent<Image>(out markedImage))
            {
                oldImageColor = markedImage.color;
                markedImage.color = new Color(.14f,.76f,.64f,oldImageColor.a);
            }
            var list=new List<Renderer>();
            foreach(var r in target.GetComponentsInChildren<MeshRenderer>()) {
                // 任务提示不重涂可移动物件及其零件，也不覆盖专用灯号、仪表和电路颜色。
                if (r.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() != null ||
                    r.GetComponentInParent<CockpitLamp>() != null || r.GetComponentInParent<DustyPanel>() != null) continue;
                if(r.GetComponent<TMP_Text>()!=null || (r.bounds.center-target.position).sqrMagnitude>1.5f || r.bounds.size.magnitude>3.5f)continue;
                list.Add(r);
            }
            marks=list.ToArray();previousBlocks=new MaterialPropertyBlock[marks.Length];
            var mark=new MaterialPropertyBlock();
            for(int i=0;i<marks.Length;i++){ var prev=new MaterialPropertyBlock(); marks[i].GetPropertyBlock(prev); previousBlocks[i]=prev.isEmpty ? null : prev;
                marks[i].GetPropertyBlock(mark);mark.SetColor("_BaseColor",new Color(.14f,.87f,.70f));marks[i].SetPropertyBlock(mark);}
        }
        private bool Inside(Vector3 point)
        {
            point.y = 1f;
            return day != null ? day.InsideHabitat(point) : life.ContainsHabitat(point);
        }

        private void BuildLanderPath(Vector3 position)
        {
            path.Clear(); position.y = .065f; path.Add(position);
            if (waypoints == null || waypoints.Length < 2) return;
            int next = 1;
            float minimum = float.PositiveInfinity;
            for (int i = 1; i < waypoints.Length; i++)
            {
                var a = waypoints[i - 1].position; a.y = position.y;
                var b = waypoints[i].position; b.y = position.y;
                var segment = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(position - a, segment) / Mathf.Max(.001f, segment.sqrMagnitude));
                float distance = (position - a - segment * t).sqrMagnitude;
                if (distance < minimum) { minimum = distance; next = i; }
            }
            for (int i = next; i < waypoints.Length; i++)
            {
                var point = waypoints[i].position; point.y = position.y;
                if (Vector3.Distance(path[^1], point) > .7f) path.Add(point);
            }
        }
    }
}
