using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Place on a coffin prefab. Assign a Canvas and a panel prefab using your own sprite/art.
/// Buttons are auto-wired by names containing Flesh, Axe, Shovel, Umbrella and Close.
/// Investments are paid once at the next dawn, including a bed-driven night skip.
/// </summary>
[DefaultExecutionOrder(-10000)]
public class CoffinResourceInvestment : MonoBehaviour
{
    public static bool IsMenuOpen { get; private set; }
    public static bool ShouldPauseSimulation => IsMenuOpen && activeMenu != null && activeMenu.pauseGameWhileOpen;
    private static CoffinResourceInvestment activeMenu;

    [Header("INTERACTION")]
    [SerializeField, Min(0.5f)] private float interactionRange = 2.5f;
    [Tooltip("Tolerance verticale entre les pieds de Princess et ce point. Assigne un point près de la face accessible du cercueil.")]
    [SerializeField, Min(0f)] private float verticalInteractionRange = 1.25f;
    [SerializeField] private Transform interactionPoint;
    [SerializeField] private bool pauseGameWhileOpen = true;
    [SerializeField] private bool debugInteraction = false;

    [Header("UI — ASSIGN TON CANVAS ET TON PREFAB") ]
    [SerializeField] private Canvas menuCanvas;
    [SerializeField] private GameObject menuPanelPrefab;
    [Tooltip("Désactivé par défaut pour conserver les libellés/typos de ton prefab. Active-le seulement si tu veux que le script écrive les coûts et rendements dans les boutons.")]
    [SerializeField] private bool updateButtonLabelsWithInvestmentDetails = false;

    [Header("CHAIR / FLESH INVESTMENT") ]
    [SerializeField, Min(1)] private int fleshCost = 5;
    [SerializeField, Min(0)] private int fleshReturnNextDay = 20;

    [Header("AXE MATERIAL INVESTMENT") ]
    [SerializeField, Min(1)] private int axeMaterialCost = 1;
    [SerializeField, Min(0)] private int axeMaterialReturnNextDay = 3;

    [Header("SHOVEL MATERIAL INVESTMENT") ]
    [SerializeField, Min(1)] private int shovelMaterialCost = 1;
    [SerializeField, Min(0)] private int shovelMaterialReturnNextDay = 3;

    [Header("UMBRELLA MATERIAL INVESTMENT") ]
    [SerializeField, Min(1)] private int umbrellaMaterialCost = 1;
    [SerializeField, Min(0)] private int umbrellaMaterialReturnNextDay = 3;

    private GameObject panelInstance;
    private CanvasGroup panelCanvasGroup;
    private Button fleshButton, axeButton, shovelButton, umbrellaButton, closeButton;
    private TMP_Text statusTmp;
    private Text statusLegacy;
    private bool interactionPointSearchComplete;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        IsMenuOpen = false;
        activeMenu = null;

        // Payout delivery must not depend on a coffin GameObject remaining active or loaded
        // at dawn. Subscribe once at the gameplay-system level, avoiding one subscription per coffin.
        DayNightCycle.DayStarted -= HandleDayStarted;
        DayNightCycle.DayStarted += HandleDayStarted;
    }

    private void Awake()
    {
        ResolveInteractionPoint();
        if (menuCanvas == null)
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (canvases.Length == 1) menuCanvas = canvases[0];
            else
            {
                Debug.LogWarning("CoffinResourceInvestment : assigne explicitement Menu Canvas. Il y a " + canvases.Length + " Canvas actifs ; le script ne choisira pas un Canvas arbitraire.", this);
                return;
            }
        }
        if (menuPanelPrefab == null)
        {
            Debug.LogWarning("CoffinResourceInvestment : assigne Menu Panel Prefab pour le menu d'investissement.", this);
            return;
        }

        panelInstance = Instantiate(menuPanelPrefab, menuCanvas.transform, false);
        panelInstance.name = menuPanelPrefab.name + " (Coffin Instance)";
        UIPanelVisibility.Prepare(panelInstance, ref panelCanvasGroup, false);
        WireButtons();
    }

    private void OnDisable()
    {
        PickupPrompt.HideHintFor(this);
        if (activeMenu == this) CloseMenu(false);
    }

    private void OnDestroy()
    {
        PickupPrompt.HideHintFor(this);
        if (activeMenu == this) CloseMenu(false);
        if (closeButton != null) closeButton.onClick.RemoveListener(CloseFromButton);
        if (fleshButton != null) fleshButton.onClick.RemoveListener(InvestFlesh);
        if (axeButton != null) axeButton.onClick.RemoveListener(InvestAxe);
        if (shovelButton != null) shovelButton.onClick.RemoveListener(InvestShovel);
        if (umbrellaButton != null) umbrellaButton.onClick.RemoveListener(InvestUmbrella);
        if (panelInstance != null) Destroy(panelInstance);
    }

    private void Update()
    {
        ResolveInteractionPoint();
        if (IsMenuOpen && activeMenu == this)
        {
            PickupPrompt.HideHintFor(this);
            if (GameInputBindings.WasPausePressedThisFrame()) CloseMenu(true);
            return;
        }

        // Use the same central gate as the bed and Core, plus the coffin-specific single-menu guard.
        if (!MenuInputController.CanUseWorldInteractions || IsMenuOpen)
        {
            PickupPrompt.HideHintFor(this);
            return;
        }

        bool inRange = IsPrincessInRange();
        if (inRange)
        {
            string keyName = GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.OpenCoffin));
            string hint = "[" + keyName + "] OUVRIR LE CERCUEIL";
            if (panelInstance == null) hint += " (UI NON CONFIGURÉE)";
            PickupPrompt.ShowHintFor(this, hint, 105, interactionPoint != null ? interactionPoint : transform);
        }
        else PickupPrompt.HideHintFor(this);

        bool pressed = GameInputBindings.WasPressedThisFrame(GameplayAction.OpenCoffin);
        if (pressed && inRange) OpenMenu();
        else if (pressed && debugInteraction) Debug.LogWarning("CoffinResourceInvestment : touche pressée mais Princess est hors de portée. Vérifie Interaction Point, Horizontal Range et Vertical Range.", this);
    }

    private bool IsPrincessInRange()
    {
        PrincessController princess = FindAnyObjectByType<PrincessController>();
        if (princess == null) return false;
        Transform point = interactionPoint != null ? interactionPoint : transform;
        return WorldInteractionUtility.IsWithinRange(princess.transform, point, interactionRange, verticalInteractionRange);
    }

    private void ResolveInteractionPoint()
    {
        if (interactionPoint != null || interactionPointSearchComplete) return;
        interactionPointSearchComplete = true;
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != transform && children[i].name == "CoffinInteractionPoint")
            {
                interactionPoint = children[i];
                return;
            }
        }
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != transform && children[i].name == "InteractionPoint")
            {
                interactionPoint = children[i];
                return;
            }
        }
    }

    private void WireButtons()
    {
        if (panelInstance == null) return;
        Button[] buttons = panelInstance.GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button == null) continue;
            string n = button.name.ToLowerInvariant();
            TMP_Text buttonTmp = button.GetComponentInChildren<TMP_Text>(true);
            Text buttonLegacy = button.GetComponentInChildren<Text>(true);
            if (buttonTmp != null) n += " " + buttonTmp.text.ToLowerInvariant();
            if (buttonLegacy != null) n += " " + buttonLegacy.text.ToLowerInvariant();
            if (n.Contains("close") || n.Contains("exit") || n.Contains("fermer") || n.Contains("retour"))
            { closeButton = button; continue; }
            if (n.Contains("flesh") || n.Contains("chair")) Bind(button, InvestFlesh, "flesh");
            else if (n.Contains("axe")) Bind(button, InvestAxe, "axe");
            else if (n.Contains("shovel") || n.Contains("pelle")) Bind(button, InvestShovel, "shovel");
            else if (n.Contains("umbrella") || n.Contains("parapluie")) Bind(button, InvestUmbrella, "umbrella");
        }
        if (closeButton != null)
        { closeButton.onClick.RemoveListener(CloseFromButton); closeButton.onClick.AddListener(CloseFromButton); }

        TMP_Text[] tmpTexts = panelInstance.GetComponentsInChildren<TMP_Text>(true);
        Text[] legacyTexts = panelInstance.GetComponentsInChildren<Text>(true);
        foreach (TMP_Text t in tmpTexts)
        { string n = t.name.ToLowerInvariant(); if (n.Contains("status") || n.Contains("result") || n.Contains("info")) { statusTmp = t; break; } }
        foreach (Text t in legacyTexts)
        { string n = t.name.ToLowerInvariant(); if (n.Contains("status") || n.Contains("result") || n.Contains("info")) { statusLegacy = t; break; } }

        if (fleshButton == null || axeButton == null || shovelButton == null || umbrellaButton == null)
            Debug.LogWarning("CoffinResourceInvestment : boutons d'investissement introuvables. Renomme le nom du Button ou son libellé enfant avec Chair/Flesh, Axe, Shovel/Pelle, Umbrella/Parapluie. Les boutons non détectés ne seront pas reliés.", this);
        if (statusTmp == null && statusLegacy == null)
            Debug.LogWarning("CoffinResourceInvestment : aucun TMP nommé Status/Result/Info trouvé. Les achats fonctionneront mais les messages de résultat ne seront pas visibles.", this);
        RefreshButtonLabels();
    }

    private void Bind(Button button, UnityEngine.Events.UnityAction callback, string resource)
    {
        if (button.onClick.GetPersistentEventCount() > 0)
        {
            Debug.LogWarning("CoffinResourceInvestment : '" + button.name + "' possède déjà des actions dans Button > On Click. Vide ces entrées pour éviter un investissement double ; le script relie ce bouton automatiquement.", button);
        }
        button.onClick.RemoveListener(callback);
        button.onClick.AddListener(callback);
        if (resource == "flesh") fleshButton = button;
        else if (resource == "axe") axeButton = button;
        else if (resource == "shovel") shovelButton = button;
        else if (resource == "umbrella") umbrellaButton = button;
    }

    private void RefreshButtonLabels()
    {
        if (!updateButtonLabelsWithInvestmentDetails) return;
        SetButtonText(fleshButton, "Investir " + fleshCost + " Chair → " + fleshReturnNextDay + " demain");
        SetButtonText(axeButton, "Investir " + axeMaterialCost + " matériau Axe → " + axeMaterialReturnNextDay + " demain");
        SetButtonText(shovelButton, "Investir " + shovelMaterialCost + " matériau Shovel → " + shovelMaterialReturnNextDay + " demain");
        SetButtonText(umbrellaButton, "Investir " + umbrellaMaterialCost + " matériau Umbrella → " + umbrellaMaterialReturnNextDay + " demain");
    }

    private static void SetButtonText(Button button, string caption)
    {
        if (button == null) return;
        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) { tmp.text = caption; return; }
        Text legacy = button.GetComponentInChildren<Text>(true);
        if (legacy != null) legacy.text = caption;
    }

    private void OpenMenu()
    {
        if (panelInstance == null)
        {
            Debug.LogError("CoffinResourceInvestment : assigne Menu Canvas et Menu Panel Prefab dans l'Inspector du cercueil.", this);
            return;
        }
        if (activeMenu != null && activeMenu != this) activeMenu.CloseMenu(false);
        activeMenu = this;
        IsMenuOpen = true;
        UIPanelVisibility.SetVisible(panelInstance, ref panelCanvasGroup, true);
        SetStatus("Investis une ressource : le rendement sera versé au prochain lever du jour.");
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void CloseFromButton() => CloseMenu(false);

    private void CloseMenu(bool escapePressed)
    {
        if (panelInstance != null) UIPanelVisibility.SetVisible(panelInstance, ref panelCanvasGroup, false);
        if (activeMenu == this) activeMenu = null;
        IsMenuOpen = activeMenu != null;
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
        if (escapePressed) MenuInputController.MarkEscapeConsumedThisFrame();
    }

    private void InvestFlesh() => Invest(ResourceKind.Flesh, fleshCost, fleshReturnNextDay);
    private void InvestAxe() => Invest(ResourceKind.Axe, axeMaterialCost, axeMaterialReturnNextDay);
    private void InvestShovel() => Invest(ResourceKind.Shovel, shovelMaterialCost, shovelMaterialReturnNextDay);
    private void InvestUmbrella() => Invest(ResourceKind.Umbrella, umbrellaMaterialCost, umbrellaMaterialReturnNextDay);

    private enum ResourceKind { Flesh, Axe, Shovel, Umbrella }

    private void Invest(ResourceKind kind, int cost, int reward)
    {
        SaveManager saveManager = SaveManager.Instance;
        SaveData data = saveManager != null && saveManager.HasSave ? saveManager.CurrentSave : null;
        if (data == null)
        { SetStatus("Sauvegarde indisponible : aucun investissement effectué."); return; }
        if (cost <= 0 || reward < 0)
        { SetStatus("Coût ou rendement invalide dans l'Inspector."); return; }

        FleshManager flesh = FleshManager.Instance;
        InventoryManager inventory = InventoryManager.Instance;
        bool paid = false;
        switch (kind)
        {
            case ResourceKind.Flesh:
                if (flesh == null || flesh.GetFlesh() < cost) { SetStatus("Pas assez de chair."); return; }
                paid = flesh.RemoveFleshWithoutImmediateSave(cost);
                if (paid) data.coffinPendingFleshReturn += reward;
                break;
            case ResourceKind.Axe:
                if (inventory == null || inventory.GetAxeMaterial() < cost) { SetStatus("Pas assez de matériaux Axe."); return; }
                paid = inventory.TryRemoveMaterials(cost, 0, 0, false);
                if (paid) data.coffinPendingAxeReturn += reward;
                break;
            case ResourceKind.Shovel:
                if (inventory == null || inventory.GetShovelMaterial() < cost) { SetStatus("Pas assez de matériaux Shovel."); return; }
                paid = inventory.TryRemoveMaterials(0, cost, 0, false);
                if (paid) data.coffinPendingShovelReturn += reward;
                break;
            case ResourceKind.Umbrella:
                if (inventory == null || inventory.GetUmbrellaMaterial() < cost) { SetStatus("Pas assez de matériaux Umbrella."); return; }
                paid = inventory.TryRemoveMaterials(0, 0, cost, false);
                if (paid) data.coffinPendingUmbrellaReturn += reward;
                break;
        }

        if (!paid) { SetStatus("Investissement impossible, aucun coût débité."); return; }
        data.hasCoffinInvestmentState = data.coffinPendingFleshReturn > 0 || data.coffinPendingAxeReturn > 0 ||
            data.coffinPendingShovelReturn > 0 || data.coffinPendingUmbrellaReturn > 0;
        saveManager.SaveGame();
        SetStatus("Investissement enregistré. Rendement dû au prochain lever du jour.");
    }

    private static void HandleDayStarted()
    {
        SaveManager saveManager = SaveManager.Instance;
        SaveData data = saveManager != null && saveManager.HasSave ? saveManager.CurrentSave : null;
        if (data == null) return;

        int fleshReturn = Mathf.Max(0, data.coffinPendingFleshReturn);
        int axeReturn = Mathf.Max(0, data.coffinPendingAxeReturn);
        int shovelReturn = Mathf.Max(0, data.coffinPendingShovelReturn);
        int umbrellaReturn = Mathf.Max(0, data.coffinPendingUmbrellaReturn);
        if (fleshReturn + axeReturn + shovelReturn + umbrellaReturn <= 0) return;

        if (fleshReturn > 0 && FleshManager.Instance == null)
        { Debug.LogWarning("CoffinResourceInvestment : FleshManager absent au lever du jour ; rendement gardé en attente."); return; }
        if ((axeReturn > 0 || shovelReturn > 0 || umbrellaReturn > 0) && InventoryManager.Instance == null)
        { Debug.LogWarning("CoffinResourceInvestment : InventoryManager absent au lever du jour ; rendement gardé en attente."); return; }

        // Clear the pending claim before the one authoritative save to prevent duplicate rewards.
        data.coffinPendingFleshReturn = 0;
        data.coffinPendingAxeReturn = 0;
        data.coffinPendingShovelReturn = 0;
        data.coffinPendingUmbrellaReturn = 0;
        data.hasCoffinInvestmentState = false;

        if (fleshReturn > 0) FleshManager.Instance.AddFleshWithoutImmediateSave(fleshReturn);
        if (InventoryManager.Instance != null)
            InventoryManager.Instance.AddMaterialsWithoutImmediateSave(axeReturn, shovelReturn, umbrellaReturn);
        saveManager.SaveGame();
        Debug.Log("Cercueil : rendements du lendemain distribués (chair " + fleshReturn + ", Axe " + axeReturn + ", Shovel " + shovelReturn + ", Umbrella " + umbrellaReturn + ").");
    }

    private void SetStatus(string message)
    {
        if (statusTmp != null) statusTmp.text = message;
        else if (statusLegacy != null) statusLegacy.text = message;
    }

    private void OnDrawGizmosSelected()
    {
        Transform target = interactionPoint != null ? interactionPoint : transform;
        float halfHeight = Mathf.Max(0f, verticalInteractionRange);
        const int segments = 32;
        Gizmos.color = new Color(0.75f, 0.35f, 0.9f, 0.85f);
        Vector3 top = target.position + Vector3.up * halfHeight;
        Vector3 bottom = target.position - Vector3.up * halfHeight;
        Vector3 prevTop = top + Vector3.right * interactionRange;
        Vector3 prevBottom = bottom + Vector3.right * interactionRange;
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * interactionRange, 0f, Mathf.Sin(angle) * interactionRange);
            Vector3 nextTop = top + offset;
            Vector3 nextBottom = bottom + offset;
            Gizmos.DrawLine(prevTop, nextTop);
            Gizmos.DrawLine(prevBottom, nextBottom);
            if (i % (segments / 4) == 0) Gizmos.DrawLine(nextTop, nextBottom);
            prevTop = nextTop;
            prevBottom = nextBottom;
        }
    }
}
