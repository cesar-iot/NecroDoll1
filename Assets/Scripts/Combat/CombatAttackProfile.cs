using UnityEngine;

/// <summary>
/// An assignable profile for one move/attack. It links interruption class, damage category,
/// and optional per-attack overrides without owning or replacing the existing health logic.
/// </summary>
[CreateAssetMenu(menuName = "Combat System/Attack Profile", fileName = "AttackProfile_")]
public sealed class CombatAttackProfile : ScriptableObject
{
    [SerializeField] private CombatAttackClassDefinition attackClass;
    [SerializeField] private CombatDamageCategory damageCategory;
    [Header("HIT STOP")]
    [SerializeField] private bool overrideHitStopDuration;
    [SerializeField, Min(0f)] private float hitStopDuration = 0.06f;
    [Header("HIT STUN")]
    [SerializeField] private bool overrideHitStunDuration;
    [SerializeField, Min(0f)] private float hitStunDuration = 0.3f;

    public CombatAttackClassDefinition AttackClass => attackClass;
    public CombatDamageCategory DamageCategory => damageCategory;
    public bool OverrideHitStopDuration => overrideHitStopDuration;
    public float HitStopDuration => hitStopDuration;
    public bool OverrideHitStunDuration => overrideHitStunDuration;
    public float HitStunDuration => hitStunDuration;
}
