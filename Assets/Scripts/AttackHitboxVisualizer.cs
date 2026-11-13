using System.Collections;
using UnityEngine;

public class AttackHitboxVisualizer : MonoBehaviour
{
    private static AttackHitboxVisualizer instance;

    [Header("Visualisation")]
    [SerializeField] private float defaultDuration = 0.12f;
    [SerializeField] private bool useUnlitMaterial = true;

    private Material redMaterial;
    private Material orangeMaterial;
    private Material greenMaterial;
    private Material diveImpactMaterial;
    private Material servantHitboxMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (instance != null) return;
        AttackHitboxVisualizer found = FindAnyObjectByType<AttackHitboxVisualizer>();
        if (found != null) { instance = found; return; }
        GameObject host = new GameObject("AttackHitboxVisualizer");
        host.AddComponent<AttackHitboxVisualizer>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        if (transform.parent != null) transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);

        redMaterial = CreateMaterial(Color.red);
        orangeMaterial = CreateMaterial(new Color(1f, 0.35f, 0f));
        greenMaterial = CreateMaterial(Color.green);
        diveImpactMaterial = CreateMaterial(Color.cyan);
        servantHitboxMaterial = CreateMaterial(new Color(0.72f, 0.25f, 1f));
    }

    private Material CreateMaterial(Color color)
    {
        Shader shader = Shader.Find(
            useUnlitMaterial ? "Universal Render Pipeline/Unlit" : "Standard"
        );

        if (shader == null)
            shader = Shader.Find("Unlit/Color");

        if (shader == null)
            return null;

        Material material = new Material(shader);
        Color translucent = new Color(color.r, color.g, color.b, 0.28f);
        material.color = translucent;

        // Prefer translucent URP unlit spheres so the indicator is readable without
        // completely hiding the attacker or target behind an opaque ball.
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f); // Transparent
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return material;
    }

    public static void Show(
        Vector3 position,
        float radius,
        Color color,
        float duration = -1f
    )
    {
        if (instance == null)
        {
            Debug.LogWarning(
                "AttackHitboxVisualizer absent de la scène."
            );
            return;
        }

        instance.ShowSphere(position, radius, color, duration);
    }

    public static void ShowPrincessHitbox(
        Vector3 position,
        float radius,
        float duration = -1f
    )
    {
        Show(position, radius, Color.red, duration);
    }

    public static void ShowEnemyHitbox(
        Vector3 position,
        float radius,
        float duration = -1f
    )
    {
        Show(position, radius, new Color(1f, 0.35f, 0f), duration);
    }

    public static void ShowServantHitbox(
        Vector3 position,
        float radius,
        float duration = -1f
    )
    {
        Show(position, radius, new Color(0.72f, 0.25f, 1f), duration);
    }

    /// <summary>Shows a ground-area hitbox that follows its owner while a spell is active.</summary>
    public static void ShowFollowingGroundZone(
        Transform owner,
        float radius,
        Color color,
        float duration
    )
    {
        if (instance == null || owner == null || duration <= 0f) return;
        instance.StartCoroutine(instance.FollowGroundZoneRoutine(owner, radius, color, duration));
    }

    private IEnumerator FollowGroundZoneRoutine(Transform owner, float radius, Color color, float duration)
    {
        if (owner == null) yield break;

        GameObject disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disk.name = "UmbrellaHealingHitbox";
        Collider diskCollider = disk.GetComponent<Collider>();
        if (diskCollider != null) Destroy(diskCollider);

        Renderer diskRenderer = disk.GetComponent<Renderer>();
        Material material = GetMaterial(color);
        if (diskRenderer != null && material != null)
        {
            diskRenderer.sharedMaterial = material;
            diskRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            diskRenderer.receiveShadows = false;
        }

        float diameter = Mathf.Max(0.1f, radius * 2f);
        disk.transform.localScale = new Vector3(diameter, 0.018f, diameter);
        float elapsed = 0f;
        while (owner != null && elapsed < duration)
        {
            if (GameOverManager.IsGameOver) break;
            if (Time.timeScale > 0f && !PauseManager.IsPaused)
                elapsed += Time.deltaTime;
            disk.transform.position = owner.position + Vector3.up * 0.04f;
            yield return null;
        }

        if (disk != null) Destroy(disk);
    }

    public static void ShowSuccessfulHit(
        Vector3 position,
        float radius,
        float duration = -1f
    )
    {
        Show(position, radius, Color.green, duration);
    }

    public static void ShowDiveImpact(
        Vector3 position,
        float radius,
        float duration = 0.22f
    )
    {
        Show(position, radius, Color.cyan, duration);
    }

    private void ShowSphere(
        Vector3 position,
        float radius,
        Color color,
        float duration
    )
    {
        GameObject sphere = GameObject.CreatePrimitive(
            PrimitiveType.Sphere
        );

        sphere.name = "TemporaryAttackHitbox";
        sphere.transform.position = position;
        sphere.transform.localScale = Vector3.one * radius * 2f;

        Collider sphereCollider = sphere.GetComponent<Collider>();

        if (sphereCollider != null)
            Destroy(sphereCollider);

        Renderer sphereRenderer = sphere.GetComponent<Renderer>();

        Material material = GetMaterial(color);

        if (sphereRenderer != null && material != null)
        {
            sphereRenderer.sharedMaterial = material;
        }

        float lifetime = duration > 0f
            ? duration
            : defaultDuration;

        Destroy(sphere, Mathf.Max(0.02f, lifetime));
    }

    private Material GetMaterial(Color color)
    {
        if (color == Color.red)
            return redMaterial;

        if (color == Color.green)
            return greenMaterial;

        if (color == Color.cyan)
            return diveImpactMaterial;

        if (Mathf.Abs(color.r - 0.72f) < 0.02f &&
            Mathf.Abs(color.g - 0.25f) < 0.02f &&
            Mathf.Abs(color.b - 1f) < 0.02f)
            return servantHitboxMaterial;

        return orangeMaterial;
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;

        instance = null;

        if (redMaterial != null)
            Destroy(redMaterial);

        if (orangeMaterial != null)
            Destroy(orangeMaterial);

        if (greenMaterial != null)
            Destroy(greenMaterial);

        if (diveImpactMaterial != null)
            Destroy(diveImpactMaterial);

        if (servantHitboxMaterial != null)
            Destroy(servantHitboxMaterial);
    }
}
