using System.Collections;
using UnityEngine;

/// <summary>Princess health, upgrade-aware maximum health and persisted death state.</summary>
public class PrincessHealth : MonoBehaviour
{
    [Header("HEALTH")]
    [SerializeField, Min(1f)] private float baseMaxHealth = 100f;

    private float maxHealth;
    private float currentHealth;
    private bool isDead;
    private bool initialized;
    private float pendingDamage;
    private Vector3 pendingAttackerPosition;
    private CombatAttackProfile pendingAttackProfile;
    private Transform pendingAttacker;

    private IEnumerator Start()
    {
        // Managers on the scene get one frame to load their saved values first.
        yield return null;

        SaveData data = SaveManager.Instance != null && SaveManager.Instance.HasSave
            ? SaveManager.Instance.CurrentSave : null;
        if (data != null && UpgradeManager.Instance != null)
            UpgradeManager.Instance.LoadFromSave(data);

        ApplyUpgrades();
        if (data != null && data.hasPrincessHealth)
        {
            currentHealth = Mathf.Clamp(data.princessCurrentHealth, 0f, maxHealth);
            isDead = data.princessWasDead || currentHealth <= 0f;
        }
        else
        {
            currentHealth = maxHealth;
            isDead = false;
        }

        initialized = true;
        if (isDead)
        {
            currentHealth = 0f;
            GameOverManager.TriggerGameOver("La princesse était déjà morte dans la sauvegarde.");
        }
        else if (pendingDamage > 0f)
        {
            float queuedDamage = pendingDamage;
            Vector3 queuedAttackerPosition = pendingAttackerPosition;
            CombatAttackProfile queuedProfile = pendingAttackProfile;
            Transform queuedAttacker = pendingAttacker;
            pendingDamage = 0f;
            pendingAttackerPosition = Vector3.zero;
            pendingAttackProfile = null;
            pendingAttacker = null;
            ApplyDamageNow(queuedDamage, queuedAttackerPosition, queuedProfile, queuedAttacker);
        }
    }

    private void ApplyUpgrades()
    {
        float bonus = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetPrincessHealthBonus() : 0f;
        maxHealth = Mathf.Max(1f, baseMaxHealth + bonus);
    }

    public void ResetForNewGame()
    {
        ApplyUpgrades();
        currentHealth = maxHealth;
        isDead = false;
        pendingDamage = 0f;
        pendingAttackerPosition = Vector3.zero;
        pendingAttackProfile = null;
        pendingAttacker = null;
        initialized = true;
        GameOverManager.ClearForNewGame();
    }

    public void TakeDamage(float damage)
    {
        Vector3 defaultAttacker = transform.position - transform.forward;
        TakeDamage(damage, defaultAttacker, null, null);
    }

    /// <summary>Legacy-compatible entry point used by old attacks and projectiles.</summary>
    public void TakeDamage(float damage, Vector3 hitSourcePosition)
    {
        TakeDamage(damage, hitSourcePosition, null, null);
    }

    /// <summary>Damage entry point with optional data-driven impact profile and attacker root.</summary>
    public void TakeDamage(float damage, Vector3 hitSourcePosition, CombatAttackProfile attackProfile, Transform attacker)
    {
        if (isDead || damage <= 0f) return;
        // Dash serves as the optional precision dodge. Only direct hits are avoided; periodic
        // status damage deliberately uses TakeStatusDamage and is not suppressed here.
        PrincessController controller = GetComponent<PrincessController>();
        if (controller == null) controller = GetComponentInParent<PrincessController>();
        if (controller != null && controller.TryAvoidIncomingDamage()) return;
        if (!initialized)
        {
            // Preserve first-frame hits until save/upgrade initialization completes.
            pendingDamage += damage;
            pendingAttackerPosition = hitSourcePosition;
            pendingAttackProfile = attackProfile;
            pendingAttacker = attacker;
            return;
        }
        ApplyDamageNow(damage, hitSourcePosition, attackProfile, attacker);
    }

    private void ApplyDamageNow(float damage, Vector3 hitSourcePosition, CombatAttackProfile attackProfile, Transform attacker)
    {
        if (isDead || damage <= 0f) return;
        CombatDamageModifiers.Resolution damageResolution =
            CombatDamageModifiers.ResolveDamage(damage, attacker, transform, attackProfile);
        damage = damageResolution.finalDamage;
        float previousHealth = currentHealth;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        float actualDamage = previousHealth - currentHealth;
        CombatFeedbackManager.ReportSuccessfulDamage(attacker, transform, actualDamage, attackProfile,
            true, true, true, damageResolution.isCritical, damageResolution.totalMultiplier);

        if (currentHealth <= 0f)
        {
            Die();
        }
        else
        {
            PrincessController controller = GetComponent<PrincessController>();
            if (controller != null)
            {
                Vector3 pushDirection = transform.position - hitSourcePosition;
                pushDirection.y = 0f;
                controller.TryApplyCombatHitReaction(pushDirection, attackProfile);
            }
            SaveManager.Instance?.RequestSave();
        }
    }

    /// <summary>Periodic status damage: health/death only, without repeatedly interrupting attacks.</summary>
    public void TakeStatusDamage(float damage)
    {
        if (isDead || damage <= 0f || !initialized) return;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        if (currentHealth <= 0f) Die();
        else SaveManager.Instance?.RequestSave();
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        currentHealth = 0f;
        Debug.LogError("GAME OVER : la princesse a été vaincue.");
        if (GameStateManager.Instance != null)
            GameStateManager.Instance.DefeatPlayer("La princesse a été vaincue.");
        else
            GameOverManager.TriggerGameOver("La princesse a été vaincue.");
        SaveManager.Instance?.SaveGame();
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;
        float previousHealth = currentHealth;
        currentHealth = Mathf.Min(currentHealth + amount, maxHealth);
        float actualHealing = currentHealth - previousHealth;
        CombatFeedbackManager.ReportHealingApplied(transform, actualHealing, maxHealth);
        if (actualHealing > 0f && SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.RequestSave();
    }

    public void RefreshUpgrades()
    {
        float oldMax = maxHealth;
        ApplyUpgrades();
        float difference = maxHealth - oldMax;
        if (difference > 0f && !isDead) currentHealth += difference;
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null || !initialized) return;
        data.hasPrincessHealth = true;
        data.princessCurrentHealth = currentHealth;
        data.princessWasDead = isDead;
    }

    public float GetCurrentHealth() => currentHealth;
    public float GetMaxHealth() => maxHealth;
    public float GetHealthPercent() => maxHealth <= 0f ? 0f : currentHealth / maxHealth;
    public bool IsDead() => isDead;
}
