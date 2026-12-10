using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape
{
    // 登舱是舱门上的主动操作：身体必须在梯子下的区域，舱体本身始终阻挡行走。
    public sealed class HatchBoardingController : MonoBehaviour
    {
        [SerializeField] private StationMissionSession session;
        [SerializeField] private CargoInventory inventory;
        [SerializeField] private Transform hatch;
        [SerializeField] private Button button;
        [SerializeField] private XRSimpleInteractable doorInteraction;
        [SerializeField] private LocalizedText hint;
        [SerializeField] private float reachDistance = 5.5f;
        [SerializeField] private Button accessibleButton;
        [SerializeField] private LocalizedText accessibleHint;
        [SerializeField] private bool helmetScanner;
        private Canvas scanner;
        public void UseHelmetScanner() => helmetScanner = true;
        public void AddLatchCollider(Collider latch)
        {
            var shell = GetComponent<Collider>();
            if(shell!=null && !doorInteraction.colliders.Contains(shell)) doorInteraction.colliders.Add(shell);
            if(latch!=null && !doorInteraction.colliders.Contains(latch)) doorInteraction.colliders.Add(latch);
        }
        private bool requested;
        public Transform Hatch => hatch;
        public Button AccessibleButton => accessibleButton;
        public bool CanBoard => !requested && session != null && session.Mission.Phase == StationMissionPhase.Evacuation
            && session.Mission.RemainingSeconds > 0 && session.Exit.ContainsPlayer
            && (session.Mission.LifeSupport == null || session.Mission.LifeSupport.SuitWorn && session.Mission.LifeSupport.DoorOpen)
            && Vector3.Distance(session.Player.Camera.transform.position, hatch.position) <= reachDistance;
        public void Configure(StationMissionSession flow, CargoInventory cargo, Transform door,
            Button control, XRSimpleInteractable interactable, LocalizedText instructions)
        {
            session=flow; inventory=cargo; hatch=door; button=control; doorInteraction=interactable; hint=instructions;
        }
        public void ConfigureAccessiblePrompt(Button control, LocalizedText instructions, float maximumReach)
        { accessibleButton=control; accessibleHint=instructions; reachDistance=maximumReach; }
        private void OnEnable() { if (session != null) { session.Mission.PhaseChanged += OnPhase; OnPhase(session.Mission.Phase); } }
        private void Start()
        {
            if (!helmetScanner || accessibleButton == null) return;
            scanner = accessibleButton.GetComponentInParent<Canvas>(true);
            if (scanner == null) return;
            var eye = session.Player.Camera;
            scanner.transform.SetParent(eye.transform,false);
            scanner.transform.SetLocalPositionAndRotation(new Vector3(-.25f,-.048f,.92f),Quaternion.identity);
            scanner.transform.localScale = Vector3.one*.00041f;
            scanner.worldCamera = eye;
            // Put the crew decision beside the boarding key. A second independent world panel
            // would otherwise stay in the landscape even after the boarding prompt moved.
            var crewPanel = session.GetComponent<CrewPanelPresenter>()?.BoardingPanel;
            if (crewPanel != null)
            {
                var crew = (RectTransform)crewPanel.transform;
                crew.SetParent(scanner.transform,false);
                crew.localScale = Vector3.one * .91f;
                crew.localRotation = Quaternion.identity;
                crew.anchoredPosition3D = new Vector3(0,500,0);
                foreach (var graphic in crew.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            }
            var fixedDisplay = button.GetComponentInParent<Canvas>();
            if (fixedDisplay != null && fixedDisplay != scanner) fixedDisplay.gameObject.SetActive(false);
            scanner.gameObject.SetActive(CanBoard);
        }
        private void OnDisable() { if (session != null) session.Mission.PhaseChanged -= OnPhase; if(scanner!=null) scanner.gameObject.SetActive(false); }
        private void OnDestroy() { if(scanner!=null) Destroy(scanner.gameObject); }
        private void OnPhase(StationMissionPhase phase) { if (phase == StationMissionPhase.Briefing) requested=false; }
        private void Update()
        {
            bool ready=CanBoard;
            if (scanner != null && scanner.gameObject.activeSelf != ready) scanner.gameObject.SetActive(ready);
            button.interactable=ready;
            // 射线可见，但远离梯子时点击不能绕过身体距离判断。
            doorInteraction.enabled=session.Mission.Phase==StationMissionPhase.Evacuation && !requested;
            bool needsSuit=session.Mission.LifeSupport!=null&&!session.Mission.LifeSupport.SuitWorn;
            bool needsAirlock=session.Mission.LifeSupport!=null&&!session.Mission.LifeSupport.DoorOpen;
            hint.SetKey(needsSuit ? "life.board.suit_required" : needsAirlock ? "life.board.hatch_required" : ready ? "lander.hatch.ready" : "lander.hatch.approach");
            if(accessibleButton!=null) accessibleButton.interactable=ready;
            if(accessibleHint!=null) accessibleHint.SetKey(needsSuit ? "life.board.suit_required" : needsAirlock ? "life.board.hatch_required" : ready ? "boarding.ready" : "boarding.approach");
        }
        public void OnSelected(SelectEnterEventArgs args) => RequestBoarding();
        public void RequestBoarding()
        {
            if (!CanBoard || !inventory.LoadAllCarriedIntoShip()) return;
            requested=session.ConfirmExit();
            // 不调用零时间 Tick；本帧倒计时归零仍然优先判失败。
            if (requested) {button.interactable=false;if(accessibleButton!=null)accessibleButton.interactable=false;}
        }
    }
}
