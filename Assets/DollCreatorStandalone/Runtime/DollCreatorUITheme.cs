using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Central visual settings for the Doll Creator UGUI scene.
    /// Place this component on the scene object named DollCreator_UI_Settings and assign
    /// DollCreatorCanvas as Target Root. The theme styles existing and runtime-created UI
    /// controls without rebuilding the scene or editing every slider individually.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class DollCreatorUITheme : MonoBehaviour
    {
        [Header("Cible")]
        [SerializeField] private Transform targetRoot;
        [SerializeField] private bool applyOnEnable = true;
        [SerializeField] private bool applyInEditMode = true;

        [Header("Typographie")]
        [SerializeField] private Font fontOverride;
        [SerializeField] private bool overrideFontWhenAssigned = true;
        [Min(6)] [SerializeField] private int defaultFontSize = 13;
        [Min(6)] [SerializeField] private int subtitleFontSize = 15;
        [Min(6)] [SerializeField] private int largeTitleFontSize = 30;
        [Min(6)] [SerializeField] private int panelTitleFontSize = 23;
        [Min(6)] [SerializeField] private int sectionTitleFontSize = 11;
        [Min(6)] [SerializeField] private int labelFontSize = 15;
        [Min(6)] [SerializeField] private int valueFontSize = 14;
        [Min(6)] [SerializeField] private int secondaryFontSize = 10;
        [Min(6)] [SerializeField] private int buttonFontSize = 15;
        [Min(6)] [SerializeField] private int tabFontSize = 10;
        [Min(6)] [SerializeField] private int inventoryNameFontSize = 12;
        [Min(6)] [SerializeField] private int statusFontSize = 11;

        [Header("Couleurs du texte")]
        [SerializeField] private Color defaultTextColor = Color.white;
        [SerializeField] private Color titleTextColor = Color.white;
        [SerializeField] private Color subtitleTextColor = new Color(0.76f, 0.78f, 0.82f, 1f);
        [SerializeField] private Color labelTextColor = new Color(0.90f, 0.91f, 0.94f, 1f);
        [SerializeField] private Color valueTextColor = new Color(0.72f, 0.82f, 0.82f, 1f);
        [SerializeField] private Color secondaryTextColor = new Color(0.68f, 0.71f, 0.76f, 1f);
        [SerializeField] private Color buttonTextColor = Color.white;
        [SerializeField] private Color statusTextColor = new Color(0.72f, 0.75f, 0.80f, 1f);

        [Header("Sliders")]
        [Min(24f)] [SerializeField] private float sliderRowHeight = 70f;
        [Min(24f)] [SerializeField] private float sliderRowMinHeight = 70f;
        [Min(1f)] [SerializeField] private float sliderTrackHeight = 5f;
        [Min(8f)] [SerializeField] private float sliderHandleSize = 18f;
        [SerializeField] private Color sliderTrackColor = new Color(0.19f, 0.20f, 0.24f, 1f);
        [SerializeField] private Color sliderFillColor = new Color(0.38f, 0.68f, 0.65f, 1f);
        [SerializeField] private Color sliderHandleColor = new Color(0.88f, 0.90f, 0.92f, 1f);

        [Header("Boutons")]
        [SerializeField] private bool overrideButtonColors = true;
        [SerializeField] private Color normalButtonColor = new Color(0.18f, 0.21f, 0.25f, 1f);
        [SerializeField] private Color tabButtonColor = new Color(0.20f, 0.22f, 0.27f, 1f);
        [SerializeField] private Color secondaryButtonColor = new Color(0.22f, 0.23f, 0.27f, 1f);
        [SerializeField] private Color primaryButtonColor = new Color(0.27f, 0.43f, 0.34f, 1f);
        [SerializeField] private Color buttonHighlightedColor = new Color(0.28f, 0.43f, 0.43f, 1f);
        [SerializeField] private Color buttonPressedColor = new Color(0.16f, 0.28f, 0.29f, 1f);
        [SerializeField] private Color buttonDisabledColor = new Color(0.18f, 0.19f, 0.21f, 0.55f);

        [Header("Panneaux — facultatif")]
        [SerializeField] private bool overridePanelColors;
        [SerializeField] private Color mainPanelColor = new Color(0.055f, 0.06f, 0.075f, 0.97f);
        [SerializeField] private Color pagePanelColor = new Color(0.08f, 0.085f, 0.10f, 0.35f);

        private bool isApplying;

        public Transform TargetRoot => targetRoot;

        private void OnEnable()
        {
            if (applyOnEnable) ApplyThemeNow();
        }

        private void OnValidate()
        {
            defaultFontSize = Mathf.Max(6, defaultFontSize);
            subtitleFontSize = Mathf.Max(6, subtitleFontSize);
            largeTitleFontSize = Mathf.Max(6, largeTitleFontSize);
            panelTitleFontSize = Mathf.Max(6, panelTitleFontSize);
            sectionTitleFontSize = Mathf.Max(6, sectionTitleFontSize);
            labelFontSize = Mathf.Max(6, labelFontSize);
            valueFontSize = Mathf.Max(6, valueFontSize);
            secondaryFontSize = Mathf.Max(6, secondaryFontSize);
            buttonFontSize = Mathf.Max(6, buttonFontSize);
            tabFontSize = Mathf.Max(6, tabFontSize);
            inventoryNameFontSize = Mathf.Max(6, inventoryNameFontSize);
            statusFontSize = Mathf.Max(6, statusFontSize);
            sliderRowHeight = Mathf.Max(24f, sliderRowHeight);
            sliderRowMinHeight = Mathf.Clamp(sliderRowMinHeight, 24f, sliderRowHeight);
            sliderTrackHeight = Mathf.Max(1f, sliderTrackHeight);
            sliderHandleSize = Mathf.Max(8f, sliderHandleSize);

            if (applyInEditMode && !Application.isPlaying)
                ApplyThemeNow();
        }

        public void SetTargetRoot(Transform root)
        {
            targetRoot = root;
            ApplyThemeNow();
        }

        [ContextMenu("Appliquer le thème maintenant")]
        public void ApplyThemeNow()
        {
            if (isApplying) return;
            Transform root = targetRoot;
            if (root == null) return;

            isApplying = true;
            bool changed = false;
            try
            {
                Text[] texts = root.GetComponentsInChildren<Text>(true);
                for (int i = 0; i < texts.Length; i++)
                    if (texts[i] != null) changed |= ApplyTextStyle(texts[i]);

                Slider[] sliders = root.GetComponentsInChildren<Slider>(true);
                for (int i = 0; i < sliders.Length; i++)
                    if (sliders[i] != null) changed |= ApplySliderStyle(sliders[i]);

                if (overrideButtonColors)
                {
                    Button[] buttons = root.GetComponentsInChildren<Button>(true);
                    for (int i = 0; i < buttons.Length; i++)
                        if (buttons[i] != null) changed |= ApplyButtonStyle(buttons[i]);
                }

                if (overridePanelColors)
                {
                    Image[] images = root.GetComponentsInChildren<Image>(true);
                    for (int i = 0; i < images.Length; i++)
                    {
                        Image image = images[i];
                        if (image == null || image.GetComponent<Button>() != null) continue;
                        string objectName = image.gameObject.name;
                        Color desiredColor;
                        bool shouldApply = false;
                        if (objectName == "Customization_Panel")
                        {
                            desiredColor = mainPanelColor;
                            shouldApply = true;
                        }
                        else if (objectName.EndsWith("_PAGE") || objectName.Contains("_PAGE_"))
                        {
                            desiredColor = pagePanelColor;
                            shouldApply = true;
                        }
                        else desiredColor = image.color;
                        if (shouldApply && image.color != desiredColor)
                        {
                            image.color = desiredColor;
                            changed = true;
                        }
                    }
                }
            }
            finally
            {
                isApplying = false;
            }

#if UNITY_EDITOR
            if (changed && !Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }

        private bool ApplyTextStyle(Text text)
        {
            bool changed = false;
            if (overrideFontWhenAssigned && fontOverride != null && text.font != fontOverride)
            {
                text.font = fontOverride;
                changed = true;
            }

            string objectName = text.gameObject.name;
            string parentName = text.transform.parent != null ? text.transform.parent.name : string.Empty;
            Button parentButton = text.GetComponentInParent<Button>();
            bool isLargeTitle = objectName == "DOLL_TITLE";
            bool isSubtitle = objectName == "DOLL_SUBTITLE";
            bool isPanelTitle = objectName == "PANEL_TITLE";
            bool isSectionTitle = objectName.Contains("_TITLE");
            bool isLabel = objectName == "Label";
            bool isValue = objectName == "Value";
            bool isAvailability = objectName == "Availability";
            bool isStatus = objectName == "STATUS" || objectName.ToLowerInvariant().Contains("status");
            bool isInventoryName = objectName == "Name";
            bool isTab = parentButton != null && (parentName.StartsWith("TAB_") || parentName.StartsWith("SUBTAB_"));

            int desiredSize;
            if (isLargeTitle) desiredSize = largeTitleFontSize;
            else if (isSubtitle) desiredSize = subtitleFontSize;
            else if (isPanelTitle) desiredSize = panelTitleFontSize;
            else if (isAvailability) desiredSize = secondaryFontSize;
            else if (isValue) desiredSize = valueFontSize;
            else if (isStatus) desiredSize = statusFontSize;
            else if (isInventoryName) desiredSize = inventoryNameFontSize;
            else if (isTab) desiredSize = tabFontSize;
            else if (parentButton != null) desiredSize = buttonFontSize;
            else if (isLabel) desiredSize = labelFontSize;
            else if (isSectionTitle) desiredSize = sectionTitleFontSize;
            else desiredSize = defaultFontSize;

            Color desiredColor;
            if (isLargeTitle || isPanelTitle || isSectionTitle) desiredColor = titleTextColor;
            else if (isSubtitle) desiredColor = subtitleTextColor;
            else if (isAvailability || isInventoryName) desiredColor = secondaryTextColor;
            else if (isStatus) desiredColor = statusTextColor;
            else if (parentButton != null) desiredColor = buttonTextColor;
            else if (isLabel) desiredColor = labelTextColor;
            else if (isValue) desiredColor = valueTextColor;
            else desiredColor = defaultTextColor;

            if (text.fontSize != desiredSize)
            {
                text.fontSize = desiredSize;
                changed = true;
            }
            if (text.color != desiredColor)
            {
                text.color = desiredColor;
                changed = true;
            }
            return changed;
        }

        private bool ApplySliderStyle(Slider slider)
        {
            bool changed = false;
            Transform row = slider.transform.parent;
            while (row != null && !row.name.StartsWith("SliderRow_")) row = row.parent;
            if (row != null)
            {
                LayoutElement layout = row.GetComponent<LayoutElement>();
                if (layout != null)
                {
                    if (!Mathf.Approximately(layout.minHeight, sliderRowMinHeight))
                    {
                        layout.minHeight = sliderRowMinHeight;
                        changed = true;
                    }
                    if (!Mathf.Approximately(layout.preferredHeight, sliderRowHeight))
                    {
                        layout.preferredHeight = sliderRowHeight;
                        changed = true;
                    }
                }
            }

            Transform trackTransform = slider.transform.Find("Track");
            if (trackTransform != null)
            {
                Image trackImage = trackTransform.GetComponent<Image>();
                if (trackImage != null && trackImage.color != sliderTrackColor)
                {
                    trackImage.color = sliderTrackColor;
                    changed = true;
                }
                RectTransform trackRect = trackTransform as RectTransform;
                if (trackRect != null)
                {
                    Vector2 min = new Vector2(0f, 0.5f);
                    Vector2 max = new Vector2(1f, 0.5f);
                    Vector2 size = new Vector2(trackRect.sizeDelta.x, sliderTrackHeight);
                    Vector2 position = new Vector2(trackRect.anchoredPosition.x, 0f);
                    if (trackRect.anchorMin != min) { trackRect.anchorMin = min; changed = true; }
                    if (trackRect.anchorMax != max) { trackRect.anchorMax = max; changed = true; }
                    if (trackRect.sizeDelta != size) { trackRect.sizeDelta = size; changed = true; }
                    if (trackRect.anchoredPosition != position) { trackRect.anchoredPosition = position; changed = true; }
                }
            }

            if (slider.fillRect != null)
            {
                Image fillImage = slider.fillRect.GetComponent<Image>();
                if (fillImage != null && fillImage.color != sliderFillColor)
                {
                    fillImage.color = sliderFillColor;
                    changed = true;
                }
                RectTransform fillArea = slider.fillRect.parent as RectTransform;
                if (fillArea != null)
                {
                    Vector2 min = new Vector2(0f, 0.5f);
                    Vector2 max = new Vector2(1f, 0.5f);
                    Vector2 size = new Vector2(fillArea.sizeDelta.x, sliderTrackHeight);
                    Vector2 position = new Vector2(fillArea.anchoredPosition.x, 0f);
                    if (fillArea.anchorMin != min) { fillArea.anchorMin = min; changed = true; }
                    if (fillArea.anchorMax != max) { fillArea.anchorMax = max; changed = true; }
                    if (fillArea.sizeDelta != size) { fillArea.sizeDelta = size; changed = true; }
                    if (fillArea.anchoredPosition != position) { fillArea.anchoredPosition = position; changed = true; }
                }
            }

            if (slider.handleRect != null)
            {
                RectTransform handle = slider.handleRect;
                Vector2 size = new Vector2(sliderHandleSize, sliderHandleSize);
                if (handle.sizeDelta != size)
                {
                    handle.sizeDelta = size;
                    changed = true;
                }
                Image handleImage = handle.GetComponent<Image>();
                if (handleImage != null && handleImage.color != sliderHandleColor)
                {
                    handleImage.color = sliderHandleColor;
                    changed = true;
                }
            }
            return changed;
        }

        private bool ApplyButtonStyle(Button button)
        {
            string name = button.gameObject.name;
            Color normal = normalButtonColor;
            if (name.StartsWith("TAB_") || name.StartsWith("SUBTAB_")) normal = tabButtonColor;
            else if (name == "RESET_BUTTON") normal = secondaryButtonColor;
            else if (name == "CONFIRM_BUTTON") normal = primaryButtonColor;

            ColorBlock colors = button.colors;
            bool changed = false;
            if (colors.normalColor != normal) { colors.normalColor = normal; changed = true; }
            if (colors.highlightedColor != buttonHighlightedColor) { colors.highlightedColor = buttonHighlightedColor; changed = true; }
            if (colors.pressedColor != buttonPressedColor) { colors.pressedColor = buttonPressedColor; changed = true; }
            if (colors.selectedColor != buttonHighlightedColor) { colors.selectedColor = buttonHighlightedColor; changed = true; }
            if (colors.disabledColor != buttonDisabledColor) { colors.disabledColor = buttonDisabledColor; changed = true; }
            if (changed) button.colors = colors;
            return changed;
        }
    }
}
