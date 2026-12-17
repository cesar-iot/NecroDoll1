using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

/// <summary>
/// Central manager for the servant squad: capacity, corruption scaling,
/// servant registration, selection, follow/guard orders, and recruitment.
/// Attach one instance to a scene object named ServantSystem.
/// </summary>
public class ServantSystem : MonoBehaviour
{
    public static ServantSystem Instance { get; private set; }
    public static bool IsCommandMode { get; private set; }

    [Header("TEAM CAPACITY")]
    [SerializeField] private int baseCapacity = 3;
    [FormerlySerializedAs("capacityPerPrincessLevel")]
    [SerializeField] private int capacityPerDollLevel = 1;

    [Header("CORRUPTION POWER")]
    [SerializeField] private float startingCorruptionPower = 1f;
    [FormerlySerializedAs("corruptionPowerPerPrincessLevel")]
    [SerializeField] private float corruptionPowerPerDollLevel = 0.25f;

    [Header("COMMANDS")]
    [SerializeField, Min(1f)] private float commandDistance = 200f;
    [SerializeField] private LayerMask commandLayers = ~0;

    [Header("COMMAND UI — STYLE PERSONNALISABLE")]
    [Tooltip("Police IMGUI facultative utilisée par la liste et le panneau de commandes. Laisse vide pour utiliser la police du skin Unity.")]
    [SerializeField] private Font commandUiFont;
    [Tooltip("Texture d'arrière-plan facultative pour la liste des servants. Laisse vide pour conserver le fond du skin Unity.")]
    [SerializeField] private Texture2D servantListBackground;
    [Tooltip("Texture d'arrière-plan facultative pour le panneau de commandes. Laisse vide pour conserver le fond du skin Unity.")]
    [SerializeField] private Texture2D commandPanelBackground;
    [SerializeField] private Color commandUiAccentColor = new Color(1f, 0.83f, 0.25f, 1f);
    [SerializeField] private Color commandUiTextColor = Color.white;
    [SerializeField, Min(8)] private int commandUiTitleFontSize = 18;
    [SerializeField, Min(8)] private int commandUiBodyFontSize = 14;

    [Header("OPTIONAL RESTORE PREFABS (normally filled by CathedralCore)")]
    [SerializeField, InspectorName("Axe Servant Prefab")] private GameObject teddyServantPrefab;
    [SerializeField, InspectorName("Umbrella Servant Prefab")] private GameObject umbrellaServantPrefab;
    [SerializeField, InspectorName("Shovel Servant Prefab")] private GameObject shovelServantPrefab;

    private readonly Dictionary<ServantController.ServantType, GameObject> servantPrefabs = new Dictionary<ServantController.ServantType, GameObject>();
    private bool restoreCompleted;

    private readonly List<ServantController> servants = new List<ServantController>();
    private ServantController selectedServant;
    private DollExperience dollExperience;
    private Camera mainCamera;
    private bool isCommandMode;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Plusieurs ServantSystem sont présents. Le composant en double est désactivé pour éviter deux systèmes de commande.", this);
            enabled = false;
            Destroy(this);
            return;
        }

        Instance = this;
        isCommandMode = false;
        IsCommandMode = false;
        mainCamera = Camera.main;
        FindDollExperience();
    }

    private void Start()
    {
        RegisterServantPrefab(ServantController.ServantType.Axe, teddyServantPrefab);
        RegisterServantPrefab(ServantController.ServantType.Umbrella, umbrellaServantPrefab);
        RegisterServantPrefab(ServantController.ServantType.Shovel, shovelServantPrefab);
        // Reconcile once after scene initialization; runtime spawns register themselves.
        RefreshServants();
        StartCoroutine(RestoreServantsAfterInitialization());
    }

    public void RegisterServantPrefab(ServantController.ServantType type, GameObject prefab)
    {
        if (prefab == null) return;
        ServantController definition = prefab.GetComponent<ServantController>();
        if (definition == null)
        {
            ServantController nested = prefab.GetComponentInChildren<ServantController>(true);
            string detail = nested != null
                ? "ServantController doit être sur la racine, pas sur un enfant."
                : "Le composant ServantController est manquant sur la racine.";
            Debug.LogError("ServantSystem : prefab affecté au type " + type + " invalide (" + prefab.name + "). " + detail, prefab);
            return;
        }
        if (definition.GetServantType() != type)
        {
            Debug.LogError("ServantSystem : le prefab " + prefab.name + " est de type " + definition.GetServantType() + " mais est enregistré comme " + type + ". Vérifie les références dans l'Inspector.", prefab);
            return;
        }
        servantPrefabs[type] = prefab;
        if (type == ServantController.ServantType.Axe) teddyServantPrefab = prefab;
        if (type == ServantController.ServantType.Umbrella) umbrellaServantPrefab = prefab;
        if (type == ServantController.ServantType.Shovel) shovelServantPrefab = prefab;
    }

    private IEnumerator RestoreServantsAfterInitialization()
    {
        yield return null;
        yield return null;

        SaveData data = SaveManager.Instance != null && SaveManager.Instance.HasSave
            ? SaveManager.Instance.CurrentSave : null;
        if (data == null || !data.hasServantSnapshot)
        {
            restoreCompleted = true;
            yield break;
        }

        ServantController[] existing = FindObjectsByType<ServantController>();
        foreach (ServantController servant in existing)
            if (servant != null) Destroy(servant.gameObject);
        servants.Clear();
        selectedServant = null;
        yield return null;

        List<KeyValuePair<ServantController, ServantSaveState>> spawned = new List<KeyValuePair<ServantController, ServantSaveState>>();
        if (data.servants != null)
        {
            foreach (ServantSaveState state in data.servants)
            {
                if (state == null) continue;
                ServantController.ServantType type = (ServantController.ServantType)Mathf.Clamp(state.type, 0, 2);
                if (!servantPrefabs.TryGetValue(type, out GameObject prefab) || prefab == null)
                {
                    Debug.LogError("ServantSystem : prefab manquant pour restaurer le serviteur " + type + ". Assigne-le dans CathedralCore ou ServantSystem.", this);
                    continue;
                }
                Vector3 position = new Vector3(state.x, state.y, state.z);
                GameObject instance = Instantiate(prefab, position, Quaternion.Euler(0f, state.yaw, 0f));
                ServantController controller = instance.GetComponent<ServantController>();
                if (controller == null)
                {
                    Debug.LogError("Le prefab de serviteur doit avoir ServantController sur sa racine.", this);
                    Destroy(instance);
                    continue;
                }
                spawned.Add(new KeyValuePair<ServantController, ServantSaveState>(controller, state));
            }
        }

        // Restore only after Awake/Start have initialized upgrade-aware max health.
        yield return null;
        foreach (KeyValuePair<ServantController, ServantSaveState> pair in spawned)
        {
            if (pair.Key != null && pair.Value != null)
                pair.Key.RestoreFromSave(pair.Value);
        }
        RefreshServants();
        restoreCompleted = true;
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;
        ServantController[] all = FindObjectsByType<ServantController>();
        List<ServantSaveState> states = new List<ServantSaveState>();
        foreach (ServantController servant in all)
        {
            if (servant == null || servant.IsDead()) continue;
            ServantSaveState state = new ServantSaveState();
            servant.WriteToSave(state);
            states.Add(state);
        }
        data.hasServantSnapshot = true;
        data.servants = states.ToArray();
    }

    private void Update()
    {
        if (CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen || CoffinResourceInvestment.IsMenuOpen || WorldMapOverlay.IsOpen || PauseManager.IsPaused || GameOverManager.IsGameOver)
        {
            bool wasInCommandMode = isCommandMode;
            isCommandMode = false;
            IsCommandMode = false;
            // Clear transient TAB previews as soon as another UI opens. Do not repeat the
            // scene-wide scan on every frame while the pause/menu remains open.
            if (wasInCommandMode) HideAllGuardPreviews();
            MenuInputController.RefreshTimeScalePolicy();
            return;
        }

        if (mainCamera == null)
            mainCamera = Camera.main;

        if (GameInputBindings.WasPressedThisFrame(GameplayAction.CommandServants))
        {
            if (isCommandMode)
                ExitCommandMode();
            else
                EnterCommandMode();

            return;
        }

        if (!isCommandMode)
            return;

        HandleKeyboardServantSelection();
        UpdateGuardPreview();

        // T recalls the selected guard to the doll's squad.
        if (GameInputBindings.WasPressedThisFrame(GameplayAction.RecallServant))
            RecallSelectedServant();

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            HandleLeftClickServantSelection();

        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
            HandleRightClickOrder();
    }

    private void HandleKeyboardServantSelection()
    {
        if (!isCommandMode || Keyboard.current == null || servants.Count == 0) return;

        bool previous = GameInputBindings.WasPressedThisFrame(GameplayAction.PreviousServant);
        bool next = GameInputBindings.WasPressedThisFrame(GameplayAction.NextServant);
        if (previous) CycleSelectedServant(-1);
        else if (next) CycleSelectedServant(1);
    }

    private void CycleSelectedServant(int direction)
    {
        List<ServantController> living = new List<ServantController>();
        foreach (ServantController servant in servants)
            if (servant != null && !servant.IsDead()) living.Add(servant);
        if (living.Count == 0) return;

        int index = living.IndexOf(selectedServant);
        if (index < 0 || index >= living.Count)
            index = direction < 0 ? living.Count - 1 : 0;
        else
            index = (index + direction + living.Count) % living.Count;

        // Guard against a squad changing while this input is being processed.
        if (index < 0 || index >= living.Count) return;
        SelectServant(living[index]);
        UpdateGuardPreview();
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        bool wasInCommandMode = isCommandMode || IsCommandMode;
        isCommandMode = false;
        IsCommandMode = false;
        if (wasInCommandMode) HideAllGuardPreviews();
        if (Application.isPlaying)
        {
            MenuInputController.RefreshTimeScalePolicy();
            MenuInputController.RefreshCursorPolicy();
        }
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        isCommandMode = false;
        IsCommandMode = false;
        HideAllGuardPreviews();
        Instance = null;
        MenuInputController.RefreshTimeScalePolicy();
    }

    private void FindDollExperience()
    {
        if (dollExperience == null)
            dollExperience = FindAnyObjectByType<DollExperience>();
    }

    private void RefreshServants()
    {
        servants.RemoveAll(servant => servant == null || servant.IsDead());

        ServantController[] found = FindObjectsByType<ServantController>();
        foreach (ServantController servant in found)
        {
            if (servant != null && !servant.IsDead() && !servants.Contains(servant))
                servants.Add(servant);
        }

        if (selectedServant == null || selectedServant.IsDead())
        {
            selectedServant = null;
            if (servants.Count > 0)
                SelectServant(servants[0]);
        }
    }

    private void EnterCommandMode()
    {
        isCommandMode = true;
        IsCommandMode = true;
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshTimeScalePolicy();

        if (selectedServant == null && servants.Count > 0)
            SelectServant(servants[0]);
    }

    private void ExitCommandMode()
    {
        isCommandMode = false;
        IsCommandMode = false;
        HideAllGuardPreviews();
        MenuInputController.RefreshTimeScalePolicy();
    }

    /// <summary>
    /// Clears temporary mouse-target previews for every servant while preserving the permanent
    /// guard-zone circle for servants that have an assigned post.
    /// </summary>
    private void HideAllGuardPreviews()
    {
        ServantController[] allServants = FindObjectsByType<ServantController>();
        for (int i = 0; i < allServants.Length; i++)
        {
            if (allServants[i] != null)
                allServants[i].HideGuardPreview();
        }
    }


    private void HandleLeftClickServantSelection()
    {
        if (mainCamera == null || Mouse.current == null) return;
        Vector2 mouse = Mouse.current.position.ReadValue();
        if (IsCommandUIHit(mouse)) return;

        Ray ray = mainCamera.ScreenPointToRay(mouse);
        RaycastHit[] hits = Physics.RaycastAll(ray, commandDistance, commandLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return;
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            ServantController clicked = hits[i].collider != null
                ? hits[i].collider.GetComponentInParent<ServantController>() : null;
            if (clicked == null || clicked.IsDead()) continue;
            SelectServant(clicked);
            UpdateGuardPreview();
            return;
        }
    }

    private bool IsCommandUIHit(Vector2 mouseScreenPosition)
    {
        float guiY = Screen.height - mouseScreenPosition.y;
        if (isCommandMode)
        {
            float scale = Mathf.Clamp(Screen.width / 1600f, 0.75f, 1.1f);
            float listWidth = 315f * scale;
            int livingCount = 0;
            foreach (ServantController servant in servants)
                if (servant != null && !servant.IsDead()) livingCount++;
            float rowHeight = 38f * scale;
            float listHeight = 59f * scale + livingCount * rowHeight + 8f * scale;
            float listY = Mathf.Clamp(Screen.height * 0.42f - listHeight * 0.5f, 80f, Screen.height - listHeight - 20f);
            if (mouseScreenPosition.x >= 16f && mouseScreenPosition.x <= 16f + listWidth && guiY >= listY && guiY <= listY + listHeight)
                return true;
            if (IsCommandPanelHit(mouseScreenPosition)) return true;
        }
        return false;
    }

    public void ForceExitCommandMode()
    {
        // Make this idempotent: menus, scene transitions and pause can call it even when the
        // local command-mode flag was already reset but a transient preview remains visible.
        isCommandMode = false;
        IsCommandMode = false;
        HideAllGuardPreviews();
        MenuInputController.RefreshTimeScalePolicy();
    }

    public GameObject GetRegisteredServantPrefab(ServantController.ServantType type)
    {
        if (servantPrefabs.TryGetValue(type, out GameObject prefab) && prefab != null) return prefab;
        switch (type)
        {
            case ServantController.ServantType.Shovel: return shovelServantPrefab;
            case ServantController.ServantType.Umbrella: return umbrellaServantPrefab;
            default: return teddyServantPrefab;
        }
    }

    private void HandleRightClickOrder()
    {
        if (mainCamera == null || Mouse.current == null) return;

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        // A right click is always an order, never a selection. Ignore clicks on the servant
        // list and command panel so UI interaction cannot issue a world-space order by accident.
        if (IsCommandUIHit(mousePosition)) return;
        if (selectedServant == null || selectedServant.IsDead()) return;

        Ray ray = mainCamera.ScreenPointToRay(mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(
            ray, Mathf.Max(1f, commandDistance), commandLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return;
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        // Search all intersections for a walkable surface. A servant may be in front of the
        // floor hit; it must not be selected here, and it must not prevent assigning the ground.
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null || hit.collider.isTrigger || hit.normal.y < 0.35f)
                continue;

            Vector3 ground;
            if (!GroundMovementUtility.TryGetGroundPoint(
                    hit.point, selectedServant.transform, out ground, 8f, 18f))
                continue;

            selectedServant.SetGuardPosition(ground);
            // Intentionally no per-order Debug.Log: this action can be repeated frequently.
            return;
        }
    }

    private void UpdateGuardPreview()
    {
        if (!isCommandMode)
        {
            HideAllGuardPreviews();
            return;
        }

        if (selectedServant == null || mainCamera == null || Mouse.current == null)
        {
            if (selectedServant != null) selectedServant.HideGuardPreview();
            return;
        }
        Ray ray = mainCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
        RaycastHit[] hits = Physics.RaycastAll(ray, commandDistance, commandLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
        {
            selectedServant.HideGuardPreview();
            return;
        }
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == null || hits[i].normal.y < 0.35f) continue;
            Vector3 ground;
            if (GroundMovementUtility.TryGetGroundPoint(hits[i].point, selectedServant.transform, out ground, 8f, 18f))
            {
                selectedServant.ShowGuardPreview(ground);
                return;
            }
        }

        // The ray hit only a wall/steep surface, not valid ground. Clear the old preview so
        // its pink circle does not remain at a stale location until the next valid raycast.
        selectedServant.HideGuardPreview();
    }

    /// <summary>Distinct trailing formation targets prevent followers from piling into one point.</summary>
    public Vector3 GetFollowTarget(ServantController servant, Transform doll, float followDistance)
    {
        if (doll == null) return servant != null ? servant.transform.position : Vector3.zero;
        int index = Mathf.Max(0, servants.IndexOf(servant));
        int column = (index % 3) - 1;
        int row = index / 3;
        Vector3 forward = doll.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 target = doll.position - forward * (followDistance + row * 1.15f) + right * (column * 1.25f);
        Vector3 ground;
        if (GroundMovementUtility.TryGetGroundPoint(target, servant != null ? servant.transform : null, out ground, 8f, 18f))
            return ground;
        target.y = servant != null ? servant.transform.position.y : doll.position.y;
        return target;
    }

    private GUIStyle commandPanelStyle;
    private GUIStyle commandTitleStyle;
    private GUIStyle commandLineStyle;
    private GUIStyle servantListBoxStyle;
    private GUIStyle servantListTitleStyle;
    private GUIStyle servantListLineStyle;
    private GUIStyle servantListSelectedLineStyle;

    private void OnGUI()
    {
        // The deployed-servant selector is IMGUI, not a Canvas; suppress it while the map is open.
        if (GameOverManager.IsGameOver || WorldMapOverlay.IsOpen) return;

        // Liste persistante au milieu à gauche. Elle s'agrandit au TAB et permet de lire la sélection.
        if (servants.Count > 0)
        {
            bool expanded = isCommandMode;
            float listScale = Mathf.Clamp(Screen.width / 1600f, 0.75f, 1.1f);
            float listWidth = (expanded ? 315f : 245f) * listScale;
            float rowHeight = (expanded ? 38f : 30f) * listScale;
            int livingCount = 0;
            foreach (ServantController servant in servants)
                if (servant != null && !servant.IsDead()) livingCount++;
            float titleHeight = (expanded ? 59f : 38f) * listScale;
            float listHeight = titleHeight + livingCount * rowHeight + 8f * listScale;
            float listY = Mathf.Clamp(Screen.height * 0.42f - listHeight * 0.5f, 80f, Screen.height - listHeight - 20f);
            Rect listRect = new Rect(16f, listY, listWidth, listHeight);
            if (servantListBoxStyle == null)
                servantListBoxStyle = new GUIStyle(GUI.skin.box);
            if (servantListTitleStyle == null)
                servantListTitleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            if (servantListLineStyle == null)
                servantListLineStyle = new GUIStyle(GUI.skin.label);
            if (servantListSelectedLineStyle == null)
                servantListSelectedLineStyle = new GUIStyle(servantListLineStyle) { fontStyle = FontStyle.Bold };

            servantListBoxStyle.normal.background = servantListBackground != null
                ? servantListBackground : GUI.skin.box.normal.background;
            int titleSize = Mathf.Max(8, commandUiTitleFontSize);
            int bodySize = Mathf.Max(8, commandUiBodyFontSize);
            Font uiFont = commandUiFont != null ? commandUiFont : GUI.skin.label.font;
            servantListTitleStyle.font = uiFont;
            servantListTitleStyle.fontSize = Mathf.RoundToInt((expanded ? titleSize : Mathf.Max(8, titleSize - 1)) * listScale);
            servantListTitleStyle.normal.textColor = commandUiAccentColor;
            servantListLineStyle.font = uiFont;
            servantListLineStyle.fontSize = Mathf.RoundToInt((expanded ? bodySize + 2 : bodySize) * listScale);
            servantListLineStyle.normal.textColor = commandUiTextColor;
            servantListSelectedLineStyle.font = uiFont;
            servantListSelectedLineStyle.fontSize = servantListLineStyle.fontSize;
            servantListSelectedLineStyle.normal.textColor = commandUiAccentColor;

            GUI.Box(listRect, GUIContent.none, servantListBoxStyle);
            GUI.Label(new Rect(listRect.x + 10f, listRect.y + 7f, listWidth - 20f, 25f * listScale), "FAMILIERS DÉPLOYÉS", servantListTitleStyle);
            if (expanded)
                GUI.Label(new Rect(listRect.x + 10f, listRect.y + 30f * listScale, listWidth - 20f, 24f * listScale), "Flèche ↑ : précédent   •   Flèche ↓ : suivant", servantListLineStyle);
            int row = 0;
            foreach (ServantController servant in servants)
            {
                if (servant == null || servant.IsDead()) continue;
                string modeLabel = servant.GetCurrentMode() == ServantController.ServantMode.Guard ? "Garde" : "Suit";
                bool selected = servant == selectedServant;
                string prefix = selected ? "▶  " : "•  ";
                float y = listRect.y + titleHeight + row * rowHeight;
                Rect rowRect = new Rect(listRect.x + 6f, y, listWidth - 12f, rowHeight);
                if (expanded)
                {
                    if (GUI.Button(rowRect, prefix + servant.GetTypeDisplayName() + " — " + modeLabel, selected ? servantListSelectedLineStyle : servantListLineStyle))
                    {
                        SelectServant(servant);
                        UpdateGuardPreview();
                    }
                }
                else
                {
                    GUI.Label(rowRect, prefix + servant.GetTypeDisplayName() + " — " + modeLabel, selected ? servantListSelectedLineStyle : servantListLineStyle);
                }
                row++;
            }
        }

        if (!isCommandMode || selectedServant == null) return;

        // The old 395x105 top-left box covered the Canvas health bar and was hard to read.
        // Put a larger, adaptive panel at the bottom-left so the player can still aim into the world.
        float scale = Mathf.Clamp(Screen.width / 1600f, 0.75f, 1.2f);
        float width = Mathf.Min(Screen.width - 32f, 760f * scale);
        float height = 172f * scale;
        Rect panel = new Rect(16f, Screen.height - height - 20f, width, height);

        if (commandPanelStyle == null)
        {
            commandPanelStyle = new GUIStyle(GUI.skin.box);
            commandPanelStyle.alignment = TextAnchor.UpperLeft;
            commandPanelStyle.fontStyle = FontStyle.Bold;
            commandPanelStyle.padding = new RectOffset(20, 20, 15, 15);
            commandTitleStyle = new GUIStyle(GUI.skin.label);
            commandTitleStyle.fontStyle = FontStyle.Bold;
            commandLineStyle = new GUIStyle(GUI.skin.label);
            commandLineStyle.wordWrap = true;
        }

        // Apply the Inspector values every GUI pass, so runtime edits are visible immediately.
        commandPanelStyle.font = commandUiFont != null ? commandUiFont : GUI.skin.box.font;
        commandPanelStyle.normal.background = commandPanelBackground != null
            ? commandPanelBackground : GUI.skin.box.normal.background;
        commandPanelStyle.fontSize = Mathf.RoundToInt(Mathf.Max(8, commandUiBodyFontSize + 4) * scale);
        commandPanelStyle.normal.textColor = commandUiTextColor;

        commandTitleStyle.font = commandUiFont != null ? commandUiFont : GUI.skin.label.font;
        commandTitleStyle.fontSize = Mathf.RoundToInt(Mathf.Max(8, commandUiTitleFontSize + 4) * scale);
        commandTitleStyle.normal.textColor = commandUiAccentColor;

        commandLineStyle.font = commandUiFont != null ? commandUiFont : GUI.skin.label.font;
        commandLineStyle.fontSize = Mathf.RoundToInt(Mathf.Max(8, commandUiBodyFontSize + 4) * scale);
        commandLineStyle.normal.textColor = commandUiTextColor;

        string mode = selectedServant.GetCurrentMode() == ServantController.ServantMode.Guard ? "GARDE" : "SUIVI";
        GUI.Box(panel, GUIContent.none, commandPanelStyle);
        GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 10f * scale, width - 40f * scale, 32f * scale), "COMMANDES DU SERVITEUR", commandTitleStyle);
        GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 44f * scale, width - 40f * scale, 29f * scale), "Sélectionné : " + selectedServant.GetTypeDisplayName() + "  •  Mode : " + mode, commandLineStyle);
        GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 76f * scale, width - 40f * scale, 38f * scale), "Clic droit sur le sol : assigner un poste. Rose = zone de garde ; rose clair = zone visée.", commandLineStyle);
        GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 119f * scale, width - 40f * scale, 36f * scale), "Clic gauche : sélectionner  •  Clic droit : garde  •  [" + GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.RecallServant)) + "] : rappeler  •  [" + GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.CommandServants)) + "] : terminer  •  Échap : pause", commandLineStyle);
    }

    private bool IsCommandPanelHit(Vector2 mouseScreenPosition)
    {
        float scale = Mathf.Clamp(Screen.width / 1600f, 0.75f, 1.2f);
        float width = Mathf.Min(Screen.width - 32f, 760f * scale);
        float height = 172f * scale;
        float guiY = Screen.height - mouseScreenPosition.y;
        return mouseScreenPosition.x >= 16f && mouseScreenPosition.x <= 16f + width &&
               guiY >= Screen.height - height - 20f && guiY <= Screen.height - 20f;
    }

    public void RegisterServant(ServantController servant)
    {
        if (servant == null || servant.IsDead() || servants.Contains(servant))
            return;

        servants.Add(servant);

        if (selectedServant == null)
            SelectServant(servant);
    }

    public void UnregisterServant(ServantController servant)
    {
        if (servant == null)
            return;

        servants.Remove(servant);

        if (selectedServant == servant)
        {
            selectedServant.SetSelected(false);
            selectedServant = null;
        }
    }

    private void SelectServant(ServantController servant)
    {
        if (servant == null || servant.IsDead())
            return;

        if (selectedServant != null)
        {
            // Selection can change while TAB is open. Clear the old servant's cursor preview
            // before assigning the new selection, otherwise both pink circles remain visible.
            selectedServant.HideGuardPreview();
            selectedServant.SetSelected(false);
        }

        selectedServant = servant;
        selectedServant.SetSelected(true);
        if (isCommandMode) UpdateGuardPreview();
    }

    /// <summary>
    /// Owns the complete inert-body -> living-servant transaction. The Core only provides
    /// the type-specific prefab; it does not perform recruitment or spend Flesh.
    /// </summary>
    public bool TryCorruptBody(CorruptibleObject body, out ServantController recruitedServant)
    {
        recruitedServant = null;
        if (body == null || body.IsCorrupted()) return false;

        GameObject prefab = body.ResolveServantPrefabForConversion();
        if (prefab == null)
        {
            Debug.LogWarning("ServantSystem : aucun prefab de serviteur n'est enregistré pour le corps " + body.GetBodyTypeDisplayName() + ". Vérifie CathedralCore / ServantSystem.", body);
            return false;
        }
        ServantController definition = prefab.GetComponent<ServantController>();
        if (definition == null)
        {
            ServantController nested = prefab.GetComponentInChildren<ServantController>(true);
            string detail = nested != null
                ? " Déplace ServantController sur la racine du prefab vivant."
                : " Ajoute ServantController sur la racine du prefab vivant.";
            Debug.LogError("ServantSystem : prefab " + prefab.name + " invalide." + detail + " Aucune chair n'a été débitée.", prefab);
            return false;
        }
        if (definition.GetServantType() != body.GetServantType())
        {
            Debug.LogError("ServantSystem : le corps " + body.GetBodyTypeDisplayName() + " pointe vers le prefab vivant " + prefab.name + " de type " + definition.GetServantType() + ". Vérifie les slots du Core ou le prefab assigné dans CorruptibleObject. Aucune chair n'a été débitée.", body);
            return false;
        }

        RefreshServants();
        if (!CanCreateServant())
        {
            Debug.Log("Escouade pleine : envoie un serviteur en garde avant d'en recruter un autre.");
            return false;
        }

        int fleshCost = body.GetFleshRequired();
        FleshManager flesh = FleshManager.Instance;
        if (fleshCost > 0 && flesh == null)
        {
            Debug.LogWarning("ServantSystem : aucun FleshManager actif ; la chair ne peut pas être débitée.", body);
            return false;
        }
        if (flesh != null && flesh.GetFlesh() < fleshCost)
        {
            Debug.Log("Pas assez de chair pour corrompre ce corps. Coût : " + fleshCost + ".");
            return false;
        }

        Transform bodyRoot = body.GetBodyRootTransform();
        if (bodyRoot == null) bodyRoot = body.transform;
        Collider[] colliders = bodyRoot.GetComponentsInChildren<Collider>(true);
        bool[] wasEnabled = new bool[colliders.Length];
        for (int i = 0; i < colliders.Length; i++)
        {
            wasEnabled[i] = colliders[i] != null && colliders[i].enabled;
            if (colliders[i] != null) colliders[i].enabled = false;
        }
        Physics.SyncTransforms();

        bool fleshPaid = fleshCost <= 0 || (flesh != null && flesh.RemoveFleshWithoutImmediateSave(fleshCost));
        if (!fleshPaid)
        {
            RestoreBodyColliders(colliders, wasEnabled);
            return false;
        }

        Vector3 spawnPosition = bodyRoot.position + body.GetServantSpawnOffset();
        bool created = TryRecruitServant(prefab, spawnPosition, bodyRoot.rotation, out recruitedServant);
        if (!created)
        {
            if (flesh != null && fleshCost > 0) flesh.AddFlesh(fleshCost);
            RestoreBodyColliders(colliders, wasEnabled);
            recruitedServant = null;
            return false;
        }

        body.CompleteCorruption();
        Physics.SyncTransforms();
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
        return true;
    }

    private static void RestoreBodyColliders(Collider[] colliders, bool[] wasEnabled)
    {
        if (colliders == null || wasEnabled == null) return;
        int count = Mathf.Min(colliders.Length, wasEnabled.Length);
        for (int i = 0; i < count; i++)
            if (colliders[i] != null) colliders[i].enabled = wasEnabled[i];
        Physics.SyncTransforms();
    }

    /// <summary>Restores the type-matched inert body when a servant dies.</summary>
    public bool TryCreateCorruptibleBodyFromDefeatedServant(
        ServantController.ServantType type,
        Vector3 deathPosition,
        Quaternion deathRotation,
        GameObject explicitBodyPrefab = null)
    {
        CathedralCore core = FindAnyObjectByType<CathedralCore>();
        GameObject bodyPrefab = explicitBodyPrefab;
        bool explicitMatches = bodyPrefab != null &&
            CathedralCore.TryValidateCorruptiblePrefabType(bodyPrefab, type);
        if (bodyPrefab != null && !explicitMatches)
            Debug.LogWarning("ServantSystem : le prefab de corps renseigné directement sur le serviteur ne correspond pas à " + type + ". Utilisation du prefab correspondant du CathedralCore.", this);
        if (!explicitMatches && core != null)
            bodyPrefab = core.GetCorruptibleBodyPrefab(type);

        if (bodyPrefab == null || !CathedralCore.TryValidateCorruptiblePrefabType(bodyPrefab, type))
        {
            Debug.LogError("ServantSystem : aucun prefab de corps corruptible correctement typé n'est configuré pour le serviteur vaincu de type " + type + ". Vérifie le slot du CathedralCore.", this);
            return false;
        }

        GameObject bodyInstance = Instantiate(bodyPrefab, deathPosition, deathRotation);
        CorruptibleObject corruptible = bodyInstance.GetComponent<CorruptibleObject>();
        if (corruptible == null)
            corruptible = bodyInstance.GetComponentInChildren<CorruptibleObject>(true);
        if (corruptible == null)
        {
            Debug.LogError("Le prefab de corps " + bodyPrefab.name + " ne contient pas CorruptibleObject ; impossible de rendre le serviteur recrutable.", bodyInstance);
            Destroy(bodyInstance);
            return false;
        }

        GameObject matchingServantPrefab = core != null ? core.GetServantPrefabForType(type) : null;
        if (matchingServantPrefab == null)
            matchingServantPrefab = GetRegisteredServantPrefab(type);

        corruptible.InitializeFromDefeatedServant(type, matchingServantPrefab);
        corruptible.SetBodyRoot(bodyInstance.transform);
        bodyInstance.name = "Corruptible " + corruptible.GetBodyTypeDisplayName();
        // CorruptibleObject now owns dynamic physics; do not teleport/snap the death body to the floor.
        Physics.SyncTransforms();
        return true;
    }

    public bool TryRecruitServant(
        GameObject servantPrefab,
        Vector3 spawnPosition,
        Quaternion spawnRotation,
        out ServantController recruitedServant)
    {
        recruitedServant = null;

        RefreshServants();

        if (servantPrefab == null)
        {
            Debug.LogWarning("ServantSystem: no servant prefab assigned to the Corruptible Object.");
            return false;
        }

        if (!CanCreateServant())
        {
            Debug.Log("The servant squad is full. Send a servant to guard a zone first.");
            return false;
        }

        GameObject instance = Instantiate(servantPrefab, spawnPosition, spawnRotation);
        Physics.SyncTransforms();
        // Use a short ground probe: an unlimited vertical search can snap a new unit onto
        // a bridge/floor above it, which looks like the servant suddenly flies away.
        GroundMovementUtility.SnapToGround(instance.transform, 8f, 24f, 0.025f, 2f);
        Physics.SyncTransforms();
        recruitedServant = instance.GetComponent<ServantController>();

        if (recruitedServant == null)
        {
            // A nested controller is not a safe root for NavMesh/Rigidbody locomotion; fail
            // explicitly rather than leaving an inert body and a partially working servant.
            ServantController nested = instance.GetComponentInChildren<ServantController>(true);
            if (nested != null)
                Debug.LogError("Le prefab " + servantPrefab.name + " place ServantController sur un enfant. Déplace ce composant sur la racine du prefab du serviteur.", nested);
            else
                Debug.LogError("Le prefab " + servantPrefab.name + " ne contient aucun ServantController.", instance);
            Destroy(instance);
            return false;
        }

        recruitedServant.SetCorruptionMultiplier(GetCorruptionPower());
        recruitedServant.SetFollowMode();
        RegisterServant(recruitedServant);
        return true;
    }

    private void RecallSelectedServant()
    {
        if (selectedServant == null || selectedServant.IsDead())
            return;

        if (selectedServant.GetCurrentMode() == ServantController.ServantMode.Follow)
            return;

        if (GetCurrentServantCount() >= GetCapacity())
        {
            Debug.Log("The squad is full. Send another servant to guard before recalling this one.");
            return;
        }

        selectedServant.SetFollowMode();
        SaveManager.Instance?.SaveGame();
        Debug.Log(selectedServant.name + " has rejoined the doll's squad.");
    }

    public int GetCapacity()
    {
        FindDollExperience();
        int level = dollExperience != null ? Mathf.Max(1, dollExperience.GetLevel()) : 1;
        int capacity = baseCapacity + (level - 1) * capacityPerDollLevel;

        // Also respect the existing Flesh-purchased capacity upgrades.
        if (UpgradeManager.Instance != null)
            capacity += UpgradeManager.Instance.GetServantCapacityLevel();

        return Mathf.Max(0, capacity);
    }

    /// <summary>Number of servants following the doll; guards do not use a squad slot.</summary>
    public int GetCurrentServantCount()
    {
        int count = 0;
        foreach (ServantController servant in servants)
        {
            if (servant != null && servant.IsInTeam())
                count++;
        }
        return count;
    }

    public int GetTotalServantCount()
    {
        int count = 0;
        foreach (ServantController servant in servants)
        {
            if (servant != null && !servant.IsDead())
                count++;
        }
        return count;
    }

    public bool CanCreateServant()
    {
        return GetCurrentServantCount() < GetCapacity();
    }

    public float GetCorruptionPower()
    {
        FindDollExperience();
        int level = dollExperience != null ? Mathf.Max(1, dollExperience.GetLevel()) : 1;
        return Mathf.Max(0f, startingCorruptionPower + (level - 1) * corruptionPowerPerDollLevel);
    }

    // Kept as an alias for the old CorruptionPower API.
    public float GetCorruptionMultiplier()
    {
        return GetCorruptionPower();
    }

    public ServantController GetSelectedServant()
    {
        return selectedServant;
    }
}
