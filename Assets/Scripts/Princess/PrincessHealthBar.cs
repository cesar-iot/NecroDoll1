using UnityEngine;
using UnityEngine.UI;

/// <summary>Updates the scene-authored Princess health Image fill and/or Slider; creates no HUD.</summary>
public class PrincessHealthBar : MonoBehaviour
{
    [SerializeField] private Image fill;
    [SerializeField] private Slider slider;
    private PrincessHealth princessHealth;

    public bool HasValidBinding =>
        (fill != null && fill.gameObject.activeInHierarchy) ||
        (slider != null && slider.gameObject.activeInHierarchy);

    private void Awake() { ResolveBindings(); }
    private void Start() { ResolveHealth(); UpdateHealthBar(); }
    private void OnEnable() { ResolveBindings(); ResolveHealth(); }

    private void Update()
    {
        if (fill == null || slider == null) ResolveBindings();
        if (princessHealth == null) ResolveHealth();
        UpdateHealthBar();
    }

    private void ResolveBindings()
    {
        if (slider == null)
        {
            slider = GetComponent<Slider>();
            if (slider == null) slider = GetComponentInChildren<Slider>(true);
        }
        if (fill == null && slider != null && slider.fillRect != null)
        {
            fill = slider.fillRect.GetComponent<Image>();
            if (fill == null) fill = slider.fillRect.GetComponentInChildren<Image>(true);
        }
        if (fill == null)
        {
            Transform[] children = GetComponentsInChildren<Transform>(true);
            foreach (Transform child in children)
            {
                if (child == transform || !child.name.ToLowerInvariant().Contains("fill")) continue;
                Image candidate = child.GetComponent<Image>();
                if (candidate != null) { fill = candidate; break; }
            }
            if (fill == null && name.ToLowerInvariant().Contains("fill")) fill = GetComponent<Image>();
        }

        ConfigureFill(fill, IsManagedBySlider());
    }

    // Unity's Slider already resizes its fillRect. If the Image is that fill, configuring
    // Image.Type.Filled as well would multiply the percentage and make the bar appear empty.
    private bool IsManagedBySlider()
    {
        if (fill == null || slider == null || slider.fillRect == null) return false;
        Transform fillTransform = fill.transform;
        Transform sliderFill = slider.fillRect;
        return fillTransform == sliderFill || fillTransform.IsChildOf(sliderFill);
    }

    private static void ConfigureFill(Image image, bool sliderManaged)
    {
        if (image == null) return;
        if (sliderManaged)
        {
            image.type = Image.Type.Simple;
            return;
        }
        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Horizontal;
        image.fillOrigin = (int)Image.OriginHorizontal.Left;
        image.fillAmount = Mathf.Clamp01(image.fillAmount);
    }

    private void ResolveHealth()
    {
        if (princessHealth == null) princessHealth = FindAnyObjectByType<PrincessHealth>();
    }

    private void UpdateHealthBar()
    {
        if (princessHealth == null) return;
        float percent = princessHealth.GetHealthPercent();
        if (slider != null) slider.normalizedValue = percent;
        if (fill != null && !IsManagedBySlider()) fill.fillAmount = percent;
    }
}
