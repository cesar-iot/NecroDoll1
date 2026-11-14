using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Single shared screen-space prompt for pickups and world interactions.
/// Each source registers one request; only the closest valid request is displayed.
/// Presentation is configured here so every interaction uses the same font and style.
/// </summary>
public class PickupPrompt : MonoBehaviour
{
    public static PickupPrompt Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        if (Instance != null)
        {
            Instance.requests.Clear();
            Instance.RefreshVisual();
        }
        Instance = null;
    }

    [Header("UI REFERENCES")]
    [Tooltip("Root object hidden/shown by CanvasGroup. If empty, this GameObject is used.")]
    [SerializeField] private GameObject promptObject;
    [Tooltip("The single TMP text used by every world interaction.")]
    [SerializeField] private TMP_Text promptText;
    [Tooltip("Optional background Image. Leave empty to auto-find the first Image below Prompt Object.")]
    [SerializeField] private Image backgroundImage;
    [Tooltip("Optional panel RectTransform. If empty, the background Image's RectTransform is used.")]
    [SerializeField] private RectTransform promptPanelRect;

    [Header("GLOBAL TEXT STYLE")]
    [SerializeField] private bool applyTextStyle = true;
    [Tooltip("Optional TMP font asset. If empty, the font already assigned to Prompt Text is preserved.")]
    [SerializeField] private TMP_FontAsset fontAsset;
    [Tooltip("Optional TMP material preset for outline/underlay or other font effects.")]
    [SerializeField] private Material fontMaterialPreset;
    [SerializeField, Min(1f)] private float fontSize = 28f;
    [SerializeField] private FontStyles fontStyle = FontStyles.Bold;
    [SerializeField] private Color textColor = UIThemeRuntime.TextPrimary;
    [SerializeField] private TextAlignmentOptions textAlignment = TextAlignmentOptions.Center;
    [SerializeField] private TextWrappingModes textWrapping = TextWrappingModes.Normal;

    [Header("GLOBAL BACKGROUND STYLE")]
    [SerializeField] private bool applyBackgroundStyle = true;
    [Tooltip("Disable this to show text without a background, for all interactions.")]
    [SerializeField] private bool showBackground = true;
    [SerializeField] private Color backgroundColor = UIThemeRuntime.WithAlpha(UIThemeRuntime.InkBackdrop, 0.88f);
    [Tooltip("Enable to replace the background sprite. Leave disabled to keep the sprite already assigned to the Image.")]
    [SerializeField] private bool overrideBackgroundSprite;
    [SerializeField] private Sprite backgroundSprite;

    [Header("OPTIONAL PANEL LAYOUT OVERRIDE")]
    [Tooltip("When disabled, the panel uses its own RectTransform settings in the Canvas/prefab. Enable only if you want the values below to override them.")]
    [SerializeField] private bool overridePanelLayout;
    [SerializeField] private Vector2 panelAnchorMin = new Vector2(0.5f, 0.075f);
    [SerializeField] private Vector2 panelAnchorMax = new Vector2(0.5f, 0.075f);
    [SerializeField] private Vector2 panelPivot = new Vector2(0.5f, 0.5f);
    [SerializeField] private Vector2 panelSize = new Vector2(1100f, 100f);
    [SerializeField] private Vector2 panelOffset = Vector2.zero;

    private sealed class PromptRequest
    {
        public Object owner;
        public Transform targetTransform;
        public string message;
        // Kept as a tie-breaker for exact same-position interactions and for API compatibility.
        public int priority;
        public long order;
        public bool useExactTargetPosition;
    }

    private readonly List<PromptRequest> requests = new List<PromptRequest>();
    private long nextOrder;
    private CanvasGroup promptCanvasGroup;
    private Transform playerTransform;

    private void Awake()
    {
        ResolveUiReferences();

        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("PickupPrompt : plusieurs instances détectées. Une seule est conservée.", this);
            // Do not destroy or hide an entire gameplay Canvas. Prefer the panel RectTransform
            // or the prompt text's dedicated parent when this component sits on a Canvas root.
            GameObject duplicateRoot = promptObject;
            if (duplicateRoot == gameObject && duplicateRoot.GetComponent<Canvas>() != null)
            {
                if (promptPanelRect != null && promptPanelRect.gameObject != gameObject)
                    duplicateRoot = promptPanelRect.gameObject;
                else if (promptText != null && promptText.transform.parent != null && promptText.transform.parent.gameObject != gameObject)
                    duplicateRoot = promptText.transform.parent.gameObject;
                else
                    duplicateRoot = null;
            }
            promptCanvasGroup = duplicateRoot != null ? duplicateRoot.GetComponent<CanvasGroup>() : null;
            if (promptCanvasGroup == null && duplicateRoot != null)
                promptCanvasGroup = duplicateRoot.AddComponent<CanvasGroup>();
            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = 0f;
                promptCanvasGroup.interactable = false;
                promptCanvasGroup.blocksRaycasts = false;
            }
            Destroy(this);
            return;
        }

        Instance = this;
        textColor = UIThemeRuntime.TextPrimary;
        backgroundColor = UIThemeRuntime.WithAlpha(UIThemeRuntime.InkBackdrop, 0.88f);

        if (promptObject != null)
        {
            promptCanvasGroup = promptObject.GetComponent<CanvasGroup>();
            if (promptCanvasGroup == null) promptCanvasGroup = promptObject.AddComponent<CanvasGroup>();
            promptCanvasGroup.interactable = false;
            promptCanvasGroup.blocksRaycasts = false;
        }

        ApplyPresentationStyle();
        ApplyPanelLayout();

        if (promptText == null)
            Debug.LogWarning("PickupPrompt : assigne un composant TextMeshProUGUI dans Prompt Text.", this);
        RefreshVisual();
    }

    private void Update()
    {
        // Requests from some pickups are event-driven rather than registered every frame.
        // Re-evaluate their distances every frame so crossing another interaction changes the prompt immediately.
        RefreshVisual();
    }

    private void OnValidate()
    {
        ResolveUiReferences();
        ApplyPresentationStyle();
        ApplyPanelLayout();
    }

    private void ResolveUiReferences()
    {
        if (promptText == null)
            promptText = GetComponentInChildren<TMP_Text>(true);

        // Prefer an Image on the text's own parent chain. Searching all images on a shared
        // gameplay Canvas can otherwise accidentally recolor an unrelated HUD element.
        if (backgroundImage == null && promptText != null)
            backgroundImage = promptText.GetComponentInParent<Image>(true);

        if (promptObject == null)
        {
            if (backgroundImage != null && promptText != null &&
                (promptText.transform == backgroundImage.transform || promptText.transform.IsChildOf(backgroundImage.transform)))
                promptObject = backgroundImage.gameObject;
            else if (promptText != null && promptText.transform.parent != null && promptText.transform.parent != transform)
                promptObject = promptText.transform.parent.gameObject;
            else if (GetComponent<Canvas>() != null && promptText != null)
                promptObject = promptText.gameObject;
            else
                promptObject = gameObject;
        }

        if (backgroundImage == null && promptObject != null && promptObject.GetComponent<Canvas>() == null)
        {
            backgroundImage = promptObject.GetComponent<Image>();
            if (backgroundImage == null)
                backgroundImage = promptObject.GetComponentInChildren<Image>(true);
        }

        if (promptPanelRect == null && backgroundImage != null)
            promptPanelRect = backgroundImage.rectTransform;
    }

    /// <summary>
    /// Preferred entry point for world hints. A single TMP prompt is created only as a safety fallback
    /// when no authored prompt component exists in the loaded scene.
    /// </summary>
    public static void ShowHintFor(Object owner, string message, int priority, Transform targetTransform = null, bool useExactTargetPosition = false)
    {
        PickupPrompt prompt = EnsureInstanceForHint();
        if (prompt != null) prompt.ShowFor(owner, message, priority, targetTransform, useExactTargetPosition);
    }

    public static void HideHintFor(Object owner)
    {
        if (Instance != null) Instance.HideFor(owner);
    }

    /// <summary>Returns true when this source owns the single prompt currently selected by proximity.</summary>
    public static bool IsCurrentOwner(Object owner)
    {
        if (Instance == null || owner == null) return false;
        PromptRequest nearest = Instance.GetNearestRequest();
        return nearest != null && nearest.owner == owner;
    }

    private static PickupPrompt EnsureInstanceForHint()
    {
        if (Instance != null && Instance.promptText != null) return Instance;

        if (Instance != null)
        {
            Instance.HideVisualOnly();
            Instance = null;
        }

        PickupPrompt[] existing = FindObjectsByType<PickupPrompt>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (PickupPrompt candidate in existing)
        {
            if (candidate == null || !candidate.gameObject.scene.IsValid() || !candidate.gameObject.scene.isLoaded)
                continue;
            if (candidate.promptText == null) candidate.promptText = candidate.GetComponentInChildren<TMP_Text>(true);
            if (candidate.promptText == null) continue;

            if (!candidate.gameObject.activeInHierarchy &&
                (candidate.transform.parent == null || candidate.transform.parent.gameObject.activeInHierarchy))
                candidate.gameObject.SetActive(true);

            if (Instance != null) return Instance;
            if (candidate.gameObject.activeInHierarchy && candidate.isActiveAndEnabled)
            {
                Instance = candidate;
                candidate.RefreshVisual();
                return candidate;
            }
        }

        return CreateRuntimeFallback();
    }

    private static PickupPrompt CreateRuntimeFallback()
    {
        GameObject canvasObject = new GameObject("World Interaction Prompt (Runtime)",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelObject = new GameObject("Prompt Background", typeof(RectTransform));
        panelObject.transform.SetParent(canvasObject.transform, false);
        Image background = panelObject.AddComponent<Image>();
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.075f);
        panelRect.anchorMax = new Vector2(0.5f, 0.075f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(1100f, 100f);
        panelRect.anchoredPosition = Vector2.zero;
        background.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.InkBackdrop, 0.88f);
        background.raycastTarget = false;

        GameObject textObject = new GameObject("Prompt Text", typeof(RectTransform));
        textObject.transform.SetParent(panelObject.transform, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(24f, 8f);
        textRect.offsetMax = new Vector2(-24f, -8f);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = string.Empty;
        text.fontSize = 28f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = UIThemeRuntime.TextPrimary;
        text.textWrappingMode = TextWrappingModes.Normal;
        if (TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;

        // Keep the manager on the dedicated panel rather than the Canvas root, so hiding a prompt
        // never fades unrelated HUD elements if this fallback is used.
        PickupPrompt prompt = panelObject.AddComponent<PickupPrompt>();
        return prompt;
    }

    /// <summary>Compatibility API for older callers. Prefer ShowFor(owner, message, priority, target).</summary>
    public void Show(string message) => ShowFor(this, message, 0, transform);

    /// <summary>Compatibility API for older callers. Prefer HideFor(owner).</summary>
    public void Hide() => HideFor(this);

    public void ShowFor(Object owner, string message, int priority, Transform targetTransform = null, bool useExactTargetPosition = false)
    {
        if (owner == null || string.IsNullOrWhiteSpace(message)) return;
        RemoveDestroyedOwners();

        PromptRequest request = requests.Find(r => r.owner == owner);
        if (request == null)
        {
            request = new PromptRequest { owner = owner, order = nextOrder++ };
            requests.Add(request);
        }
        request.message = message;
        request.priority = priority;
        request.targetTransform = targetTransform != null ? targetTransform : GetTransformForOwner(owner);
        request.useExactTargetPosition = useExactTargetPosition;
        RefreshVisual();
    }

    public void HideFor(Object owner)
    {
        if (owner == null)
        {
            RemoveDestroyedOwners();
            RefreshVisual();
            return;
        }
        requests.RemoveAll(r => r == null || r.owner == null || r.owner == owner);
        RefreshVisual();
    }

    private static Transform GetTransformForOwner(Object owner)
    {
        if (owner is Component component) return component.transform;
        if (owner is GameObject gameObject) return gameObject.transform;
        return null;
    }

    private void RemoveDestroyedOwners()
    {
        requests.RemoveAll(r => r == null || r.owner == null);
    }

    private Transform ResolvePlayerTransform()
    {
        if (playerTransform != null && playerTransform.gameObject.activeInHierarchy)
            return playerTransform;

        playerTransform = null;
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null)
        {
            playerTransform = doll.transform;
            return playerTransform;
        }

        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null) playerTransform = playerObject.transform;
        return playerTransform;
    }

    private float GetDistanceSqr(PromptRequest request, Transform actor)
    {
        if (request == null) return float.PositiveInfinity;
        Transform target = request.targetTransform;
        if (target == null) target = GetTransformForOwner(request.owner);
        if (target == null || actor == null) return float.PositiveInfinity;

        Vector3 feet = WorldInteractionUtility.GetFeetPoint(actor);
        Vector3 targetPoint = request.useExactTargetPosition
            ? target.position
            : WorldInteractionUtility.GetTargetPoint(target, feet);
        Vector3 delta = targetPoint - feet;
        return IsFinite(delta) ? delta.sqrMagnitude : float.PositiveInfinity;
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private void RefreshVisual()
    {
        RemoveDestroyedOwners();
        string message = BuildVisibleMessage();
        bool visible = !string.IsNullOrEmpty(message);

        if (promptText != null && promptText.text != message)
            promptText.text = message;

        // Keep the central manager alive; CanvasGroup hides it without unregistering requests.
        if (promptObject != null)
        {
            if (!promptObject.activeSelf) promptObject.SetActive(true);
            if (promptCanvasGroup == null) promptCanvasGroup = promptObject.GetComponent<CanvasGroup>();
            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = visible ? 1f : 0f;
                promptCanvasGroup.interactable = false;
                promptCanvasGroup.blocksRaycasts = false;
            }
        }
    }

    private string BuildVisibleMessage()
    {
        PromptRequest nearest = GetNearestRequest();
        return nearest != null ? nearest.message : string.Empty;
    }

    private PromptRequest GetNearestRequest()
    {
        if (requests.Count == 0) return null;

        Transform actor = ResolvePlayerTransform();
        PromptRequest nearest = null;
        float nearestDistanceSqr = float.PositiveInfinity;

        for (int i = 0; i < requests.Count; i++)
        {
            PromptRequest request = requests[i];
            if (request == null || request.owner == null || string.IsNullOrWhiteSpace(request.message))
                continue;

            float distanceSqr = GetDistanceSqr(request, actor);
            bool closer = nearest == null || distanceSqr < nearestDistanceSqr - 0.0001f;
            bool sameDistance = nearest != null &&
                (Mathf.Approximately(distanceSqr, nearestDistanceSqr) ||
                 (float.IsPositiveInfinity(distanceSqr) && float.IsPositiveInfinity(nearestDistanceSqr)));
            bool tieBreakWins = sameDistance &&
                (request.priority > nearest.priority ||
                 (request.priority == nearest.priority && request.order < nearest.order));

            if (closer || tieBreakWins)
            {
                nearest = request;
                nearestDistanceSqr = distanceSqr;
            }
        }

        return nearest;
    }

    private void ApplyPresentationStyle()
    {
        if (applyTextStyle && promptText != null)
        {
            if (fontAsset != null) promptText.font = fontAsset;
            if (fontMaterialPreset != null) promptText.fontMaterial = fontMaterialPreset;
            promptText.fontSize = Mathf.Max(1f, fontSize);
            promptText.fontStyle = fontStyle;
            promptText.color = textColor;
            promptText.alignment = textAlignment;
            promptText.textWrappingMode = textWrapping;
            promptText.raycastTarget = false;
        }

        if (applyBackgroundStyle && backgroundImage != null)
        {
            backgroundImage.enabled = showBackground;
            backgroundImage.color = backgroundColor;
            backgroundImage.raycastTarget = false;
            if (overrideBackgroundSprite)
                backgroundImage.sprite = backgroundSprite;
        }
    }

    private void ApplyPanelLayout()
    {
        if (!overridePanelLayout || promptPanelRect == null) return;
        promptPanelRect.anchorMin = panelAnchorMin;
        promptPanelRect.anchorMax = panelAnchorMax;
        promptPanelRect.pivot = panelPivot;
        promptPanelRect.sizeDelta = panelSize;
        promptPanelRect.anchoredPosition = panelOffset;
    }

    private void HideVisualOnly()
    {
        if (promptCanvasGroup == null && promptObject != null)
            promptCanvasGroup = promptObject.GetComponent<CanvasGroup>();
        if (promptCanvasGroup != null)
        {
            promptCanvasGroup.alpha = 0f;
            promptCanvasGroup.interactable = false;
            promptCanvasGroup.blocksRaycasts = false;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
