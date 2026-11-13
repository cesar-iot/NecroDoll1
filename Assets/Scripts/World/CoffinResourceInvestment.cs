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
    private TMP_Text resourceSummaryTmp;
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

    private bool ownsDetachedCanvas;

    private void Awake()
    {
        ResolveInteractionPoint();

        if (menuCanvas == null)
            menuCanvas = GetComponentInChildren<Canvas>(true);

        if (menuCanvas == null)
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (canvases.Length == 1) menuCanvas = canvases[0];
            else
            {
                Debug.LogError("CoffinResourceInvestment : aucun Canvas dédié trouvé. Assigne CoffinUICanvas dans Menu Canvas.", this);
                return;
            }
        }

        ConfigureRuntimeCanvas();
        BuildInvestmentMenu();
        UIPanelVisibility.Prepare(panelInstance, ref panelCanvasGroup, false);
        WireButtons();
        RefreshButtonLabels();
    }

    private void ConfigureRuntimeCanvas()
    {
        if (menuCanvas == null) return;

        menuCanvas.gameObject.SetActive(true);
        // A Screen Space Overlay canvas must not inherit the coffin's world transform.
        if (menuCanvas.transform.parent != null)
        {
            menuCanvas.transform.SetParent(null, false);
            ownsDetachedCanvas = true;
        }

        RectTransform canvasRect = menuCanvas.GetComponent<RectTransform>();
        if (canvasRect != null)
        {
            canvasRect.localPosition = Vector3.zero;
            canvasRect.localRotation = Quaternion.identity;
            canvasRect.localScale = Vector3.one;
            canvasRect.anchorMin = Vector2.zero;
            canvasRect.anchorMax = Vector2.one;
            canvasRect.offsetMin = Vector2.zero;
            canvasRect.offsetMax = Vector2.zero;
            canvasRect.pivot = new Vector2(0.5f, 0.5f);
        }

        menuCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        menuCanvas.worldCamera = null;
        menuCanvas.overrideSorting = true;
        menuCanvas.sortingOrder = 20;

        CanvasScaler scaler = menuCanvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = menuCanvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (menuCanvas.GetComponent<GraphicRaycaster>() == null)
            menuCanvas.gameObject.AddComponent<GraphicRaycaster>();
    }

    private void BuildInvestmentMenu()
    {
        if (menuCanvas == null) return;

        panelInstance = new GameObject("Coffin Investment Menu",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        panelInstance.transform.SetParent(menuCanvas.transform, false);

        RectTransform root = panelInstance.GetComponent<RectTransform>();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        root.localScale = Vector3.one;

        Image overlay = panelInstance.GetComponent<Image>();
        overlay.sprite = GetBuiltInUiSprite();
        overlay.color = new Color(0.012f, 0.014f, 0.022f, 0.64f);
        overlay.raycastTarget = true;

        RectTransform card = CreateMenuImage("Coffin Investment Window", panelInstance.transform,
            new Vector2(900f, 620f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Color(0.075f, 0.064f, 0.078f, 0.99f));
        AddMenuOutline(card.gameObject, new Color(0.57f, 0.40f, 0.25f, 1f), 2f);

        RectTransform header = CreateMenuImage("Coffin Investment Header", card,
            new Vector2(900f, 104f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Color(0.16f, 0.105f, 0.09f, 1f));

        CreateMenuText("Coffin Menu Title", header, "LES OFFRANDES DU CERCUEIL",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-8f, 10f),
            new Vector2(700f, 44f), 29f, new Color(0.94f, 0.82f, 0.64f, 1f),
            TextAlignmentOptions.Center, FontStyles.Bold);

        CreateMenuText("Coffin Menu Subtitle", header,
            "Confie une ressource au cercueil. Elle te sera rendue au prochain lever du jour.",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-8f, -27f),
            new Vector2(760f, 28f), 15f, new Color(0.76f, 0.69f, 0.64f, 1f),
            TextAlignmentOptions.Center, FontStyles.Normal);

        Button close = CreateMenuButton("Close Button", header, "×",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-40f, 0f),
            new Vector2(48f, 48f), new Color(0.34f, 0.17f, 0.16f, 1f), 27f);

        resourceSummaryTmp = CreateMenuText("Resource Summary", card,
            "EN POSSESSION : —",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -130f),
            new Vector2(790f, 34f), 16f, new Color(0.82f, 0.76f, 0.68f, 1f),
            TextAlignmentOptions.Center, FontStyles.Bold);

        fleshButton = CreateMenuButton("Flesh Button", card, "CHAIR\n5  →  +20 DEMAIN",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-190f, 62f),
            new Vector2(350f, 140f), new Color(0.34f, 0.17f, 0.17f, 1f), 20f);

        axeButton = CreateMenuButton("Axe Button", card, "MATÉRIAU AXE\n1  →  +3 DEMAIN",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(190f, 62f),
            new Vector2(350f, 140f), new Color(0.28f, 0.22f, 0.15f, 1f), 19f);

        shovelButton = CreateMenuButton("Shovel Button", card, "MATÉRIAU SHOVEL\n1  →  +3 DEMAIN",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-190f, -100f),
            new Vector2(350f, 140f), new Color(0.15f, 0.25f, 0.31f, 1f), 19f);

        umbrellaButton = CreateMenuButton("Umbrella Button", card, "MATÉRIAU UMBRELLA\n1  →  +3 DEMAIN",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(190f, -100f),
            new Vector2(350f, 140f), new Color(0.25f, 0.19f, 0.33f, 1f), 19f);

        statusTmp = CreateMenuText("Status", card,
            "Le rendement sera distribué au prochain lever du jour.",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f),
            new Vector2(800f, 52f), 15f, new Color(0.91f, 0.80f, 0.65f, 1f),
            TextAlignmentOptions.Center, FontStyles.Normal);

        closeButton = close;
    }

    private RectTransform CreateMenuImage(string objectName, Transform parent, Vector2 size,
        Vector2 anchor, Vector2 pivot, Vector2 position, Color color)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Image image = go.GetComponent<Image>();
        image.sprite = GetBuiltInUiSprite();
        image.type = Image.Type.Sliced;
        image.color = color;
        return rect;
    }

    private TMP_Text CreateMenuText(string objectName, Transform parent, string value,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, float fontSize,
        Color color, TextAlignmentOptions alignment, FontStyles fontStyle)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;
        text.text = value;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.fontStyle = fontStyle;
        text.raycastTarget = false;
        return text;
    }

    private Button CreateMenuButton(string objectName, Transform parent, string caption,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color, float fontSize)
    {
        RectTransform rect = CreateMenuImage(objectName, parent, size, anchor, pivot, position, color);
        Button button = rect.gameObject.AddComponent<Button>();
        Image image = rect.GetComponent<Image>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = new Color(Mathf.Min(1f, color.r + 0.13f), Mathf.Min(1f, color.g + 0.13f), Mathf.Min(1f, color.b + 0.13f), color.a);
        colors.pressedColor = new Color(color.r * 0.75f, color.g * 0.75f, color.b * 0.75f, color.a);
        button.colors = colors;

        CreateMenuText(objectName + " Label", rect, caption,
            Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
            size - new Vector2(12f, 12f), fontSize, new Color(0.96f, 0.91f, 0.84f, 1f),
            TextAlignmentOptions.Center, FontStyles.Bold);
        return button;
    }

    private static Sprite GetBuiltInUiSprite()
    {
        return Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");
    }

    private static void AddMenuOutline(GameObject target, Color color, float thickness)
    {
        Outline outline = target.GetComponent<Outline>();
        if (outline == null) outline = target.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(thickness, -thickness);
        outline.useGraphicAlpha = true;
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
        if (ownsDetachedCanvas && menuCanvas != null) Destroy(menuCanvas.gameObject);
    }

    private void Update()
    {
        ResolveInteractionPoint();
        if (IsMenuOpen && activeMenu == this)
        {
            PickupPrompt.HideHintFor(this);
            if (GameInputBindings.WasPausePressedThisFrame()) { CloseMenu(true); return; }
            RefreshButtonLabels();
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
        FleshManager flesh = FleshManager.Instance;
        InventoryManager inventory = InventoryManager.Instance;

        int fleshAmount = flesh != null ? flesh.GetFlesh() : 0;
        int axeAmount = inventory != null ? inventory.GetAxeMaterial() : 0;
        int shovelAmount = inventory != null ? inventory.GetShovelMaterial() : 0;
        int umbrellaAmount = inventory != null ? inventory.GetUmbrellaMaterial() : 0;

        SetButtonText(fleshButton, "CHAIR\nOFFRIR " + fleshCost + "  →  +" + fleshReturnNextDay + " DEMAIN");
        SetButtonText(axeButton, "MATÉRIAU AXE\nOFFRIR " + axeMaterialCost + "  →  +" + axeMaterialReturnNextDay + " DEMAIN");
        SetButtonText(shovelButton, "MATÉRIAU SHOVEL\nOFFRIR " + shovelMaterialCost + "  →  +" + shovelMaterialReturnNextDay + " DEMAIN");
        SetButtonText(umbrellaButton, "MATÉRIAU UMBRELLA\nOFFRIR " + umbrellaMaterialCost + "  →  +" + umbrellaMaterialReturnNextDay + " DEMAIN");

        if (resourceSummaryTmp != null)
            resourceSummaryTmp.text = "EN POSSESSION  •  CHAIR " + fleshAmount +
                "     AXE " + axeAmount + "     SHOVEL " + shovelAmount +
                "     UMBRELLA " + umbrellaAmount;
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
        RefreshButtonLabels();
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
