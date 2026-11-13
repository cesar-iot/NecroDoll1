using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

/// <summary>
/// Échap pause manager. It only controls UI authored in the scene/prefab by the developer;
/// it never creates a Canvas, Image, Text or replacement menu at runtime.
/// </summary>
public class PauseManager : MonoBehaviour
{
    public static PauseManager Instance { get; private set; }
    public static bool IsPaused { get; private set; }
    // Shared guard in case the Main Menu button is wired both in the Inspector and in code.
    private static bool isLoadingMainMenu;

    [Header("MENUS PERSONNALISÉS (assigner les objets existants dans l'Inspector)")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private CanvasGroup pausePanelCanvasGroup;
    [SerializeField] private CanvasGroup settingsPanelCanvasGroup;
    private bool isSettingsOpen;
    // Prevent duplicate Button.onClick routes (Inspector + runtime listener) from loading the scene twice.
    private bool isReturningToMainMenu;
    private readonly Dictionary<GameObject, CanvasGroup> looseVisibilityGroups = new Dictionary<GameObject, CanvasGroup>();
    [Header("BOUTONS OPTIONNELS")]
    [SerializeField] private Button continueButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button settingsButton;
    [Tooltip("Objets UI de pause isolés hors du Pause Panel (par ex. titres/Textes placés directement sous le Canvas). Ils seront masqués au lancement, affichés pendant Pause et masqués dans Réglages/reprise.")]
    [SerializeField] private GameObject[] loosePauseObjectsToHideAtStartup;
    [Header("SCÈNE")]
    [SerializeField] private string mainMenuSceneName = "MainTitle";

    // Controls accidentally placed directly under the Canvas (instead of inside Pause Panel).
    // They are discovered by their GameObject names or visible labels so they do not flash on startup.
    private readonly List<GameObject> autoDetectedLoosePauseControls = new List<GameObject>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        // A new gameplay-scene PauseManager means the previous scene transition has completed.
        isLoadingMainMenu = false;
        IsPaused = false;

        // Run in Awake, before the first rendered frame, to avoid a one-frame flash of pause labels.
        CacheLoosePauseControlsOutsidePanels();
        SetLoosePauseObjectsVisible(false);
        if (pausePanel != null) UIPanelVisibility.Prepare(pausePanel, ref pausePanelCanvasGroup, false);
        if (settingsPanel != null) UIPanelVisibility.Prepare(settingsPanel, ref settingsPanelCanvasGroup, false);
        isSettingsOpen = false;
    }

    private void Start()
    {
        if (Instance != this) return;
        IsPaused = false;
        if (pausePanel != null) UIPanelVisibility.Prepare(pausePanel, ref pausePanelCanvasGroup, false);
        if (settingsPanel != null) UIPanelVisibility.Prepare(settingsPanel, ref settingsPanelCanvasGroup, false);
        isSettingsOpen = false;
        HideLoosePauseObjectsAtStartup();
        if (continueButton != null) continueButton.onClick.AddListener(ResumeGame);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(ReturnToMainMenu);
        if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
        MenuInputController.RefreshTimeScalePolicy();
        if (pausePanel == null)
            Debug.LogWarning("PauseManager : aucun Pause Panel assigné. Aucun menu ne sera généré automatiquement ; assigne ton panneau UI existant dans l'Inspector.", this);
    }

    /// <summary>Finds a scene-authored PauseManager; deliberately does not create a runtime one.</summary>
    public static void EnsureExistsForCurrentScene()
    {
        if (Instance != null) return;
        PauseManager found = FindAnyObjectByType<PauseManager>();
        if (found != null) Instance = found;
    }

    private void Update()
    {
        if (Instance != this || isReturningToMainMenu) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (BedSleepInteraction.IsMenuOpen) return;

        // Escape cancels a binding capture; it must not also pause or close the parent menu.
        if (SettingsControlsUI.IsWaitingForRebind && keyboard.escapeKey.wasPressedThisFrame)
        {
            SettingsControlsUI.CancelCurrentRebind();
            MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }

        if (!GameInputBindings.WasPausePressedThisFrame() ||
            GameOverManager.IsGameOver || MenuInputController.WasEscapeConsumedThisFrame)
            return;

        // Give existing overlays first ownership of the key, even if this scene has no Pause Panel
        // assigned. Their scripts use the same shared key detector and mark the frame consumed.
        if (!IsPaused && (CathedralMenuUI.IsOpen || InventoryUI.IsOpen || CoffinResourceInvestment.IsMenuOpen))
            return;

        if (settingsPanel != null && isSettingsOpen)
        {
            UIPanelVisibility.SetVisible(settingsPanel, ref settingsPanelCanvasGroup, false);
            isSettingsOpen = false;
            if (pausePanel != null) UIPanelVisibility.SetVisible(pausePanel, ref pausePanelCanvasGroup, true);
            SetLoosePauseObjectsVisible(true);
            MenuInputController.MarkEscapeConsumedThisFrame();
            MenuInputController.RefreshCursorPolicy();
            return;
        }

        if (FindAnyObjectByType<PrincessController>() == null)
            return;

        if (pausePanel == null)
        {
            Debug.LogError("PauseManager : aucun Pause Panel assigné. Assigne ton panneau existant dans l'Inspector.", this);
            return;
        }

        // Escape leaves TAB and pauses in the same key press.
        if (!IsPaused && ServantSystem.IsCommandMode && ServantSystem.Instance != null)
            ServantSystem.Instance.ForceExitCommandMode();

        if (IsPaused) ResumeGame();
        else PauseGame();
    }

    private void HideLoosePauseObjectsAtStartup()
    {
        CacheLoosePauseControlsOutsidePanels();
        SetLoosePauseObjectsVisible(false);
    }

    private void CacheLoosePauseControlsOutsidePanels()
    {
        autoDetectedLoosePauseControls.Clear();
        Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (Transform item in all)
        {
            if (item == null || item.gameObject == gameObject || IsInsidePauseOrSettingsPanel(item))
                continue;

            string objectName = NormalizePauseKey(item.name);
            string visibleLabel = GetVisibleLabel(item);
            bool matchesName = IsPauseControlName(objectName);
            bool matchesLabel = IsPauseControlLabel(NormalizePauseKey(visibleLabel));
            if (!matchesName && !matchesLabel)
                continue;

            // If this is a label under a real Button, toggle the Button root instead of leaving
            // an invisible but still-clickable button behind.
            Button ownerButton = item.GetComponent<Button>();
            if (ownerButton == null) ownerButton = item.GetComponentInParent<Button>();
            GameObject target = ownerButton != null ? ownerButton.gameObject : item.gameObject;

            if (target == gameObject || IsInsidePauseOrSettingsPanel(target.transform))
                continue;
            if (!autoDetectedLoosePauseControls.Contains(target))
                autoDetectedLoosePauseControls.Add(target);
        }
    }

    private bool IsInsidePauseOrSettingsPanel(Transform item)
    {
        if (item == null) return false;
        if (pausePanel != null && (item == pausePanel.transform || item.IsChildOf(pausePanel.transform))) return true;
        if (settingsPanel != null && (item == settingsPanel.transform || item.IsChildOf(settingsPanel.transform))) return true;
        return false;
    }

    private static string GetVisibleLabel(Transform item)
    {
        TMP_Text tmp = item.GetComponent<TMP_Text>();
        if (tmp != null) return tmp.text;
        Text legacy = item.GetComponent<Text>();
        return legacy != null ? legacy.text : string.Empty;
    }

    private static string NormalizePauseKey(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.ToLowerInvariant()
            .Replace(" ", "").Replace("_", "").Replace("-", "")
            .Replace("é", "e").Replace("è", "e").Replace("ê", "e")
            .Replace("à", "a").Replace("â", "a").Replace("ù", "u")
            .Replace("ç", "c").Replace("ô", "o").Replace("’", "").Replace("'", "");
    }

    private static bool IsPauseControlName(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        return key.Contains("continue") || key.Contains("continuer") || key.Contains("resume") || key.Contains("reprendre") ||
               key.Contains("mainmenu") || key.Contains("menuprincipal") || key.Contains("returntomenu") || key.Contains("retourmenu") ||
               key.Contains("settings") || key.Contains("setting") || key.Contains("reglage") || key.Contains("parametre") ||
               key == "options" || key.Contains("optionsbutton");
    }

    private static bool IsPauseControlLabel(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        return key == "continue" || key == "continuer" || key == "resume" || key == "reprendre" ||
               key == "mainmenu" || key == "menuprincipal" || key == "returntomenu" || key == "retourmenu" ||
               key == "settings" || key == "setting" || key == "reglages" || key == "parametres" || key == "options";
    }

    private void SetLoosePauseObjectsVisible(bool visible)
    {
        if (loosePauseObjectsToHideAtStartup != null)
        {
            foreach (GameObject item in loosePauseObjectsToHideAtStartup)
            {
                if (item == null || item == pausePanel || item == settingsPanel || IsInsidePauseOrSettingsPanel(item.transform)) continue;
                SetLooseUiObjectVisible(item, visible);
            }
        }

        foreach (GameObject item in autoDetectedLoosePauseControls)
        {
            if (item == null || item == pausePanel || item == settingsPanel || IsInsidePauseOrSettingsPanel(item.transform)) continue;
            SetLooseUiObjectVisible(item, visible);
        }

        // Also manage common, separately-parented pause title/text objects. Do not toggle arbitrary
        // generic Text objects because the game scene can contain HUD labels.
        Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Transform item in all)
        {
            if (item == null || item.gameObject == gameObject || item.gameObject == pausePanel || item.gameObject == settingsPanel) continue;
            if (pausePanel != null && (item == pausePanel.transform || item.IsChildOf(pausePanel.transform))) continue;
            if (settingsPanel != null && (item == settingsPanel.transform || item.IsChildOf(settingsPanel.transform))) continue;
            string n = item.name.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
            bool looksLikeLoosePauseLabel = n.Contains("pausetitle") || n.Contains("pausetext") ||
                n.Contains("pausemessage") || n.Contains("pausehint") || n.Contains("pauselabel");
            if (!looksLikeLoosePauseLabel) continue;
            if (item.GetComponent<Graphic>() == null && item.GetComponent<TMP_Text>() == null) continue;
            SetLooseUiObjectVisible(item.gameObject, visible);
        }
    }

    private void SetLooseUiObjectVisible(GameObject target, bool visible)
    {
        if (target == null || target == pausePanel || target == settingsPanel) return;
        looseVisibilityGroups.TryGetValue(target, out CanvasGroup group);
        UIPanelVisibility.SetVisible(target, ref group, visible);
        if (group != null) looseVisibilityGroups[target] = group;
    }

    public static void ResetPauseStateForNewGame()
    {
        IsPaused = false;
        MenuInputController.RefreshTimeScalePolicy();
    }

    public void PauseGame()
    {
        if (GameOverManager.IsGameOver) return;
        if (pausePanel == null)
        {
            Debug.LogError("PauseManager : aucun Pause Panel assigné. Assigne ton panneau UI existant dans l'Inspector.", this);
            return;
        }
        IsPaused = true;
        isSettingsOpen = false;
        if (settingsPanel != null) UIPanelVisibility.SetVisible(settingsPanel, ref settingsPanelCanvasGroup, false);
        UIPanelVisibility.SetVisible(pausePanel, ref pausePanelCanvasGroup, true);
        SetLoosePauseObjectsVisible(true);
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    public void ResumeGame()
    {
        IsPaused = false;
        if (pausePanel != null) UIPanelVisibility.Prepare(pausePanel, ref pausePanelCanvasGroup, false);
        if (settingsPanel != null) UIPanelVisibility.Prepare(settingsPanel, ref settingsPanelCanvasGroup, false);
        isSettingsOpen = false;
        HideLoosePauseObjectsAtStartup();
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    public void OpenSettings()
    {
        if (settingsPanel == null)
        {
            Debug.LogWarning("Le panneau Réglages n'est pas assigné ; le menu Pause reste ouvert.", this);
            return;
        }
        bool settingsNestedUnderPause = pausePanel != null && (settingsPanel.transform == pausePanel.transform || settingsPanel.transform.IsChildOf(pausePanel.transform));
        if (pausePanel != null && !settingsNestedUnderPause)
            UIPanelVisibility.SetVisible(pausePanel, ref pausePanelCanvasGroup, false);
        // Keep the parent panel active when Settings is nested underneath it.
        else if (settingsNestedUnderPause && pausePanel != null)
            UIPanelVisibility.SetVisible(pausePanel, ref pausePanelCanvasGroup, true);
        SetLoosePauseObjectsVisible(false);
        UIPanelVisibility.SetVisible(settingsPanel, ref settingsPanelCanvasGroup, true);
        isSettingsOpen = true;
        SettingsControlsUI.EnsureForPanel(settingsPanel);
        MenuInputController.RefreshCursorPolicy();
    }

    public void ReturnToMainMenu()
    {
        // This method may be wired both in the Inspector and by Start(). Make scene
        // transitions idempotent: a second UnityEvent listener must not start a second load.
        if (isReturningToMainMenu) return;

        if (!Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            Debug.LogError("Scène menu introuvable : " + mainMenuSceneName + ". Vérifie la Scene List.", this);
            return;
        }

        if (isLoadingMainMenu) return;
        isLoadingMainMenu = true;
        isReturningToMainMenu = true;
        IsPaused = false;
        isSettingsOpen = false;

        // Save once, then leave the outgoing scene's UI untouched while Unity unloads it.
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
        {
            try
            {
                SaveManager.Instance.SaveGame();
            }
            catch (System.Exception exception)
            {
                // A save failure should be visible, but must not trigger a second scene load
                // or leave the player trapped in the pause menu.
                Debug.LogException(exception, this);
            }
        }

        // Do not ask the normal pause policy to recalculate here: other overlay flags may
        // still be clearing during scene unload. Explicitly restore a playable time scale.
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        AsyncOperation load = SceneManager.LoadSceneAsync(mainMenuSceneName, LoadSceneMode.Single);
        if (load == null)
        {
            isReturningToMainMenu = false;
            isLoadingMainMenu = false;
            Debug.LogError("Unity n'a pas pu démarrer le chargement de la scène " + mainMenuSceneName + ".", this);
        }
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        IsPaused = false;
        isSettingsOpen = false;

        // Do not mutate CanvasGroups or run global cursor/time policies while the old
        // scene is being unloaded for the Main Menu transition.
        if (isReturningToMainMenu) return;

        if (pausePanel != null) UIPanelVisibility.SetVisible(pausePanel, ref pausePanelCanvasGroup, false);
        if (settingsPanel != null) UIPanelVisibility.SetVisible(settingsPanel, ref settingsPanelCanvasGroup, false);
        if (Application.isPlaying)
        {
            MenuInputController.RefreshTimeScalePolicy();
            MenuInputController.RefreshCursorPolicy();
        }
    }

    private void OnDestroy()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(ResumeGame);
        if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(ReturnToMainMenu);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OpenSettings);
        if (Instance == this) Instance = null;
        if (IsPaused) IsPaused = false;
        isSettingsOpen = false;

        // Scene transitions should not trigger extra UI visibility changes or cursor-policy
        // work on objects which Unity is already tearing down.
        if (isReturningToMainMenu) return;
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }
}
