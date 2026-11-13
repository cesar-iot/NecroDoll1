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
        public Slider valueSlider;
        public Text channelLabel;

        private float hue;
        private float saturation;
        private float value = 1f;
        private const int TextureSize = 256;
        private static Texture2D sharedWheelTexture;
        private DollCreatorColorWheelLabelInput labelInput;
        private Color baseWheelTint = Color.white;
        private bool originalLabelRaycastTarget;
        private bool capturedLabelRaycastTarget;

        private void Awake()
        {
            if (wheelRect == null && wheelImage != null) wheelRect = wheelImage.rectTransform;
            if (wheelImage != null)
            {
                baseWheelTint = wheelImage.color;
                wheelImage.texture = GetWheelTexture();
            }
            if (valueSlider != null)
            {
                valueSlider.minValue = 0f;
                valueSlider.maxValue = 1f;
                valueSlider.onValueChanged.RemoveListener(OnValueChanged);
                valueSlider.onValueChanged.AddListener(OnValueChanged);
            }
            ConfigureZoneCycleButton();
            RefreshFromManager();
        }

        private void Start()
        {
            // Start runs after every scene Awake, so the central manager has initialized its defaults.
            RefreshFromManager();
        }

        private void OnDestroy()
        {
            if (valueSlider != null) valueSlider.onValueChanged.RemoveListener(OnValueChanged);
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
            if (manager != null && (channelId == "clothing" || channelId == "accessories"))
                manager.CycleColorZone();
        }

        public void ToggleGlobalPaletteFromLabel()
        {
            if (manager != null && (channelId == "clothing" || channelId == "accessories" || channelId == "hair"))
                manager.ToggleGlobalPaletteEditing();
        }

        public void ClearAssetOverrideFromLabel()
        {
            if (manager == null) return;
            if ((channelId == "clothing" || channelId == "accessories" || channelId == "hair") &&
                !manager.IsEditingGlobalColor(channelId))
                manager.ClearSelectedItemColorOverride();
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
            float refreshedHue;
            float refreshedSaturation;
            float refreshedValue;
            Color.RGBToHSV(color, out refreshedHue, out refreshedSaturation, out refreshedValue);
            // Pure black has no recoverable hue/saturation. Keep the last selection so the
            // user can move the value slider back up without losing the chosen colour.
            if (color.maxColorComponent > 0.0001f)
            {
                hue = refreshedHue;
                saturation = refreshedSaturation;
            }
            value = refreshedValue;
            if (valueSlider != null) valueSlider.SetValueWithoutNotify(Mathf.Clamp(value, valueSlider.minValue, valueSlider.maxValue));
            UpdateWheelBrightness();
            UpdateMarker();
            if (channelLabel != null)
            {
                string label = ChannelDisplayName(channelId);
                if (channelId == "clothing" || channelId == "accessories")
                {
                    string mode = manager.IsEditingGlobalColor(channelId) ? "GLOBAL" : "ASSET";
                    label += " — " + manager.activeColorZone.ToString().ToUpperInvariant() + " · " + mode;
                }
                else if (channelId == "hair")
                {
                    label += " · " + (manager.IsEditingGlobalColor("hair") ? "GLOBAL" : "ASSET");
                }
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
            float radius = Mathf.Min(wheelRect.rect.width, wheelRect.rect.height) * 0.5f;
            if (radius <= 1f) return;
            Vector2 normalized = local / radius;
            saturation = Mathf.Clamp01(normalized.magnitude);
            if (normalized.sqrMagnitude > 0.00001f)
                hue = Mathf.Repeat(Mathf.Atan2(normalized.y, normalized.x) / (Mathf.PI * 2f), 1f);
            UpdateMarker();
            UpdateWheelBrightness();
            ApplyColor();
        }

        private void OnValueChanged(float newValue)
        {
            value = Mathf.Clamp01(newValue);
            UpdateWheelBrightness();
            ApplyColor();
        }

        private void UpdateWheelBrightness()
        {
            if (wheelImage != null)
            {
                // The generated HSV wheel is authored at V=1. Tinting the RawImage with
                // the current HSV value makes the visible wheel follow the brightness slider.
                // Keep its original alpha so the circular transparent edge remains unchanged.
                wheelImage.color = new Color(baseWheelTint.r * value, baseWheelTint.g * value,
                    baseWheelTint.b * value, baseWheelTint.a);
            }

            // The filled part of the value slider previews the selected hue/saturation/value.
            // This replaces the old permanently-white fill with the actual selected colour.
            if (valueSlider != null && valueSlider.fillRect != null)
            {
                Image fillImage = valueSlider.fillRect.GetComponent<Image>();
                if (fillImage != null)
                    fillImage.color = Color.HSVToRGB(hue, saturation, value);
            }
        }

        private void ApplyColor()
        {
            if (manager == null) return;
            manager.SetColor(channelId, Color.HSVToRGB(hue, saturation, value));
        }

        private void UpdateMarker()
        {
            if (marker == null || wheelRect == null) return;
            float radius = Mathf.Min(wheelRect.rect.width, wheelRect.rect.height) * 0.5f;
            float angle = hue * Mathf.PI * 2f;
            marker.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (saturation * radius);
        }

        private static Texture2D GetWheelTexture()
        {
            if (sharedWheelTexture != null) return sharedWheelTexture;
            Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, true);
            texture.name = "DollCreator_HSV_Wheel_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color[] pixels = new Color[TextureSize * TextureSize];
            float center = (TextureSize - 1) * 0.5f;
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float nx = (x - center) / center;
                    float ny = (y - center) / center;
                    float distance = Mathf.Sqrt(nx * nx + ny * ny);
                    int index = y * TextureSize + x;
                    if (distance > 1f)
                    {
                        pixels[index] = Color.clear;
                        continue;
                    }
                    float hue = Mathf.Repeat(Mathf.Atan2(ny, nx) / (Mathf.PI * 2f), 1f);
                    pixels[index] = Color.HSVToRGB(hue, Mathf.Clamp01(distance), 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            sharedWheelTexture = texture;
            return sharedWheelTexture;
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
