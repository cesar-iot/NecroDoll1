using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// Adds rebindable keyboard controls inside the existing Settings panel. It does not create another
/// Canvas. If a custom BindingsContainer/ControlsContainer exists, rows are placed there; otherwise
/// a small "Commandes clavier" entry opens a child panel inside the existing Settings UI.
/// </summary>
[DisallowMultipleComponent]
public class SettingsControlsUI : MonoBehaviour
{
    public static bool IsWaitingForRebind { get; private set; }
    private static SettingsControlsUI activeRebinder;
    private static GameObject pendingPanelForAdd;

    [Header("OPTIONAL EXISTING UI REFERENCES")]
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private Transform bindingsContainer;
    [SerializeField] private Button bindingButtonPrefab;
    [SerializeField] private TMP_Text statusText;

    private readonly Dictionary<GameplayAction, TMP_Text> bindingLabels = new Dictionary<GameplayAction, TMP_Text>();
    private GameObject generatedControlsPanel;
    private CanvasGroup generatedControlsCanvasGroup;
    private bool uiBuilt;
    private GameplayAction pendingAction;
    private TMP_Text localStatusText;

    public static void EnsureForPanel(GameObject panel)
    {
        if (panel == null) return;
        SettingsControlsUI controls = panel.GetComponentInChildren<SettingsControlsUI>(true);
        if (controls == null)
        {
            pendingPanelForAdd = panel;
            controls = panel.AddComponent<SettingsControlsUI>();
            pendingPanelForAdd = null;
        }
        controls.settingsPanel = panel;
        controls.BuildUIIfNeeded();
    }

    public static void CancelCurrentRebind()
    {
        if (activeRebinder != null) activeRebinder.CancelRebind("Réaffectation annulée.");
    }

    private void Awake()
    {
        if (settingsPanel == null)
            settingsPanel = pendingPanelForAdd != null ? pendingPanelForAdd : FindSettingsPanelFromAncestors();
    }

    private GameObject FindSettingsPanelFromAncestors()
    {
        Transform node = transform;
        while (node != null)
        {
            string lower = node.name.ToLowerInvariant();
            if (lower.Contains("settings") || lower.Contains("setting") || lower.Contains("réglage") || lower.Contains("reglage"))
                return node.gameObject;
            node = node.parent;
        }
        return transform.root.gameObject;
    }

    private void OnEnable()
    {
        BuildUIIfNeeded();
        RefreshKeyLabels();
    }

    private void Update()
    {
        if (!IsWaitingForRebind || activeRebinder != this || Keyboard.current == null) return;

        foreach (KeyControl keyControl in Keyboard.current.allKeys)
        {
            if (keyControl == null || !keyControl.wasPressedThisFrame || keyControl.keyCode == Key.None) continue;

            Key key = keyControl.keyCode;
            if (key == Key.Escape)
            {
                CancelRebind("Réaffectation annulée.");
                MenuInputController.MarkEscapeConsumedThisFrame();
                return;
            }

            if (GameInputBindings.IsKeyUsedByOtherAction(pendingAction, key))
            {
                SetStatus("Cette touche est déjà utilisée. Choisis-en une autre.");
                return;
            }

            GameInputBindings.SetKey(pendingAction, key);
            IsWaitingForRebind = false;
            activeRebinder = null;
            SetStatus(GameInputBindings.GetActionDisplayName(pendingAction) + " : " + GameInputBindings.GetKeyDisplayName(key));
            RefreshKeyLabels();
            MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }
    }

    private void BuildUIIfNeeded()
    {
        if (uiBuilt) return;
        if (settingsPanel == null)
            settingsPanel = pendingPanelForAdd != null ? pendingPanelForAdd : FindSettingsPanelFromAncestors();
        if (settingsPanel == null) return;

        if (bindingsContainer == null)
            bindingsContainer = FindExistingContainer(settingsPanel.transform);

        if (bindingsContainer == null)
        {
            bindingsContainer = CreateDefaultControlsPanel(settingsPanel.transform);
            if (bindingsContainer == null) return;
        }
        else
        {
            ConfigureLayoutIfNeeded(bindingsContainer);
        }

        // Build in display order: one row per action, a compact mouse hint, then status/reset.
        // No replacement Canvas is created; the default list stays inside the existing Settings panel.
        foreach (GameplayAction action in System.Enum.GetValues(typeof(GameplayAction)))
            CreateBindingRow(action);
        CreateMouseControlsRow();
        CreateFooterControls(bindingsContainer);
        uiBuilt = true;
    }

    private Transform FindExistingContainer(Transform root)
    {
        if (root == null) return null;
        string[] candidates = { "BindingsContainer", "ControlsContainer", "RebindContainer", "ControlsContent", "KeyboardControls" };
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform item in transforms)
        {
            for (int i = 0; i < candidates.Length; i++)
                if (string.Equals(item.name, candidates[i], System.StringComparison.OrdinalIgnoreCase))
                    return item;
        }
        return null;
    }

    private void ConfigureLayoutIfNeeded(Transform container)
    {
        if (container == null) return;
        if (container.GetComponent<VerticalLayoutGroup>() == null)
        {
            VerticalLayoutGroup layout = container.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 5f;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }
        ContentSizeFitter fitter = container.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = container.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
    }

    private void RemoveGeneratedRows(Transform container)
    {
        List<GameObject> oldRows = new List<GameObject>();
        foreach (Transform child in container)
        {
            if (child.name.EndsWith(" Binding Row") || child.name == "Mouse Controls Static Row" ||
                child.name == "Reset Keyboard Bindings Row")
                oldRows.Add(child.gameObject);
        }
        foreach (GameObject oldRow in oldRows) Destroy(oldRow);
    }

    private Transform CreateDefaultControlsPanel(Transform parent)
    {
        if (parent == null) return null;

        Button openButton = CreateButton(parent, "Open Keyboard Controls Button");
        LayoutElement openLayout = openButton.GetComponent<LayoutElement>();
        if (openLayout == null) openLayout = openButton.gameObject.AddComponent<LayoutElement>();
        openLayout.ignoreLayout = true;
        RectTransform openRect = openButton.GetComponent<RectTransform>();
        openRect.anchorMin = new Vector2(0.04f, 0.06f);
        openRect.anchorMax = new Vector2(0.30f, 0.14f);
        openRect.offsetMin = Vector2.zero;
        openRect.offsetMax = Vector2.zero;
        TMP_Text openLabel = openButton.GetComponentInChildren<TMP_Text>(true);
        if (openLabel != null) openLabel.text = "COMMANDES CLAVIER";

        generatedControlsPanel = new GameObject("Keyboard Controls Panel", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        generatedControlsPanel.transform.SetParent(parent, false);
        generatedControlsPanel.GetComponent<LayoutElement>().ignoreLayout = true;
        RectTransform panelRect = generatedControlsPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.06f, 0.07f);
        panelRect.anchorMax = new Vector2(0.94f, 0.93f);
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        Image panelBackground = generatedControlsPanel.GetComponent<Image>();
        panelBackground.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.98f);
        panelBackground.raycastTarget = true;

        TMP_Text title = CreateText(generatedControlsPanel.transform, "Keyboard Controls Title", "COMMANDES CLAVIER", 24, TextAlignmentOptions.MidlineLeft);
        RectTransform titleRect = title.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.045f, 0.89f);
        titleRect.anchorMax = new Vector2(0.65f, 0.97f);
        titleRect.offsetMin = Vector2.zero;
        titleRect.offsetMax = Vector2.zero;
        title.fontStyle = FontStyles.Bold;

        Button backButton = CreateButton(generatedControlsPanel.transform, "Back To Settings Button");
        RectTransform backRect = backButton.GetComponent<RectTransform>();
        backRect.anchorMin = new Vector2(0.73f, 0.895f);
        backRect.anchorMax = new Vector2(0.955f, 0.965f);
        backRect.offsetMin = Vector2.zero;
        backRect.offsetMax = Vector2.zero;
        TMP_Text backLabel = backButton.GetComponentInChildren<TMP_Text>(true);
        if (backLabel != null) backLabel.text = "RETOUR";
        backButton.onClick.AddListener(() => UIPanelVisibility.SetVisible(generatedControlsPanel, ref generatedControlsCanvasGroup, false));

        GameObject scrollObject = new GameObject("Keyboard Controls Scroll Area", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollObject.transform.SetParent(generatedControlsPanel.transform, false);
        RectTransform scrollRect = scrollObject.GetComponent<RectTransform>();
        scrollRect.anchorMin = new Vector2(0.035f, 0.045f);
        scrollRect.anchorMax = new Vector2(0.965f, 0.875f);
        scrollRect.offsetMin = Vector2.zero;
        scrollRect.offsetMax = Vector2.zero;
        Image scrollBackground = scrollObject.GetComponent<Image>();
        scrollBackground.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceInset, 0.72f);

        GameObject viewportObject = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewportObject.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;
        viewportRect.offsetMin = Vector2.zero;
        viewportRect.offsetMax = Vector2.zero;
        viewportObject.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        viewportObject.GetComponent<Mask>().showMaskGraphic = false;

        GameObject contentObject = new GameObject("Controls Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentObject.transform.SetParent(viewportObject.transform, false);
        RectTransform contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;

        VerticalLayoutGroup contentLayout = contentObject.GetComponent<VerticalLayoutGroup>();
        contentLayout.spacing = 5f;
        contentLayout.padding = new RectOffset(8, 8, 8, 8);
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;
        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.content = contentRect;
        scroll.viewport = viewportRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // The controls subpanel lives in the existing Settings panel; no new Canvas is created.
        UIPanelVisibility.Prepare(generatedControlsPanel, ref generatedControlsCanvasGroup, false);
        openButton.onClick.AddListener(() => UIPanelVisibility.SetVisible(generatedControlsPanel, ref generatedControlsCanvasGroup, true));
        return contentRect;
    }

    private void CreateBindingRow(GameplayAction action)
    {
        if (bindingsContainer == null) return;
        GameObject row = new GameObject(action + " Binding Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(bindingsContainer, false);
        LayoutElement rowLayout = row.GetComponent<LayoutElement>();
        rowLayout.minHeight = 38f;
        rowLayout.preferredHeight = 38f;
        HorizontalLayoutGroup horizontal = row.GetComponent<HorizontalLayoutGroup>();
        horizontal.spacing = 8f;
        horizontal.padding = new RectOffset(5, 5, 1, 1);
        horizontal.childControlWidth = true;
        horizontal.childControlHeight = true;
        horizontal.childForceExpandWidth = false;
        horizontal.childForceExpandHeight = true;

        TMP_Text actionLabel = CreateText(row.transform, "Action Label", GameInputBindings.GetActionDisplayName(action), 17, TextAlignmentOptions.MidlineLeft);
        LayoutElement labelLayout = actionLabel.gameObject.AddComponent<LayoutElement>();
        labelLayout.flexibleWidth = 1f;

        Button button = bindingButtonPrefab != null
            ? Instantiate(bindingButtonPrefab, row.transform)
            : CreateButton(row.transform, "Rebind Button");
        LayoutElement buttonLayout = button.GetComponent<LayoutElement>();
        if (buttonLayout == null) buttonLayout = button.gameObject.AddComponent<LayoutElement>();
        buttonLayout.minWidth = 120f;
        buttonLayout.preferredWidth = 145f;
        buttonLayout.flexibleWidth = 0f;

        TMP_Text keyLabel = button.GetComponentInChildren<TMP_Text>(true);
        if (keyLabel == null)
        {
            // Support older custom button prefabs containing the legacy UI.Text component.
            UnityEngine.UI.Text legacyLabel = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (legacyLabel != null) legacyLabel.enabled = false;
            GameObject labelObject = new GameObject("Key Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(button.transform, false);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(5f, 2f);
            labelRect.offsetMax = new Vector2(-5f, -2f);
            keyLabel = labelObject.GetComponent<TMP_Text>();
            keyLabel.alignment = TextAlignmentOptions.Center;
            keyLabel.fontSize = 17f;
            keyLabel.color = UIThemeRuntime.TextPrimary;
        }
        keyLabel.text = GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(action));
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => BeginRebind(action));
        bindingLabels[action] = keyLabel;
    }

    private void CreateMouseControlsRow()
    {
        if (bindingsContainer == null || bindingsContainer.Find("Mouse Controls Static Row") != null) return;
        GameObject row = new GameObject("Mouse Controls Static Row", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(bindingsContainer, false);
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.minHeight = 54f;
        layout.preferredHeight = 54f;
        TMP_Text hint = CreateText(row.transform, "Mouse Controls Hint",
            "SOURIS : clic gauche = attaque / sélection TAB   •   clic droit = ordre de garde TAB   •   molette = zoom pendant TAB",
            14, TextAlignmentOptions.MidlineLeft);
        RectTransform rect = hint.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(5f, 2f);
        rect.offsetMax = new Vector2(-5f, -2f);
        hint.textWrappingMode = TextWrappingModes.Normal;
    }

    private void CreateFooterControls(Transform parent)
    {
        if (parent == null || parent.Find("Reset Keyboard Bindings Row") != null) return;
        GameObject row = new GameObject("Reset Keyboard Bindings Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        LayoutElement rowLayout = row.GetComponent<LayoutElement>();
        rowLayout.minHeight = 42f;
        rowLayout.preferredHeight = 42f;
        HorizontalLayoutGroup horizontal = row.GetComponent<HorizontalLayoutGroup>();
        horizontal.spacing = 8f;
        horizontal.childControlWidth = true;
        horizontal.childControlHeight = true;
        horizontal.childForceExpandWidth = false;
        horizontal.childForceExpandHeight = true;

        Button reset = CreateButton(row.transform, "Reset Keyboard Bindings Button");
        LayoutElement buttonLayout = reset.GetComponent<LayoutElement>();
        if (buttonLayout == null) buttonLayout = reset.gameObject.AddComponent<LayoutElement>();
        buttonLayout.minWidth = 190f;
        buttonLayout.preferredWidth = 220f;
        TMP_Text label = reset.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = "RÉINITIALISER LES TOUCHES";
        reset.onClick.AddListener(() =>
        {
            CancelRebind(null);
            GameInputBindings.ResetToDefaults();
            RefreshKeyLabels();
            SetStatus("Touches par défaut restaurées.");
        });

        if (statusText == null)
            statusText = CreateText(row.transform, "Keyboard Bindings Status", "Clique sur une touche pour la modifier. Échap annule.", 15, TextAlignmentOptions.MidlineLeft);
        LayoutElement statusLayout = statusText.GetComponent<LayoutElement>();
        if (statusLayout == null) statusLayout = statusText.gameObject.AddComponent<LayoutElement>();
        statusLayout.flexibleWidth = 1f;
        localStatusText = statusText;
    }

    private TMP_Text CreateText(Transform parent, string objectName, string value, float fontSize, TextAlignmentOptions alignment)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        TMP_Text text = obj.GetComponent<TMP_Text>();
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = UIThemeRuntime.TextPrimary;
        if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
        return text;
    }

    private Button CreateButton(Transform parent, string objectName)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        Image image = obj.GetComponent<Image>();
        image.color = UIThemeRuntime.ButtonNormal;
        Button button = obj.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = UIThemeRuntime.ButtonNormal;
        colors.highlightedColor = UIThemeRuntime.ButtonHover;
        colors.pressedColor = UIThemeRuntime.ButtonPressed;
        colors.selectedColor = UIThemeRuntime.ButtonHover;
        colors.disabledColor = UIThemeRuntime.ButtonDisabled;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.12f;
        button.colors = colors;
        TMP_Text label = CreateText(obj.transform, "Label", "Rebind", 16, TextAlignmentOptions.Center);
        RectTransform labelRect = label.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(4f, 2f);
        labelRect.offsetMax = new Vector2(-4f, -2f);
        return button;
    }

    private void BeginRebind(GameplayAction action)
    {
        if (activeRebinder != null && activeRebinder != this)
            activeRebinder.CancelRebind(null);
        pendingAction = action;
        activeRebinder = this;
        IsWaitingForRebind = true;
        SetStatus("Appuie sur une nouvelle touche pour : " + GameInputBindings.GetActionDisplayName(action) + " (Échap annule).");
    }

    private void CancelRebind(string message)
    {
        if (activeRebinder == this) activeRebinder = null;
        IsWaitingForRebind = false;
        if (!string.IsNullOrEmpty(message)) SetStatus(message);
        RefreshKeyLabels();
    }

    private void RefreshKeyLabels()
    {
        foreach (KeyValuePair<GameplayAction, TMP_Text> pair in bindingLabels)
        {
            if (pair.Value == null) continue;
            pair.Value.text = GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(pair.Key));
            if (activeRebinder == this && IsWaitingForRebind && pair.Key == pendingAction)
                pair.Value.text = "APPUYER SUR UNE TOUCHE…";
        }
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
        if (localStatusText != null) localStatusText.text = message;
    }

    private void OnDisable()
    {
        if (activeRebinder == this) CancelRebind(null);
    }
}
