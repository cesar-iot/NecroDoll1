using System;
using UnityEngine;

/// <summary>
/// Optional, Inspector-driven critical-hit and incoming damage-resistance rules.
/// Add this component to an actor root only when that actor should use custom rules.
/// Leaving it absent on every actor preserves the previous damage values.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatDamageModifiers : MonoBehaviour
{
    [Serializable]
    private sealed class CategoryMultiplier
    {
        [Tooltip("Exact Damage Category asset to match. Leave empty only if this entry is intentionally the fallback.")]
        public CombatDamageCategory category;
        [Tooltip("Incoming damage multiplier: 1 = normal, 0.5 = 50% resistance, 0 = immunity, 1.5 = vulnerability.")]
        [Min(0f)] public float damageMultiplier = 1f;
    }

    [Header("CRITICAL HITS — ATTACKER")]
    [SerializeField, Range(0f, 1f)] private float criticalChance = 0f;
    [SerializeField, Min(1f)] private float criticalDamageMultiplier = 1.5f;

    [Header("INCOMING DAMAGE — VICTIM")]
    [Tooltip("Fallback multiplier when no category-specific rule matches. 1 = unchanged.")]
    [SerializeField, Min(0f)] private float defaultIncomingDamageMultiplier = 1f;
    [SerializeField] private CategoryMultiplier[] categoryMultipliers = Array.Empty<CategoryMultiplier>();

    public float CriticalChance => Mathf.Clamp01(criticalChance);
    public float CriticalDamageMultiplier => Mathf.Max(1f, criticalDamageMultiplier);

    public float GetIncomingMultiplier(CombatDamageCategory category)
    {
        if (categoryMultipliers != null)
        {
            for (int i = 0; i < categoryMultipliers.Length; i++)
            {
                CategoryMultiplier rule = categoryMultipliers[i];
                if (rule == null) continue;
                if (category != null && rule.category == category)
                    return SanitizeMultiplier(rule.damageMultiplier);
            }
        }
        return SanitizeMultiplier(defaultIncomingDamageMultiplier);
    }

    private static float SanitizeMultiplier(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return 1f;
        return Mathf.Clamp(value, 0f, 5f);
    }

    public struct Resolution
    {
        public float finalDamage;
        public float totalMultiplier;
        public float incomingMultiplier;
        public bool isCritical;
    }

    /// <summary>
    /// Resolves optional attacker critical chance and victim category multiplier exactly once.
    /// Legacy actors without this component retain their incoming damage unless the other side
    /// explicitly supplies one of these optional rules.
    /// </summary>
    public static Resolution ResolveDamage(float baseDamage, Transform attacker, Transform victim, CombatAttackProfile attackProfile)
    {
        float safeBase = (!float.IsNaN(baseDamage) && !float.IsInfinity(baseDamage)) ? Mathf.Max(0f, baseDamage) : 0f;
        CombatAttackProfile profile = CombatFeedbackManager.ResolveAttackProfile(attackProfile);
        CombatDamageCategory category = profile != null ? profile.DamageCategory : null;

        CombatDamageModifiers attackerRules = FindOnActor(attacker);
        CombatDamageModifiers victimRules = FindOnActor(victim);
        bool critical = safeBase > 0f && attackerRules != null && attackerRules.CriticalChance > 0f &&
                        UnityEngine.Random.value < attackerRules.CriticalChance;
        float criticalMultiplier = critical ? attackerRules.CriticalDamageMultiplier : 1f;
        float incomingMultiplier = victimRules != null ? victimRules.GetIncomingMultiplier(category) : 1f;
        float totalMultiplier = criticalMultiplier * incomingMultiplier;

        return new Resolution
        {
            finalDamage = safeBase * totalMultiplier,
            totalMultiplier = totalMultiplier,
            incomingMultiplier = incomingMultiplier,
            isCritical = critical
        };
    }

    private static CombatDamageModifiers FindOnActor(Transform actor)
    {
        if (actor == null) return null;
        CombatDamageModifiers rules = actor.GetComponent<CombatDamageModifiers>();
        if (rules == null) rules = actor.GetComponentInParent<CombatDamageModifiers>();
        return rules;
    }
}
