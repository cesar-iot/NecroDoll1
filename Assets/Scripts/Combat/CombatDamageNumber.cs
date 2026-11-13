using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Optional animation behaviour for a project-authored world-space damage/healing number prefab.
/// Fonts, materials, layout, outline, background and other artwork stay editable on the prefab.
/// </summary>
public sealed class CombatDamageNumber : MonoBehaviour
{
    [Header("PREFAB REFERENCES")]
    [SerializeField] private TMP_Text tmpLabel;
    [SerializeField] private Text legacyLabel;
    [SerializeField] private CanvasGroup canvasGroup;
    [Header("ANIMATION")]
    [SerializeField, Min(0f)] private float extraRiseDistance = 0.9f;
    [SerializeField, Min(0f)] private float popScale = 0.12f;
    [SerializeField] private bool billboardToCamera = true;
    [SerializeField] private bool useUnscaledTime = true;

    private Vector3 startPosition;
    private Vector3 startScale;
    private float lifetime = 0.85f;
    private float elapsed;
    private float riseDistance;
    private bool initialized;

    private void Awake()
    {
        ResolveReferences();
    }

    public void Initialize(float amount, bool healing, Color damageColor, Color healingColor,
        float duration, float configuredRiseDistance, bool isCritical = false)
    {
        ResolveReferences();
        startPosition = transform.position;
        startScale = transform.localScale;
        lifetime = Mathf.Max(0.1f, duration);
        riseDistance = Mathf.Max(0f, configuredRiseDistance) + extraRiseDistance;
        elapsed = 0f;
        initialized = true;

        string value = (healing ? "+" : "-") + Mathf.Abs(amount).ToString("0.#") + (isCritical ? " CRIT!" : "");
        Color color = healing ? healingColor : damageColor;
        if (tmpLabel != null) { tmpLabel.text = value; tmpLabel.color = color; }
        if (legacyLabel != null) { legacyLabel.text = value; legacyLabel.color = color; }
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        gameObject.SetActive(true);
        enabled = true;
    }

    private void ResolveReferences()
    {
        if (tmpLabel == null) tmpLabel = GetComponentInChildren<TMP_Text>(true);
        if (legacyLabel == null) legacyLabel = GetComponentInChildren<Text>(true);
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
    }

    private void Update()
    {
        if (!initialized) return;
        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        elapsed += Mathf.Max(0f, dt);
        float t = Mathf.Clamp01(elapsed / lifetime);
        float ease = 1f - (1f - t) * (1f - t);
        transform.position = startPosition + Vector3.up * (riseDistance * ease);
        float pop = 1f + popScale * Mathf.Sin(Mathf.Clamp01(t * 5f) * Mathf.PI);
        transform.localScale = startScale * pop;

        float alpha = t < 0.25f ? 1f : 1f - Mathf.Clamp01((t - 0.25f) / 0.75f);
        if (canvasGroup != null) canvasGroup.alpha = alpha;
        else
        {
            if (tmpLabel != null) { Color c = tmpLabel.color; c.a = alpha; tmpLabel.color = c; }
            if (legacyLabel != null) { Color c = legacyLabel.color; c.a = alpha; legacyLabel.color = c; }
        }

        if (billboardToCamera)
        {
            Camera cam = Camera.main;
            if (cam != null) transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
        }
        if (elapsed >= lifetime) Destroy(gameObject);
    }
}
