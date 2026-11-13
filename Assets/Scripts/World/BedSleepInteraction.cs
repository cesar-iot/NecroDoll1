using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Add to the bed GameObject. Assign your own confirmation panel and Yes/No buttons;
/// the script does not create any Canvas or UI objects.
/// </summary>
[DefaultExecutionOrder(-10000)]
public class BedSleepInteraction : MonoBehaviour
{
    public static bool IsMenuOpen { get; private set; }
    public static bool ShouldPauseSimulation => IsMenuOpen && activeMenuBed != null && activeMenuBed.pauseGameWhileConfirming;
    public static bool ShouldReserveInteractKey => IsMenuOpen ||
        (focusedBed != null && focusedBed.princessInRange && PickupPrompt.IsCurrentOwner(focusedBed) &&
         !PauseManager.IsPaused && !CathedralMenuUI.IsOpen && !InventoryUI.IsOpen && !CoffinResourceInvestment.IsMenuOpen && !ServantSystem.IsCommandMode && !WorldMapOverlay.IsOpen && !GameOverManager.IsGameOver);

    private static BedSleepInteraction focusedBed;
    private static BedSleepInteraction activeMenuBed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        IsMenuOpen = false;
        focusedBed = null;
        activeMenuBed = null;
    }

    [Header("INTERACTION")]
    [Tooltip("Distance horizontale maximale (plan XZ).")]
    [SerializeField, Min(0.5f)] private float interactionRange = 2.5f;
    [Tooltip("Écart vertical maximal entre les pieds de Princess et le point d'interaction (plafonné à 1,25 m pour empêcher les interactions à travers les étages).")]
    [SerializeField, Range(0.25f, 1.25f)] private float verticalInteractionRange = 0.9f;
    [Tooltip("Place ce Transform près du côté du lit où Princess doit se tenir, idéalement à hauteur de ses pieds.")]
    [SerializeField] private Transform interactionPoint;
    [Tooltip("Optional. Leave empty to find the PrincessController automatically.")]
    [SerializeField] private PrincessController princess;

    [Header("YOUR EXISTING UI — ASSIGN IN INSPECTOR")]
    [SerializeField] private GameObject sleepConfirmationPanel;
    [SerializeField] private Button yesButton;
    [SerializeField] private Button noButton;
    [SerializeField] private CanvasGroup sleepPanelCanvasGroup;

    [Header("BEHAVIOUR")]
    [SerializeField] private bool pauseGameWhileConfirming = true;
    [SerializeField] private bool debugInteraction = false;

    private bool princessInRange;
    private void Awake()
    {
        ResolveInteractionPoint();
        if (sleepConfirmationPanel != null) UIPanelVisibility.Prepare(sleepConfirmationPanel, ref sleepPanelCanvasGroup, false);
        if (yesButton != null)
        {
            yesButton.onClick.RemoveListener(ConfirmSleep);
            yesButton.onClick.AddListener(ConfirmSleep);
        }
        if (noButton != null)
        {
            noButton.onClick.RemoveListener(CloseFromButton);
            noButton.onClick.AddListener(CloseFromButton);
        }
        if (sleepConfirmationPanel != null && (yesButton == null || noButton == null))
            Debug.LogWarning("BedSleepInteraction : assigne les boutons Yes et No du panneau de sommeil dans l'Inspector.", this);
    }

    private void Update()
    {
        if (princess == null) princess = FindAnyObjectByType<PrincessController>();
        ResolveInteractionPoint();

        if (IsMenuOpen && activeMenuBed == this)
        {
            PickupPrompt.HideHintFor(this);
            // Escape closes this confirmation and is consumed so it cannot open Pause on the same frame.
            if (GameInputBindings.WasPausePressedThisFrame())
                CloseMenu(true);
            return;
        }

        if (!MenuInputController.CanUseWorldInteractions || princess == null)
        {
            princessInRange = false;
            PickupPrompt.HideHintFor(this);
            if (focusedBed == this) focusedBed = null;
            if (debugInteraction && GameInputBindings.WasPressedThisFrame(GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh)))
                Debug.LogWarning("BedSleepInteraction: R ne peut pas ouvrir le lit. Princess=" + (princess != null) +
                    ", CanUseWorldInteractions=" + MenuInputController.CanUseWorldInteractions +
                    ", Time.timeScale=" + Time.timeScale.ToString("0.##") +
                    ", Pause=" + PauseManager.IsPaused + ", CoreOpen=" + CathedralMenuUI.IsOpen + ".", this);
            return;
        }

        Transform target = interactionPoint != null ? interactionPoint : transform;
        // Clamp legacy serialized values as well as the Inspector range; the foot point prevents
        // Princess's body/root offset from allowing activation through a floor.
        float safeVerticalRange = Mathf.Clamp(verticalInteractionRange, 0.25f, 1.25f);
        princessInRange = WorldInteractionUtility.IsWithinRange(
            princess.transform, target, interactionRange, safeVerticalRange);

        if (princessInRange)
        {
            if (focusedBed == null || !focusedBed.princessInRange)
                focusedBed = this;
        }
        else if (focusedBed == this)
        {
            focusedBed = null;
        }

        if (princessInRange && focusedBed == this)
        {
            string keyName = GameInputBindings.GetKeyDisplayName(
                GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh));
            string message = "[" + keyName + "] DORMIR / PASSER AU JOUR";
            if (sleepConfirmationPanel == null) message += " (UI DU LIT NON ASSIGNÉE)";
            PickupPrompt.ShowHintFor(this, message, 100, target);
        }
        else
        {
            PickupPrompt.HideHintFor(this);
        }

        // Bed deliberately reads the bound key directly: the shared action normally reserves R
        // for a nearby bed so loot/Core storage cannot consume the same press.
        Key interactionKey = GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh);
        bool pressedInteract = GameInputBindings.WasPressedThisFrame(interactionKey);
        if (pressedInteract && princessInRange && focusedBed == this && PickupPrompt.IsCurrentOwner(this) &&
            WorldInteractionUtility.TryClaimCollectActionThisFrame())
            OpenMenu();
        else if (pressedInteract && debugInteraction)
        {
            Vector3 footPoint = WorldInteractionUtility.GetFeetPoint(princess.transform);
            Vector3 targetPoint = WorldInteractionUtility.GetTargetPoint(target, footPoint);
            Vector3 delta = targetPoint - footPoint;
            Debug.LogWarning("BedSleepInteraction: touche pressée hors de portée ou bed non prioritaire. Horizontal=" +
                new Vector2(delta.x, delta.z).magnitude.ToString("0.00") + " / max=" + interactionRange.ToString("0.00") +
                " m; vertical=" + Mathf.Abs(delta.y).ToString("0.00") + " / max=" + safeVerticalRange.ToString("0.00") +
                " m; point=" + (interactionPoint != null ? interactionPoint.name : transform.name + " (racine)") + ".", this);
        }
    }

    private void ResolveInteractionPoint()
    {
        if (interactionPoint != null) return;
        // Auto-pick the conventional child name if it exists; otherwise retain the root fallback.
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] == transform) continue;
            if (children[i].name == "BedInteractionPoint" || children[i].name == "InteractionPoint")
            {
                interactionPoint = children[i];
                break;
            }
        }
    }

    private void OpenMenu()
    {
        if (sleepConfirmationPanel == null)
        {
            Debug.LogError("BedSleepInteraction : assigne le panneau Sleep?/Yes/No dans l'Inspector.", this);
            return;
        }

        PickupPrompt.HideHintFor(this);
        IsMenuOpen = true;
        activeMenuBed = this;
        UIPanelVisibility.SetVisible(sleepConfirmationPanel, ref sleepPanelCanvasGroup, true);
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void ConfirmSleep()
    {
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle == null)
            Debug.LogWarning("BedSleepInteraction : aucun DayNightCycle trouvé dans la scène.", this);
        else
            cycle.SkipNightAndStartDay();

        CloseMenu(false);
    }

    private void CloseFromButton() => CloseMenu(false);

    private void CloseMenu(bool escapePressed)
    {
        if (sleepConfirmationPanel != null) UIPanelVisibility.SetVisible(sleepConfirmationPanel, ref sleepPanelCanvasGroup, false);
        if (activeMenuBed == this) activeMenuBed = null;
        IsMenuOpen = false;
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
        if (escapePressed) MenuInputController.MarkEscapeConsumedThisFrame();
    }

    private void OnDisable()
    {
        if (activeMenuBed == this) CloseMenu(false);
        if (focusedBed == this) focusedBed = null;
        PickupPrompt.HideHintFor(this);
    }

    private void OnDestroy()
    {
        if (yesButton != null) yesButton.onClick.RemoveListener(ConfirmSleep);
        if (noButton != null) noButton.onClick.RemoveListener(CloseFromButton);
        // Never leave a static open-menu flag or paused time behind if the bed/scene is destroyed.
        if (activeMenuBed == this) CloseMenu(false);
        if (focusedBed == this) focusedBed = null;
        PickupPrompt.HideHintFor(this);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 point = interactionPoint != null ? interactionPoint.position : transform.position;
        Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.8f);
        Gizmos.DrawWireCube(point, new Vector3(interactionRange * 2f, Mathf.Clamp(verticalInteractionRange, 0.25f, 1.25f) * 2f, interactionRange * 2f));
    }
}
