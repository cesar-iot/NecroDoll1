using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// À placer sur le prefab du PNJ qui permet de modifier l'apparence de Doll.
/// </summary>
public class DollAppearanceNpcInteraction : MonoBehaviour
{
    public static bool IsMenuOpen { get; private set; }

    private static DollAppearanceNpcInteraction focusedNpc;
    private static DollAppearanceNpcInteraction activeNpc;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        IsMenuOpen = false;
        focusedNpc = null;
        activeNpc = null;
    }

    [Header("Interaction")]
    [SerializeField, Min(0.5f)]
    private float interactionRange = 2.5f;

    [SerializeField, Range(0.25f, 1.25f)]
    private float verticalInteractionRange = 0.9f;

    [SerializeField]
    private Transform interactionPoint;

    [Header("Fenêtre de confirmation")]
    [SerializeField]
    private GameObject confirmationPanel;

    [SerializeField]
    private Button yesButton;

    [SerializeField]
    private Button noButton;

    [SerializeField]
    private CanvasGroup panelCanvasGroup;

    [SerializeField]
    private Text dialogueText;

    [SerializeField]
    private string confirmationMessage =
        "Souhaites-tu modifier l'apparence de Doll ?";

    [Header("Action après confirmation")]
    [SerializeField]
    private UnityEvent onConfirmAppearance;

    private DollController doll;
    private bool dollInRange;

    private void Awake()
    {
        if (confirmationPanel != null)
            UIPanelVisibility.Prepare(
                confirmationPanel, ref panelCanvasGroup, false);

        if (dialogueText != null)
            dialogueText.text = confirmationMessage;

        if (yesButton != null)
        {
            yesButton.onClick.RemoveListener(Confirm);
            yesButton.onClick.AddListener(Confirm);
        }

        if (noButton != null)
        {
            noButton.onClick.RemoveListener(CloseFromButton);
            noButton.onClick.AddListener(CloseFromButton);
        }

        if (interactionPoint == null)
        {
            Transform[] children = GetComponentsInChildren<Transform>(true);

            foreach (Transform child in children)
            {
                if (child != transform &&
                    child.name == "InteractionPoint")
                {
                    interactionPoint = child;
                    break;
                }
            }
        }
    }

    private void Update()
    {
        if (IsMenuOpen && activeNpc == this)
        {
            PickupPrompt.HideHintFor(this);

            if (GameInputBindings.WasPausePressedThisFrame())
                CloseMenu();

            return;
        }

        if (doll == null)
            doll = FindAnyObjectByType<DollController>();

        if (!MenuInputController.CanUseWorldInteractions || doll == null)
        {
            dollInRange = false;

            if (focusedNpc == this)
                focusedNpc = null;

            PickupPrompt.HideHintFor(this);
            return;
        }

        Transform target = interactionPoint != null
            ? interactionPoint
            : transform;

        dollInRange = WorldInteractionUtility.IsWithinRange(
            doll.transform,
            target,
            interactionRange,
            verticalInteractionRange
        );

        if (dollInRange)
        {
            if (focusedNpc == null || !focusedNpc.dollInRange)
                focusedNpc = this;
        }
        else if (focusedNpc == this)
        {
            focusedNpc = null;
        }

        if (dollInRange && focusedNpc == this)
        {
            string keyName = GameInputBindings.GetKeyDisplayName(
                GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh));

            PickupPrompt.ShowHintFor(
                this,
                "[" + keyName + "] PARLER",
                100,
                target
            );
        }
        else
        {
            PickupPrompt.HideHintFor(this);
        }

        Key interactionKey =
            GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh);

        if (GameInputBindings.WasPressedThisFrame(interactionKey)
            && dollInRange
            && focusedNpc == this
            && PickupPrompt.IsCurrentOwner(this)
            && WorldInteractionUtility.TryClaimCollectActionThisFrame())
        {
            OpenMenu();
        }
    }

    private void OpenMenu()
    {
        if (confirmationPanel == null)
        {
            Debug.LogError(
                "DollAppearanceNpcInteraction : panneau de confirmation non assigné.",
                this
            );
            return;
        }

        PickupPrompt.HideHintFor(this);

        IsMenuOpen = true;
        activeNpc = this;

        UIPanelVisibility.SetVisible(
            confirmationPanel, ref panelCanvasGroup, true);

        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void Confirm()
    {
        CloseMenu();

        onConfirmAppearance?.Invoke();
    }

    private void CloseFromButton()
    {
        CloseMenu();
    }

    private void CloseMenu()
    {
        if (confirmationPanel != null)
        {
            UIPanelVisibility.SetVisible(
                confirmationPanel, ref panelCanvasGroup, false);
        }

        if (activeNpc == this)
            activeNpc = null;

        IsMenuOpen = false;

        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void OnDisable()
    {
        if (activeNpc == this)
            CloseMenu();

        if (focusedNpc == this)
            focusedNpc = null;

        PickupPrompt.HideHintFor(this);
    }

    private void OnDestroy()
    {
        if (yesButton != null)
            yesButton.onClick.RemoveListener(Confirm);

        if (noButton != null)
            noButton.onClick.RemoveListener(CloseFromButton);

        if (activeNpc == this)
            CloseMenu();

        if (focusedNpc == this)
            focusedNpc = null;
    }

    private void OnDrawGizmosSelected()
    {
        Transform target = interactionPoint != null
            ? interactionPoint
            : transform;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(target.position, interactionRange);
    }
}
