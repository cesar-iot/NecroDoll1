using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime statuses for one character. Applying the same Status asset refreshes its remaining
/// duration; effects do not stack by default. Can be added to actor prefabs or lazily by combat.
/// </summary>
public sealed class CombatStatusController : MonoBehaviour
{
    private sealed class ActiveStatus
    {
        public CombatStatusDefinition definition;
        public float remaining;
        public float tickTimer;
        public Transform source;
        public GameObject visual;
    }

    private readonly List<ActiveStatus> activeStatuses = new List<ActiveStatus>();

    public static CombatStatusController GetOrAdd(Transform actor)
    {
        Transform root = CombatFeedbackManager.ResolveActorRoot(actor);
        if (root == null) return null;
        CombatStatusController controller = root.GetComponent<CombatStatusController>();
        if (controller == null) controller = root.gameObject.AddComponent<CombatStatusController>();
        return controller;
    }

    public static float GetMovementSpeedMultiplier(Transform actor)
    {
        Transform root = CombatFeedbackManager.ResolveActorRoot(actor);
        CombatStatusController controller = root != null ? root.GetComponent<CombatStatusController>() : null;
        if (controller == null) return 1f;

        float result = 1f;
        for (int i = 0; i < controller.activeStatuses.Count; i++)
            result *= controller.activeStatuses[i].definition.MovementSpeedMultiplier;
        return Mathf.Clamp(result, 0f, 3f);
    }

    public static bool PreventsAttacksFor(Transform actor)
    {
        Transform root = CombatFeedbackManager.ResolveActorRoot(actor);
        CombatStatusController controller = root != null ? root.GetComponent<CombatStatusController>() : null;
        if (controller == null) return false;
        for (int i = 0; i < controller.activeStatuses.Count; i++)
            if (controller.activeStatuses[i].definition.PreventsAttacks) return true;
        return false;
    }

    public void Apply(CombatStatusDefinition definition, Transform source)
    {
        if (definition == null) return;
        for (int i = 0; i < activeStatuses.Count; i++)
        {
            ActiveStatus existing = activeStatuses[i];
            if (existing.definition != definition) continue;
            existing.remaining = Mathf.Max(0.01f, definition.Duration); // Refresh, do not stack.
            existing.source = source;
            if (definition.PreventsAttacks) CancelCurrentAttackForStatus();
            return;
        }

        ActiveStatus status = new ActiveStatus
        {
            definition = definition,
            remaining = Mathf.Max(0.01f, definition.Duration),
            tickTimer = Mathf.Max(0.05f, definition.TickInterval),
            source = source
        };
        if (definition.StatusVfxPrefab != null)
        {
            status.visual = Instantiate(definition.StatusVfxPrefab, transform, false);
            status.visual.transform.localPosition = definition.LocalVfxOffset;
        }
        activeStatuses.Add(status);
        if (definition.PreventsAttacks) CancelCurrentAttackForStatus();
    }

    private void CancelCurrentAttackForStatus()
    {
        PrincessController princess = GetComponent<PrincessController>();
        if (princess != null) princess.CancelAttackForStatus();
        EnemyHealth enemy = GetComponent<EnemyHealth>();
        if (enemy != null) enemy.CancelAttackForStatus();
        ServantController servant = GetComponent<ServantController>();
        if (servant != null) servant.CancelAttackForStatus();
        CrowController crow = GetComponent<CrowController>();
        if (crow != null) crow.CancelAttackForStatus();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || activeStatuses.Count == 0) return;

        for (int i = activeStatuses.Count - 1; i >= 0; i--)
        {
            ActiveStatus status = activeStatuses[i];
            status.remaining -= dt;

            if (status.definition.DamagePerTick > 0f && status.definition.TickInterval > 0f)
            {
                status.tickTimer -= dt;
                int safety = 0;
                while (status.tickTimer <= 0f && status.remaining > 0f && safety++ < 4)
                {
                    ApplyPeriodicDamage(status.definition.DamagePerTick, status.source);
                    status.tickTimer += status.definition.TickInterval;
                    if (IsDead()) break;
                }
            }

            if (status.remaining > 0f && !IsDead()) continue;
            RemoveStatusAt(i);
        }
    }

    private bool IsDead()
    {
        PrincessHealth princess = GetComponent<PrincessHealth>();
        if (princess != null) return princess.IsDead();
        EnemyHealth enemy = GetComponent<EnemyHealth>();
        if (enemy != null) return enemy.IsDead();
        ServantController servant = GetComponent<ServantController>();
        if (servant != null) return servant.IsDead();
        CrowController crow = GetComponent<CrowController>();
        return crow != null && crow.IsDead();
    }

    private void ApplyPeriodicDamage(float amount, Transform source)
    {
        if (amount <= 0f || IsDead()) return;
        // Continuing damage keeps both sides in combat, but deliberately does not trigger
        // another hit-stop, hit-stun, or recursive status application on every tick.
        CombatFeedbackManager.ReportCombatActivity(source);
        CombatFeedbackManager.ReportCombatActivity(transform);
        PrincessHealth princess = GetComponent<PrincessHealth>();
        if (princess != null) { princess.TakeStatusDamage(amount); return; }
        EnemyHealth enemy = GetComponent<EnemyHealth>();
        if (enemy != null) { enemy.TakeStatusDamage(amount); return; }
        ServantController servant = GetComponent<ServantController>();
        if (servant != null) { servant.TakeStatusDamage(amount); return; }
        CrowController crow = GetComponent<CrowController>();
        if (crow != null) crow.TakeStatusDamage(amount);
    }

    private void RemoveStatusAt(int index)
    {
        ActiveStatus status = activeStatuses[index];
        if (status.visual != null) Destroy(status.visual);
        activeStatuses.RemoveAt(index);
    }

    private void OnDisable()
    {
        for (int i = 0; i < activeStatuses.Count; i++)
            if (activeStatuses[i].visual != null) Destroy(activeStatuses[i].visual);
        activeStatuses.Clear();
    }
}
