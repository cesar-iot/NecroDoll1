using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Optional helper for the project's authored GameOver scene. Attach it to the scene Canvas
/// (or a root object), then assign the reason text and buttons when desired. If the buttons have
/// no Inspector callbacks, this component wires them to GameOverManager automatically.
/// </summary>
public class GameOverSceneUI : MonoBehaviour
{
    [Header("Optional references from the existing GameOver scene")]
    [SerializeField] private TMP_Text reasonTMPText;
    [SerializeField] private Text reasonLegacyText;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button mainMenuButton;

    private void Awake()
    {
        ResolveReasonText();
        ResolveButtons();
        WireButtonsIfNeeded();
    }

    private void Start()
    {
        GameOverManager manager = GameOverManager.EnsureInstance();
        SetReason(manager != null ? GameOverManager.CurrentReason : string.Empty);
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshCursorPolicy();
    }

    private void ResolveReasonText()
    {
        if (reasonTMPText != null || reasonLegacyText != null) return;

        Transform[] children = GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            string lower = child.name.ToLowerInvariant();
            bool looksLikeReason = lower.Contains("reason") || lower.Contains("message") ||
                lower.Contains("description") || lower.Contains("cause") || lower.Contains("raison") ||
                lower.Contains("motif") || lower.Contains("defeat");
            if (!looksLikeReason) continue;

            reasonTMPText = child.GetComponent<TMP_Text>();
            if (reasonTMPText != null) return;
            reasonLegacyText = child.GetComponent<Text>();
            if (reasonLegacyText != null) return;
        }
    }

    private void ResolveButtons()
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button == null) continue;
            string search = (button.name + " " + GetButtonLabel(button)).ToLowerInvariant();
            if (restartButton == null &&
                (search.Contains("restart") || search.Contains("retry") || search.Contains("nouvelle partie") || search.Contains("recommencer") || search.Contains("new game")))
            {
                restartButton = button;
            }
            else if (mainMenuButton == null &&
                (search.Contains("main menu") || search.Contains("menu principal") || search.Contains("title") || search.Contains("accueil") || search.Contains("retour menu")))
            {
                mainMenuButton = button;
            }
        }

        // Useful for simply named designer buttons: use the first two only when a name match failed.
        if (restartButton == null && buttons.Length > 0) restartButton = buttons[0];
        if (mainMenuButton == null && buttons.Length > 1 && buttons[1] != restartButton) mainMenuButton = buttons[1];
    }

    private static string GetButtonLabel(Button button)
    {
        if (button == null) return string.Empty;
        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) return tmp.text;
        Text legacy = button.GetComponentInChildren<Text>(true);
        return legacy != null ? legacy.text : string.Empty;
    }

    private void WireButtonsIfNeeded()
    {
        GameOverManager manager = GameOverManager.EnsureInstance();
        if (manager == null) return;

        if (restartButton != null && restartButton.onClick.GetPersistentEventCount() == 0)
            restartButton.onClick.AddListener(manager.RestartAsNewGame);
        if (mainMenuButton != null && mainMenuButton.onClick.GetPersistentEventCount() == 0)
            mainMenuButton.onClick.AddListener(manager.ReturnToMainMenu);
    }

    private void SetReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return;
        if (reasonTMPText != null) reasonTMPText.text = reason;
        if (reasonLegacyText != null) reasonLegacyText.text = reason;
    }
}
