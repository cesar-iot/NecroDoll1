using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    [DisallowMultipleComponent]
    public sealed class DollCreatorColorWheelUI : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public DollCreatorManager manager;
        public string channelId = "skin";
        public RawImage wheelImage;
        public RectTransform wheelRect;
        public RectTransform marker;
        public Slider hueSlider;
        public Text channelLabel;

        private float hue = 0.08f;
        private float saturation;
        private float value = 1f;
        private const int TextureSize = 256;
        private static Texture2D sharedSquareTexture;
        private static Texture2D sharedHueTexture;
        private DollCreatorColorWheelLabelInput labelInput;
        private bool originalLabelRaycastTarget;
        private bool capturedLabelRaycastTarget;

        private void Awake()
        {
            if (wheelRect == null && wheelImage != null) wheelRect = wheelImage.rectTransform;
            if (wheelImage != null) wheelImage.texture = GetSquareTexture();
            if (hueSlider != null)
            {
                hueSlider.minValue = 0f;
                hueSlider.maxValue = 1f;
                hueSlider.onValueChanged.RemoveListener(OnHueChanged);
                hueSlider.onValueChanged.AddListener(OnHueChanged);
                if (hueSlider.transform.Find("Track") is RectTransform track)
                {
                    RawImage gradient = track.GetComponent<RawImage>();
                    if (gradient == null) gradient = track.gameObject.AddComponent<RawImage>();
                    gradient.texture = GetHueTexture();
                    gradient.raycastTarget = false;
                }
            }
            ConfigureZoneCycleButton();
            RefreshFromManager();
        }

        private void Start() => RefreshFromManager();

        private void OnDestroy()
        {
            if (hueSlider != null) hueSlider.onValueChanged.RemoveListener(OnHueChanged);
            if (labelInput != null) labelInput.owner = null;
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
                // Preserve the last hue when the selected color is neutral.
                if (s > 0.0001f || channelId != "skin") hue = h;
                saturation = s;
            }
            value = v;
            if (hueSlider != null) hueSlider.SetValueWithoutNotify(hue);
            UpdateSquare();
            UpdateMarker();
            if (channelLabel != null)
            {
                string label = ChannelDisplayName(channelId);
                if (channelId == "clothing" || channelId == "accessories")
                    label += " — " + manager.activeColorZone.ToString().ToUpperInvariant() + " · " + (manager.IsEditingGlobalColor(channelId) ? "GLOBAL" : "ASSET");
                else if (channelId == "hair") label += " · " + (manager.IsEditingGlobalColor("hair") ? "GLOBAL" : "ASSET");
                channelLabel.text = label;
            }
        }

        public void OnPointerDown(PointerEventData eventData) => UpdateFromPointer(eventData);
        public void OnDrag(PointerEventData eventData) => UpdateFromPointer(eventData);

        private void UpdateFromPointer(PointerEventData eventData)
        {
            if (wheelRect == null || manager == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(wheelRect, eventData.position, eventData.pressEventCamera, out local)) return;
            Rect rect = wheelRect.rect;
            saturation = Mathf.Clamp01((local.x - rect.xMin) / Mathf.Max(1f, rect.width));
            value = Mathf.Clamp01((local.y - rect.yMin) / Mathf.Max(1f, rect.height));
            UpdateMarker();
            ApplyColor();
        }

        private void OnHueChanged(float newHue)
        {
            hue = Mathf.Clamp01(newHue);
            UpdateSquare();
            ApplyColor();
        }

        private void UpdateSquare()
        {
            if (wheelImage != null) wheelImage.texture = GetSquareTexture(hue);
            if (hueSlider != null && hueSlider.fillRect != null)
            {
                Image fill = hueSlider.fillRect.GetComponent<Image>();
                if (fill != null) fill.color = Color.HSVToRGB(hue, 1f, 1f);
            }
        }

        private void ApplyColor()
        {
            if (manager != null) manager.SetColor(channelId, Color.HSVToRGB(hue, saturation, value));
        }

        private void UpdateMarker()
        {
            if (marker == null || wheelRect == null) return;
            Rect rect = wheelRect.rect;
            marker.anchoredPosition = new Vector2(
                rect.xMin + saturation * rect.width,
                rect.yMin + value * rect.height);
        }

        private static Texture2D GetSquareTexture(float selectedHue = -1f)
        {
            if (selectedHue < 0f && sharedSquareTexture != null) return sharedSquareTexture;
            Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, true);
            texture.name = "DollCreator_HSV_Square_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color[] pixels = new Color[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            for (int x = 0; x < TextureSize; x++)
                pixels[y * TextureSize + x] = Color.HSVToRGB(selectedHue < 0f ? 0.08f : selectedHue,
                    x / (float)(TextureSize - 1), y / (float)(TextureSize - 1));
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            if (selectedHue < 0f) sharedSquareTexture = texture;
            return texture;
        }

        private static Texture2D GetHueTexture()
        {
            if (sharedHueTexture != null) return sharedHueTexture;
            Texture2D texture = new Texture2D(TextureSize, 1, TextureFormat.RGBA32, false, true);
            texture.name = "DollCreator_Hue_Gradient_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color[] pixels = new Color[TextureSize];
            for (int x = 0; x < TextureSize; x++) pixels[x] = Color.HSVToRGB(x / (float)(TextureSize - 1), 1f, 1f);
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            sharedHueTexture = texture;
            return texture;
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