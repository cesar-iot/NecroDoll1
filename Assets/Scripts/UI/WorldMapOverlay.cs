using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Keeps the authored map visible as a compact top-right minimap and expands it into the
/// existing full-screen layout when the player opens the map. Markers keep using the authored
/// Image prefabs; the small expanded-map legend is built from those same icons.
/// </summary>
[DefaultExecutionOrder(-9000)]
public class WorldMapOverlay : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public RectTransform MapAreaRect => mapArea;

    [Header("UI de la carte")]
    [SerializeField] private GameObject mapPanel;
    [SerializeField] private RectTransform mapArea;
    [FormerlySerializedAs("princessMarkerPrefab")]
    [SerializeField] private Image dollMarkerPrefab;
    [SerializeField] private Image enemyMarkerPrefab;
    [SerializeField] private Image servantMarkerPrefab;
    [Tooltip("Facultatif. Si vide, l'icône de serviteur teintée en orange représente le Core.")]
    [SerializeField] private Image coreMarkerPrefab;

    [Header("Repère du monde")]
    [SerializeField] private Transform worldCenterTransform;
    [SerializeField] private Vector3 worldCenter = Vector3.zero;
    [SerializeField, Min(1f)] private float worldWidth = 100f;
    [SerializeField, Min(1f)] private float worldDepth = 100f;
    [SerializeField] private Vector2 markerSize = new Vector2(18f, 18f);

    [Header("Minimap")]
    [SerializeField] private Vector2 minimapSize = new Vector2(320f, 205f);
    [SerializeField] private Vector2 minimapPadding = new Vector2(24f, 24f);
    [SerializeField] private Vector2 minimapMarkerSize = new Vector2(13f, 13f);
    [SerializeField, Min(0.05f)] private float layoutTransitionDuration = 0.18f;
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.2f;

    [SerializeField] private CanvasGroup mapPanelCanvasGroup;

    private Canvas mapCanvas;
    private bool originalOverrideSorting;
    private int originalSortingOrder;
    private readonly Dictionary<Canvas, bool> canvasEnabledStatesBeforeMap = new Dictionary<Canvas, bool>();

    private Image dollMarker;
    private Image coreMarker;
    private Image fullMapBackdrop;
    private Color fullMapBackdropColor;
    private CanvasGroup legendCanvasGroup;
    private GameObject legendRoot;
    private bool usingFallbackCoreMarker;
    private bool hasLoggedSetupError;
    private float refreshTimer;
    private float layoutProgress;
    private float layoutBlend;

    private Vector2 fullMapAnchorMin;
    private Vector2 fullMapAnchorMax;
    private Vector2 fullMapPivot;
    private Vector2 fullMapPosition;
    private Vector2 fullMapSize;
    private readonly Dictionary<EntityId, Image> enemyMarkers = new Dictionary<EntityId, Image>();
    private readonly Dictionary<EntityId, Image> servantMarkers = new Dictionary<EntityId, Image>();

    private static readonly Vector2 MinimapAnchor = Vector2.one;
    private static readonly Vector2 MinimapPivot = Vector2.one;

    private void Start()
    {
        IsOpen = false;
        MenuInputController.EnsureExistsForMenus();

        if (mapPanel != null)
        {
            mapCanvas = mapPanel.GetComponent<Canvas>();
            if (mapCanvas != null)
            {
                originalOverrideSorting = mapCanvas.overrideSorting;
                originalSortingOrder = mapCanvas.sortingOrder;
            }
            UIPanelVisibility.Prepare(mapPanel, ref mapPanelCanvasGroup, true);
            mapPanelCanvasGroup.alpha = 1f;
            mapPanelCanvasGroup.interactable = false;
            mapPanelCanvasGroup.blocksRaycasts = false;
        }

        if (mapArea == null || mapPanel == null)
            LogSetupError("MapPanel ou MapArea n'est pas assigné. La minimap ne peut pas s'afficher.");
        else
        {
            CacheFullMapLayout();
            AddMapFrameOutline();
            FindFullMapBackdrop();
            CreateLegend();
            ApplyMapLayout(0f);
        }

        if (dollMarkerPrefab == null || enemyMarkerPrefab == null || servantMarkerPrefab == null)
            LogSetupError("Assigne les prefabs Image de la princesse, des ennemis et des serviteurs.");
    }

    private void Update()
    {
        // Escape ferme d'abord la carte avant que le gestionnaire de pause ne traite la touche.
        if (IsOpen && GameInputBindings.WasPausePressedThisFrame() && !MenuInputController.WasEscapeConsumedThisFrame)
        {
            SetMapOpen(false);
            MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }

        if (Keyboard.current != null && GameInputBindings.WasPressedThisFrame(GameplayAction.WorldMapToggle) &&
            !PauseManager.IsPaused && !GameOverManager.IsGameOver &&
            !CathedralMenuUI.IsOpen && !InventoryUI.IsOpen && !ServantSystem.IsCommandMode &&
            !BedSleepInteraction.IsMenuOpen && !CoffinResourceInvestment.IsMenuOpen)
        {
            if (mapPanel == null)
                LogSetupError("Impossible d'ouvrir la carte : MapPanel n'est pas assigné.");
            else
                SetMapOpen(!IsOpen);
        }

        if (mapPanel == null || mapArea == null) return;

        ApplyMapLayout(Time.unscaledDeltaTime);
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer <= 0f)
        {
            refreshTimer = refreshInterval;
            RefreshMarkers();
        }
    }

    private void OnDisable()
    {
        IsOpen = false;
        RestoreOtherCanvasesAfterMap();
        if (mapCanvas != null)
        {
            mapCanvas.overrideSorting = originalOverrideSorting;
            mapCanvas.sortingOrder = originalSortingOrder;
        }
        if (mapPanelCanvasGroup != null)
        {
            mapPanelCanvasGroup.alpha = 0f;
            mapPanelCanvasGroup.interactable = false;
            mapPanelCanvasGroup.blocksRaycasts = false;
        }
        if (Application.isPlaying) MenuInputController.RefreshCursorPolicy();
    }

    private void SetMapOpen(bool open)
    {
        IsOpen = open;
        if (mapCanvas != null)
        {
            mapCanvas.overrideSorting = open || originalOverrideSorting;
            mapCanvas.sortingOrder = open ? 32767 : originalSortingOrder;
        }
        if (open) HideOtherCanvasesForMap();
        else RestoreOtherCanvasesAfterMap();

        if (mapPanelCanvasGroup != null)
        {
            mapPanelCanvasGroup.alpha = 1f;
            mapPanelCanvasGroup.interactable = open;
            mapPanelCanvasGroup.blocksRaycasts = open;
        }

        if (open) refreshTimer = 0f;
        MenuInputController.RefreshCursorPolicy();
    }

    private void HideOtherCanvasesForMap()
    {
        if (mapPanel == null) return;

        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || canvas == mapCanvas) continue;

            Transform canvasTransform = canvas.transform;
            Transform mapTransform = mapPanel.transform;
            bool belongsToMap = canvasTransform == mapTransform ||
                                canvasTransform.IsChildOf(mapTransform) ||
                                mapTransform.IsChildOf(canvasTransform);
            if (belongsToMap) continue;

            if (!canvasEnabledStatesBeforeMap.ContainsKey(canvas))
                canvasEnabledStatesBeforeMap.Add(canvas, canvas.enabled);

            canvas.enabled = false;
        }
    }

    private void RestoreOtherCanvasesAfterMap()
    {
        foreach (KeyValuePair<Canvas, bool> pair in canvasEnabledStatesBeforeMap)
            if (pair.Key != null)
                pair.Key.enabled = pair.Value;

        canvasEnabledStatesBeforeMap.Clear();
    }

    private void CacheFullMapLayout()
    {
        // Expanded map fills nearly the whole screen, leaving a small safe margin.
        fullMapAnchorMin = Vector2.zero;
        fullMapAnchorMax = Vector2.one;
        fullMapPivot = new Vector2(0.5f, 0.5f);
        fullMapPosition = Vector2.zero;
        fullMapSize = new Vector2(-48f, -48f);
    }

    private void AddMapFrameOutline()
    {
        Outline outline = mapArea.GetComponent<Outline>();
        if (outline == null) outline = mapArea.gameObject.AddComponent<Outline>();
        outline.effectColor = UIThemeRuntime.Border;
        outline.effectDistance = new Vector2(2f, -2f);
        outline.useGraphicAlpha = true;
    }

    private void FindFullMapBackdrop()
    {
        Transform backdropTransform = mapPanel.transform.Find("BackGroundMap (1)");
        if (backdropTransform == null) return;

        fullMapBackdrop = backdropTransform.GetComponent<Image>();
        if (fullMapBackdrop != null)
        {
            RectTransform backdropRect = fullMapBackdrop.rectTransform;
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.pivot = new Vector2(0.5f, 0.5f);
            backdropRect.anchoredPosition = Vector2.zero;
            backdropRect.sizeDelta = Vector2.zero;
            fullMapBackdropColor = UIThemeRuntime.WithAlpha(UIThemeRuntime.InkBackdrop, fullMapBackdrop.color.a);
            fullMapBackdrop.raycastTarget = false;
            fullMapBackdrop.gameObject.SetActive(false);
        }
    }

    private void ApplyMapLayout(float deltaTime)
    {
        float duration = Mathf.Max(0.05f, layoutTransitionDuration);
        float target = IsOpen ? 1f : 0f;
        layoutProgress = Mathf.MoveTowards(layoutProgress, target, deltaTime / duration);
        layoutBlend = Mathf.SmoothStep(0f, 1f, layoutProgress);

        mapArea.anchorMin = Vector2.Lerp(MinimapAnchor, fullMapAnchorMin, layoutBlend);
        mapArea.anchorMax = Vector2.Lerp(MinimapAnchor, fullMapAnchorMax, layoutBlend);
        mapArea.pivot = Vector2.Lerp(MinimapPivot, fullMapPivot, layoutBlend);
        mapArea.anchoredPosition = Vector2.Lerp(
            new Vector2(-minimapPadding.x, -minimapPadding.y),
            fullMapPosition,
            layoutBlend);
        mapArea.sizeDelta = Vector2.Lerp(minimapSize, fullMapSize, layoutBlend);

        bool expanded = IsOpen || layoutProgress > 0.001f;
        if (fullMapBackdrop != null)
        {
            if (fullMapBackdrop.gameObject.activeSelf != expanded)
                fullMapBackdrop.gameObject.SetActive(expanded);
            Color color = fullMapBackdropColor;
            color.a *= layoutBlend;
            fullMapBackdrop.color = color;
        }

        if (legendRoot != null && legendCanvasGroup != null)
        {
            if (legendRoot.activeSelf != expanded)
                legendRoot.SetActive(expanded);
            legendCanvasGroup.alpha = layoutBlend;
            legendCanvasGroup.interactable = IsOpen;
            legendCanvasGroup.blocksRaycasts = IsOpen;
        }
    }

    private void CreateLegend()
    {
        if (mapPanel == null || legendRoot != null) return;

        legendRoot = new GameObject("Expanded Map Legend", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        RectTransform panel = legendRoot.GetComponent<RectTransform>();
        panel.SetParent(mapArea, false);
        panel.anchorMin = new Vector2(1f, 0f);
        panel.anchorMax = new Vector2(1f, 0f);
        panel.pivot = new Vector2(1f, 0f);
        panel.anchoredPosition = new Vector2(-16f, 16f);
        panel.sizeDelta = new Vector2(248f, 178f);

        Image background = legendRoot.GetComponent<Image>();
        background.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.82f);
        background.raycastTarget = false;
        Outline legendOutline = legendRoot.GetComponent<Outline>();
        if (legendOutline == null) legendOutline = legendRoot.AddComponent<Outline>();
        legendOutline.effectColor = UIThemeRuntime.Border;
        legendOutline.effectDistance = new Vector2(1.5f, -1.5f);
        legendOutline.useGraphicAlpha = true;

        legendCanvasGroup = legendRoot.GetComponent<CanvasGroup>();
        legendCanvasGroup.alpha = 0f;
        legendCanvasGroup.interactable = false;
        legendCanvasGroup.blocksRaycasts = false;

        TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        CreateLegendText(panel, "Legend Title", "♡ LÉGENDE ♡", font, 18f, FontStyles.Bold,
            new Vector2(14f, -12f), new Vector2(220f, 28f));

        Image divider = CreateLegendImage(panel, "Legend Divider");
        RectTransform dividerRect = divider.rectTransform;
        SetTopLeftRect(dividerRect, new Vector2(14f, -40f), new Vector2(220f, 1f));
        divider.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.Border, 0.65f);

        CreateLegendEntry(panel, "Princesse", dollMarkerPrefab, UIThemeRuntime.PrincessMarker, font, 0);
        CreateLegendEntry(panel, "Ennemis", enemyMarkerPrefab, UIThemeRuntime.EnemyMarker, font, 1);
        CreateLegendEntry(panel, "Serviteurs", servantMarkerPrefab, UIThemeRuntime.ServantMarker, font, 2);
        Image coreIcon = coreMarkerPrefab != null ? coreMarkerPrefab : servantMarkerPrefab;
        Color coreTint = UIThemeRuntime.CoreMarker;
        CreateLegendEntry(panel, "Cœur", coreIcon, coreTint, font, 3);

        legendRoot.SetActive(false);
    }

    private void CreateLegendEntry(
        RectTransform parent,
        string label,
        Image iconPrefab,
        Color iconTint,
        TMP_FontAsset font,
        int row)
    {
        float y = -53f - row * 28f;
        if (iconPrefab != null)
        {
            Image icon = Instantiate(iconPrefab, parent, false);
            icon.gameObject.name = "Legend Icon - " + label;
            RectTransform iconRect = icon.rectTransform;
            SetTopLeftRect(iconRect, new Vector2(27f, y), new Vector2(20f, 20f));
            icon.color = iconTint;
            icon.raycastTarget = false;
        }

        TextMeshProUGUI text = CreateLegendText(parent, "Legend Label - " + label, label, font,
            15f, FontStyles.Normal, new Vector2(48f, y - 1f), new Vector2(180f, 22f));
        text.alignment = TextAlignmentOptions.MidlineLeft;
    }

    private static TextMeshProUGUI CreateLegendText(
        RectTransform parent,
        string objectName,
        string value,
        TMP_FontAsset font,
        float fontSize,
        FontStyles style,
        Vector2 topLeftPosition,
        Vector2 size)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        SetTopLeftRect(rect, topLeftPosition, size);

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.color = UIThemeRuntime.TextPrimary;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateLegendImage(RectTransform parent, string objectName)
    {
        GameObject imageObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        RectTransform rect = imageObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private static void SetTopLeftRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private void RefreshMarkers()
    {
        CathedralCore core = FindAnyObjectByType<CathedralCore>();
        Image chosenCorePrefab = coreMarkerPrefab != null ? coreMarkerPrefab : servantMarkerPrefab;
        usingFallbackCoreMarker = coreMarkerPrefab == null;
        if (core != null && chosenCorePrefab != null)
        {
            if (coreMarker == null)
            {
                coreMarker = Instantiate(chosenCorePrefab, mapArea, false);
                coreMarker.gameObject.name = "Map Core Marker";
                coreMarker.color = UIThemeRuntime.CoreMarker;
            }
            coreMarker.gameObject.SetActive(true);
            RectTransform coreRect = coreMarker.rectTransform;
            PlaceMarker(coreMarker, core.transform.position);
            coreRect.sizeDelta = Vector2.Lerp(minimapMarkerSize, markerSize, layoutBlend) * 1.25f;
        }
        else if (coreMarker != null)
            coreMarker.gameObject.SetActive(false);

        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null && dollMarkerPrefab != null)
        {
            if (dollMarker == null)
            {
                dollMarker = Instantiate(dollMarkerPrefab, mapArea, false);
                dollMarker.gameObject.name = "Map Princess Marker";
            }
            dollMarker.color = UIThemeRuntime.PrincessMarker;
            PlaceMarker(dollMarker, doll.transform.position);
        }
        else if (dollMarker != null) dollMarker.gameObject.SetActive(false);

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>();
        HashSet<EntityId> liveEnemyIds = new HashSet<EntityId>();
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy.IsDead() || enemyMarkerPrefab == null) continue;
            EntityId id = enemy.GetEntityId();
            liveEnemyIds.Add(id);
            if (!enemyMarkers.TryGetValue(id, out Image marker) || marker == null)
            {
                marker = Instantiate(enemyMarkerPrefab, mapArea, false);
                marker.gameObject.name = "Map Enemy Marker";
                marker.color = UIThemeRuntime.EnemyMarker;
                enemyMarkers[id] = marker;
            }
            marker.gameObject.SetActive(true);
            PlaceMarker(marker, enemy.transform.position);
        }
        RemoveMissingMarkers(enemyMarkers, liveEnemyIds);

        ServantController[] servants = FindObjectsByType<ServantController>();
        HashSet<EntityId> liveServantIds = new HashSet<EntityId>();
        foreach (ServantController servant in servants)
        {
            if (servant == null || servant.IsDead() || servantMarkerPrefab == null) continue;
            EntityId id = servant.GetEntityId();
            liveServantIds.Add(id);
            if (!servantMarkers.TryGetValue(id, out Image marker) || marker == null)
            {
                marker = Instantiate(servantMarkerPrefab, mapArea, false);
                marker.gameObject.name = "Map Servant Marker";
                marker.color = UIThemeRuntime.ServantMarker;
                servantMarkers[id] = marker;
            }
            marker.gameObject.SetActive(true);
            PlaceMarker(marker, servant.transform.position);
        }
        RemoveMissingMarkers(servantMarkers, liveServantIds);
    }

    private void PlaceMarker(Image marker, Vector3 worldPosition)
    {
        if (marker == null || mapArea == null) return;

        Vector3 center = worldCenterTransform != null ? worldCenterTransform.position : worldCenter;
        float nx = Mathf.Clamp01((worldPosition.x - (center.x - worldWidth * 0.5f)) / worldWidth);
        float ny = Mathf.Clamp01((worldPosition.z - (center.z - worldDepth * 0.5f)) / worldDepth);
        RectTransform rect = marker.rectTransform;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchorMin = new Vector2(nx, ny);
        rect.anchorMax = new Vector2(nx, ny);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.Lerp(minimapMarkerSize, markerSize, layoutBlend);
        marker.raycastTarget = false;
        marker.gameObject.SetActive(true);
    }

    private static void RemoveMissingMarkers(Dictionary<EntityId, Image> markers, HashSet<EntityId> liveIds)
    {
        List<EntityId> remove = null;
        foreach (KeyValuePair<EntityId, Image> pair in markers)
        {
            if (liveIds.Contains(pair.Key) && pair.Value != null) continue;
            if (pair.Value != null) Destroy(pair.Value.gameObject);
            if (remove == null) remove = new List<EntityId>();
            remove.Add(pair.Key);
        }
        if (remove != null)
            foreach (EntityId id in remove) markers.Remove(id);
    }

    private void LogSetupError(string message)
    {
        if (hasLoggedSetupError) return;
        hasLoggedSetupError = true;
        Debug.LogWarning("WorldMapOverlay : " + message, this);
    }
}
