using System.Collections.Generic;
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
    public bool PauseGameWhileOpen=>pauseGameWhileOpen;
    public int FleshCost=>fleshCost;
    public bool HasPendingProduction=>FindSavedInvestment(GetCurrentSave())!=null;

    [Header("INTERACTION")]
    [SerializeField, Min(0.5f)] private float interactionRange = 2.5f;
    [Tooltip("Tolerance verticale entre les pieds de Doll et ce point. Assigne un point près de la face accessible du cercueil.")]
    [SerializeField, Min(0f)] private float verticalInteractionRange = 1.25f;
    [SerializeField] private Transform interactionPoint;
    [SerializeField] private bool pauseGameWhileOpen = false;
    [SerializeField] private bool debugInteraction = false;
    [Header("PERSISTENCE")]
    [SerializeField] private string persistentCoffinId;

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
    private string resolvedCoffinId;
    private string lastStatusMessage = "Choisis une ressource à confier à ce cercueil.";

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
    private CanvasGroup legacyMenuCanvasGroup;

    private void Awake()
    {
        ResolveInteractionPoint();
        if (menuCanvas == null) menuCanvas = GetComponentInChildren<Canvas>(true);

        // This legacy canvas is no longer used by the Coffin flow. Keep its hierarchy
        // active so child Selectables complete their normal OnEnable registration;
        // hide it through CanvasGroup instead of deactivating Buttons during Awake.
        if (menuCanvas != null)
        {
            legacyMenuCanvasGroup = menuCanvas.GetComponent<CanvasGroup>();
            if (legacyMenuCanvasGroup == null)
                legacyMenuCanvasGroup = menuCanvas.gameObject.AddComponent<CanvasGroup>();

            legacyMenuCanvasGroup.alpha = 0f;
            legacyMenuCanvasGroup.interactable = false;
            legacyMenuCanvasGroup.blocksRaycasts = false;
        }

        // Resolve the stable ID lazily when the Coffin is first used, after any spawner
        // has placed it at its final world position.
    }

    private void ConfigureRuntimeCanvas()
    {
        if (menuCanvas == null) return;

        if (legacyMenuCanvasGroup == null)
        {
            legacyMenuCanvasGroup = menuCanvas.GetComponent<CanvasGroup>();
            if (legacyMenuCanvasGroup == null)
                legacyMenuCanvasGroup = menuCanvas.gameObject.AddComponent<CanvasGroup>();
        }
        if (!menuCanvas.gameObject.activeSelf)
            menuCanvas.gameObject.SetActive(true);
        legacyMenuCanvasGroup.alpha = 1f;
        legacyMenuCanvasGroup.interactable = true;
        legacyMenuCanvasGroup.blocksRaycasts = true;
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
        return RuntimeUISprite.GetWhiteSprite();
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
        if(IsMenuOpen&&activeMenu==this){PickupPrompt.HideHintFor(this);return;}

        // Use the same central gate as the bed and Core, plus the coffin-specific single-menu guard.
        if (!MenuInputController.CanUseWorldInteractions || IsMenuOpen)
        {
            PickupPrompt.HideHintFor(this);
            return;
        }

        bool inRange = IsDollInRange();
        if (inRange)
        {
            string keyName = GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.OpenCoffin));
            string hint = "[" + keyName + "] OUVRIR LE CERCUEIL";
            if (InventoryUI.Instance == null) hint += " (INVENTAIRE UI ABSENT)";
            PickupPrompt.ShowHintFor(this, hint, 105, interactionPoint != null ? interactionPoint : transform);
        }
        else PickupPrompt.HideHintFor(this);

        bool pressed = GameInputBindings.WasPressedThisFrame(GameplayAction.OpenCoffin);
        if (pressed && inRange) OpenMenu();
        else if (pressed && debugInteraction) Debug.LogWarning("CoffinResourceInvestment : touche pressée mais Doll est hors de portée. Vérifie Interaction Point, Horizontal Range et Vertical Range.", this);
    }

    private bool IsDollInRange()
    {
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll == null) return false;
        Transform point = interactionPoint != null ? interactionPoint : transform;
        return WorldInteractionUtility.IsWithinRange(doll.transform, point, interactionRange, verticalInteractionRange);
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

        if (updateButtonLabelsWithInvestmentDetails)
        {
            SetButtonText(fleshButton, "CHAIR\nOFFRIR " + fleshCost + "  →  +" + fleshReturnNextDay + " DEMAIN");
            SetButtonText(axeButton, "MATÉRIAU AXE\nOFFRIR " + axeMaterialCost + "  →  +" + axeMaterialReturnNextDay + " DEMAIN");
            SetButtonText(shovelButton, "MATÉRIAU SHOVEL\nOFFRIR " + shovelMaterialCost + "  →  +" + shovelMaterialReturnNextDay + " DEMAIN");
            SetButtonText(umbrellaButton, "MATÉRIAU UMBRELLA\nOFFRIR " + umbrellaMaterialCost + "  →  +" + umbrellaMaterialReturnNextDay + " DEMAIN");
        }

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
        if(activeMenu!=null&&activeMenu!=this)activeMenu.CloseMenu(false);
        InventoryUI inv=InventoryUI.Instance;if(inv==null)inv=FindAnyObjectByType<InventoryUI>();
        if(inv==null||!inv.OpenForCoffin(this)){lastStatusMessage="Inventaire indisponible.";Debug.LogError("InventoryUI absent pour le Coffin.",this);return;}
        activeMenu=this;IsMenuOpen=true;lastStatusMessage=HasPendingProduction?"Ce cercueil contient déjà une production en attente.":"Clique une ressource ou glisse-la dans l'emplacement central.";
        MenuInputController.EnsureExistsForMenus();MenuInputController.RefreshTimeScalePolicy();MenuInputController.RefreshCursorPolicy();
    }
    private void CloseFromButton()=>CloseMenu(false);
    private void CloseMenu(bool escapePressed)
    {
        if(activeMenu==this){activeMenu=null;IsMenuOpen=false;}
        InventoryUI inv=InventoryUI.Instance;if(inv!=null)inv.CloseCoffinMenuFromOwner(this);
        MenuInputController.RefreshTimeScalePolicy();MenuInputController.RefreshCursorPolicy();if(escapePressed)MenuInputController.MarkEscapeConsumedThisFrame();
    }
    public void NotifyMenuClosedFromInventory()
    {
        if(activeMenu==this){activeMenu=null;IsMenuOpen=false;}MenuInputController.RefreshTimeScalePolicy();MenuInputController.RefreshCursorPolicy();
    }
    public string GetProductionSlotDescription()
    {
        CoffinInvestmentSaveState s=FindSavedInvestment(GetCurrentSave());
        if(s==null)return "EMPLACEMENT VIDE\n\nDépose une ressource ici pour lancer une production.";
        return "EN PRODUCTION\n\n"+GetResourceName(s.resourceKind)+"\n\n+"+Mathf.Max(0,s.returnAmount)+" au prochain lever du jour";
    }
    public string GetLastStatusMessage()=>string.IsNullOrEmpty(lastStatusMessage)?"Dépose une ressource pour lancer une production.":lastStatusMessage;
    public bool TryAcceptProduction(int kind)
    {
        SaveManager saver=SaveManager.Instance;SaveData data=saver!=null&&saver.HasSave?saver.CurrentSave:null;
        if(data==null){lastStatusMessage="Sauvegarde indisponible.";return false;}
        if(kind<0||kind>3){lastStatusMessage="Ressource inconnue.";return false;}
        if(FindSavedInvestment(data)!=null){lastStatusMessage="Ce cercueil est déjà occupé.";return false;}
        int cost,reward;
        switch(kind){case 0:cost=fleshCost;reward=fleshReturnNextDay;break;case 1:cost=axeMaterialCost;reward=axeMaterialReturnNextDay;break;case 2:cost=shovelMaterialCost;reward=shovelMaterialReturnNextDay;break;default:cost=umbrellaMaterialCost;reward=umbrellaMaterialReturnNextDay;break;}
        if(cost<=0||reward<0){lastStatusMessage="Coût ou rendement invalide.";return false;}
        bool paid=false;
        if(kind==0){FleshManager f=FleshManager.Instance;if(f==null||f.GetFlesh()<cost){lastStatusMessage="Pas assez de chair.";return false;}paid=f.RemoveFleshWithoutImmediateSave(cost);}
        else
        {
            InventoryManager inv=InventoryManager.Instance;if(inv==null){lastStatusMessage="Inventaire indisponible.";return false;}
            if(kind==1){if(inv.GetAxeMaterial()<cost){lastStatusMessage="Pas assez d'Axe.";return false;}paid=inv.TryRemoveMaterials(cost,0,0,false);}
            else if(kind==2){if(inv.GetShovelMaterial()<cost){lastStatusMessage="Pas assez de Shovel.";return false;}paid=inv.TryRemoveMaterials(0,cost,0,false);}
            else{if(inv.GetUmbrellaMaterial()<cost){lastStatusMessage="Pas assez d'Umbrella.";return false;}paid=inv.TryRemoveMaterials(0,0,cost,false);}
        }
        if(!paid){lastStatusMessage="Débit impossible.";return false;}
        List<CoffinInvestmentSaveState> entries=new List<CoffinInvestmentSaveState>(data.coffinInvestments??new CoffinInvestmentSaveState[0]);
        entries.Add(new CoffinInvestmentSaveState{coffinId=GetPersistentCoffinId(),resourceKind=kind,returnAmount=reward});
        data.coffinInvestments=entries.ToArray();data.hasCoffinInvestmentState=true;saver.SaveGame();
        lastStatusMessage=GetResourceName(kind)+" confié au cercueil. +"+reward+" sera rendu à l'aube.";return true;
    }
    private SaveData GetCurrentSave()=>SaveManager.Instance!=null&&SaveManager.Instance.HasSave?SaveManager.Instance.CurrentSave:null;
    private CoffinInvestmentSaveState FindSavedInvestment(SaveData data)
    {
        if(data==null||data.coffinInvestments==null)return null;string id=GetPersistentCoffinId();
        for(int i=0;i<data.coffinInvestments.Length;i++){var s=data.coffinInvestments[i];if(s!=null&&s.coffinId==id)return s;}return null;
    }
    private string BuildPersistentCoffinId()
    {
        if(!string.IsNullOrWhiteSpace(persistentCoffinId))return persistentCoffinId.Trim();
        Stack<string> names=new Stack<string>();Transform t=transform;while(t!=null){names.Push(t.GetSiblingIndex()+":"+t.name);t=t.parent;}
        Vector3 p=transform.position;return gameObject.scene.path+"|"+string.Join("/",names.ToArray())+"|"+Mathf.RoundToInt(p.x*100f)+":"+Mathf.RoundToInt(p.y*100f)+":"+Mathf.RoundToInt(p.z*100f);
    }
    private string GetPersistentCoffinId(){if(!string.IsNullOrEmpty(persistentCoffinId))return persistentCoffinId.Trim();if(string.IsNullOrEmpty(resolvedCoffinId))resolvedCoffinId=BuildPersistentCoffinId();return resolvedCoffinId;}
    private static string GetResourceName(int k){switch(k){case 0:return "Chair";case 1:return "Matériau Axe";case 2:return "Matériau Shovel";case 3:return "Matériau Umbrella";default:return "Ressource inconnue";}}
    private void InvestFlesh()=>TryAcceptProduction(0);
    private void InvestAxe()=>TryAcceptProduction(1);
    private void InvestShovel()=>TryAcceptProduction(2);
    private void InvestUmbrella()=>TryAcceptProduction(3);
    private enum ResourceKind{Flesh,Axe,Shovel,Umbrella}
    private void Invest(ResourceKind kind,int cost,int reward)=>TryAcceptProduction((int)kind);
    private static void HandleDayStarted()
    {
        SaveManager saver=SaveManager.Instance;SaveData data=saver!=null&&saver.HasSave?saver.CurrentSave:null;if(data==null)return;
        int flesh=Mathf.Max(0,data.coffinPendingFleshReturn),axe=Mathf.Max(0,data.coffinPendingAxeReturn),shovel=Mathf.Max(0,data.coffinPendingShovelReturn),umbrella=Mathf.Max(0,data.coffinPendingUmbrellaReturn);
        CoffinInvestmentSaveState[] entries=data.coffinInvestments??new CoffinInvestmentSaveState[0];
        for(int i=0;i<entries.Length;i++){var s=entries[i];if(s==null)continue;switch(s.resourceKind){case 0:flesh+=Mathf.Max(0,s.returnAmount);break;case 1:axe+=Mathf.Max(0,s.returnAmount);break;case 2:shovel+=Mathf.Max(0,s.returnAmount);break;case 3:umbrella+=Mathf.Max(0,s.returnAmount);break;}}
        if(flesh+axe+shovel+umbrella<=0)
        {
            // A zero-yield production still completes at dawn and must free its Coffin slot.
            if(entries.Length>0)
            {
                data.coffinInvestments=new CoffinInvestmentSaveState[0];
                data.hasCoffinInvestmentState=false;
                saver.SaveGame();
                AnnouncementManager.Announce(AnnouncementEvent.CoffinReady);
            }
            return;
        }
        if(flesh>0&&FleshManager.Instance==null)return;
        if((axe>0||shovel>0||umbrella>0)&&InventoryManager.Instance==null)return;
        data.coffinPendingFleshReturn=data.coffinPendingAxeReturn=data.coffinPendingShovelReturn=data.coffinPendingUmbrellaReturn=0;
        data.coffinInvestments=new CoffinInvestmentSaveState[0];data.hasCoffinInvestmentState=false;
        if(flesh>0)FleshManager.Instance.AddFleshWithoutImmediateSave(flesh);
        if(InventoryManager.Instance!=null)InventoryManager.Instance.AddMaterialsWithoutImmediateSave(axe,shovel,umbrella);
        saver.SaveGame();
        AnnouncementManager.Announce(AnnouncementEvent.CoffinReady);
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
