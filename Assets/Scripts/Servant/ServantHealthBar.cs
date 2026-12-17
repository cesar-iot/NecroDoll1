using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Servant version of EnemyHealthBar. Attach this to an existing world-space health-bar
/// object under the servant prefab and provide a child Image named "Fill" (or assign it).
/// It deliberately does not create a Canvas or a second HUD at runtime.
/// </summary>
[DisallowMultipleComponent]
public class ServantHealthBar : MonoBehaviour
{
    [Header("REFERENCES")]
    [SerializeField] private ServantController servantController;
    [SerializeField] private Image fillImage;

    [Header("DISPLAY")]
    [SerializeField] private bool hideWhenDead = true;

    private Camera mainCamera;
    private Canvas healthBarCanvas;
    private bool hasReportedMissingReference;

    private void Awake()
    {
        mainCamera = Camera.main;
        healthBarCanvas = GetComponent<Canvas>();

        if (servantController == null)
            servantController = GetComponentInParent<ServantController>();

        if (fillImage == null)
        {
            Transform fill = transform.Find("Fill");
            if (fill != null)
                fillImage = fill.GetComponent<Image>();
        }
    }

    private void Start()
    {
        if (servantController == null)
        {
            ReportMissingReference("ServantController introuvable dans les parents. Place cette barre sous la racine du prefab du serviteur.");
            return;
        }

        if (fillImage == null)
        {
            ReportMissingReference("Image Fill introuvable. Assigne l'Image Fill dans l'Inspector ou crée un enfant nommé Fill.");
            return;
        }

        UpdateHealthBar();
        FaceCamera();
    }

    private void Update()
    {
        // World-space servant health canvases can otherwise remain visible over the full-screen map.
        if (healthBarCanvas != null)
            healthBarCanvas.enabled = !WorldMapOverlay.IsOpen;

        if (servantController == null || fillImage == null)
            return;

        UpdateHealthBar();
        FaceCamera();
    }

    private void UpdateHealthBar()
    {
        float maxHealth = servantController.GetMaxHealth();
        if (maxHealth <= 0f)
            return;

        float currentHealth = servantController.GetCurrentHealth();
        fillImage.fillAmount = Mathf.Clamp01(currentHealth / maxHealth);

        if (hideWhenDead && servantController.IsDead())
            gameObject.SetActive(false);
    }

    private void FaceCamera()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        transform.LookAt(
            transform.position + mainCamera.transform.rotation * Vector3.forward,
            mainCamera.transform.rotation * Vector3.up);
    }

    private void ReportMissingReference(string message)
    {
        if (hasReportedMissingReference) return;
        hasReportedMissingReference = true;
        Debug.LogError("ServantHealthBar : " + message, this);
    }
}
