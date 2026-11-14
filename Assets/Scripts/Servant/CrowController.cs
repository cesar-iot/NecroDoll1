using UnityEngine;
using System.Collections;

public class CrowController : MonoBehaviour
{
    [Header("FLIGHT")]
    [SerializeField] private float flightHeight = 6f;
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField] private float rotationSpeed = 8f;

    [Header("ORBIT")]
    [SerializeField] private float orbitRadius = 18f;
    [SerializeField] private float orbitRadiusVariation = 4f;
    [SerializeField] private float orbitSpeed = 20f;
    [SerializeField] private float heightVariation = 1.5f;

    [Header("COMBAT")]
    [SerializeField] private float detectionRadius = 25f;
    [SerializeField] private float attackRange = 3f;
    [SerializeField] private float attackDamage = 8f;
    [SerializeField] private float attackCooldown = 8f;
    [Tooltip("Optional profile used by this crow's attacks.")]
    [SerializeField] private CombatAttackProfile attackCombatProfile;
    private CombatAttackProfile activeAttackProfile;

    [Header("HEALTH")]
    [SerializeField] private float maxHealth = 35f;

    [Header("SELECTION")]
    [SerializeField] private GameObject selectionRing;

    private DollController doll;
    private EnemyHealth currentEnemy;

    private float currentHealth;
    private float attackCooldownTimer;

    private float orbitAngle;
    private float orbitOffset;

    private bool isAttacking;
    private bool isDead;

    private void Awake()
    {
        currentHealth = maxHealth;

        orbitAngle = Random.Range(0f, 360f);
        orbitOffset = Random.Range(0f, 1000f);

        if (selectionRing == null)
        {
            Transform ring = transform.Find("SelectionRing");

            if (ring != null)
                selectionRing = ring.gameObject;
        }
    }

    private void Start()
    {
        doll = FindAnyObjectByType<DollController>();

        if (selectionRing != null)
            selectionRing.SetActive(false);
    }

    private void Update()
    {
        // Hit-stop freezes gameplay logic while UI/Input remain live through the shared pause policy.
        if (isDead || Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver ||
            CombatFeedbackManager.IsActorInHitStop(transform))
            return;

        if (doll == null)
        {
            doll = FindAnyObjectByType<DollController>();

            if (doll == null)
                return;
        }

        if (attackCooldownTimer > 0f)
            attackCooldownTimer -= Time.deltaTime;

        if (currentEnemy != null)
        {
            if (currentEnemy.IsDead())
            {
                currentEnemy = null;
            }
            else
            {
                CombatFeedbackManager.ReportPursuit(transform, currentEnemy.transform);
                HandleEnemy();
                return;
            }
        }

        if (!isAttacking && attackCooldownTimer <= 0f)
        {
            FindEnemy();
        }

        if (currentEnemy == null)
        {
            FlyAroundDoll();
        }
    }

    private void FlyAroundDoll()
    {
        orbitAngle += orbitSpeed * Time.deltaTime;

        float angle = orbitAngle * Mathf.Deg2Rad;

        float radiusVariation =
            Mathf.Sin(Time.time * 0.5f + orbitOffset)
            * orbitRadiusVariation;

        float radius =
            orbitRadius + radiusVariation;

        float verticalVariation =
            Mathf.Sin(Time.time * 0.8f + orbitOffset)
            * heightVariation;

        Vector3 center =
            doll.transform.position;

        Vector3 targetPosition =
            center +
            new Vector3(
                Mathf.Cos(angle) * radius,
                flightHeight + verticalVariation,
                Mathf.Sin(angle) * radius
            );

        MoveTowardsPosition(targetPosition);
    }

    private void FindEnemy()
    {
        EnemyHealth[] enemies =
            FindObjectsByType<EnemyHealth>(
                FindObjectsSortMode.None
            );

        EnemyHealth closestEnemy = null;

        float closestDistance = detectionRadius;

        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null)
                continue;

            if (enemy.IsDead())
                continue;

            float distance =
                Vector3.Distance(
                    transform.position,
                    enemy.transform.position
                );

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestEnemy = enemy;
            }
        }

        currentEnemy = closestEnemy;
    }

    private void HandleEnemy()
    {
        if (currentEnemy == null)
            return;

        Vector3 targetPosition =
            currentEnemy.transform.position +
            Vector3.up * 1.5f;

        float distance =
            Vector3.Distance(
                transform.position,
                targetPosition
            );

        if (distance > attackRange)
        {
            MoveTowardsPosition(targetPosition);
            return;
        }

        if (CombatStatusController.PreventsAttacksFor(transform)) return;
        if (!isAttacking)
            StartCoroutine(AttackCoroutine());
    }

    private IEnumerator AttackCoroutine()
    {
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(attackCombatProfile);
        isAttacking = true;

        if (currentEnemy == null)
        {
            isAttacking = false;
            yield break;
        }

        Vector3 direction =
            currentEnemy.transform.position -
            transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude > 0.01f)
        {
            transform.rotation =
                Quaternion.LookRotation(direction);
        }

        yield return new WaitForSeconds(0.25f);
        while (CombatFeedbackManager.IsActorInHitStop(transform))
            yield return null;

        if (currentEnemy != null &&
            !currentEnemy.IsDead())
        {
            Vector3 hitDirection =
                currentEnemy.transform.position -
                transform.position;

            currentEnemy.TakeDamage(attackDamage, hitDirection, true, activeAttackProfile, transform);
        }

        attackCooldownTimer = attackCooldown;
        currentEnemy = null;
        isAttacking = false;
        activeAttackProfile = null;
    }

    private void MoveTowardsPosition(
        Vector3 targetPosition
    )
    {
        Vector3 direction =
            targetPosition -
            transform.position;

        if (direction.sqrMagnitude < 0.01f)
            return;

        direction.Normalize();

        transform.position +=
            direction *
            moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform) *
            Time.deltaTime;

        Quaternion targetRotation =
            Quaternion.LookRotation(direction);

        transform.rotation =
            Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
    }

    public void CancelAttackForStatus()
    {
        if (!isAttacking) return;
        StopAllCoroutines();
        isAttacking = false;
        activeAttackProfile = null;
    }

    public void TakeDamage(float damage, Vector3 hitDirection)
    {
        TakeDamage(damage, hitDirection, null, null);
    }

    public void TakeDamage(float damage, Vector3 hitDirection, CombatAttackProfile incomingProfile, Transform attacker)
    {
        if (isDead || damage <= 0f) return;
        CombatDamageModifiers.Resolution damageResolution =
            CombatDamageModifiers.ResolveDamage(damage, attacker, transform, incomingProfile);
        damage = damageResolution.finalDamage;
        float previousHealth = currentHealth;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        float actualDamage = previousHealth - currentHealth;
        bool canInterrupt = !isAttacking || CombatFeedbackManager.ShouldInterrupt(activeAttackProfile, incomingProfile);
        CombatFeedbackManager.ReportSuccessfulDamage(attacker, transform, actualDamage, incomingProfile,
            true, true, true, damageResolution.isCritical, damageResolution.totalMultiplier);
        if (currentHealth <= 0f) { Die(); return; }
        if (canInterrupt && isAttacking)
        {
            StopAllCoroutines();
            isAttacking = false;
            activeAttackProfile = null;
        }
    }

    public void TakeStatusDamage(float damage)
    {
        if (isDead || damage <= 0f) return;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        if (currentHealth <= 0f) Die();
    }

    private void Die()
    {
        isDead = true;
        isAttacking = false;
        activeAttackProfile = null;
        StopAllCoroutines();

        Debug.Log(
            "The crow has been defeated."
        );

        Destroy(gameObject);
    }

    public void SetSelected(bool selected)
    {
        if (selectionRing != null)
            selectionRing.SetActive(selected);
    }

    public bool IsDead()
    {
        return isDead;
    }

    public float GetCurrentHealth()
    {
        return currentHealth;
    }

    public float GetMaxHealth()
    {
        return maxHealth;
    }
}
