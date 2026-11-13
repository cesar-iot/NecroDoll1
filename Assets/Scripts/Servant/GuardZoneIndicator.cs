using UnityEngine;

/// <summary>
/// Draws a servant's persistent assigned guard zone and a separate transient TAB preview.
/// Keeping two LineRenderers prevents moving the preview from hiding/replacing the actual post.
/// Both rings are projected onto walkable ground and use pink at 50% opacity by default.
/// </summary>
[DisallowMultipleComponent]
public class GuardZoneIndicator : MonoBehaviour
{
    [SerializeField, Min(1f)] private float radius = 7.5f;
    [SerializeField, Range(16, 96)] private int segments = 48;
    [SerializeField] private float lineWidth = 0.075f;
    [Header("APPEARANCE")]
    [SerializeField] private Color assignedZoneColor = new Color(1f, 0.25f, 0.55f, 1f);
    [SerializeField, Range(0f, 1f)] private float assignedZoneOpacity = 0.5f;
    [SerializeField] private Color previewZoneColor = new Color(1f, 0.6f, 0.78f, 1f);
    [SerializeField, Range(0f, 1f)] private float previewZoneOpacity = 0.5f;

    private LineRenderer assignedLine;
    private LineRenderer previewLine;
    private Vector3 assignedCenter;
    private Vector3 previewCenter;
    private float assignedRadius;
    private float previewRadius;
    private Transform actorRoot;
    private Material runtimeMaterial;

    private void Awake()
    {
        actorRoot = transform;
        assignedRadius = radius;
        previewRadius = radius;
        CreateMaterial();
        assignedLine = CreateLine("Assigned Guard Zone", WithOpacity(assignedZoneColor, assignedZoneOpacity));
        previewLine = CreateLine("Guard Zone Preview", WithOpacity(previewZoneColor, previewZoneOpacity));
        assignedLine.enabled = false;
        previewLine.enabled = false;
    }

    private void CreateMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        runtimeMaterial = new Material(shader);
        if (runtimeMaterial.HasProperty("_Surface")) runtimeMaterial.SetFloat("_Surface", 1f);
        if (runtimeMaterial.HasProperty("_SrcBlend")) runtimeMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (runtimeMaterial.HasProperty("_DstBlend")) runtimeMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (runtimeMaterial.HasProperty("_ZWrite")) runtimeMaterial.SetFloat("_ZWrite", 0f);
        runtimeMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        runtimeMaterial.SetOverrideTag("RenderType", "Transparent");
    }

    private LineRenderer CreateLine(string objectName, Color color)
    {
        GameObject ringObject = new GameObject(objectName);
        // Keep the helper object owned by this indicator so it is destroyed together with its
        // servant. The LineRenderer uses world-space vertices, so the circle remains at its
        // assigned world location even while the servant moves or fights; it cannot be orphaned.
        ringObject.transform.SetParent(transform, false);
        LineRenderer created = ringObject.AddComponent<LineRenderer>();
        created.useWorldSpace = true;
        created.loop = true;
        created.positionCount = segments;
        created.widthMultiplier = lineWidth;
        created.numCapVertices = 3;
        created.numCornerVertices = 2;
        created.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        created.receiveShadows = false;
        if (runtimeMaterial != null) created.material = runtimeMaterial;
        created.startColor = color;
        created.endColor = color;
        return created;
    }

    public void SetRadius(float value)
    {
        radius = Mathf.Max(1f, value);
        assignedRadius = radius;
        previewRadius = radius;
    }

    public void SetAppearance(Color assignedColor, float assignedOpacity, Color previewColor, float previewOpacity)
    {
        assignedZoneColor = assignedColor;
        assignedZoneOpacity = Mathf.Clamp01(assignedOpacity);
        previewZoneColor = previewColor;
        previewZoneOpacity = Mathf.Clamp01(previewOpacity);

        Color assigned = WithOpacity(assignedZoneColor, assignedZoneOpacity);
        Color preview = WithOpacity(previewZoneColor, previewZoneOpacity);
        if (assignedLine != null)
        {
            assignedLine.startColor = assigned;
            assignedLine.endColor = assigned;
        }
        if (previewLine != null)
        {
            previewLine.startColor = preview;
            previewLine.endColor = preview;
        }
    }

    private static Color WithOpacity(Color color, float opacity)
    {
        color.a = Mathf.Clamp01(opacity);
        return color;
    }

    public void ShowAssignedZone(Vector3 position, float value)
    {
        assignedCenter = position;
        assignedRadius = Mathf.Max(1f, value);
        if (assignedLine != null) assignedLine.enabled = true;
    }

    public void ShowPreview(Vector3 position, float value)
    {
        previewCenter = position;
        previewRadius = Mathf.Max(1f, value);
        if (previewLine != null) previewLine.enabled = true;
    }

    public void HidePreview()
    {
        if (previewLine != null) previewLine.enabled = false;
        // Do not touch the permanent assigned circle here; it remains visible when the servant guards.
    }

    public void Hide()
    {
        if (assignedLine != null) assignedLine.enabled = false;
        if (previewLine != null) previewLine.enabled = false;
    }

    private void LateUpdate()
    {
        segments = Mathf.Clamp(segments, 16, 96);
        UpdateRing(assignedLine, assignedCenter, assignedRadius);
        UpdateRing(previewLine, previewCenter, previewRadius);
    }

    private void UpdateRing(LineRenderer targetLine, Vector3 center, float ringRadius)
    {
        if (targetLine == null || !targetLine.enabled) return;
        if (targetLine.positionCount != segments) targetLine.positionCount = segments;

        Vector3 sampledCenter;
        if (!GroundMovementUtility.TryGetGroundPoint(center, actorRoot, out sampledCenter, 4f, 12f, 0.8f))
            sampledCenter = center;

        for (int i = 0; i < segments; i++)
        {
            float angle = (Mathf.PI * 2f * i) / segments;
            Vector3 requested = sampledCenter + new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius);
            Vector3 grounded;
            if (!GroundMovementUtility.TryGetGroundPoint(requested, actorRoot, out grounded, 4f, 12f, 0.8f))
                grounded = requested + Vector3.up * 0.05f;
            targetLine.SetPosition(i, grounded + Vector3.up * 0.04f);
        }
    }

    private void OnDestroy()
    {
        if (assignedLine != null && assignedLine.gameObject != null) Destroy(assignedLine.gameObject);
        if (previewLine != null && previewLine.gameObject != null) Destroy(previewLine.gameObject);
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
    }
}
