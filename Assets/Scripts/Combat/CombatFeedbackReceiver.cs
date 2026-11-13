using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Per-character visual feedback. Original model materials are never replaced;
/// tinting uses MaterialPropertyBlocks and Fresnel shells mirror each source Renderer.
/// Shells are children of their source Renderer transform so animated / scaled prefabs stay aligned.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatFeedbackReceiver : MonoBehaviour
{
    [Tooltip("Optional exact renderer list. If empty, all child Renderers are discovered automatically.")]
    [SerializeField] private Renderer[] targetRenderers;
    [Tooltip("Base shader color property used for short flashes. URP/Lit normally uses _BaseColor.")]
    [SerializeField] private string colorPropertyName = "_BaseColor";

    private sealed class RendererFlashState
    {
        public Renderer renderer;
        public MaterialPropertyBlock originalBlock;
        public MaterialPropertyBlock workingBlock;
        public Color baseColor;
        public bool supportsColor;
    }

    private sealed class AuraShellState
    {
        public Renderer source;
        public Renderer shell;
        public Mesh mesh;
        public MaterialPropertyBlock block;
        public Material sourceAuraMaterial;
        public Material runtimeAuraMaterial;
        public Material unsupportedAuraMaterial;
    }

    private static readonly int AuraColorId = Shader.PropertyToID("_AuraColor");
    private static readonly int AuraIntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ShellWidthId = Shader.PropertyToID("_ShellWidth");
    private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
    private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
    private static readonly int AuraAlphaId = Shader.PropertyToID("_AuraAlpha");

    private readonly List<RendererFlashState> flashStates = new List<RendererFlashState>();
    private readonly List<AuraShellState> auraShells = new List<AuraShellState>();
    private int colorPropertyId;
    private bool cacheReady;
    private bool flashActive;
    private Color activeFlashColor = Color.white;
    private float flashStartTime;
    private float flashDuration;
    private bool auraActive;
    private float auraEndTime;
    private bool auraTransparencyWarningLogged;

    private void Awake() => CacheRenderers();

    public void PlayDamageFlash(Color color, float duration) => StartFlash(color, duration);
    public void PlayHealingFlash(Color color, float duration) => StartFlash(color, duration);

    public void PlayDamageAura(Material material, Color color, float duration, float intensity,
        float shellWidth, float fresnelPower, float pulseSpeed, float alpha) =>
        PlayAura(material, color, duration, intensity, shellWidth, fresnelPower, pulseSpeed, alpha);

    public void PlayHealingAura(Material material, Color color, float duration, float intensity,
        float shellWidth, float fresnelPower, float pulseSpeed, float alpha) =>
        PlayAura(material, color, duration, intensity, shellWidth, fresnelPower, pulseSpeed, alpha);

    private void PlayAura(Material auraMaterial, Color color, float duration, float intensity,
        float shellWidth, float fresnelPower, float pulseSpeed, float alpha)
    {
        if (auraMaterial == null || duration <= 0f) return;
        CacheRenderers();
        EnsureAuraShells();
        if (auraShells.Count == 0) return;

        for (int i = 0; i < auraShells.Count; i++)
        {
            AuraShellState state = auraShells[i];
            if (state.shell == null || state.mesh == null) continue;

            if (!EnsureTransparentAuraMaterial(state, auraMaterial))
            {
                // A custom opaque shader cannot be made translucent by changing a Material alone.
                // Never draw an opaque duplicate over the original character; keep the base model intact.
                state.shell.enabled = false;
                continue;
            }
            int slotCount = Mathf.Max(1, state.mesh.subMeshCount);
            Material[] materials = new Material[slotCount];
            for (int slot = 0; slot < materials.Length; slot++) materials[slot] = state.runtimeAuraMaterial;
            state.shell.sharedMaterials = materials;

            if (state.block == null) state.block = new MaterialPropertyBlock();
            state.block.Clear();
            state.block.SetColor(AuraColorId, color);
            state.block.SetFloat(AuraIntensityId, Mathf.Max(0f, intensity));
            state.block.SetFloat(ShellWidthId, Mathf.Max(0f, shellWidth));
            state.block.SetFloat(FresnelPowerId, Mathf.Max(0.1f, fresnelPower));
            state.block.SetFloat(PulseSpeedId, Mathf.Max(0f, pulseSpeed));
            state.block.SetFloat(AuraAlphaId, Mathf.Clamp01(alpha));
            state.shell.SetPropertyBlock(state.block);
            state.shell.enabled = true;
        }

        bool anyVisibleShell = false;
        for (int i = 0; i < auraShells.Count; i++)
            if (auraShells[i].shell != null && auraShells[i].shell.enabled) { anyVisibleShell = true; break; }
        if (!anyVisibleShell) return;
        auraEndTime = Mathf.Max(auraEndTime, Time.unscaledTime + Mathf.Max(0.01f, duration));
        auraActive = true;
    }

    private void LateUpdate()
    {
        UpdateFlash();
        if (auraActive && Time.unscaledTime >= auraEndTime)
            HideAuraShells();
    }

    private void StartFlash(Color color, float duration)
    {
        if (duration <= 0f) return;
        CacheRenderers();
        if (flashStates.Count == 0) return;
        if (!flashActive) CaptureOriginalBlocks();
        activeFlashColor = color;
        flashStartTime = Time.unscaledTime;
        flashDuration = Mathf.Max(0.01f, duration);
        flashActive = true;
    }

    private void UpdateFlash()
    {
        if (!flashActive) return;
        float normalized = (Time.unscaledTime - flashStartTime) / flashDuration;
        if (normalized >= 1f)
        {
            RestoreOriginalBlocks();
            flashActive = false;
            return;
        }
        float strength = Mathf.Sin(Mathf.Clamp01(normalized) * Mathf.PI);
        for (int i = 0; i < flashStates.Count; i++)
        {
            RendererFlashState state = flashStates[i];
            if (state.renderer == null || !state.supportsColor) continue;
            state.renderer.GetPropertyBlock(state.workingBlock);
            state.workingBlock.SetColor(colorPropertyId, Color.Lerp(state.baseColor, activeFlashColor, strength));
            state.renderer.SetPropertyBlock(state.workingBlock);
        }
    }

    private void CacheRenderers()
    {
        if (cacheReady) return;
        cacheReady = true;
        flashStates.Clear();
        colorPropertyName = string.IsNullOrWhiteSpace(colorPropertyName) ? "_BaseColor" : colorPropertyName.Trim();
        colorPropertyId = Shader.PropertyToID(colorPropertyName);
        Renderer[] found = targetRenderers != null && targetRenderers.Length > 0
            ? targetRenderers
            : GetComponentsInChildren<Renderer>(true);

        foreach (Renderer renderer in found)
        {
            if (renderer == null) continue;
            bool supports = false;
            Color baseColor = Color.white;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material != null && material.HasProperty(colorPropertyId))
                {
                    baseColor = material.GetColor(colorPropertyId);
                    supports = true;
                    break;
                }
            }
            flashStates.Add(new RendererFlashState
            {
                renderer = renderer,
                originalBlock = new MaterialPropertyBlock(),
                workingBlock = new MaterialPropertyBlock(),
                baseColor = baseColor,
                supportsColor = supports
            });
        }
    }

    private void EnsureAuraShells()
    {
        if (auraShells.Count > 0) return;
        for (int i = 0; i < flashStates.Count; i++)
        {
            Renderer source = flashStates[i].renderer;
            if (source == null) continue;

            if (source is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
            {
                GameObject shellObject = CreateShellObject(source);
                SkinnedMeshRenderer shell = shellObject.AddComponent<SkinnedMeshRenderer>();
                shell.sharedMesh = skinned.sharedMesh;
                shell.rootBone = skinned.rootBone;
                shell.bones = skinned.bones;
                shell.quality = skinned.quality;
                shell.updateWhenOffscreen = true;
                shell.skinnedMotionVectors = skinned.skinnedMotionVectors;
                Bounds localBounds = IsFinite(skinned.localBounds) ? skinned.localBounds : skinned.sharedMesh.bounds;
                if (!IsFinite(localBounds))
                {
                    Debug.LogWarning("CombatFeedbackReceiver : aura ignorée pour '" + source.name + "' car le mesh et ses localBounds sont invalides. Corrige le mesh source.", source);
                    Destroy(shellObject);
                    continue;
                }
                shell.localBounds = localBounds;
                CopyRendererSettings(source, shell);
                ConfigureShellRenderer(shell);
                auraShells.Add(new AuraShellState { source = source, shell = shell, mesh = skinned.sharedMesh, block = new MaterialPropertyBlock() });
            }
            else if (source is MeshRenderer meshRenderer)
            {
                MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
                if (sourceFilter == null || sourceFilter.sharedMesh == null) continue;
                GameObject shellObject = CreateShellObject(source);
                MeshFilter shellFilter = shellObject.AddComponent<MeshFilter>();
                shellFilter.sharedMesh = sourceFilter.sharedMesh;
                MeshRenderer shell = shellObject.AddComponent<MeshRenderer>();
                CopyRendererSettings(meshRenderer, shell);
                ConfigureShellRenderer(shell);
                auraShells.Add(new AuraShellState { source = source, shell = shell, mesh = sourceFilter.sharedMesh, block = new MaterialPropertyBlock() });
            }
        }
    }


    /// <summary>
    /// Uses a per-shell runtime instance so transparency adjustments never modify a project asset.
    /// A duplicated mesh using an opaque material will cover the original character completely;
    /// where the assigned shader exposes common URP transparency properties, force alpha blending
    /// and disable depth writes. Custom Shader Graph shaders must still be authored in Transparent
    /// mode for their fragment alpha to be respected.
    /// </summary>
    private bool EnsureTransparentAuraMaterial(AuraShellState state, Material source)
    {
        if (state == null || source == null) return false;
        if (state.runtimeAuraMaterial != null && state.sourceAuraMaterial == source) return true;
        if (state.runtimeAuraMaterial == null && state.unsupportedAuraMaterial == source) return false;

        if (state.runtimeAuraMaterial != null)
        {
            if (Application.isPlaying) Destroy(state.runtimeAuraMaterial);
            else DestroyImmediate(state.runtimeAuraMaterial);
            state.runtimeAuraMaterial = null;
        }

        Material runtime = new Material(source)
        {
            name = source.name + " (Runtime Transparent Aura)"
        };

        // Transparent Shader Graphs normally have a transparent render queue; URP/Lit exposes
        // _Surface and blend controls. An opaque custom graph may expose neither, in which case
        // forcing a queue alone does not change its shader pass and would cover the base mesh.
        bool hasSurfaceControl = runtime.HasProperty("_Surface");
        bool hasBlendControls = runtime.HasProperty("_SrcBlend") && runtime.HasProperty("_DstBlend");
        bool shaderAlreadyTransparent = source.renderQueue >= (int)RenderQueue.Transparent;
        bool hasCustomAuraAlpha = runtime.HasProperty("_AuraAlpha");
        // Do not trust renderQueue alone: it can be changed on a material while the shader pass
        // remains opaque and still writes depth. A custom Fresnel shader without URP blend controls
        // is accepted only when it is already in the transparent queue and exposes our alpha input.
        bool canConfigureTransparency = hasSurfaceControl || hasBlendControls ||
            (shaderAlreadyTransparent && hasCustomAuraAlpha);
        if (!canConfigureTransparency)
        {
            if (Application.isPlaying) Destroy(runtime);
            else DestroyImmediate(runtime);
            if (!auraTransparencyWarningLogged)
            {
                Debug.LogWarning("CombatFeedbackReceiver (" + name + "): le shader d’aura '" + source.name +
                    "' semble opaque et n’expose pas de réglages de transparence. La coque Fresnel est masquée pour éviter de recouvrir entièrement le matériau de base. Configure le Shader Graph en Surface Type = Transparent ou utilise un shader transparent compatible.", this);
                auraTransparencyWarningLogged = true;
            }
            state.sourceAuraMaterial = null;
            state.runtimeAuraMaterial = null;
            state.unsupportedAuraMaterial = source;
            return false;
        }

        state.sourceAuraMaterial = source;
        state.runtimeAuraMaterial = runtime;
        state.unsupportedAuraMaterial = null;
        Material material = state.runtimeAuraMaterial;

        // URP/Lit-style transparent state. Set only properties supported by the assigned shader.
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f); // Alpha blend.
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);
        if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        return true;
    }

    private static GameObject CreateShellObject(Renderer source)
    {
        GameObject go = new GameObject(source.gameObject.name + "_FresnelAuraShell");
        go.layer = source.gameObject.layer;
        // Parent directly to the source renderer and preserve exact world alignment through all parent motion.
        go.transform.SetParent(source.transform, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go;
    }

    private static void CopyRendererSettings(Renderer source, Renderer destination)
    {
        destination.sortingLayerID = source.sortingLayerID;
        destination.sortingOrder = source.sortingOrder;
        destination.renderingLayerMask = source.renderingLayerMask;
    }

    private static void ConfigureShellRenderer(Renderer renderer)
    {
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.enabled = false;
    }

    private static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool IsFinite(Bounds bounds) => IsFinite(bounds.center) && IsFinite(bounds.size) &&
        bounds.size.x >= 0f && bounds.size.y >= 0f && bounds.size.z >= 0f;

    private void HideAuraShells()
    {
        auraActive = false;
        for (int i = 0; i < auraShells.Count; i++)
            if (auraShells[i].shell != null) auraShells[i].shell.enabled = false;
    }

    private void CaptureOriginalBlocks()
    {
        for (int i = 0; i < flashStates.Count; i++)
        {
            RendererFlashState state = flashStates[i];
            if (state.renderer != null) state.renderer.GetPropertyBlock(state.originalBlock);
        }
    }

    private void RestoreOriginalBlocks()
    {
        for (int i = 0; i < flashStates.Count; i++)
        {
            RendererFlashState state = flashStates[i];
            if (state.renderer != null) state.renderer.SetPropertyBlock(state.originalBlock);
        }
    }

    private void OnDisable()
    {
        if (flashActive) RestoreOriginalBlocks();
        flashActive = false;
        HideAuraShells();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < auraShells.Count; i++)
        {
            AuraShellState state = auraShells[i];
            if (state == null) continue;
            if (state.runtimeAuraMaterial != null)
            {
                if (Application.isPlaying) Destroy(state.runtimeAuraMaterial);
                else DestroyImmediate(state.runtimeAuraMaterial);
            }
            if (state.shell == null) continue;
            if (Application.isPlaying) Destroy(state.shell.gameObject);
            else DestroyImmediate(state.shell.gameObject);
        }
        auraShells.Clear();
    }
}

