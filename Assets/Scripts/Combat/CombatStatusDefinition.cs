using UnityEngine;

/// <summary>
/// Configurable status payload. Reapplying the same asset refreshes its duration instead of
/// stacking duplicate copies. Initial supported behaviors are periodic damage, movement slow,
/// attack suppression, and an optional looping visual prefab.
/// </summary>
[CreateAssetMenu(menuName = "Combat System/Status Effect", fileName = "Status_")]
public sealed class CombatStatusDefinition : ScriptableObject
{
    [SerializeField] private string displayName = "Burning";
    [SerializeField, Min(0.01f)] private float duration = 3f;
    [Header("PERIODIC DAMAGE (optional)")]
    [SerializeField, Min(0f)] private float damagePerTick;
    [SerializeField, Min(0.05f)] private float tickInterval = 1f;
    [Header("CONTROL MODIFIERS")]
    [Tooltip("1 = no change, 0.5 = half movement speed. Multiple statuses multiply their modifiers.")]
    [SerializeField, Range(0f, 2f)] private float movementSpeedMultiplier = 1f;
    [SerializeField] private bool preventsAttacks;
    [Header("VISUAL")]
    [Tooltip("Optional looping prefab attached to the affected character for the status duration.")]
    [SerializeField] private GameObject statusVfxPrefab;
    [SerializeField] private Vector3 localVfxOffset = Vector3.zero;

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public float Duration => duration;
    public float DamagePerTick => damagePerTick;
    public float TickInterval => tickInterval;
    public float MovementSpeedMultiplier => movementSpeedMultiplier;
    public bool PreventsAttacks => preventsAttacks;
    public GameObject StatusVfxPrefab => statusVfxPrefab;
    public Vector3 LocalVfxOffset => localVfxOffset;
}
