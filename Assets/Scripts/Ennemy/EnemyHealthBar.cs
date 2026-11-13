using UnityEngine;
using UnityEngine.UI;

public class EnemyHealthBar : MonoBehaviour
{
    [Header("REFERENCES")]
    [SerializeField] private EnemyHealth enemyHealth;
    [SerializeField] private Image fillImage;

    [Header("DISPLAY")]
    [SerializeField] private bool hideWhenDead = true;

    private Camera mainCamera;

    private void Awake()
    {
        mainCamera = Camera.main;

        // Si EnemyHealth n'est pas assigné manuellement,
        // on le cherche automatiquement sur le parent.
        if (enemyHealth == null)
        {
            enemyHealth =
                GetComponentInParent<EnemyHealth>();
        }

        // Si Fill n'est pas assigné manuellement,
        // on cherche automatiquement dans les enfants.
        if (fillImage == null)
        {
            Transform fill =
                transform.Find("Fill");

            if (fill != null)
            {
                fillImage =
                    fill.GetComponent<Image>();
            }
        }
    }

    private void Start()
    {
        if (enemyHealth == null)
        {
            Debug.LogError(
                "EnemyHealthBar : EnemyHealth introuvable !"
            );

            return;
        }

        if (fillImage == null)
        {
            Debug.LogError(
                "EnemyHealthBar : Fill Image introuvable !"
            );

            return;
        }

        // Au début, la barre est pleine.
        UpdateHealthBar();
    }

    private void Update()
    {
        if (enemyHealth == null)
            return;

        if (fillImage == null)
            return;

        UpdateHealthBar();

        FaceCamera();
    }

    private void UpdateHealthBar()
    {
        float maxHealth =
            enemyHealth.GetMaxHealth();

        float currentHealth =
            enemyHealth.GetCurrentHealth();

        if (maxHealth <= 0f)
            return;

        float healthPercent =
            currentHealth / maxHealth;

        healthPercent =
            Mathf.Clamp01(healthPercent);

        // Mise à jour de la barre.
        fillImage.fillAmount =
            healthPercent;

        // Quand l'ennemi meurt,
        // on cache toute la barre.
        if (hideWhenDead &&
            enemyHealth.IsDead())
        {
            gameObject.SetActive(false);
        }
    }

    private void FaceCamera()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;

            if (mainCamera == null)
                return;
        }

        transform.LookAt(
            transform.position +
            mainCamera.transform.rotation *
            Vector3.forward,
            mainCamera.transform.rotation *
            Vector3.up
        );
    }
}
