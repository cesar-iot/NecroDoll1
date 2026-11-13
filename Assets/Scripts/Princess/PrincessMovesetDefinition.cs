using UnityEngine;

/// <summary>The four planned Princess weapon/styling movesets.</summary>
public enum PrincessMovesetType
{
    Base = 0,
    Axe = 1,
    Shovel = 2,
    Umbrella = 3
}

/// <summary>
/// Optional, data-only combat tuning for a Princess moveset. Assign profiles to the matching
/// slots on PrincessController when ready. Unassigned slots keep the Inspector's existing tuning.
/// All numbers are gameplay tuning only; animation transitions can branch on Animator int MovesetIndex.
/// </summary>
[CreateAssetMenu(fileName = "PrincessMoveset", menuName = "Lifesteal/Princess Moveset Definition")]
public sealed class PrincessMovesetDefinition : ScriptableObject
{
    [SerializeField] private PrincessMovesetType movesetType = PrincessMovesetType.Base;
    public PrincessMovesetType MovesetType => movesetType;

    [Header("Attack 1")]
    [SerializeField, Min(0f)] private float attack1Move = 0.7f;
    [SerializeField, Min(0.01f)] private float attack1Duration = 0.12f;
    [SerializeField, Min(0f)] private float attack1Cooldown = 0.18f;
    [SerializeField, Min(0f)] private float attack1Damage = 10f;
    [SerializeField, Min(0.1f)] private float attack1Range = 1.5f;

    [Header("Attack 2")]
    [SerializeField, Min(0f)] private float attack2Move = 0.9f;
    [SerializeField, Min(0.01f)] private float attack2Duration = 0.14f;
    [SerializeField, Min(0f)] private float attack2Cooldown = 0.2f;
    [SerializeField, Min(0f)] private float attack2Damage = 12f;
    [SerializeField, Min(0.1f)] private float attack2Range = 1.6f;

    [Header("Attack 3")]
    [SerializeField, Min(0f)] private float attack3Move = 1.5f;
    [SerializeField, Min(0.01f)] private float attack3Duration = 0.22f;
    [SerializeField, Min(0f)] private float attack3Cooldown = 0.55f;
    [SerializeField, Min(0f)] private float attack3Damage = 25f;
    [SerializeField, Min(0.1f)] private float attack3Range = 1.9f;

    [Header("Shared Melee Hitbox")]
    [SerializeField, Min(0f)] private float attackHeight = 1f;
    [SerializeField, Min(0.1f)] private float attackRadius = 0.8f;

    [Header("Dive Attack")]
    [SerializeField, Min(0.1f)] private float diveHorizontalSpeed = 9f;
    [SerializeField, Min(0.1f)] private float diveVerticalSpeed = 14f;
    [SerializeField, Min(0.5f)] private float diveMaxDuration = 3f;
    [SerializeField, Min(0f)] private float diveCooldown = 1.25f;
    [SerializeField, Min(0f)] private float diveImpactDamage = 35f;
    [SerializeField, Min(0.5f)] private float diveImpactRadius = 4.5f;

    [Header("Ground Special (V)")]
    [SerializeField, Min(0f)] private float groundVImpactDamage = 22f;
    [SerializeField, Min(0.5f)] private float groundVImpactRadius = 2.2f;
    [SerializeField, Min(0.1f)] private float groundVForwardOffset = 1.45f;
    [SerializeField, Min(0f)] private float groundVHorizontalKnockback = 4.5f;
    [SerializeField, Min(0f)] private float groundVVerticalKnockback = 11f;
    [SerializeField, Min(0f)] private float groundVStunDuration = 0.35f;
    [SerializeField, Min(0f)] private float groundVStartup = 0.08f;
    [SerializeField, Min(0f)] private float groundVRecovery = 0.22f;

    public float Attack1Move => attack1Move;
    public float Attack1Duration => attack1Duration;
    public float Attack1Cooldown => attack1Cooldown;
    public float Attack1Damage => attack1Damage;
    public float Attack1Range => attack1Range;
    public float Attack2Move => attack2Move;
    public float Attack2Duration => attack2Duration;
    public float Attack2Cooldown => attack2Cooldown;
    public float Attack2Damage => attack2Damage;
    public float Attack2Range => attack2Range;
    public float Attack3Move => attack3Move;
    public float Attack3Duration => attack3Duration;
    public float Attack3Cooldown => attack3Cooldown;
    public float Attack3Damage => attack3Damage;
    public float Attack3Range => attack3Range;
    public float AttackHeight => attackHeight;
    public float AttackRadius => attackRadius;
    public float DiveHorizontalSpeed => diveHorizontalSpeed;
    public float DiveVerticalSpeed => diveVerticalSpeed;
    public float DiveMaxDuration => diveMaxDuration;
    public float DiveCooldown => diveCooldown;
    public float DiveImpactDamage => diveImpactDamage;
    public float DiveImpactRadius => diveImpactRadius;
    public float GroundVImpactDamage => groundVImpactDamage;
    public float GroundVImpactRadius => groundVImpactRadius;
    public float GroundVForwardOffset => groundVForwardOffset;
    public float GroundVHorizontalKnockback => groundVHorizontalKnockback;
    public float GroundVVerticalKnockback => groundVVerticalKnockback;
    public float GroundVStunDuration => groundVStunDuration;
    public float GroundVStartup => groundVStartup;
    public float GroundVRecovery => groundVRecovery;
}
