using UnityEngine;

public class ShovelProjectile : MonoBehaviour
{
    [Header("PROJECTILE")]
    [SerializeField] private float speed = 10f;
    [SerializeField] private float lifetime = 3f;
    [SerializeField] private float hitDistance = 0.5f;

    private EnemyHealth target;
    private float damage;
    private float sourceHeight;
    private float targetHeightAtLaunch;
    private float maximumVerticalDifference = 0.65f;
    private CombatAttackProfile attackProfile;
    private Transform attacker;

    public void Initialize(
        EnemyHealth newTarget,
        float newDamage,
        float sourceY = float.NaN,
        float verticalTolerance = 0.65f,
        CombatAttackProfile newAttackProfile = null,
        Transform newAttacker = null
    )
    {
        target = newTarget;
        damage = newDamage;
        attackProfile = CombatFeedbackManager.ResolveAttackProfile(newAttackProfile);
        attacker = newAttacker;
        sourceHeight = float.IsNaN(sourceY) ? CombatVerticalUtility.GetFootHeight(transform) : sourceY;
        targetHeightAtLaunch = newTarget != null ? CombatVerticalUtility.GetFootHeight(newTarget.transform) : sourceHeight;
        maximumVerticalDifference = Mathf.Max(0.1f, verticalTolerance);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver)
            return;

        if (target == null ||
            target.IsDead())
        {
            Destroy(gameObject);
            return;
        }

        Vector3 targetPosition =
            target.transform.position +
            Vector3.up * 0.8f;

        Vector3 direction =
            targetPosition -
            transform.position;

        if (direction.sqrMagnitude <
            hitDistance * hitDistance)
        {
            HitTarget();
            return;
        }

        direction.Normalize();

        transform.position +=
            direction *
            speed *
            Time.deltaTime;

        transform.rotation =
            Quaternion.LookRotation(
                direction
            );

        lifetime -=
            Time.deltaTime;

        if (lifetime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void HitTarget()
    {
        if (target != null && !target.IsDead())
        {
            // A homing throw may not damage through a tall ledge even if the target moved after launch.
            if (Mathf.Abs(CombatVerticalUtility.GetFootHeight(target.transform) - sourceHeight) > maximumVerticalDifference ||
                Mathf.Abs(CombatVerticalUtility.GetFootHeight(target.transform) - targetHeightAtLaunch) > maximumVerticalDifference)
            {
                Destroy(gameObject);
                return;
            }
            Vector3 hitCenter = target.transform.position + Vector3.up * 0.8f;
            AttackHitboxVisualizer.ShowServantHitbox(hitCenter, Mathf.Max(0.1f, hitDistance), 0.12f);
            target.TakeDamage(damage, target.transform.position - transform.position, true, attackProfile, attacker);
            AttackHitboxVisualizer.ShowSuccessfulHit(hitCenter, Mathf.Max(0.1f, hitDistance), 0.08f);
        }

        Destroy(gameObject);
    }
}
