using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class InventoryUI : MonoBehaviour
{
    public static InventoryUI Instance { get; private set; }
    public static bool IsOpen { get; private set; }
    public static bool ShouldPauseSimulation => IsOpen && (Instance==null || !Instance.IsCoffinMode || Instance.coffinOwner==null || Instance.coffinOwner.PauseGameWhileOpen);
    public bool IsCoffinMode => coffinOwner!=null;

    private const int Columns = 6;
    private const int Rows = 4;
    private const int SlotCount = Columns * Rows;

    [Header("PANEL")]
    [SerializeField] private GameObject inventoryPanel;

    [Header("STARTUP / OWNERSHIP")]
    [SerializeField] private bool openOnStart = false;
    [SerializeField] private CanvasGroup panelCanvasGroup;

    private Canvas targetCanvas;
    private RectTransform panelRect,windowRect,headerRect,gridFrameRect,gridRect,coffinPanelRect,coffinDropSlotRect;
    private GridLayoutGroup gridLayout;
    private RectTransform tooltipRect;
    private RectTransform dragGhostRect;
    private Image tooltipImage;
    private Image dragGhostImage;
    private TMP_Text tooltipTitle;
    private TMP_Text tooltipDescription;
    private TMP_Text fleshBalanceText,inventoryTitleText,coffinSlotText,coffinStatusText;
    private readonly List<InventorySlotView> slots = new List<InventorySlotView>();
    private Button closeButton,offerFleshButton;
    private CanvasGroup offerFleshButtonCanvasGroup;
    private CoffinResourceInvestment coffinOwner;
    private float refreshTimer;
    private bool built;
    private int draggedSlot = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState(){IsOpen=false;Instance=null;}

    private void Awake()
    {
        if(Instance!=null&&Instance!=this){enabled=false;return;}
        Instance=this;
        if (inventoryPanel == null) inventoryPanel = gameObject;
        if (!ResolveCanvas())
        {
            Debug.LogError("InventoryUI : aucun Canvas actif n'a été trouvé pour l'inventaire.", this);
            enabled = false;
            return;
        }

        BuildInterface();
        panelCanvasGroup = inventoryPanel.GetComponent<CanvasGroup>();
        UIPanelVisibility.Prepare(inventoryPanel, ref panelCanvasGroup, false);
        IsOpen = false;
    }

    private void Start()
    {
        MenuInputController.EnsureExistsForMenus();
        SetInventoryVisible(openOnStart);
        RefreshInventory();
    }

    private bool ResolveCanvas()
    {
        if (inventoryPanel == null) return false;

        targetCanvas = inventoryPanel.GetComponentInParent<Canvas>(true);
        if (targetCanvas == null)
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (canvases.Length > 0)
            {
                targetCanvas = canvases[0];
                inventoryPanel.transform.SetParent(targetCanvas.transform, false);
            }
        }

        if (targetCanvas == null) return false;
        if (targetCanvas.renderMode == RenderMode.WorldSpace)
        {
            Debug.LogWarning("InventoryUI : le Canvas de l'inventaire est en World Space. Utilise un Canvas Screen Space Overlay ou Screen Space Camera.", this);
        }

        panelRect = inventoryPanel.GetComponent<RectTransform>();
        if (panelRect == null) return false;

        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        panelRect.localScale = Vector3.one;
        return true;
    }

    private void BuildInterface()
    {
        if (built || inventoryPanel == null) return;
        built = true;

        HideLegacyContent();

        Image backdrop = inventoryPanel.GetComponent<Image>();
        if (backdrop == null) backdrop = inventoryPanel.AddComponent<Image>();
        backdrop.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.InkBackdrop, 0.42f);
        backdrop.raycastTarget = true;

        windowRect=CreateImage("Inventory Window",inventoryPanel.transform,new Vector2(930f,650f),new Vector2(0.5f,0.5f),new Vector2(0.5f,0.5f),Vector2.zero,UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.68f));
        AddOutline(windowRect.gameObject,UIThemeRuntime.WithAlpha(UIThemeRuntime.Border, 0.95f),2f);
        headerRect=CreateImage("Inventory Header",windowRect,new Vector2(930f,94f),new Vector2(0.5f,1f),new Vector2(0.5f,1f),Vector2.zero,UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceRaised, 0.84f));
        inventoryTitleText=CreateText("Inventory Title",headerRect,"INVENTAIRE",new Vector2(0f,0.5f),new Vector2(0f,0.5f),new Vector2(28f,7f),new Vector2(440f,48f),34f,UIThemeRuntime.AccentLavender,TextAlignmentOptions.MidlineLeft,FontStyles.Bold);

        CreateText("Inventory Subtitle", headerRect, "SACOCHE DE LA POUPÉE",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30f, -27f),
            new Vector2(440f, 24f), 14f, UIThemeRuntime.TextMuted,
            TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

        fleshBalanceText = CreateText("Flesh Balance", headerRect, "CHAIR : 0",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-104f, 0f),
            new Vector2(220f, 44f), 20f, UIThemeRuntime.AccentRose,
            TextAlignmentOptions.MidlineRight, FontStyles.Bold);

        closeButton = CreateButton("Close Inventory", headerRect, "×",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-38f, 0f),
            new Vector2(48f, 48f), UIThemeRuntime.ButtonClose, 28f);
        closeButton.onClick.AddListener(CloseInventory);

        gridFrameRect=CreateImage("Inventory Grid Frame",windowRect,new Vector2(620f,440f),new Vector2(0.5f,0.5f),new Vector2(0.5f,0.5f),new Vector2(0f,-18f),UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceInset, 0.78f));
        AddOutline(gridFrameRect.gameObject,UIThemeRuntime.Border,1.5f);
        gridRect=CreateRect("Inventory Grid",gridFrameRect,new Vector2(580f,390f),new Vector2(0.5f,0.5f),new Vector2(0.5f,0.5f),Vector2.zero);
        gridLayout=gridRect.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize=new Vector2(82f,82f);gridLayout.spacing=new Vector2(9f,9f);gridLayout.padding=new RectOffset(8,8,8,8);
        gridLayout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;gridLayout.constraintCount=Columns;
        gridLayout.startCorner=GridLayoutGroup.Corner.UpperLeft;gridLayout.startAxis=GridLayoutGroup.Axis.Horizontal;gridLayout.childAlignment=TextAnchor.MiddleCenter;
        offerFleshButton=CreateButton("Offer Flesh",gridFrameRect,"CHAIR — OFFRIR",new Vector2(0.5f,1f),new Vector2(0.5f,1f),new Vector2(0f,-26f),new Vector2(490f,38f),UIThemeRuntime.DangerSurface,15f);
        offerFleshButton.onClick.AddListener(TryDepositFlesh);
        offerFleshButtonCanvasGroup = offerFleshButton.GetComponent<CanvasGroup>();
        if (offerFleshButtonCanvasGroup == null)
            offerFleshButtonCanvasGroup = offerFleshButton.gameObject.AddComponent<CanvasGroup>();
        SetOfferFleshButtonVisible(false);

        for (int i = 0; i < SlotCount; i++)
            CreateSlot(i);

        CreateText("Inventory Drag Hint",windowRect,"GLISSE UN OBJET POUR LE DÉPLACER  •  B / I OU ÉCHAP POUR FERMER",new Vector2(0.5f,0f),new Vector2(0.5f,0f),new Vector2(0f,22f),new Vector2(840f,28f),14f,UIThemeRuntime.TextMuted,TextAlignmentOptions.Center,FontStyles.Normal);
        coffinPanelRect=CreateImage("Coffin Offering Panel",windowRect,new Vector2(480f,470f),new Vector2(0.5f,0.5f),new Vector2(0.5f,0.5f),new Vector2(300f,-18f),UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.76f));
        AddOutline(coffinPanelRect.gameObject,UIThemeRuntime.WithAlpha(UIThemeRuntime.Border, 0.95f),1.5f);
        CreateText("Coffin Offering Title",coffinPanelRect,"EMPLACEMENT DE PRODUCTION",new Vector2(0.5f,1f),new Vector2(0.5f,1f),new Vector2(0f,-34f),new Vector2(440f,40f),19f,UIThemeRuntime.AccentRose,TextAlignmentOptions.Center,FontStyles.Bold);
        CreateText("Coffin Offering Subtitle",coffinPanelRect,"Un seul objet peut être confié à ce cercueil à la fois.",new Vector2(0.5f,1f),new Vector2(0.5f,1f),new Vector2(0f,-72f),new Vector2(430f,36f),14f,UIThemeRuntime.TextMuted,TextAlignmentOptions.Center,FontStyles.Normal);
        coffinDropSlotRect=CreateImage("Coffin Deposit Slot",coffinPanelRect,new Vector2(190f,190f),new Vector2(0.5f,0.5f),new Vector2(0.5f,0.5f),new Vector2(0f,28f),UIThemeRuntime.SurfaceInset);
        AddOutline(coffinDropSlotRect.gameObject,UIThemeRuntime.Gold,3f);
        coffinSlotText=CreateText("Coffin Deposit Slot Label",coffinDropSlotRect,"DÉPOSE UNE RESSOURCE",Vector2.zero,new Vector2(0.5f,0.5f),Vector2.zero,new Vector2(166f,166f),16f,UIThemeRuntime.AccentLavender,TextAlignmentOptions.Center,FontStyles.Bold);
        coffinStatusText=CreateText("Coffin Deposit Status",coffinPanelRect,"Clique une ressource ou glisse-la dans le carré.",new Vector2(0.5f,0f),new Vector2(0.5f,0f),new Vector2(0f,34f),new Vector2(430f,76f),15f,UIThemeRuntime.TextPrimary,TextAlignmentOptions.Center,FontStyles.Normal);
        coffinPanelRect.gameObject.SetActive(false);CreateTooltip();
    }

    public bool OpenForCoffin(CoffinResourceInvestment owner)
    {
        if(owner==null||inventoryPanel==null||!enabled)return false;
        coffinOwner=owner;ApplyCoffinLayout(true);if(!IsOpen)SetInventoryVisible(true);else{RefreshInventory();RefreshCoffinDisplay();}HideTooltip();return true;
    }
    public void CloseCoffinMenuFromOwner(CoffinResourceInvestment owner)
    {
        if(owner==null||coffinOwner!=owner)return;coffinOwner=null;ApplyCoffinLayout(false);if(IsOpen)SetInventoryVisible(false);HideTooltip();
    }
    private void ApplyCoffinLayout(bool compact)
    {
        if(windowRect==null)return;
        windowRect.sizeDelta=compact?new Vector2(1150f,650f):new Vector2(930f,650f);
        if(headerRect!=null)headerRect.sizeDelta=compact?new Vector2(1150f,94f):new Vector2(930f,94f);
        if(inventoryTitleText!=null)inventoryTitleText.text=compact?"INVENTAIRE — OFFRANDES":"INVENTAIRE";
        if(gridFrameRect!=null){gridFrameRect.sizeDelta=compact?new Vector2(550f,470f):new Vector2(620f,440f);gridFrameRect.anchoredPosition=compact?new Vector2(-300f,-18f):new Vector2(0f,-18f);}
        if(gridRect!=null){gridRect.sizeDelta=compact?new Vector2(500f,350f):new Vector2(580f,390f);gridRect.anchoredPosition=compact?new Vector2(0f,-24f):Vector2.zero;}
        if(gridLayout!=null){gridLayout.cellSize=compact?new Vector2(70f,70f):new Vector2(82f,82f);gridLayout.spacing=compact?new Vector2(8f,8f):new Vector2(9f,9f);}
        if(coffinPanelRect!=null){coffinPanelRect.anchoredPosition=new Vector2(300f,-18f);coffinPanelRect.gameObject.SetActive(compact);}
        SetOfferFleshButtonVisible(compact);if(compact)RefreshCoffinDisplay();
    }
    private void SetOfferFleshButtonVisible(bool visible)
    {
        if (offerFleshButtonCanvasGroup == null && offerFleshButton != null)
        {
            offerFleshButtonCanvasGroup = offerFleshButton.GetComponent<CanvasGroup>();
            if (offerFleshButtonCanvasGroup == null)
                offerFleshButtonCanvasGroup = offerFleshButton.gameObject.AddComponent<CanvasGroup>();
        }

        if (offerFleshButtonCanvasGroup == null) return;
        offerFleshButtonCanvasGroup.alpha = visible ? 1f : 0f;
        offerFleshButtonCanvasGroup.interactable = visible;
        offerFleshButtonCanvasGroup.blocksRaycasts = visible;
    }

    private void RefreshCoffinDisplay()
    {
        if(coffinOwner==null)return;
        if(coffinSlotText!=null)coffinSlotText.text=coffinOwner.GetProductionSlotDescription();
        if(coffinStatusText!=null)coffinStatusText.text=coffinOwner.GetLastStatusMessage();
        if(offerFleshButton!=null)offerFleshButton.interactable=!coffinOwner.HasPendingProduction&&FleshManager.Instance!=null&&FleshManager.Instance.GetFlesh()>=coffinOwner.FleshCost;
    }
    public void TryDepositFromSlot(int index)
    {
        if(coffinOwner==null)return;InventoryManager inv=InventoryManager.Instance;if(inv==null)return;
        int kind=inv.GetMaterialKindAtSlot(index);if(kind<0)return;coffinOwner.TryAcceptProduction(kind+1);RefreshInventory();
    }
    private void TryDepositFlesh(){if(coffinOwner!=null){coffinOwner.TryAcceptProduction(0);RefreshInventory();}}
    private bool IsPointerOverCoffinDropSlot(PointerEventData e)
    {
        if(coffinOwner==null||coffinDropSlotRect==null||EventSystem.current==null)return false;
        List<RaycastResult> hits=new List<RaycastResult>();EventSystem.current.RaycastAll(e,hits);
        for(int i=0;i<hits.Count;i++){Transform t=hits[i].gameObject!=null?hits[i].gameObject.transform:null;if(t==coffinDropSlotRect||(t!=null&&t.IsChildOf(coffinDropSlotRect)))return true;}return false;
    }

    private void HideLegacyContent()
    {
        if (inventoryPanel == null) return;
        string[] legacyNames = { "Inventaire", "FleshText", "InventoryContents", "Panel (1)" };
        for (int i = 0; i < legacyNames.Length; i++)
        {
            Transform old = inventoryPanel.transform.Find(legacyNames[i]);
            if (old != null)
            {
                CanvasGroup legacyGroup = old.GetComponent<CanvasGroup>();
                if (legacyGroup == null) legacyGroup = old.gameObject.AddComponent<CanvasGroup>();
                legacyGroup.alpha = 0f;
                legacyGroup.interactable = false;
                legacyGroup.blocksRaycasts = false;
            }
        }
    }

    private void CreateSlot(int index)
    {
        GameObject slotObject = new GameObject("Inventory Slot " + index,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        slotObject.layer = inventoryPanel.layer;
        RectTransform rect = slotObject.GetComponent<RectTransform>();
        rect.SetParent(gridRect, false);

        Image image = slotObject.GetComponent<Image>();
        image.sprite = BuiltInUiSprite();
        image.type = Image.Type.Sliced;
        image.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceInset, 0.92f);
        image.raycastTarget = true;

        TMP_Text icon = CreateText("Item Icon", rect, string.Empty,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(72f, 56f), 23f, Color.white,
            TextAlignmentOptions.Center, FontStyles.Bold);

        TMP_Text count = CreateText("Item Count", rect, string.Empty,
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-5f, 3f),
            new Vector2(70f, 23f), 15f, UIThemeRuntime.TextPrimary,
            TextAlignmentOptions.BottomRight, FontStyles.Bold);

        AddOutline(slotObject, UIThemeRuntime.Border, 1f);
        InventorySlotView view = slotObject.AddComponent<InventorySlotView>();
        view.Initialize(this, index, image, icon, count);
        slots.Add(view);
    }

    private void CreateTooltip()
    {
        tooltipRect = CreateImage("Item Tooltip", inventoryPanel.transform,
            new Vector2(270f, 132f), new Vector2(0.5f, 0.5f), new Vector2(0f, 1f),
            Vector2.zero, UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.82f));
        tooltipImage = tooltipRect.GetComponent<Image>();
        tooltipImage.raycastTarget = false;
        AddOutline(tooltipRect.gameObject, UIThemeRuntime.Gold, 1.5f);

        tooltipTitle = CreateText("Tooltip Title", tooltipRect, string.Empty,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -18f),
            new Vector2(240f, 32f), 19f, UIThemeRuntime.AccentRose,
            TextAlignmentOptions.MidlineLeft, FontStyles.Bold);

        tooltipDescription = CreateText("Tooltip Description", tooltipRect, string.Empty,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -57f),
            new Vector2(240f, 62f), 14f, UIThemeRuntime.TextMuted,
            TextAlignmentOptions.TopLeft, FontStyles.Normal);

        tooltipRect.gameObject.SetActive(false);
    }

    private RectTransform CreateImage(string objectName, Transform parent, Vector2 size,
        Vector2 anchor, Vector2 pivot, Vector2 position, Color color)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = inventoryPanel.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Image image = go.GetComponent<Image>();
        image.sprite = BuiltInUiSprite();
        image.type = Image.Type.Sliced;
        image.color = color;
        return rect;
    }

    private RectTransform CreateRect(string objectName, Transform parent, Vector2 size,
        Vector2 anchor, Vector2 pivot, Vector2 position)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.layer = inventoryPanel.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private TMP_Text CreateText(string objectName, Transform parent, string value,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, float fontSize,
        Color color, TextAlignmentOptions alignment, FontStyles style)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.layer = inventoryPanel.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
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
        text.fontStyle = style;
        text.raycastTarget = false;
        return text;
    }

    private Button CreateButton(string objectName, Transform parent, string caption,
        Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color, float fontSize)
    {
        RectTransform rect = CreateImage(objectName, parent, size, anchor, pivot, position, color);
        Button button = rect.gameObject.AddComponent<Button>();
        Image image = rect.GetComponent<Image>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = UIThemeRuntime.ButtonHover;
        colors.pressedColor = UIThemeRuntime.ButtonPressed;
        colors.selectedColor = UIThemeRuntime.ButtonHover;
        colors.disabledColor = UIThemeRuntime.ButtonDisabled;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.12f;
        button.colors = colors;

        CreateText(objectName + " Label", rect, caption,
            Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
            size - new Vector2(8f, 8f), fontSize, UIThemeRuntime.TextPrimary,
            TextAlignmentOptions.Center, FontStyles.Bold);
        return button;
    }

    private void AddOutline(GameObject target, Color color, float thickness)
    {
        Outline outline = target.GetComponent<Outline>();
        if (outline == null) outline = target.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(thickness, -thickness);
        outline.useGraphicAlpha = true;
    }

    private static Sprite BuiltInUiSprite()
    {
        return RuntimeUISprite.GetWhiteSprite();
    }

    private void SetInventoryVisible(bool visible)
    {
        if (inventoryPanel == null) return;
        UIPanelVisibility.SetVisible(inventoryPanel, ref panelCanvasGroup, visible);
        IsOpen = visible;
        if (visible)
        {
            RefreshInventory();
            HideTooltip();
        }
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void Update()
    {
        if (IsOpen)
        {
            refreshTimer -= Time.unscaledDeltaTime;
            if (refreshTimer <= 0f)
            {
                RefreshInventory();
                refreshTimer = 0.2f;
            }
        }

        Keyboard keyboard = Keyboard.current;
        bool togglePressed = GameInputBindings.WasPressedThisFrame(GameplayAction.Inventory) ||
            (keyboard != null && (keyboard.bKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame));
        bool backPressed = GameInputBindings.WasPausePressedThisFrame();

        if (IsOpen && (togglePressed || backPressed))
        {
            CloseInventory();
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }

        if (!togglePressed || backPressed)
            return;
        if (PauseManager.IsPaused || CathedralMenuUI.IsOpen || BedSleepInteraction.IsMenuOpen ||
            CoffinResourceInvestment.IsMenuOpen || ServantSystem.IsCommandMode ||
            WorldMapOverlay.IsOpen || GameOverManager.IsGameOver)
            return;

        SetInventoryVisible(true);
    }

    private void RefreshInventory()
    {
        InventoryManager inventory = InventoryManager.Instance;
        FleshManager flesh = FleshManager.Instance;

        if (fleshBalanceText != null)
            fleshBalanceText.text = "CHAIR : " + (flesh != null ? flesh.GetFlesh() : 0);

        for (int i = 0; i < slots.Count; i++)
        {
            int kind = inventory != null ? inventory.GetMaterialKindAtSlot(i) : -1;
            int count = kind >= 0 ? inventory.GetMaterialCount(kind) : 0;
            string abbreviation = kind >= 0 ? inventory.GetMaterialAbbreviation(kind) : string.Empty;
            slots[i].SetItem(kind, count, abbreviation);
        }
        RefreshCoffinDisplay();
    }

    public void ShowTooltipForSlot(int slotIndex, Vector2 screenPosition)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null || tooltipRect == null) return;

        int kind = inventory.GetMaterialKindAtSlot(slotIndex);
        int count = kind >= 0 ? inventory.GetMaterialCount(kind) : 0;
        if (kind < 0 || count <= 0)
        {
            HideTooltip();
            return;
        }

        string title = inventory.GetMaterialName(kind);
        string description;
        switch (kind)
        {
            case 0:
                description = "Fragments imprégnés de chair, utilisés pour façonner les corps des serviteurs Axe.\n\nQuantité : " + count;
                break;
            case 1:
                description = "Matériaux récupérés pour créer les corps des serviteurs Shovel.\n\nQuantité : " + count;
                break;
            default:
                description = "Matériaux liés aux serviteurs Umbrella, spécialisés dans le soutien et les soins.\n\nQuantité : " + count;
                break;
        }

        tooltipTitle.text = title;
        tooltipDescription.text = description;
        PositionTooltip(screenPosition);
        tooltipRect.gameObject.SetActive(true);
        tooltipRect.SetAsLastSibling();
    }

    public void HideTooltip()
    {
        if (tooltipRect != null)
            tooltipRect.gameObject.SetActive(false);
    }

    private void PositionTooltip(Vector2 screenPosition)
    {
        if (panelRect == null || tooltipRect == null) return;

        Vector2 localPoint;
        Camera camera = targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? targetCanvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, screenPosition, camera, out localPoint))
            return;

        float halfWidth = panelRect.rect.width * 0.5f;
        float halfHeight = panelRect.rect.height * 0.5f;
        float x = Mathf.Clamp(localPoint.x + 18f, -halfWidth + 12f, halfWidth - tooltipRect.rect.width - 12f);
        float y = Mathf.Clamp(localPoint.y - 18f, -halfHeight + tooltipRect.rect.height + 12f, halfHeight - 12f);
        tooltipRect.anchoredPosition = new Vector2(x, y);
    }

    public void BeginSlotDrag(InventorySlotView slot, PointerEventData eventData)
    {
        if (slot == null || !slot.HasItem) return;

        draggedSlot = slot.SlotIndex;
        HideTooltip();
        if (dragGhostRect == null)
        {
            dragGhostRect = CreateImage("Dragged Inventory Item", inventoryPanel.transform,
                new Vector2(82f, 82f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceRaised, 0.94f));
            dragGhostImage = dragGhostRect.GetComponent<Image>();
            dragGhostImage.raycastTarget = false;
            TMP_Text ghostLabel = CreateText("Dragged Item Label", dragGhostRect, string.Empty,
                Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(76f, 76f), 20f, UIThemeRuntime.TextPrimary,
                TextAlignmentOptions.Center, FontStyles.Bold);
            ghostLabel.raycastTarget = false;
            dragGhostRect.gameObject.SetActive(false);
        }

        InventoryManager inventory = InventoryManager.Instance;
        int kind = inventory != null ? inventory.GetMaterialKindAtSlot(draggedSlot) : -1;
        if (kind >= 0)
        {
            dragGhostRect.GetComponentInChildren<TMP_Text>().text = inventory.GetMaterialAbbreviation(kind);
            dragGhostRect.gameObject.SetActive(true);
            UpdateSlotDrag(eventData);
        }
    }

    public void UpdateSlotDrag(PointerEventData eventData)
    {
        if (dragGhostRect == null || !dragGhostRect.gameObject.activeSelf || panelRect == null)
            return;

        Vector2 localPoint;
        Camera camera = targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? targetCanvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, eventData.position, camera, out localPoint))
            dragGhostRect.anchoredPosition = localPoint;
    }

    public void EndSlotDrag(InventorySlotView source, PointerEventData eventData)
    {
        if (dragGhostRect != null)
            dragGhostRect.gameObject.SetActive(false);

        if (source == null || draggedSlot < 0)
        {
            draggedSlot = -1;
            return;
        }

        if(IsPointerOverCoffinDropSlot(eventData)&&coffinOwner!=null)
        {
            InventoryManager inv=InventoryManager.Instance;int kind=inv!=null?inv.GetMaterialKindAtSlot(source.SlotIndex):-1;
            if(kind>=0){coffinOwner.TryAcceptProduction(kind+1);RefreshInventory();}draggedSlot=-1;return;
        }
        InventorySlotView target = FindSlotUnderPointer(eventData);
        if (target != null && target.SlotIndex != source.SlotIndex)
        {
            InventoryManager inventory = InventoryManager.Instance;
            if (inventory != null && inventory.MoveMaterialStack(source.SlotIndex, target.SlotIndex))
                RefreshInventory();
        }
        draggedSlot=-1;
    }

    private InventorySlotView FindSlotUnderPointer(PointerEventData eventData)
    {
        if (EventSystem.current == null) return null;
        List<RaycastResult> hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(eventData, hits);
        for (int i = 0; i < hits.Count; i++)
        {
            InventorySlotView slot = hits[i].gameObject.GetComponentInParent<InventorySlotView>();
            if (slot != null) return slot;
        }
        return null;
    }

    private void CloseInventory()
    {
        if(!IsOpen)return;CoffinResourceInvestment owner=coffinOwner;coffinOwner=null;ApplyCoffinLayout(false);
        SetInventoryVisible(false);HideTooltip();if(owner!=null)owner.NotifyMenuClosedFromInventory();
    }

    private void OnDisable()
    {
        CoffinResourceInvestment owner=coffinOwner;coffinOwner=null;
        if(inventoryPanel!=null&&panelCanvasGroup!=null)UIPanelVisibility.SetVisible(inventoryPanel,ref panelCanvasGroup,false);
        IsOpen=false;ApplyCoffinLayout(false);if(owner!=null)owner.NotifyMenuClosedFromInventory();
        MenuInputController.RefreshTimeScalePolicy();MenuInputController.RefreshCursorPolicy();
    }
    private void OnDestroy()
    {
        if(closeButton!=null)closeButton.onClick.RemoveListener(CloseInventory);
        if(offerFleshButton!=null)offerFleshButton.onClick.RemoveListener(TryDepositFlesh);
        if(Instance==this)Instance=null;
    }
}
