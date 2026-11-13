using UnityEngine;

public class EnemyProjectile : MonoBehaviour
{
    [Header("PROJECTILE")]
    [SerializeField] private float speed = 8f;
    [SerializeField] private float lifetime = 5f;
    [SerializeField] private float hitDistance = 0.5f;

    private Transform target;

    private EnemyHealth.TargetType targetType;

    private float damage;
    private float sourceHeight;
    private float targetHeightAtLaunch;
    private float maximumVerticalDifference = 0.95f;
    private CombatAttackProfile attackProfile;
    private Transform attacker;

    public void Initialize(
        Transform newTarget,
        EnemyHealth.TargetType newTargetType,
        float newDamage,
        float sourceY = float.NaN,
        float verticalTolerance = 0.95f,
        CombatAttackProfile newAttackProfile = null,
        Transform newAttacker = null
    )
    {
        target = newTarget;
        targetType = newTargetType;
        damage = newDamage;
        attackProfile = CombatFeedbackManager.ResolveAttackProfile(newAttackProfile);
        attacker = newAttacker;
        sourceHeight = float.IsNaN(sourceY) ? CombatVerticalUtility.GetFootHeight(transform) : sourceY;
        targetHeightAtLaunch = newTarget != null ? CombatVerticalUtility.GetFootHeight(newTarget) : sourceHeight;
        maximumVerticalDifference = Mathf.Max(0.1f, verticalTolerance);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver)
            return;

        if (target == null)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 targetPosition =
            target.position +
            Vector3.up;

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
        if (target == null)
            return;

        // The projectile homes towards a target, but it must not make a ground-level shooter
        // hit a player/servant standing on a distant vertical platform.
        if (targetType != EnemyHealth.TargetType.Core &&
            (Mathf.Abs(CombatVerticalUtility.GetFootHeight(target) - sourceHeight) > maximumVerticalDifference ||
             Mathf.Abs(CombatVerticalUtility.GetFootHeight(target) - targetHeightAtLaunch) > maximumVerticalDifference))
        {
            Destroy(gameObject);
            return;
        }

        if (targetType ==
            EnemyHealth.TargetType.Princess)
        {
            PrincessHealth princess =
                target.GetComponent<PrincessHealth>();

            if (princess != null)
            {
                princess.TakeDamage(damage, transform.position, attackProfile, attacker);
            }
        }
        else if (
            targetType ==
            EnemyHealth.TargetType.Servant)
        {
            ServantController servant =
                target.GetComponent<ServantController>();

            if (servant != null)
            {
                servant.TakeDamage(damage, transform.position, attackProfile, attacker);
            }
        }
        else if (
            targetType ==
            EnemyHealth.TargetType.Core)
        {
            CathedralCore core =
                target.GetComponent<CathedralCore>();

            if (core != null)
            {
                core.TakeDamage(damage, attackProfile, attacker);
            }
        }

        Destroy(gameObject);
    }
}
