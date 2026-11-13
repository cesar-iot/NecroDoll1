using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class InventoryUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private const int Columns = 6;
    private const int Rows = 4;
    private const int SlotCount = Columns * Rows;

    [Header("PANEL")]
    [SerializeField] private GameObject inventoryPanel;

    [Header("STARTUP / OWNERSHIP")]
    [SerializeField] private bool openOnStart = false;
    [SerializeField] private CanvasGroup panelCanvasGroup;

    private Canvas targetCanvas;
    private RectTransform panelRect;
    private RectTransform gridRect;
    private RectTransform tooltipRect;
    private RectTransform dragGhostRect;
    private Image tooltipImage;
    private Image dragGhostImage;
    private TMP_Text tooltipTitle;
    private TMP_Text tooltipDescription;
    private TMP_Text fleshBalanceText;
    private readonly List<InventorySlotView> slots = new List<InventorySlotView>();
    private Button closeButton;
    private float refreshTimer;
    private bool built;
    private int draggedSlot = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        IsOpen = false;
    }

    private void Awake()
    {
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
        backdrop.color = new Color(0.015f, 0.018f, 0.028f, 0.68f);
        backdrop.raycastTarget = true;

        RectTransform window = CreateImage("Inventory Window", inventoryPanel.transform,
            new Vector2(930f, 650f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Color(0.075f, 0.065f, 0.085f, 0.985f));
        AddOutline(window.gameObject, new Color(0.56f, 0.40f, 0.24f, 0.95f), 2f);

        RectTransform header = CreateImage("Inventory Header", window,
            new Vector2(930f, 94f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Color(0.15f, 0.105f, 0.09f, 1f));
        CreateText("Inventory Title", header, "INVENTAIRE",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(28f, 7f),
            new Vector2(440f, 48f), 34f, new Color(0.94f, 0.83f, 0.67f, 1f),
            TextAlignmentOptions.MidlineLeft, FontStyles.Bold);

        CreateText("Inventory Subtitle", header, "SACOCHE DE LA POUPÉE",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30f, -27f),
            new Vector2(440f, 24f), 14f, new Color(0.72f, 0.65f, 0.59f, 1f),
            TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

        fleshBalanceText = CreateText("Flesh Balance", header, "CHAIR : 0",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-104f, 0f),
            new Vector2(220f, 44f), 20f, new Color(0.82f, 0.70f, 0.68f, 1f),
            TextAlignmentOptions.MidlineRight, FontStyles.Bold);

        closeButton = CreateButton("Close Inventory", header, "×",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-38f, 0f),
            new Vector2(48f, 48f), new Color(0.33f, 0.17f, 0.16f, 1f), 28f);
        closeButton.onClick.AddListener(CloseInventory);

        RectTransform gridFrame = CreateImage("Inventory Grid Frame", window,
            new Vector2(620f, 440f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -18f), new Color(0.035f, 0.037f, 0.05f, 1f));
        AddOutline(gridFrame.gameObject, new Color(0.28f, 0.24f, 0.22f, 1f), 1.5f);

        gridRect = CreateRect("Inventory Grid", gridFrame,
            new Vector2(580f, 390f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero);
        GridLayoutGroup grid = gridRect.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(82f, 82f);
        grid.spacing = new Vector2(9f, 9f);
        grid.padding = new RectOffset(8, 8, 8, 8);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = Columns;
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.MiddleCenter;

        for (int i = 0; i < SlotCount; i++)
            CreateSlot(i);

        CreateText("Inventory Drag Hint", window, "GLISSE UN OBJET POUR LE DÉPLACER  •  I OU ÉCHAP POUR FERMER",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f),
            new Vector2(840f, 28f), 14f, new Color(0.68f, 0.62f, 0.59f, 1f),
            TextAlignmentOptions.Center, FontStyles.Normal);

        CreateTooltip();
    }

    private void HideLegacyContent()
    {
        if (inventoryPanel == null) return;
        string[] legacyNames = { "Inventaire", "FleshText", "InventoryContents", "Panel (1)" };
        for (int i = 0; i < legacyNames.Length; i++)
        {
            Transform old = inventoryPanel.transform.Find(legacyNames[i]);
            if (old != null) old.gameObject.SetActive(false);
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
        image.color = new Color(0.075f, 0.075f, 0.095f, 0.92f);
        image.raycastTarget = true;

        TMP_Text icon = CreateText("Item Icon", rect, string.Empty,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(72f, 56f), 23f, Color.white,
            TextAlignmentOptions.Center, FontStyles.Bold);

        TMP_Text count = CreateText("Item Count", rect, string.Empty,
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-5f, 3f),
            new Vector2(70f, 23f), 15f, new Color(0.96f, 0.91f, 0.82f, 1f),
            TextAlignmentOptions.BottomRight, FontStyles.Bold);

        AddOutline(slotObject, new Color(0.31f, 0.27f, 0.24f, 1f), 1f);
        InventorySlotView view = slotObject.AddComponent<InventorySlotView>();
        view.Initialize(this, index, image, icon, count);
        slots.Add(view);
    }

    private void CreateTooltip()
    {
        tooltipRect = CreateImage("Item Tooltip", inventoryPanel.transform,
            new Vector2(270f, 132f), new Vector2(0.5f, 0.5f), new Vector2(0f, 1f),
            Vector2.zero, new Color(0.055f, 0.047f, 0.065f, 0.99f));
        tooltipImage = tooltipRect.GetComponent<Image>();
        tooltipImage.raycastTarget = false;
        AddOutline(tooltipRect.gameObject, new Color(0.72f, 0.52f, 0.30f, 1f), 1.5f);

        tooltipTitle = CreateText("Tooltip Title", tooltipRect, string.Empty,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -18f),
            new Vector2(240f, 32f), 19f, new Color(0.95f, 0.82f, 0.63f, 1f),
            TextAlignmentOptions.MidlineLeft, FontStyles.Bold);

        tooltipDescription = CreateText("Tooltip Description", tooltipRect, string.Empty,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -57f),
            new Vector2(240f, 62f), 14f, new Color(0.82f, 0.81f, 0.79f, 1f),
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
        colors.highlightedColor = new Color(Mathf.Min(1f, color.r + 0.13f), Mathf.Min(1f, color.g + 0.13f), Mathf.Min(1f, color.b + 0.13f), color.a);
        colors.pressedColor = new Color(color.r * 0.75f, color.g * 0.75f, color.b * 0.75f, color.a);
        button.colors = colors;

        CreateText(objectName + " Label", rect, caption,
            Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
            size - new Vector2(8f, 8f), fontSize, new Color(0.96f, 0.91f, 0.84f, 1f),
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
        return Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");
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

        if (Keyboard.current == null)
            return;

        if (IsOpen && GameInputBindings.WasPausePressedThisFrame())
        {
            CloseInventory();
            MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }

        if (!GameInputBindings.WasPressedThisFrame(GameplayAction.Inventory))
            return;

        if (PauseManager.IsPaused || CathedralMenuUI.IsOpen || BedSleepInteraction.IsMenuOpen ||
            CoffinResourceInvestment.IsMenuOpen || ServantSystem.IsCommandMode ||
            WorldMapOverlay.IsOpen || GameOverManager.IsGameOver)
            return;

        SetInventoryVisible(!IsOpen);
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
                Vector2.zero, new Color(0.34f, 0.26f, 0.20f, 0.94f));
            dragGhostImage = dragGhostRect.GetComponent<Image>();
            dragGhostImage.raycastTarget = false;
            TMP_Text ghostLabel = CreateText("Dragged Item Label", dragGhostRect, string.Empty,
                Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(76f, 76f), 20f, new Color(1f, 0.9f, 0.75f, 1f),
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

        InventorySlotView target = FindSlotUnderPointer(eventData);
        if (target != null && target.SlotIndex != source.SlotIndex)
        {
            InventoryManager inventory = InventoryManager.Instance;
            if (inventory != null && inventory.MoveMaterialStack(source.SlotIndex, target.SlotIndex))
                RefreshInventory();
        }

        draggedSlot = -1;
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
        if (!IsOpen) return;
        SetInventoryVisible(false);
        HideTooltip();
    }

    private void OnDisable()
    {
        if (inventoryPanel != null && panelCanvasGroup != null)
            UIPanelVisibility.SetVisible(inventoryPanel, ref panelCanvasGroup, false);
        IsOpen = false;
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void OnDestroy()
    {
        if (closeButton != null) closeButton.onClick.RemoveListener(CloseInventory);
    }
}
