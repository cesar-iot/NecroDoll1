using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Compact HSV editor: a clickable color preview opens three horizontal sliders.
    /// The component upgrades legacy scene instances at runtime, so existing scenes
    /// do not need to be rebuilt and their serialized references remain usable.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorColorWheelUI : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public DollCreatorManager manager;
        public string channelId = "skin";

        // Legacy serialized fields are retained for existing DollCreator scenes.
        public RawImage wheelImage;
        public RectTransform wheelRect;
        public RectTransform marker;
        public Slider hueSlider;
        public Text channelLabel;

        [Header("HSV controls (created automatically when empty)")]
        public Slider saturationSlider;
        public Slider valueSlider;
        public Image previewImage;
        public GameObject controlsPanel;

        private float hue = 0.08f;
        private float saturation;
        private float value = 1f;
        private DollCreatorColorWheelLabelInput labelInput;
        private bool originalLabelRaycastTarget;
        private bool capturedLabelRaycastTarget;
        private RawImage hueTrack;
        private RawImage saturationTrack;
        private RawImage valueTrack;
        private Texture2D saturationTexture;
        private Texture2D valueTexture;
        private const int GradientWidth = 128;

        private void Awake()
        {
            if (hueSlider == null) hueSlider = GetComponentInChildren<Slider>(true);
            if (hueSlider == null)
            {
                Debug.LogWarning("[Doll Creator] Aucun slider HSV n'est assigné à " + name + ".", this);
                return;
            }

            ConfigureLegacyObjects();
            BuildCompactColorEditor();
            ConfigureZoneCycleButton();
            RefreshFromManager();
        }

        private void Start() => RefreshFromManager();

        private void OnDestroy()
        {
            if (hueSlider != null) hueSlider.onValueChanged.RemoveListener(OnHueChanged);
            if (saturationSlider != null) saturationSlider.onValueChanged.RemoveListener(OnSaturationChanged);
            if (valueSlider != null) valueSlider.onValueChanged.RemoveListener(OnValueChanged);
            if (labelInput != null) labelInput.owner = null;
            if (saturationTexture != null) Destroy(saturationTexture);
            if (valueTexture != null) Destroy(valueTexture);
        }

        private void ConfigureLegacyObjects()
        {
            if (wheelImage != null) wheelImage.gameObject.SetActive(false);
            if (marker != null) marker.gameObject.SetActive(false);
            if (channelLabel != null)
            {
                RectTransform labelRect = channelLabel.rectTransform;
                labelRect.anchorMin = new Vector2(0.04f, 0.72f);
                labelRect.anchorMax = new Vector2(0.96f, 0.98f);
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
            }
        }

        private void BuildCompactColorEditor()
        {
            Transform root = transform;
            if (previewImage == null)
            {
                GameObject preview = new GameObject("ColorPreview", typeof(RectTransform), typeof(Image), typeof(Button));
                preview.transform.SetParent(root, false);
                previewImage = preview.GetComponent<Image>();
                Button button = preview.GetComponent<Button>();
                button.targetGraphic = previewImage;
                button.onClick.AddListener(ToggleControls);
                RectTransform previewRect = preview.GetComponent<RectTransform>();
                previewRect.anchorMin = new Vector2(0.04f, 0.40f);
                previewRect.anchorMax = new Vector2(0.96f, 0.62f);
                previewRect.offsetMin = new Vector2(0f, 1f);
                previewRect.offsetMax = new Vector2(0f, -1f);
            }

            if (controlsPanel == null)
            {
                controlsPanel = new GameObject("HSVControls", typeof(RectTransform), typeof(Image));
                controlsPanel.transform.SetParent(root, false);
                Image background = controlsPanel.GetComponent<Image>();
                background.color = new Color(0.07f, 0.08f, 0.10f, 0.96f);
                background.raycastTarget = true;
                RectTransform panelRect = controlsPanel.GetComponent<RectTransform>();
                panelRect.anchorMin = new Vector2(0.04f, 0.02f);
                panelRect.anchorMax = new Vector2(0.96f, 0.37f);
                panelRect.offsetMin = Vector2.zero;
                panelRect.offsetMax = Vector2.zero;
                controlsPanel.SetActive(false);
            }

            // Older scenes serialized valueSlider as the original single Hue slider.
            // Do not reuse that same object for the new Value control.
            if (saturationSlider == hueSlider) saturationSlider = null;
            if (valueSlider == hueSlider) valueSlider = null;

            hueSlider.transform.SetParent(controlsPanel.transform, false);
            ConfigureSlider(hueSlider, "Hue", 0.70f, 0.96f);
            saturationSlider = saturationSlider != null
                ? saturationSlider
                : Instantiate(hueSlider, controlsPanel.transform, false);
            saturationSlider.gameObject.name = "SaturationSlider";
            ConfigureSlider(saturationSlider, "Saturation", 0.37f, 0.63f);
            valueSlider = valueSlider != null
                ? valueSlider
                : Instantiate(hueSlider, controlsPanel.transform, false);
            valueSlider.gameObject.name = "ValueSlider";
            ConfigureSlider(valueSlider, "Value", 0.04f, 0.30f);

            hueSlider.minValue = saturationSlider.minValue = valueSlider.minValue = 0f;
            hueSlider.maxValue = saturationSlider.maxValue = valueSlider.maxValue = 1f;
            hueSlider.wholeNumbers = saturationSlider.wholeNumbers = valueSlider.wholeNumbers = false;
            hueSlider.onValueChanged.RemoveListener(OnHueChanged);
            saturationSlider.onValueChanged.RemoveListener(OnSaturationChanged);
            valueSlider.onValueChanged.RemoveListener(OnValueChanged);
            hueSlider.onValueChanged.AddListener(OnHueChanged);
            saturationSlider.onValueChanged.AddListener(OnSaturationChanged);
            valueSlider.onValueChanged.AddListener(OnValueChanged);

            hueTrack = GetTrack(hueSlider);
            saturationTrack = GetTrack(saturationSlider);
            valueTrack = GetTrack(valueSlider);
            UpdateGradients();
        }

        private void ConfigureSlider(Slider slider, string label, float minY, float maxY)
        {
            if (slider == null) return;
            RectTransform rect = slider.GetComponent<RectTransform>();
            // Reserve a small strip below the slider for endpoint explanations.
            rect.anchorMin = new Vector2(0.24f, minY + 0.075f);
            rect.anchorMax = new Vector2(0.98f, maxY - 0.025f);
            rect.offsetMin = new Vector2(0f, 0f);
            rect.offsetMax = new Vector2(0f, 0f);

            Text rowLabel = FindRowLabel(slider.transform);
            if (rowLabel == null)
            {
                GameObject labelObject = new GameObject(label + "Label", typeof(RectTransform), typeof(Text));
                labelObject.transform.SetParent(controlsPanel.transform, false);
                rowLabel = labelObject.GetComponent<Text>();
            }
            rowLabel.text = label;
            rowLabel.font = channelLabel != null ? channelLabel.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rowLabel.fontSize = 11;
            rowLabel.color = Color.white;
            rowLabel.alignment = TextAnchor.MiddleLeft;
            rowLabel.raycastTarget = false;
            RectTransform labelRect = rowLabel.rectTransform;
            labelRect.anchorMin = new Vector2(0.02f, minY);
            labelRect.anchorMax = new Vector2(0.23f, maxY);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            string leftCaption;
            string rightCaption;
            switch (label)
            {
                case "Hue":
                    leftCaption = "ROUGE";
                    rightCaption = "ROUGE";
                    break;
                case "Saturation":
                    leftCaption = "GRIS";
                    rightCaption = "INTENSE";
                    break;
                default:
                    leftCaption = "NOIR";
                    rightCaption = "BLANC";
                    break;
            }

            CreateEndpointCaption(slider.name + "LeftCaption", leftCaption,
                new Vector2(0.24f, minY), new Vector2(0.60f, minY + 0.075f), TextAnchor.MiddleLeft);
            CreateEndpointCaption(slider.name + "RightCaption", rightCaption,
                new Vector2(0.60f, minY), new Vector2(0.98f, minY + 0.075f), TextAnchor.MiddleRight);
        }

        private void CreateEndpointCaption(string objectName, string caption, Vector2 anchorMin,
            Vector2 anchorMax, TextAnchor alignment)
        {
            Transform existing = controlsPanel.transform.Find(objectName);
            Text captionText;
            if (existing != null)
            {
                captionText = existing.GetComponent<Text>();
                if (captionText == null) captionText = existing.gameObject.AddComponent<Text>();
            }
            else
            {
                GameObject captionObject = new GameObject(objectName, typeof(RectTransform), typeof(Text));
                captionObject.transform.SetParent(controlsPanel.transform, false);
                captionText = captionObject.GetComponent<Text>();
            }

            captionText.text = caption;
            captionText.font = channelLabel != null ? channelLabel.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            captionText.fontSize = 8;
            captionText.color = new Color(0.82f, 0.84f, 0.88f, 0.9f);
            captionText.alignment = alignment;
            captionText.raycastTarget = false;
            RectTransform captionRect = captionText.rectTransform;
            captionRect.anchorMin = anchorMin;
            captionRect.anchorMax = anchorMax;
            captionRect.offsetMin = Vector2.zero;
            captionRect.offsetMax = Vector2.zero;
        }

        private static Text FindRowLabel(Transform sliderRoot)
        {
            Text[] texts = sliderRoot.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
                if (texts[i].gameObject.name.EndsWith("Label")) return texts[i];
            return null;
        }

        private static RawImage GetTrack(Slider slider)
        {
            if (slider == null) return null;

            Transform sliderTransform = slider.transform;
            if (sliderTransform == null) return null;

            Transform track = sliderTransform.Find("Track");
            if (track == null)
            {
                GameObject trackObject = new GameObject("Track", typeof(RectTransform), typeof(RawImage));
                track = trackObject.transform;
                track.SetParent(sliderTransform, false);
            }

            // Normalize pre-existing tracks too. Older scene instances may already
            // contain a Track with stale anchors or an Image that paints over the HSV map.
            RectTransform trackRect = track.GetComponent<RectTransform>();
            if (trackRect != null)
            {
                trackRect.anchorMin = new Vector2(0f, 0.35f);
                trackRect.anchorMax = new Vector2(1f, 0.65f);
                trackRect.offsetMin = Vector2.zero;
                trackRect.offsetMax = Vector2.zero;
            }
            track.SetAsFirstSibling();

            Image legacyTrackImage = track.GetComponent<Image>();
            if (legacyTrackImage != null) legacyTrackImage.enabled = false;

            RawImage image = track.GetComponent<RawImage>();
            if (image == null) image = track.gameObject.AddComponent<RawImage>();
            if (image == null) return null;

            image.raycastTarget = false;
            image.color = Color.white;

            // The stock Unity Slider background/fill is drawn above a first-sibling
            // track, hiding the HSV texture. Hide those stock graphics and keep the
            // handle visible so the generated gradient is the actual slider track.
            Transform background = sliderTransform.Find("Background");
            if (background != null)
            {
                Image backgroundImage = background.GetComponent<Image>();
                if (backgroundImage != null) backgroundImage.enabled = false;
            }

            Transform fillArea = sliderTransform.Find("Fill Area");
            if (fillArea != null)
            {
                Image fillImage = fillArea.GetComponentInChildren<Image>(true);
                if (fillImage != null) fillImage.enabled = false;
            }

            Transform handleArea = sliderTransform.Find("Handle Slide Area");
            if (handleArea != null)
            {
                Image handleImage = handleArea.GetComponentInChildren<Image>(true);
                if (handleImage != null) handleImage.color = Color.white;
            }

            slider.transition = Selectable.Transition.None;
            return image;
        }

        private void ConfigureZoneCycleButton()
        {
            if (channelLabel == null) return;
            if (!capturedLabelRaycastTarget)
            {
                originalLabelRaycastTarget = channelLabel.raycastTarget;
                capturedLabelRaycastTarget = true;
            }
            bool supportsAssetPalette = channelId == "clothing" || channelId == "accessories" || channelId == "hair";
            if (!supportsAssetPalette)
            {
                if (labelInput != null) labelInput.owner = null;
                channelLabel.raycastTarget = originalLabelRaycastTarget;
                return;
            }
            labelInput = channelLabel.GetComponent<DollCreatorColorWheelLabelInput>();
            if (labelInput == null) labelInput = channelLabel.gameObject.AddComponent<DollCreatorColorWheelLabelInput>();
            labelInput.owner = this;
            channelLabel.raycastTarget = true;
        }

        public void CycleZoneFromLabel()
        {
            if (manager != null && (channelId == "clothing" || channelId == "accessories")) manager.CycleColorZone();
        }

        public void ToggleGlobalPaletteFromLabel()
        {
            if (manager != null && (channelId == "clothing" || channelId == "accessories" || channelId == "hair")) manager.ToggleGlobalPaletteEditing();
        }

        public void ClearAssetOverrideFromLabel()
        {
            if (manager != null && (channelId == "clothing" || channelId == "accessories" || channelId == "hair") &&
                !manager.IsEditingGlobalColor(channelId)) manager.ClearSelectedItemColorOverride();
        }

        public void SetChannel(string newChannelId)
        {
            if (string.IsNullOrWhiteSpace(newChannelId)) return;
            channelId = newChannelId;
            ConfigureZoneCycleButton();
            RefreshFromManager();
        }

        public void RefreshFromManager()
        {
            if (manager == null) return;
            Color color = manager.GetColor(channelId);
            float h, s, v;
            Color.RGBToHSV(color, out h, out s, out v);
            if (color.maxColorComponent > 0.0001f)
            {
                if (s > 0.0001f || channelId != "skin") hue = h;
                saturation = s;
            }
            value = v;
            if (hueSlider != null) hueSlider.SetValueWithoutNotify(hue);
            if (saturationSlider != null) saturationSlider.SetValueWithoutNotify(saturation);
            if (valueSlider != null) valueSlider.SetValueWithoutNotify(value);
            UpdatePreview(color);
            UpdateGradients();
            if (channelLabel != null)
            {
                string label = ChannelDisplayName(channelId);
                if (channelId == "clothing" || channelId == "accessories")
                    label += " — " + ColorZoneDisplayName(manager.activeColorZone) + " · " + (manager.IsEditingGlobalColor(channelId) ? "GLOBAL" : "ASSET");
                else if (channelId == "hair") label += " · " + (manager.IsEditingGlobalColor("hair") ? "GLOBAL" : "ASSET");
                channelLabel.text = label;
            }
        }

        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }

        private void ToggleControls()
        {
            if (controlsPanel != null) controlsPanel.SetActive(!controlsPanel.activeSelf);
        }

        private void OnHueChanged(float newHue)
        {
            hue = Mathf.Clamp01(newHue);
            ApplyColor();
        }

        private void OnSaturationChanged(float newSaturation)
        {
            saturation = Mathf.Clamp01(newSaturation);
            ApplyColor();
        }

        private void OnValueChanged(float newValue)
        {
            value = Mathf.Clamp01(newValue);
            ApplyColor();
        }

        private void ApplyColor()
        {
            Color color = Color.HSVToRGB(hue, saturation, value);
            UpdatePreview(color);
            UpdateGradients();
            if (manager != null) manager.SetColor(channelId, color);
        }

        private void UpdatePreview(Color color)
        {
            if (previewImage != null) previewImage.color = color;
        }

        private void UpdateGradients()
        {
            if (hueTrack != null) hueTrack.texture = BuildGradientTexture(0);
            if (saturationTrack != null) saturationTrack.texture = BuildGradientTexture(1);
            if (valueTrack != null) valueTrack.texture = BuildGradientTexture(2);
        }

        private Texture2D BuildGradientTexture(int mode)
        {
            Texture2D texture = mode == 1 ? saturationTexture : mode == 2 ? valueTexture : null;
            if (mode == 0 && hueTrack != null && hueTrack.texture != null) return hueTrack.texture as Texture2D;
            if (texture == null)
            {
                texture = new Texture2D(GradientWidth, 1, TextureFormat.RGBA32, false, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                if (mode == 1) saturationTexture = texture;
                else if (mode == 2) valueTexture = texture;
            }
            Color[] pixels = new Color[GradientWidth];
            for (int i = 0; i < GradientWidth; i++)
            {
                float t = i / (float)(GradientWidth - 1);
                if (mode == 0) pixels[i] = Color.HSVToRGB(t, 1f, 1f);
                else if (mode == 1) pixels[i] = Color.HSVToRGB(hue, t, value);
                else pixels[i] = Color.HSVToRGB(hue, saturation, t);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static string ColorZoneDisplayName(DollCreatorColorZone zone)
        {
            switch (zone)
            {
                case DollCreatorColorZone.X: return "MAIN COLOR";
                case DollCreatorColorZone.Y: return "SECONDARY COLOR";
                default: return "ACCENT COLOR";
            }
        }

        private static string ChannelDisplayName(string id)
        {
            switch (id)
            {
                case "skin": return "COULEUR DE PEAU";
                case "eyes": return "COULEUR DES IRIS";
                case "hair": return "COULEUR DES CHEVEUX";
                case "clothing": return "COULEUR DES VÊTEMENTS";
                case "accessories": return "COULEUR DES ACCESSOIRES";
                default: return id.ToUpperInvariant();
            }
        }
    }
}