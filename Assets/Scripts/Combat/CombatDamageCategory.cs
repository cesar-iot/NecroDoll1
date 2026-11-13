using UnityEngine;

/// <summary>
/// Data-driven damage kind (Physical, Fire, Poison, etc.). Visual feedback thresholds affect
/// presentation only; configured statuses are applied after any positive amount of real damage.
/// </summary>
[CreateAssetMenu(menuName = "Combat System/Damage Category", fileName = "DamageCategory_")]
public sealed class CombatDamageCategory : ScriptableObject
{
    [SerializeField] private string displayName = "Physical";
    [Header("HIT FLASH")]
    [SerializeField] private Color flashColor = Color.white;
    [SerializeField, Min(0f)] private float flashDuration = 0.12f;
    [Tooltip("Damage must reach this amount for the hit flash, hit VFX and hit sound. Statuses still apply on any positive damage.")]
    [SerializeField, Min(0f)] private float minimumDamageForVisualFeedback = 0f;
    [Header("IMPACT EFFECTS")]
    [SerializeField] private GameObject impactVfxPrefab;
    [Tooltip("Offset in the victim actor's local axes, relative to its renderer bounds center.")]
    [SerializeField] private Vector3 impactVfxLocalOffset;
    [SerializeField, Min(0.05f)] private float impactVfxLifetime = 2f;
    [SerializeField] private AudioClip impactSound;
    [SerializeField, Range(0f, 1f)] private float impactSoundVolume = 0.8f;
    [Header("FRESNEL DAMAGE AURA (OPTIONAL)")]
    [Tooltip("Material using Custom/Combat/Fresnel Damage Aura (URP). Leave empty to disable this aura.")]
    [SerializeField] private Material damageAuraMaterial;
    [SerializeField, ColorUsage(true, true)] private Color damageAuraColor = new Color(1f, 0.16f, 0.08f, 1f);
    [SerializeField, Min(0f)] private float damageAuraDuration = 0.22f;
    [SerializeField, Min(0f)] private float damageAuraIntensity = 2f;
    [Tooltip("Expansion is measured in world metres, so it behaves consistently when prefab scale changes.")]
    [SerializeField, Min(0f)] private float damageAuraShellWidth = 0.025f;
    [SerializeField, Min(0.1f)] private float damageAuraFresnelPower = 3f;
    [SerializeField, Min(0f)] private float damageAuraPulseSpeed = 12f;
    [SerializeField, Range(0f, 1f)] private float damageAuraAlpha = 0.75f;
    [Header("HIT STUN")]
    [Tooltip("Optional hit-stun duration for every hit using this damage category. An Attack Profile override takes precedence.")]
    [SerializeField] private bool overrideHitStunDuration;
    [SerializeField, Min(0f)] private float hitStunDuration = 0.25f;
    [Header("STATUSES APPLIED ON HIT")]
    [SerializeField] private CombatStatusDefinition[] statusesToApply = new CombatStatusDefinition[0];

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public Color FlashColor => flashColor;
    public float FlashDuration => flashDuration;
    public float MinimumDamageForVisualFeedback => minimumDamageForVisualFeedback;
    public GameObject ImpactVfxPrefab => impactVfxPrefab;
    public Vector3 ImpactVfxLocalOffset => impactVfxLocalOffset;
    public float ImpactVfxLifetime => impactVfxLifetime;
    public AudioClip ImpactSound => impactSound;
    public float ImpactSoundVolume => impactSoundVolume;
    public Material DamageAuraMaterial => damageAuraMaterial;
    public Color DamageAuraColor => damageAuraColor;
    public float DamageAuraDuration => damageAuraDuration;
    public float DamageAuraIntensity => damageAuraIntensity;
    public float DamageAuraShellWidth => damageAuraShellWidth;
    public float DamageAuraFresnelPower => damageAuraFresnelPower;
    public float DamageAuraPulseSpeed => damageAuraPulseSpeed;
    public float DamageAuraAlpha => damageAuraAlpha;
    public bool OverrideHitStunDuration => overrideHitStunDuration;
    public float HitStunDuration => hitStunDuration;
    public CombatStatusDefinition[] StatusesToApply => statusesToApply;
}
