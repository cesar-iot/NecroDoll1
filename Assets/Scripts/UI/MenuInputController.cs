using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Single cursor policy for gameplay: overlays release the cursor and block camera/player input;
/// when no gameplay menu is open, the cursor is captured again. Created automatically at runtime.
/// </summary>
public class MenuInputController : MonoBehaviour
{
    private static MenuInputController instance;
    private DollController cachedDoll;
    private CursorLockMode lastLockMode = (CursorLockMode)(-1);
    private bool lastCursorVisible;
    [Header("CURSEUR GLOBAL — assigner sur le MenuInputController de la scène de démarrage")]
    [SerializeField] private Texture2D customCursorTexture;
    [SerializeField] private Vector2 customCursorHotspot = Vector2.zero;
    [SerializeField] private CursorMode customCursorMode = CursorMode.Auto;
    private Texture2D lastAppliedCursorTexture;
    private Vector2 lastAppliedCursorHotspot;
    private CursorMode lastAppliedCursorMode;
    private bool cursorTextureApplied;
    private static int escapeConsumedFrame = -1;
    private static bool repairingEventSystems;

    // Command mode releases the cursor and blocks doll movement, but MUST NOT pause the world.
    public static bool IsGameplayOverlayOpen =>
        CathedralMenuUI.IsOpen || InventoryUI.IsOpen || PauseManager.IsPaused ||
        BedSleepInteraction.IsMenuOpen || CoffinResourceInvestment.IsMenuOpen || ServantSystem.IsCommandMode || WorldMapOverlay.IsOpen || GameOverManager.IsGameOver;

    public static bool IsSimulationPaused =>
        CathedralMenuUI.IsOpen || InventoryUI.ShouldPauseSimulation || PauseManager.IsPaused ||
        BedSleepInteraction.ShouldPauseSimulation || CoffinResourceInvestment.ShouldPauseSimulation ||
        (GameOverManager.IsGameOver && instance != null && instance.cachedDoll != null && instance.cachedDoll.isActiveAndEnabled);

    public static bool ShouldBlockPlayerControls => IsGameplayOverlayOpen;
    public static bool CanUseWorldInteractions => !ShouldBlockPlayerControls && !IsSimulationPaused && Time.timeScale > 0f && !SettingsControlsUI.IsWaitingForRebind;

    /// <summary>
    /// Reapplies the cursor policy only when the service already exists.
    /// Deliberately does NOT create the service: this method is also called by UI
    /// OnDisable/OnDestroy callbacks, and spawning a new MenuInputController while
    /// Unity is closing a scene causes "Some objects were not cleaned up" warnings.
    /// Call EnsureExistsForMenus explicitly when opening/initializing a menu.
    /// </summary>
    public static void RefreshCursorPolicy()
    {
        if (!Application.isPlaying) return;
        if (instance != null) instance.ApplyCursorPolicy(true);
    }

    /// <summary>
    /// Only real pause/gameplay overlays stop simulation. Servant command mode stays live so
    /// the player can rotate the camera and assign a world position while the game continues.
    /// </summary>
    public static void RefreshTimeScalePolicy()
    {
        Time.timeScale = IsSimulationPaused ? 0f : 1f;
    }

    public static void EnsureExistsForMenus()
    {
        EnsureExists();
        EnsureEventSystem();
    }

    private static void EnsureEventSystem()
    {
        // Keep a single enabled EventSystem, but never destroy EventSystem/InputModule
        // components while a scene is loading or unloading. Unity owns that lifecycle.
        if (repairingEventSystems) return;
        repairingEventSystems = true;
        try
        {
            Scene activeScene = SceneManager.GetActiveScene();
            EventSystem[] systems = FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            EventSystem eventSystem = ChooseEventSystem(systems, activeScene);

            if (eventSystem == null)
            {
                GameObject go = new GameObject("EventSystem (Runtime)");
                eventSystem = go.AddComponent<EventSystem>();
            }

            // Disable duplicates only. Do not Destroy their components: doing so from a
            // sceneLoaded callback causes unnecessary OnDisable callbacks during transitions.
            foreach (EventSystem other in systems)
            {
                if (other == null || other == eventSystem) continue;
                foreach (BaseInputModule module in other.GetComponents<BaseInputModule>())
                    if (module != null) module.enabled = false;
                other.enabled = false;
            }

            // EventSystem should be on a dedicated GameObject. We only activate the chosen
            // system, not any Canvas or UI panel, and do not toggle it off/on to reorder it.
            if (!eventSystem.gameObject.activeSelf)
                eventSystem.gameObject.SetActive(true);
            if (!eventSystem.enabled)
                eventSystem.enabled = true;

            InputSystemUIInputModule inputModule = eventSystem.GetComponent<InputSystemUIInputModule>();
            if (inputModule == null)
            {
                inputModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
                inputModule.AssignDefaultActions();
            }
            else if (!inputModule.enabled)
            {
                inputModule.enabled = true;
            }

            // A scene can contain a serialized module whose action asset was deleted or renamed.
            // Restore Unity's standard pointer, click, submit and cancel actions in that case.
            if (inputModule.actionsAsset == null)
                inputModule.AssignDefaultActions();

            // Use one input module only. Other modules remain attached but disabled.
            foreach (BaseInputModule module in eventSystem.GetComponents<BaseInputModule>())
                if (module != null && module != inputModule) module.enabled = false;

            if (EventSystem.current != eventSystem)
                Debug.LogWarning("MenuInputController : EventSystem actif non prioritaire. Vérifie qu'il n'existe qu'un EventSystem actif par jeu et place-le sur un GameObject dédié.", eventSystem);
        }
        finally
        {
            repairingEventSystems = false;
        }
    }

    private static EventSystem ChooseEventSystem(EventSystem[] systems, Scene activeScene)
    {
        EventSystem current = EventSystem.current;

        // Prefer an active-scene EventSystem which already uses the Input System module.
        if (current != null && current.isActiveAndEnabled && current.gameObject.scene == activeScene &&
            current.GetComponent<InputSystemUIInputModule>() != null)
            return current;

        foreach (EventSystem candidate in systems)
            if (candidate != null && candidate.isActiveAndEnabled && candidate.gameObject.scene == activeScene &&
                candidate.GetComponent<InputSystemUIInputModule>() != null)
                return candidate;

        // Otherwise prefer any EventSystem authored in the active scene, even if it
        // needs to be enabled or have its input module repaired.
        if (current != null && current.gameObject.scene == activeScene)
            return current;
        foreach (EventSystem candidate in systems)
            if (candidate != null && candidate.gameObject.scene == activeScene)
                return candidate;

        // No scene-owned system exists (for example, a gameplay scene without UI).
        // Reuse a live system if one is already present; otherwise caller creates one.
        if (current != null) return current;
        foreach (EventSystem candidate in systems)
            if (candidate != null && candidate.isActiveAndEnabled) return candidate;
        foreach (EventSystem candidate in systems)
            if (candidate != null) return candidate;
        return null;
    }

    public static void MarkEscapeConsumedThisFrame() => escapeConsumedFrame = Time.frameCount;
    public static bool WasEscapeConsumedThisFrame => escapeConsumedFrame == Time.frameCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureExists()
    {
        if (instance != null) return;
        MenuInputController found = FindAnyObjectByType<MenuInputController>();
        if (found != null) { instance = found; return; }
        GameObject host = new GameObject("MenuInputController");
        host.AddComponent<MenuInputController>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        if (transform.parent != null) transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        ApplyCustomCursor();
        SceneManager.sceneLoaded += OnSceneLoaded;
        RefreshPlayerCache();
        EnsureEventSystem();
        RefreshTimeScalePolicy();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshPlayerCache();
        // Pause is a core gameplay service, not an optional scene decoration.
        // This also covers scenes where the author forgot to add PauseManager.
        PauseManager.EnsureExistsForCurrentScene();
        EnsureEventSystem();
        RefreshTimeScalePolicy();
        ApplyCursorPolicy(true);
    }

    private void Update()
    {
        if (cachedDoll == null || !cachedDoll.isActiveAndEnabled) RefreshPlayerCache();
        EventSystem currentEventSystem = EventSystem.current;
        InputSystemUIInputModule currentInputModule = currentEventSystem != null
            ? currentEventSystem.GetComponent<InputSystemUIInputModule>() : null;
        if (currentEventSystem == null || currentInputModule == null ||
            !currentInputModule.enabled || currentInputModule.actionsAsset == null)
            EnsureEventSystem();
        RefreshTimeScalePolicy();
        ApplyCursorPolicy(false);
    }

    private void RefreshPlayerCache()
    {
        cachedDoll = FindAnyObjectByType<DollController>();
    }

    private void ApplyCursorPolicy(bool force)
    {
        ApplyCustomCursor();
        bool hasPlayer = cachedDoll != null && cachedDoll.isActiveAndEnabled;
        if (!hasPlayer)
        {
            RefreshPlayerCache();
            hasPlayer = cachedDoll != null && cachedDoll.isActiveAndEnabled;
        }
        bool releaseCursor = !hasPlayer || IsGameplayOverlayOpen;
        CursorLockMode wantedLock = releaseCursor ? CursorLockMode.None : CursorLockMode.Locked;
        bool wantedVisible = releaseCursor;

        if (!force && lastLockMode == wantedLock && lastCursorVisible == wantedVisible) return;
        Cursor.lockState = wantedLock;
        Cursor.visible = wantedVisible;
        lastLockMode = wantedLock;
        lastCursorVisible = wantedVisible;
    }

    private void ApplyCustomCursor()
    {
        if (cursorTextureApplied && lastAppliedCursorTexture == customCursorTexture &&
            lastAppliedCursorHotspot == customCursorHotspot && lastAppliedCursorMode == customCursorMode)
            return;

        Vector2 hotspot = customCursorTexture != null
            ? new Vector2(Mathf.Clamp(customCursorHotspot.x, 0f, Mathf.Max(0, customCursorTexture.width - 1)),
                          Mathf.Clamp(customCursorHotspot.y, 0f, Mathf.Max(0, customCursorTexture.height - 1)))
            : Vector2.zero;
        Cursor.SetCursor(customCursorTexture, hotspot, customCursorMode);
        lastAppliedCursorTexture = customCursorTexture;
        lastAppliedCursorHotspot = customCursorHotspot;
        lastAppliedCursorMode = customCursorMode;
        cursorTextureApplied = true;
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        instance = null;
    }
}
