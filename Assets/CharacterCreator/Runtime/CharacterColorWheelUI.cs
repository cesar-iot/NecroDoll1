using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    /// <summary>
    /// UGUI HSV picker. Assign a circular hue texture to the RawImage.
    /// Pointer angle selects Hue; optional sliders control Saturation and Brightness.
    /// One wheel can be reused for multiple color channels with SetColorChannelId.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RawImage))]
    public sealed class CharacterColorWheelUI : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private CharacterCreatorController controller;
        [SerializeField] private RawImage wheelImage;
        [SerializeField] private Slider saturationSlider;
        [SerializeField] private Slider brightnessSlider;
        [SerializeField] private Image colorPreview;
        [SerializeField] private string colorChannelId;
        [SerializeField] private float initialHue;
        [SerializeField] private float initialSaturation = 1f;
        [SerializeField] private float initialBrightness = 1f;
        [SerializeField] private bool initializeFromCharacter = true;

        private RectTransform wheelRect;
        private float hue;
        private float saturation = 1f;
        private float brightness = 1f;
        private bool initialized;

        public event Action<string> ColorChannelChanged;
        public string ColorChannelId { get { return colorChannelId; } }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static bool IsReasonable(Vector2 value)
        {
            const float maximumMagnitude = 1000000f;
            return IsFinite(value) && Mathf.Abs(value.x) <= maximumMagnitude && Mathf.Abs(value.y) <= maximumMagnitude;
        }

        private static bool IsFinite(Color value)
        {
            return IsFinite(value.r) && IsFinite(value.g) && IsFinite(value.b) && IsFinite(value.a);
        }

        private void OnValidate()
        {
            if (!IsFinite(initialHue)) initialHue = 0f;
            if (!IsFinite(initialSaturation)) initialSaturation = 1f;
            if (!IsFinite(initialBrightness)) initialBrightness = 1f;
            initialHue = Mathf.Repeat(initialHue, 1f);
            initialSaturation = Mathf.Clamp01(initialSaturation);
            initialBrightness = Mathf.Clamp01(initialBrightness);
        }

        private void Reset()
        {
            wheelImage = GetComponent<RawImage>();
        }

        private void OnEnable()
        {
            if (wheelImage == null) wheelImage = GetComponent<RawImage>();
            wheelRect = wheelImage != null ? wheelImage.rectTransform : transform as RectTransform;

            if (saturationSlider != null)
            {
                saturationSlider.onValueChanged.RemoveListener(OnSaturationChanged);
                saturationSlider.onValueChanged.AddListener(OnSaturationChanged);
            }
            if (brightnessSlider != null)
            {
                brightnessSlider.onValueChanged.RemoveListener(OnBrightnessChanged);
                brightnessSlider.onValueChanged.AddListener(OnBrightnessChanged);
            }

            InitializeFromCurrentChannel();
        }

        private void OnDisable()
        {
            if (saturationSlider != null) saturationSlider.onValueChanged.RemoveListener(OnSaturationChanged);
            if (brightnessSlider != null) brightnessSlider.onValueChanged.RemoveListener(OnBrightnessChanged);
        }

        /// <summary>Bind this wheel to another configured color channel, e.g. Skin, Hair, Shoes or Tops.</summary>
        public void SetColorChannelId(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                Debug.LogWarning("[Character Creator] ColorChannelId vide : la roue n'a pas été rebondée.", this);
                return;
            }

            if (string.Equals(colorChannelId, id, StringComparison.Ordinal))
            {
                InitializeFromCurrentChannel();
                return;
            }

            colorChannelId = id;
            initialized = false;
            InitializeFromCurrentChannel();
            if (ColorChannelChanged != null) ColorChannelChanged(colorChannelId);
        }

        public void InitializeFromCurrentChannel()
        {
            if (!initialized)
            {
                if (!IsFinite(initialHue)) initialHue = 0f;
                if (!IsFinite(initialSaturation)) initialSaturation = 1f;
                if (!IsFinite(initialBrightness)) initialBrightness = 1f;
                hue = Mathf.Repeat(initialHue, 1f);
                saturation = Mathf.Clamp01(initialSaturation);
                brightness = Mathf.Clamp01(initialBrightness);

                if (initializeFromCharacter && controller != null && !string.IsNullOrWhiteSpace(colorChannelId))
                {
                    Color current = controller.GetColor(colorChannelId);
                    if (IsFinite(current))
                        Color.RGBToHSV(current, out hue, out saturation, out brightness);
                }

                if (saturationSlider != null) saturationSlider.SetValueWithoutNotify(saturation);
                if (brightnessSlider != null) brightnessSlider.SetValueWithoutNotify(brightness);
                initialized = true;
            }

            UpdatePreviewAndApply(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            UpdateHueFromPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            UpdateHueFromPointer(eventData);
        }

        private void UpdateHueFromPointer(PointerEventData eventData)
        {
            if (wheelRect == null || eventData == null || !IsFinite(eventData.position)) return;
            Vector2 localPoint;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    wheelRect, eventData.position, eventData.pressEventCamera, out localPoint))
                return;

            Vector2 rectSize = wheelRect.rect.size;
            if (!IsReasonable(localPoint) || !IsReasonable(rectSize)) return;
            float halfSize = Mathf.Min(rectSize.x, rectSize.y) * 0.5f;
            if (!IsFinite(halfSize) || halfSize <= 0.001f) return;

            Vector2 centerOffset = localPoint - wheelRect.rect.center;
            if (centerOffset.sqrMagnitude > halfSize * halfSize * 1.25f) return;

            float angle = Mathf.Atan2(centerOffset.y, centerOffset.x) * Mathf.Rad2Deg;
            hue = Mathf.Repeat((angle + 360f) / 360f, 1f);
            UpdatePreviewAndApply(true);
        }

        private void OnSaturationChanged(float value)
        {
            if (!IsFinite(value)) return;
            saturation = Mathf.Clamp01(value);
            UpdatePreviewAndApply(true);
        }

        private void OnBrightnessChanged(float value)
        {
            if (!IsFinite(value)) return;
            brightness = Mathf.Clamp01(value);
            UpdatePreviewAndApply(true);
        }

        private void UpdatePreviewAndApply(bool applyToCharacter)
        {
            if (!IsFinite(hue) || !IsFinite(saturation) || !IsFinite(brightness)) return;
            Color color = Color.HSVToRGB(hue, saturation, brightness);
            if (!IsFinite(color)) return;
            if (colorPreview != null) colorPreview.color = color;

            if (applyToCharacter && controller != null && !string.IsNullOrWhiteSpace(colorChannelId))
                controller.SetColor(colorChannelId, color);
        }

        public void SetHSV(float newHue, float newSaturation, float newBrightness)
        {
            if (!IsFinite(newHue) || !IsFinite(newSaturation) || !IsFinite(newBrightness)) return;
            hue = Mathf.Repeat(newHue, 1f);
            saturation = Mathf.Clamp01(newSaturation);
            brightness = Mathf.Clamp01(newBrightness);
            if (saturationSlider != null) saturationSlider.SetValueWithoutNotify(saturation);
            if (brightnessSlider != null) brightnessSlider.SetValueWithoutNotify(brightness);
            UpdatePreviewAndApply(true);
        }
    }
}
