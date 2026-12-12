using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace LunarEscape
{
    [RequireComponent(typeof(XRSocketInteractor))]
    public sealed class StationPatchSocket : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
    {
        [SerializeField] private StationPatchPuzzle puzzle;
        [SerializeField] private int identity;
        [SerializeField] private CockpitLamp lamp;
        [SerializeField] private StationPatchModule installed;
        private XRSocketInteractor socket;
        private AudioSource audioSource;
        public XRSocketInteractor Socket => socket != null ? socket : GetComponent<XRSocketInteractor>();
        public int Identity => identity;
        public int Digit
        {
            get
            {
                var module = installed;
                if (module == null && Socket.firstInteractableSelected is Component block)
                    block.TryGetComponent(out module);
                return module != null && module.Puzzle == puzzle ? module.Identity : -1;
            }
        }
        public void Seal(StationPatchModule module)
        {
            installed = module;
            Socket.enabled = false;
            module.gameObject.SetActive(true);
            module.transform.SetPositionAndRotation(Socket.attachTransform.position, Socket.attachTransform.rotation);
        }
        public bool Correct => puzzle != null && !puzzle.IsResetting &&
            (puzzle.IsEquation ? puzzle.EquationMatches : Digit == identity);
        public bool canProcess => isActiveAndEnabled;
        public void Configure(StationPatchPuzzle owner, int id, CockpitLamp indicator)
        { puzzle = owner; identity = id; lamp = indicator; }
        private void Awake()
        {
            socket = GetComponent<XRSocketInteractor>();
            audioSource = FeedbackSounds.CreateSource(transform, "Patch Socket Audio", 1);
        }
        private void OnEnable()
        {
            Socket.selectFilters.Add(this); Socket.hoverFilters.Add(this);
            Socket.selectEntered.AddListener(Inserted);
        }
        private void OnDisable()
        {
            Socket.selectFilters.Remove(this); Socket.hoverFilters.Remove(this);
            Socket.selectEntered.RemoveListener(Inserted);
        }
        private bool Accept(object value) => puzzle != null && puzzle.Active && value is Component c
            && c.TryGetComponent<StationPatchModule>(out var module) && module.Puzzle == puzzle;
        public bool Process(IXRSelectInteractor hand, IXRSelectInteractable item) => hand.IsSelecting(item) || Accept(item);
        public bool Process(IXRHoverInteractor hand, IXRHoverInteractable item) => Accept(item);
        private void Inserted(SelectEnterEventArgs args)
        {
            if (!Accept(args.interactableObject)) { Clear(); return; }
            FeedbackSounds.Play(audioSource, Correct ? FeedbackSound.Click : FeedbackSound.Knock, .7f);
            puzzle.Inserted(this);
        }
        private void Update()
        {
            if (lamp == null) return;
            if (Correct) lamp.State = LampState.Done;
            else if (!Socket.hasSelection) lamp.State = puzzle != null && puzzle.Active ? LampState.Next : LampState.Off;
            else if (puzzle.IsEquation && (puzzle.Sockets[0].Digit < 0 || puzzle.Sockets[1].Digit < 0))
                lamp.State = LampState.Busy;
            else lamp.State = LampState.Fault;
        }
        public void Clear()
        {
            if (Socket.hasSelection && Socket.interactionManager != null)
                Socket.interactionManager.SelectExit((IXRSelectInteractor)Socket, Socket.firstInteractableSelected);
        }
    }
}
