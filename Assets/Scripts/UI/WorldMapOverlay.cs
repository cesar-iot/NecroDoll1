using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Simple top-down minimap overlay. All visual elements come from UI prefabs authored by the user:
/// mapPanel, mapArea and three Image marker prefabs. No Canvas or graphic is generated at runtime.
/// </summary>
[DefaultExecutionOrder(-9000)]
public class WorldMapOverlay : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    [Header("UI QUE TU AS CRÉÉE")]
    [SerializeField] private GameObject mapPanel;
    [SerializeField] private RectTransform mapArea;
    [FormerlySerializedAs("princessMarkerPrefab")]
    [SerializeField] private Image dollMarkerPrefab;
    [SerializeField] private Image enemyMarkerPrefab;
    [SerializeField] private Image servantMarkerPrefab;
    [Tooltip("Facultatif. Si vide, le marqueur du serviteur est réutilisé avec une teinte orange pour représenter le Core.")]
    [SerializeField] private Image coreMarkerPrefab;

    [Header("REPÈRE DU MONDE")]
    [SerializeField] private Transform worldCenterTransform;
    [SerializeField] private Vector3 worldCenter = Vector3.zero;
    [SerializeField, Min(1f)] private float worldWidth = 100f;
    [SerializeField, Min(1f)] private float worldDepth = 100f;
    [SerializeField] private Vector2 markerSize = new Vector2(18f, 18f);

    [Header("TOUCHE")]
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.2f;

    private Image dollMarker;
    private Image coreMarker;
    private bool usingFallbackCoreMarker;
    private readonly Dictionary<EntityId, Image> enemyMarkers = new Dictionary<EntityId, Image>();
    private readonly Dictionary<EntityId, Image> servantMarkers = new Dictionary<EntityId, Image>();
    private float refreshTimer;
    private bool hasLoggedSetupError;
    [SerializeField] private CanvasGroup mapPanelCanvasGroup;

    private void Start()
    {
        if (mapPanel != null) UIPanelVisibility.Prepare(mapPanel, ref mapPanelCanvasGroup, false);
        IsOpen = false;
        MenuInputController.EnsureExistsForMenus();
        if (mapArea == null || mapPanel == null)
            LogSetupError("MapPanel ou MapArea n'est pas assigné. Crée-les dans ton Canvas et relie-les dans l'Inspector.");
        else if (dollMarkerPrefab == null || enemyMarkerPrefab == null || servantMarkerPrefab == null)
            LogSetupError("Assigne les 3 prefabs Image (dolle, ennemi, servant) pour afficher les marqueurs sur la carte.");
    }

    private void Update()
    {
        // Escape closes the topmost map overlay first and is consumed before PauseManager.Update.
        if (IsOpen && GameInputBindings.WasPausePressedThisFrame() && !MenuInputController.WasEscapeConsumedThisFrame)
        {
            IsOpen = false;
            if (mapPanel != null) UIPanelVisibility.SetVisible(mapPanel, ref mapPanelCanvasGroup, false);
            MenuInputController.MarkEscapeConsumedThisFrame();
            MenuInputController.RefreshCursorPolicy();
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
            {
                bool open = !IsOpen;
                IsOpen = open;
                UIPanelVisibility.SetVisible(mapPanel, ref mapPanelCanvasGroup, open);
                MenuInputController.RefreshCursorPolicy();
            }
        }

        if (mapPanel == null || !IsOpen || mapArea == null) return;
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
        if (mapPanelCanvasGroup != null)
        {
            mapPanelCanvasGroup.alpha = 0f;
            mapPanelCanvasGroup.interactable = false;
            mapPanelCanvasGroup.blocksRaycasts = false;
        }
        if (Application.isPlaying) MenuInputController.RefreshCursorPolicy();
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
                if (usingFallbackCoreMarker) coreMarker.color = new Color(1f, 0.55f, 0.12f, 1f);
            }
            coreMarker.gameObject.SetActive(true);
            RectTransform coreRect = coreMarker.rectTransform;
            PlaceMarker(coreMarker, core.transform.position);
            coreRect.sizeDelta = markerSize * 1.25f;
        }
        else if (coreMarker != null)
            coreMarker.gameObject.SetActive(false);

        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null && dollMarkerPrefab != null)
        {
            if (dollMarker == null) dollMarker = Instantiate(dollMarkerPrefab, mapArea, false);
            PlaceMarker(dollMarker, doll.transform.position);
        }
        else if (dollMarker != null) dollMarker.gameObject.SetActive(false);

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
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
                enemyMarkers[id] = marker;
            }
            marker.gameObject.SetActive(true);
            PlaceMarker(marker, enemy.transform.position);
        }
        RemoveMissingMarkers(enemyMarkers, liveEnemyIds);

        ServantController[] servants = FindObjectsByType<ServantController>(FindObjectsSortMode.None);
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
        rect.sizeDelta = markerSize;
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
