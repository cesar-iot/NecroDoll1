using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Enemy brain, targeting, combat, health and death behaviour.
/// Uses a NavMeshAgent for obstacle-aware navigation when available; otherwise
/// uses physics gravity/collisions and grounded steering as a fallback.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    public enum EnemyType { Melee, Ranged, Healer }
    public enum TargetType { Core, Doll, Servant }

    private const float MovementProgressCheckInterval = 0.5f;
    private const float MovementStuckTimeout = 1.5f;
    private const float MinimumMovementProgress = 0.04f;
    private const float FallbackDetourDuration = 0.75f;
    private const int NavMeshRecoveryAttemptsBeforeFallback = 2;
    private static readonly float[] FallbackDetourAngles = { 60f, -60f, 120f, -120f, 180f };

    [Header("FLESH CORPSE MATERIAL — SHARED BY ALL ENEMY TYPES")]
    [Tooltip("Assign M_FleshGore_Pickup here. This material is applied to the enemy model when it dies and becomes a flesh pickup corpse.")]
    [InspectorName("Flesh Corpse Material")] public Material fleshCorpseMaterial;
    [Tooltip("Optional root containing only the visible enemy model. Leave empty to search MeshRenderer and SkinnedMeshRenderer under the enemy root.")]
    [InspectorName("Flesh Visual Root (Optional)")] public Transform fleshVisualRoot;

    [Header("ENEMY TYPE")]
    [SerializeField] private EnemyType enemyType = EnemyType.Melee;
    [Header("HEALTH")]
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [Header("HIT REACTION")]
    [SerializeField, Min(0f)] private float normalHitKnockbackForce = 2.8f;
    [SerializeField, Min(0f)] private float normalHitUpwardForce = 1.0f;
    [SerializeField, Min(0.05f)] private float normalHitStunDuration = 0.38f;
    [SerializeField, Min(0f)] private float postLandingStunDuration = 0.35f;
    [Header("MOVEMENT")]
    [SerializeField, Min(0f)] private float moveSpeed = 2.5f;
    [SerializeField, Min(0f)] private float rotationSpeed = 8f;
    [SerializeField, Min(0f)] private float obstacleProbeDistance = 1.2f;
    [Tooltip("Autorise l'arc de saut pour les OffMeshLinks placés dans le niveau. Sans lien NavMesh, l'agent conserve son comportement normal.")]
    [SerializeField] private bool enableOffMeshLinkJumping = true;
    [Header("TARGETING")]
    [SerializeField, Min(0f)] private float aggroRange = 9f;
    [SerializeField, Min(0f)] private float targetLoseRange = 17f;
    // Legacy value kept only so older enemy prefabs still deserialize cleanly.
    // Nearby-defender aggro now always outranks the Core, so this value is intentionally unused.
#pragma warning disable CS0414
    [SerializeField, HideInInspector, Min(0f)] private float corePriorityRange = 12f;
#pragma warning restore CS0414
    [Header("COMBAT PROFILES — ASSIGNABLE ASSETS")]
    [Tooltip("Optional profiles for each enemy attack. Empty slots use CombatFeedbackManager's default profile.")]
    [SerializeField] private CombatAttackProfile meleeCombatProfile;
    [SerializeField] private CombatAttackProfile rangedCombatProfile;
    private CombatAttackProfile activeAttackProfile;

    [Header("MELEE")]
    [SerializeField, Min(0f)] private float meleeDamage = 10f;
    [SerializeField, Min(0.1f)] private float meleeRange = 1.8f;
    [SerializeField, Min(0.1f)] private float meleeCooldown = 1.2f;
    [SerializeField, Min(0.01f)] private float meleeAttackDuration = 0.35f;
    [Header("ATTACK READABILITY — OPTIONAL TELEGRAPH PREFAB")]
    [Tooltip("Prefab de danger personnalisé (cercle, cône, particules) placé sur la cible avant l'impact. Vide = conserve la cadence de combat actuelle.")]
    [SerializeField] private GameObject attackTelegraphPrefab;
    [SerializeField, Min(0f)] private float meleeTelegraphLeadTime = 0.22f;
    [SerializeField, Min(0f)] private float rangedTelegraphLeadTime = 0.28f;
    [SerializeField] private Vector3 attackTelegraphOffset = new Vector3(0f, 0.06f, 0f);
    [Header("AUDIO GAMEPLAY — OPTIONAL CLIPS")]
    [SerializeField] private AudioSource combatAudioSource;
    [SerializeField] private AudioClip meleeAttackSound;
    [SerializeField] private AudioClip rangedAttackSound;
    [SerializeField] private AudioClip hurtSound;
    [SerializeField] private AudioClip deathSound;
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField, Min(0.05f)] private float footstepInterval = 0.42f;
    [SerializeField, Min(0f)] private float footstepMinimumSpeed = 0.35f;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.55f;
    [SerializeField, Range(0f, 1f)] private float combatSoundVolume = 0.8f;
    private float footstepTimer;
    [Tooltip("Vertical difference allowed while approaching for melee. Actual damage has its own stricter gate.")]
    [SerializeField, Min(0.1f)] private float meleeVerticalTolerance = 1.25f;
    [Tooltip("Legacy per-enemy vertical damage tolerance. The strict cap below prevents older prefab values from allowing attacks through tall ledges.")]
    [SerializeField, Min(0.1f)] private float maxVerticalDamageDifference = 0.95f;
    [Tooltip("Hard safety cap on vertical height difference for damage to Doll or servants. Lower this if elevated platforms still get hit.")]
    [SerializeField, Min(0.1f)] private float strictVerticalDamageCap = 0.65f;
    [Header("RANGED")]
    [SerializeField, Min(0f)] private float rangedDamage = 8f;
    [SerializeField, Min(0.1f)] private float rangedAttackRange = 10f;
    [SerializeField, Min(0f)] private float rangedMinimumDistance = 6f;
    [SerializeField, Min(0.1f)] private float rangedCooldown = 2.5f;
    [SerializeField, Min(0.01f)] private float rangedAttackDuration = 0.3f;
    [Tooltip("Maximum vertical difference required before a ranged enemy will shoot.")]
    [SerializeField, Min(0.1f)] private float rangedVerticalTolerance = 1.25f;
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private Transform projectileSpawnPoint;
    [Header("HEALER")]
    [SerializeField, Min(0f)] private float healRange = 8f;
    [SerializeField, Min(0f)] private float healAmount = 15f;
    [SerializeField, Min(0.1f)] private float healCooldown = 4f;
    [SerializeField, Min(0.1f)] private float healerFollowDistance = 5f;
    [Header("CORE")]
    [SerializeField, Min(0.1f)] private float coreAttackRange = 2.2f;
    [Header("REWARDS")]
    [SerializeField, Min(0)] private int fleshReward = 10;
    [SerializeField, Min(0f)] private float xpReward = 25f;

    private float currentHealth;
    private DollController doll;
    private DollHealth dollHealth;
    private DollExperience dollExperience;
    private CathedralCore cathedralCore;
    private ServantController currentServantTarget;
    private Transform currentTarget;
    private TargetType currentTargetType = TargetType.Core;
    private bool isDead;
    private bool corpseConsumed;
    private bool isAttacking;
    private int animatorAttackIndex;
    private CharacterAnimatorBridge animatorBridge;
    private float nextAnimatorBridgeSearchTime;
    // Avoid repeating the same missing-controller warning for every clone in a wave.
    private static readonly HashSet<string> warnedMissingAnimatorControllerPrefabs = new HashSet<string>();
    private static readonly HashSet<string> warnedMissingFleshMaterialPrefabs = new HashSet<string>();
    private static readonly HashSet<string> warnedNoFleshRenderersPrefabs = new HashSet<string>();
    private static readonly HashSet<string> loggedFleshMaterialAppliedPrefabs = new HashSet<string>();
    private bool isKnockedUp;
    private Coroutine diveKnockbackRoutine;
    private bool restoreNavMeshAfterKnockback;
    private int knockbackNavAreaMask = NavMesh.AllAreas;
    private float attackCooldownTimer;
    private float healCooldownTimer;
    private float destinationRefreshTimer;
    private Vector3 desiredMoveDirection;
    private Vector3 movementIntentDirection;
    private Vector3 movementProgressPosition;
    private float movementProgressCheckTimer;
    private float movementStuckTimer;
    private float fallbackDetourTimer;
    private float fallbackDetourAngle;
    private int fallbackDetourIndex;
    private int navMeshRecoveryAttempts;
    private NavMeshAgent agent;
    private Rigidbody body;
    private LootPickup lootPickup;
    private bool restoringSnapshot;
    private readonly Dictionary<Renderer, Material[]> originalFleshMaterials = new Dictionary<Renderer, Material[]>();
    private bool originalFleshMaterialsCached;

    // Wave tactics: newly spawned enemies stage at their spawn point, retreat to that point
    // when the local defence outnumbers them, and rejoin the next wave when ordered.
    private WaveManager waveManager;
    private Vector3 spawnAnchor;
    private int spawnWaveNumber;
    private bool hasWaveSpawnContext;
    private bool isRetreatingToSpawn;
    private float retreatStartedAt;

    private void Awake()
    {
        currentHealth = maxHealth;
        agent = GetComponent<NavMeshAgent>();
        if (agent != null && enableOffMeshLinkJumping && GetComponent<NavMeshAgentJumpLinkTraversal>() == null)
            gameObject.AddComponent<NavMeshAgentJumpLinkTraversal>();
        body = GetComponent<Rigidbody>();
        lootPickup = GetComponentInChildren<LootPickup>();
        CacheOriginalFleshMaterials();
        animatorBridge = GetComponent<CharacterAnimatorBridge>();
        if (animatorBridge == null)
            TryCreateAnimatorBridgeIfControllerExists(true);
        spawnAnchor = transform.position;

        if (lootPickup != null) lootPickup.SetAvailable(false);

        if (agent != null)
        {
            agent.updateRotation = false;
            agent.updateUpAxis = true;
            if (body != null)
            {
                body.isKinematic = true;
                body.useGravity = false;
            }
        }
        else if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    private void CacheOriginalFleshMaterials()
    {
        if (originalFleshMaterialsCached && originalFleshMaterials.Count > 0)
            return;

        originalFleshMaterials.Clear();
        Transform root = fleshVisualRoot != null ? fleshVisualRoot : transform;
        if (root == null)
        {
            originalFleshMaterialsCached = false;
            return;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            if (IsInsideSeparateLootPickupSubtree(renderer.transform, root)) continue;
            if (!originalFleshMaterials.ContainsKey(renderer))
                originalFleshMaterials.Add(renderer, renderer.sharedMaterials);
        }

        originalFleshMaterialsCached = originalFleshMaterials.Count > 0;
    }

    private bool IsInsideSeparateLootPickupSubtree(Transform candidate, Transform visualRoot)
    {
        if (lootPickup == null || candidate == null || visualRoot == null)
            return false;

        Transform pickupRoot = lootPickup.transform;
        // LootPickup is commonly attached to the EnemyHealth root. In that case it is a gameplay
        // component, not a dedicated visual subtree: do not exclude the entire character mesh.
        if (pickupRoot == transform || pickupRoot == visualRoot || pickupRoot.IsChildOf(visualRoot))
            return false;

        return candidate == pickupRoot || candidate.IsChildOf(pickupRoot);
    }

    private void ApplyFleshCorpseMaterial()
    {
        string prefabKey = name.Replace("(Clone)", string.Empty).Trim();
        if (fleshCorpseMaterial == null)
        {
            if (warnedMissingFleshMaterialPrefabs.Add(prefabKey))
                Debug.LogWarning("EnemyHealth '" + name + "': Flesh Corpse Material is empty. Assign M_FleshGore_Pickup on this enemy prefab; the field is at the top of EnemyHealth.", this);
            return;
        }

        CacheOriginalFleshMaterials();
        if (originalFleshMaterials.Count == 0)
        {
            if (warnedNoFleshRenderersPrefabs.Add(prefabKey))
                Debug.LogWarning("EnemyHealth '" + name + "': Flesh Corpse Material is assigned, but no MeshRenderer or SkinnedMeshRenderer was found. Assign Flesh Visual Root to the visible model child.", this);
            return;
        }

        int appliedCount = 0;
        foreach (KeyValuePair<Renderer, Material[]> entry in originalFleshMaterials)
        {
            Renderer renderer = entry.Key;
            if (renderer == null) continue;
            Material[] originalSlots = entry.Value;
            int slotCount = Mathf.Max(1, originalSlots != null ? originalSlots.Length : renderer.sharedMaterials.Length);
            Material[] replacement = new Material[slotCount];
            for (int i = 0; i < replacement.Length; i++) replacement[i] = fleshCorpseMaterial;
            renderer.sharedMaterials = replacement;
            appliedCount++;
        }

        if (appliedCount == 0)
        {
            if (warnedNoFleshRenderersPrefabs.Add(prefabKey))
                Debug.LogWarning("EnemyHealth '" + name + "': no mesh renderer accepted Flesh Corpse Material. Check Flesh Visual Root.", this);
        }
        else if (loggedFleshMaterialAppliedPrefabs.Add(prefabKey))
        {
            Debug.Log("EnemyHealth '" + name + "': applied Flesh Corpse Material to " + appliedCount + " renderer(s).", this);
        }
    }

    private void RestoreOriginalFleshMaterials()
    {
        if (!originalFleshMaterialsCached) return;
        foreach (KeyValuePair<Renderer, Material[]> entry in originalFleshMaterials)
            if (entry.Key != null && entry.Value != null)
                entry.Key.sharedMaterials = entry.Value;
    }

    private void Start()
    {
        FindTargets();
        // Enforce this after all Awake calls, because a child LootPickup.Awake can
        // otherwise re-enable a pickup that the enemy root disabled earlier.
        if (!isDead && lootPickup != null)
            lootPickup.SetAvailable(false);

        if (agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 3f, agent.areaMask))
                agent.Warp(navHit.position);
            if (!agent.isOnNavMesh)
            {
                agent.enabled = false;
                if (body != null) { body.isKinematic = false; body.useGravity = true; }
                Debug.LogWarning(name + ": aucun NavMesh proche ; utilisation du déplacement physique de secours.", this);
            }
        }

        movementProgressPosition = transform.position;
        movementProgressCheckTimer = MovementProgressCheckInterval;
        if (!isDead) ChooseTarget(true);
    }

    private void Update()
    {
        if (isDead) return;
        if (Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver ||
            CombatFeedbackManager.IsActorInHitStop(transform))
        {
            ResetMovementProgressTracking();
            return;
        }
        if (isKnockedUp)
        {
            ResetMovementProgressTracking();
            return;
        }

        UpdateMovementRecovery();
        UpdateFootstepAudio();

        FindTargets();
        if (HandleWaveTactics()) return;
        HandleCooldowns();
        if (isAttacking) return;

        if (enemyType == EnemyType.Healer)
        {
            HandleHealer();
            return;
        }

        destinationRefreshTimer -= Time.deltaTime;
        if (currentTarget == null || !IsCurrentTargetValid() || destinationRefreshTimer <= 0f)
        {
            ChooseTarget(false);
            destinationRefreshTimer = 0.25f;
        }
        if (currentTarget == null) { StopMoving(); return; }
        CombatFeedbackManager.ReportPursuit(transform, currentTarget);

        if (enemyType == EnemyType.Ranged) HandleRanged();
        else HandleMelee();

        if (agent != null && agent.enabled && agent.isOnNavMesh && agent.velocity.sqrMagnitude > 0.02f)
            FaceDirection(agent.desiredVelocity);
        else if (desiredMoveDirection.sqrMagnitude > 0.01f)
            FaceDirection(desiredMoveDirection);
    }

    private void FixedUpdate()
    {
        if (isDead || isKnockedUp || isAttacking || agent != null && agent.enabled && agent.isOnNavMesh || body == null || body.isKinematic) return;
        Vector3 velocity = body.linearVelocity;
        float effectiveMoveSpeed = moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform);
        velocity.x = desiredMoveDirection.x * effectiveMoveSpeed;
        velocity.z = desiredMoveDirection.z * effectiveMoveSpeed;
        body.linearVelocity = velocity;
    }

    private void TryCreateAnimatorBridgeIfControllerExists(bool logMissingOnce)
    {
        if (animatorBridge != null) return;
        if (!logMissingOnce && Time.unscaledTime < nextAnimatorBridgeSearchTime) return;
        nextAnimatorBridgeSearchTime = Time.unscaledTime + 1f;

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        bool hasConfiguredAnimator = false;
        for (int i = 0; i < animators.Length; i++)
        {
            if (animators[i] != null && animators[i].runtimeAnimatorController != null)
            {
                hasConfiguredAnimator = true;
                break;
            }
        }

        if (hasConfiguredAnimator)
        {
            // AddComponent invokes CharacterAnimatorBridge.Awake immediately; because we only
            // do this after finding a Controller, ResolveAnimator can bind to a valid target.
            animatorBridge = GetComponent<CharacterAnimatorBridge>();
            if (animatorBridge == null)
                animatorBridge = gameObject.AddComponent<CharacterAnimatorBridge>();
            return;
        }

        if (logMissingOnce)
        {
            string prefabKey = name.Replace("(Clone)", string.Empty).Trim();
            if (warnedMissingAnimatorControllerPrefabs.Add(prefabKey))
            {
                Debug.LogWarning(
                    "EnemyHealth sur '" + prefabKey + "' ne trouve aucun Animator avec Runtime Animator Controller. " +
                    "CharacterAnimatorBridge ne sera pas ajouté. Si cet ennemi doit jouer des animations pilotées par script, " +
                    "assigne un Controller au composant Animator du prefab. Le comportement de combat et les dégâts restent actifs, " +
                    "mais les paramètres d'animation ne seront pas pilotés tant qu'aucun Controller valide n'est disponible.", this);
            }
        }
    }

    private void LateUpdate()
    {
        // Some enemy prefabs assign/configure their Animator just after initialization.
        // Retry at a low rate, but never add the bridge unless a real Controller exists.
        if (animatorBridge == null)
            TryCreateAnimatorBridgeIfControllerExists(false);

        if (animatorBridge == null)
        {
            if (!isAttacking) animatorAttackIndex = 0;
            return;
        }

        bool hasActiveAgent = agent != null && agent.enabled && agent.isOnNavMesh;
        bool grounded = !isKnockedUp && (hasActiveAgent || IsGroundedAfterKnockback());
        float referenceSpeed = hasActiveAgent ? Mathf.Max(0.1f, agent.speed) : Mathf.Max(0.1f, moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform));
        animatorBridge.Refresh(referenceSpeed, grounded, false, isAttacking, false, false,
            isAttacking ? animatorAttackIndex : 0, isKnockedUp,
            body != null && !body.isKinematic ? body.linearVelocity.y : float.NaN);
        if (!isAttacking) animatorAttackIndex = 0;
    }

    private void FindTargets()
    {
        if (doll == null)
            doll = FindAnyObjectByType<DollController>();

        if (doll != null)
        {
            if (dollHealth == null)
                dollHealth = doll.GetComponent<DollHealth>();
            // If a prefab/scene forgot the health component, the enemy should not silently
            // become unable to damage the protagonist (and therefore unable to trigger Game Over).
            if (dollHealth == null)
                dollHealth = doll.gameObject.AddComponent<DollHealth>();

            if (dollExperience == null)
                dollExperience = doll.GetComponent<DollExperience>();
        }

        if (cathedralCore == null)
            cathedralCore = FindAnyObjectByType<CathedralCore>();
    }

    private void ChooseTarget(bool force)
    {
        // Defenders (Doll / servants) always take priority over the Core when one is
        // actually inside this enemy's aggro radius. The Core is a fallback objective, not a
        // closer-distance competitor to a defender standing beside the enemy.
        Transform nearestDefender = null;
        ServantController nearestServant = null;
        TargetType nearestDefenderType = TargetType.Core;
        float nearestDistance = Mathf.Max(0f, aggroRange);

        if (doll != null && dollHealth != null && !dollHealth.IsDead())
        {
            float distance = PlanarDistance(transform.position, doll.transform.position);
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearestDefender = doll.transform;
                nearestDefenderType = TargetType.Doll;
                nearestServant = null;
            }
        }

        ServantController[] servants = FindObjectsByType<ServantController>();
        foreach (ServantController servant in servants)
        {
            if (servant == null || servant.IsDead()) continue;
            float distance = PlanarDistance(transform.position, servant.transform.position);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestDefender = servant.transform;
                nearestDefenderType = TargetType.Servant;
                nearestServant = servant;
            }
        }

        if (nearestDefender != null)
        {
            // Preserve target stability when two defenders are almost equally close, but never
            // let the Core lock prevent a local defender from drawing aggro.
            if (!force && currentTargetType != TargetType.Core && currentTarget != nearestDefender &&
                IsCurrentTargetValid() && PlanarDistance(transform.position, currentTarget.position) <= targetLoseRange)
            {
                float currentDistance = PlanarDistance(transform.position, currentTarget.position);
                if (nearestDistance > 1.5f && nearestDistance + 0.55f >= currentDistance)
                    return;
            }

            currentTarget = nearestDefender;
            currentTargetType = nearestDefenderType;
            currentServantTarget = nearestServant;
            return;
        }

        // If no defender is close, keep the current valid objective until it is genuinely lost.
        if (!force && IsCurrentTargetValid() && currentTarget != null &&
            PlanarDistance(transform.position, currentTarget.position) <= targetLoseRange)
            return;

        if (cathedralCore != null && !cathedralCore.IsDestroyed())
        {
            currentTarget = cathedralCore.transform;
            currentTargetType = TargetType.Core;
            currentServantTarget = null;
        }
        else
        {
            currentTarget = null;
            currentTargetType = TargetType.Core;
            currentServantTarget = null;
        }
    }

    private bool HandleWaveTactics()
    {
        if (isDead || isKnockedUp) return false;
        if (waveManager == null)
            waveManager = WaveManager.Instance != null ? WaveManager.Instance : FindAnyObjectByType<WaveManager>();
        if (waveManager == null || !hasWaveSpawnContext) return false;

        if (isRetreatingToSpawn)
        {
            // Stay at the spawn until the following wave starts. Existing retreaters then become
            // reinforcements rather than being counted as a new-wave staging group.
            if (waveManager.IsWaveInProgress() && waveManager.GetCurrentWave() > spawnWaveNumber)
            {
                isRetreatingToSpawn = false;
                spawnWaveNumber = waveManager.GetCurrentWave();
                hasWaveSpawnContext = true;
                currentTarget = null;
                currentServantTarget = null;
                destinationRefreshTimer = 0f;
                return false;
            }

            currentTarget = null;
            currentServantTarget = null;
            currentTargetType = TargetType.Core;
            float homeDistance = PlanarDistance(transform.position, spawnAnchor);
            if (homeDistance > 1.0f) MoveTowards(spawnAnchor);
            else StopMoving();
            return true;
        }

        if (waveManager.ShouldEnemyWaitForGroup(spawnWaveNumber))
        {
            currentTarget = null;
            currentServantTarget = null;
            currentTargetType = TargetType.Core;
            float homeDistance = PlanarDistance(transform.position, spawnAnchor);
            if (homeDistance > 1.0f) MoveTowards(spawnAnchor);
            else StopMoving();
            return true;
        }

        return false;
    }

    public void ConfigureWaveSpawn(WaveManager manager, int waveNumber, Vector3 sharedSpawnAnchor)
    {
        waveManager = manager;
        spawnWaveNumber = Mathf.Max(0, waveNumber);
        spawnAnchor = sharedSpawnAnchor;
        hasWaveSpawnContext = manager != null && spawnWaveNumber > 0;
        isRetreatingToSpawn = false;
    }

    public int GetSpawnWaveNumber() => spawnWaveNumber;
    public bool HasWaveSpawnContext() => hasWaveSpawnContext;
    public bool IsRetreatingToSpawn() => isRetreatingToSpawn;

    public void OrderRetreatToSpawn()
    {
        if (isDead || isRetreatingToSpawn || isKnockedUp) return;
        isRetreatingToSpawn = true;
        retreatStartedAt = Time.time;
        isAttacking = false;
        currentTarget = null;
        currentServantTarget = null;
        destinationRefreshTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.ResetPath();
        }
    }

    public bool TryReleaseRetreatToCombat(float minimumDuration)
    {
        if (!isRetreatingToSpawn || Time.time - retreatStartedAt < Mathf.Max(0f, minimumDuration))
            return false;
        isRetreatingToSpawn = false;
        retreatStartedAt = 0f;
        currentTarget = null;
        currentServantTarget = null;
        destinationRefreshTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        return true;
    }

    public void ReleaseForNextWave(int newWaveNumber)
    {
        if (!isRetreatingToSpawn || newWaveNumber <= spawnWaveNumber) return;
        isRetreatingToSpawn = false;
        retreatStartedAt = 0f;
        spawnWaveNumber = newWaveNumber;
        hasWaveSpawnContext = waveManager != null;
        currentTarget = null;
        currentServantTarget = null;
        destinationRefreshTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
    }

    private bool IsCurrentTargetValid()
    {
        if (currentTarget == null) return false;
        switch (currentTargetType)
        {
            case TargetType.Core: return cathedralCore != null && !cathedralCore.IsDestroyed();
            case TargetType.Doll: return dollHealth != null && !dollHealth.IsDead();
            case TargetType.Servant: return currentServantTarget != null && !currentServantTarget.IsDead();
            default: return false;
        }
    }

    private void HandleMelee()
    {
        if (CombatStatusController.PreventsAttacksFor(transform))
        {
            if (currentTarget != null) MoveTowards(currentTarget.position);
            return;
        }
        float attackRange = currentTargetType == TargetType.Core ? coreAttackRange : meleeRange;
        float distance = PlanarDistance(transform.position, currentTarget.position);
        if (currentTargetType != TargetType.Core &&
            CombatVerticalUtility.FootHeightDifference(transform, currentTarget) > Mathf.Min(meleeVerticalTolerance, GetStrictVerticalDamageTolerance()))
        {
            MoveTowards(currentTarget.position);
            return;
        }
        if (distance <= attackRange + 0.12f)
        {
            StopMoving();
            TryMeleeAttack(attackRange);
        }
        else MoveTowards(currentTarget.position);
    }

    private void TryMeleeAttack(float range)
    {
        if (attackCooldownTimer > 0f || isAttacking || CombatStatusController.PreventsAttacksFor(transform)) return;
        StartCoroutine(MeleeAttackCoroutine(range));
    }

    private IEnumerator MeleeAttackCoroutine(float range)
    {
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(meleeCombatProfile);
        isAttacking = true;
        animatorAttackIndex = 1;
        if (animatorBridge != null)
        {
            animatorBridge.SetInteger("AttackIndex", animatorAttackIndex);
            animatorBridge.SetTrigger("Attack");
        }
        StopMoving();
        float cooldownMultiplier = GetEnemyCooldownMultiplier();
        attackCooldownTimer = meleeCooldown * cooldownMultiplier;
        Transform targetAtStart = currentTarget;
        TargetType targetTypeAtStart = currentTargetType;
        // Melee damage uses a radial distance check, so the visual radius represents that exact range.
        Vector3 center = transform.position + Vector3.up * 0.9f;
        float radius = range + 0.4f;
        FaceTarget(targetAtStart != null ? targetAtStart.position : transform.position + transform.forward);
        PlayCombatSound(meleeAttackSound, combatSoundVolume);
        yield return ShowAttackTelegraph(targetAtStart, meleeTelegraphLeadTime);
        AttackHitboxVisualizer.ShowEnemyHitbox(center, radius, meleeAttackDuration);
        yield return new WaitForSeconds(meleeAttackDuration);
        while (CombatFeedbackManager.IsActorInHitStop(transform))
            yield return null;

        if (!isDead && targetAtStart != null && IsTargetStillValid(targetAtStart, targetTypeAtStart) &&
            PlanarDistance(transform.position, targetAtStart.position) <= range + 0.4f &&
            (targetTypeAtStart == TargetType.Core ||
             CombatVerticalUtility.FootHeightDifference(transform, targetAtStart) <= Mathf.Min(meleeVerticalTolerance, GetStrictVerticalDamageTolerance())))
        {
            float finalDamage = meleeDamage * GetEnemyDamageMultiplier();
            DamageTarget(targetAtStart, targetTypeAtStart, finalDamage, activeAttackProfile);
            AttackHitboxVisualizer.ShowSuccessfulHit(center, radius, 0.08f);
        }

        isAttacking = false;
        activeAttackProfile = null;
        ResumeMovement();
    }

    private void HandleRanged()
    {
        if (currentTarget == null) return;
        if (CombatStatusController.PreventsAttacksFor(transform)) { MoveTowards(currentTarget.position); return; }
        float distance = PlanarDistance(transform.position, currentTarget.position);
        if (currentTargetType != TargetType.Core &&
            CombatVerticalUtility.FootHeightDifference(transform, currentTarget) > Mathf.Min(rangedVerticalTolerance, GetStrictVerticalDamageTolerance()))
        {
            MoveTowards(currentTarget.position);
            return;
        }
        if (distance > rangedAttackRange) { MoveTowards(currentTarget.position); return; }
        if (distance < rangedMinimumDistance) { MoveAwayFromTarget(); return; }
        StopMoving();
        FaceTarget(currentTarget.position);
        TryRangedAttack();
    }

    private void MoveAwayFromTarget()
    {
        if (currentTarget == null) return;
        Vector3 away = transform.position - currentTarget.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -transform.forward;
        away.Normalize();
        MoveTowards(transform.position + away * 2f);
    }

    private void TryRangedAttack()
    {
        if (attackCooldownTimer > 0f || isAttacking || CombatStatusController.PreventsAttacksFor(transform)) return;
        if (projectilePrefab == null)
        {
            Debug.LogWarning(name + ": projectile prefab distance manquant.", this);
            return;
        }
        StartCoroutine(RangedAttackCoroutine());
    }

    private IEnumerator RangedAttackCoroutine()
    {
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(rangedCombatProfile);
        isAttacking = true;
        animatorAttackIndex = 2;
        if (animatorBridge != null)
        {
            animatorBridge.SetInteger("AttackIndex", animatorAttackIndex);
            animatorBridge.SetTrigger("Attack");
        }
        StopMoving();
        attackCooldownTimer = rangedCooldown * GetEnemyCooldownMultiplier();
        Transform targetAtStart = currentTarget;
        TargetType targetTypeAtStart = currentTargetType;
        FaceTarget(targetAtStart != null ? targetAtStart.position : transform.position + transform.forward);
        PlayCombatSound(rangedAttackSound, combatSoundVolume);
        Vector3 center = transform.position + Vector3.up * 1f + transform.forward * 0.8f;
        yield return ShowAttackTelegraph(targetAtStart, rangedTelegraphLeadTime);
        AttackHitboxVisualizer.ShowEnemyHitbox(center, 0.45f, rangedAttackDuration);
        yield return new WaitForSeconds(rangedAttackDuration);
        while (CombatFeedbackManager.IsActorInHitStop(transform))
            yield return null;

        if (!isDead && targetAtStart != null && IsTargetStillValid(targetAtStart, targetTypeAtStart) &&
            (targetTypeAtStart == TargetType.Core ||
             CombatVerticalUtility.FootHeightDifference(transform, targetAtStart) <= Mathf.Min(rangedVerticalTolerance, GetStrictVerticalDamageTolerance())))
        {
            Transform spawn = projectileSpawnPoint != null ? projectileSpawnPoint : transform;
            GameObject projectile = Instantiate(projectilePrefab, spawn.position, spawn.rotation);
            EnemyProjectile projectileScript = projectile.GetComponent<EnemyProjectile>();
            if (projectileScript == null) projectileScript = projectile.AddComponent<EnemyProjectile>();
            projectileScript.Initialize(targetAtStart, targetTypeAtStart, rangedDamage * GetEnemyDamageMultiplier(),
                CombatVerticalUtility.GetFootHeight(transform), GetStrictVerticalDamageTolerance(), activeAttackProfile, transform);
        }
        isAttacking = false;
        activeAttackProfile = null;
        ResumeMovement();
    }

    private void PlayCombatSound(AudioClip clip, float volume)
    {
        if (clip == null || volume <= 0f) return;
        if (combatAudioSource != null) combatAudioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        else AudioSource.PlayClipAtPoint(clip, transform.position, Mathf.Clamp01(volume));
    }

    private void UpdateFootstepAudio()
    {
        if (footstepClips == null || footstepClips.Length == 0 || isAttacking || footstepVolume <= 0f)
        {
            footstepTimer = 0f;
            return;
        }

        Vector3 velocity = Vector3.zero;
        if (agent != null && agent.enabled && agent.isOnNavMesh) velocity = agent.velocity;
        else if (body != null) velocity = body.linearVelocity;
        else velocity = desiredMoveDirection * moveSpeed;
        velocity.y = 0f;
        if (velocity.magnitude < Mathf.Max(0f, footstepMinimumSpeed))
        {
            footstepTimer = 0f;
            return;
        }

        footstepTimer -= Time.deltaTime;
        if (footstepTimer > 0f) return;
        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
        PlayCombatSound(clip, footstepVolume);
        footstepTimer = Mathf.Max(0.05f, footstepInterval);
    }

    private IEnumerator ShowAttackTelegraph(Transform target, float leadTime)
    {
        if (attackTelegraphPrefab == null || target == null || leadTime <= 0f)
            yield break;

        GameObject warning = Instantiate(attackTelegraphPrefab, target.position + attackTelegraphOffset, Quaternion.identity);
        if (warning != null)
        {
            warning.name = attackTelegraphPrefab.name + " (Attack Warning)";
            // Follow a moving target during the warning window; art and scale remain prefab-authored.
            warning.transform.SetParent(target, true);
            Destroy(warning, Mathf.Max(0.1f, leadTime + 0.08f));
        }
        yield return new WaitForSeconds(leadTime);
        if (warning != null) Destroy(warning);
    }

    private void HandleHealer()
    {
        EnemyHealth wounded = FindWoundedEnemy();
        if (wounded != null)
        {
            // The support unit and nearby injured ally are participating in the same fight.
            CombatFeedbackManager.ReportPursuit(transform, wounded.transform);
            float distance = PlanarDistance(transform.position, wounded.transform.position);
            if (distance <= healRange) { StopMoving(); FaceTarget(wounded.transform.position); TryHeal(wounded); }
            else MoveTowards(wounded.transform.position);
            return;
        }

        EnemyHealth ally = FindNearestLivingEnemy();
        if (ally != null)
        {
            Vector3 dir = ally.transform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                dir.Normalize();
                Vector3 desired = ally.transform.position - dir * healerFollowDistance;
                if (PlanarDistance(transform.position, desired) > 1f) MoveTowards(desired);
                else StopMoving();
            }
            return;
        }
        if (cathedralCore != null && !cathedralCore.IsDestroyed()) MoveTowards(cathedralCore.transform.position);
    }

    private EnemyHealth FindWoundedEnemy()
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>();
        EnemyHealth closest = null;
        float closestDistance = healRange;
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy == this || enemy.IsDead() || enemy.GetCurrentHealth() >= enemy.GetMaxHealth()) continue;
            float d = PlanarDistance(transform.position, enemy.transform.position);
            if (d < closestDistance) { closestDistance = d; closest = enemy; }
        }
        return closest;
    }

    private EnemyHealth FindNearestLivingEnemy()
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>();
        EnemyHealth closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy == this || enemy.IsDead()) continue;
            float d = PlanarDistance(transform.position, enemy.transform.position);
            if (d < closestDistance) { closestDistance = d; closest = enemy; }
        }
        return closest;
    }

    private void TryHeal(EnemyHealth target)
    {
        if (healCooldownTimer > 0f || target == null || target.IsDead() || CombatStatusController.PreventsAttacksFor(transform)) return;
        target.Heal(healAmount);
        healCooldownTimer = healCooldown;
        AttackHitboxVisualizer.ShowEnemyHitbox(target.transform.position + Vector3.up, 0.5f, 0.1f);
    }

    private float GetStrictVerticalDamageTolerance()
    {
        return Mathf.Max(0.1f, Mathf.Min(maxVerticalDamageDifference, strictVerticalDamageCap));
    }

    private void DamageTarget(Transform target, TargetType type, float damage, CombatAttackProfile attackProfile)
    {
        // Core attacks are objective-based; damage to characters must stay on the same vertical level.
        if (type != TargetType.Core && target != null &&
            CombatVerticalUtility.FootHeightDifference(transform, target) > GetStrictVerticalDamageTolerance())
            return;

        if (type == TargetType.Core)
        {
            if (cathedralCore != null) cathedralCore.TakeDamage(damage, attackProfile, transform);
        }
        else if (type == TargetType.Doll)
        {
            if (dollHealth != null) dollHealth.TakeDamage(damage, transform.position, attackProfile, transform);
        }
        else if (type == TargetType.Servant)
        {
            ServantController servant = target != null ? target.GetComponentInParent<ServantController>() : null;
            if (servant != null && !servant.IsDead())
                servant.TakeDamage(damage, transform.position, attackProfile, transform);
        }
    }

    private bool IsTargetStillValid(Transform target, TargetType type)
    {
        if (target == null) return false;
        if (type == TargetType.Core) return cathedralCore != null && !cathedralCore.IsDestroyed();
        if (type == TargetType.Doll) return dollHealth != null && !dollHealth.IsDead();
        if (type == TargetType.Servant)
        {
            ServantController servant = target.GetComponentInParent<ServantController>();
            return servant != null && !servant.IsDead();
        }
        return false;
    }

    private float GetEnemyDamageMultiplier()
    {
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        float multiplier = cycle != null ? cycle.GetEnemyDamageMultiplier() : 1f;
        if (DangerManager.Instance != null)
            multiplier *= DangerManager.Instance.GetEnemyPressureMultiplier();
        return multiplier;
    }

    private float GetEnemyCooldownMultiplier()
    {
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        float multiplier = cycle != null ? cycle.GetEnemyCooldownMultiplier() : 1f;
        if (DangerManager.Instance != null)
            multiplier /= Mathf.Max(0.65f, DangerManager.Instance.GetEnemyPressureMultiplier());
        return Mathf.Max(0.55f, multiplier);
    }

    private void MoveTowards(Vector3 targetPosition)
    {
        if (isDead || isAttacking) return;
        movementIntentDirection = targetPosition - transform.position;
        movementIntentDirection.y = 0f;
        if (movementIntentDirection.sqrMagnitude < 0.0004f) { StopMoving(); return; }
        movementIntentDirection.Normalize();
        desiredMoveDirection = movementIntentDirection;

        bool canUseNavMesh = agent != null && agent.enabled && agent.isOnNavMesh;
        if (!canUseNavMesh && fallbackDetourTimer > 0f)
        {
            fallbackDetourTimer -= Time.deltaTime;
            if (fallbackDetourTimer > 0f)
                desiredMoveDirection = Quaternion.Euler(0f, fallbackDetourAngle, 0f) * movementIntentDirection;
            else
                fallbackDetourTimer = 0f;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform);
            agent.angularSpeed = rotationSpeed * 45f;
            if (destinationRefreshTimer <= 0f || (agent.destination - targetPosition).sqrMagnitude > 0.5f)
            {
                agent.SetDestination(targetPosition);
                destinationRefreshTimer = 0.25f;
            }
        }
        else if (body != null && !body.isKinematic)
        {
            desiredMoveDirection = GroundMovementUtility.SteerAroundObstacles(transform, desiredMoveDirection, obstacleProbeDistance);
        }
        else
        {
            Vector3 steered = GroundMovementUtility.SteerAroundObstacles(transform, desiredMoveDirection, obstacleProbeDistance);
            if (steered.sqrMagnitude > 0.001f)
            {
                transform.position += steered * moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform) * Time.deltaTime;
                FaceDirection(steered);
            }
            GroundMovementUtility.SnapToGround(transform);
        }
    }

    private void UpdateMovementRecovery()
    {
        if (movementIntentDirection.sqrMagnitude < 0.01f || isAttacking || isKnockedUp)
        {
            ResetMovementProgressTracking();
            return;
        }

        float speedMultiplier = CombatStatusController.GetMovementSpeedMultiplier(transform);
        if (speedMultiplier <= 0.05f)
        {
            ResetMovementProgressTracking();
            return;
        }

        movementProgressCheckTimer -= Time.deltaTime;
        if (movementProgressCheckTimer > 0f)
            return;

        Vector3 currentPosition = transform.position;
        Vector3 progress = currentPosition - movementProgressPosition;
        progress.y = 0f;
        movementProgressPosition = currentPosition;
        movementProgressCheckTimer = MovementProgressCheckInterval;

        float minimumProgress = Mathf.Max(
            MinimumMovementProgress,
            moveSpeed * speedMultiplier * MovementProgressCheckInterval * 0.15f
        );
        if (progress.magnitude >= minimumProgress)
        {
            movementStuckTimer = 0f;
            navMeshRecoveryAttempts = 0;
            fallbackDetourIndex = 0;
            fallbackDetourTimer = 0f;
            return;
        }

        movementStuckTimer += MovementProgressCheckInterval;
        if (movementStuckTimer < MovementStuckTimeout)
            return;

        movementStuckTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh &&
            navMeshRecoveryAttempts < NavMeshRecoveryAttemptsBeforeFallback)
        {
            navMeshRecoveryAttempts++;
            agent.isStopped = false;
            agent.ResetPath();
            destinationRefreshTimer = 0f;
            return;
        }

        SwitchToFallbackMovement();
        fallbackDetourAngle = FallbackDetourAngles[fallbackDetourIndex];
        fallbackDetourIndex = (fallbackDetourIndex + 1) % FallbackDetourAngles.Length;
        fallbackDetourTimer = FallbackDetourDuration;
    }

    private void ResetMovementProgressTracking()
    {
        movementProgressPosition = transform.position;
        movementProgressCheckTimer = MovementProgressCheckInterval;
        movementStuckTimer = 0f;
        navMeshRecoveryAttempts = 0;
        fallbackDetourIndex = 0;
        fallbackDetourTimer = 0f;
    }

    private void SwitchToFallbackMovement()
    {
        if (agent != null && agent.enabled)
        {
            if (agent.isOnNavMesh)
                agent.ResetPath();
            agent.enabled = false;
        }

        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        destinationRefreshTimer = 0f;
    }

    private void StopMoving()
    {
        desiredMoveDirection = Vector3.zero;
        movementIntentDirection = Vector3.zero;
        ResetMovementProgressTracking();
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
        if (body != null && !body.isKinematic)
        {
            Vector3 v = body.linearVelocity;
            v.x = 0f; v.z = 0f;
            body.linearVelocity = v;
        }
    }

    private void ResumeMovement()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f) FaceDirection(direction.normalized);
    }

    private void FaceDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
    }

    private void HandleCooldowns()
    {
        attackCooldownTimer = Mathf.Max(0f, attackCooldownTimer - Time.deltaTime);
        healCooldownTimer = Mathf.Max(0f, healCooldownTimer - Time.deltaTime);
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    public void CancelAttackForStatus()
    {
        if (!isAttacking) return;
        StopAllCoroutines();
        isAttacking = false;
        activeAttackProfile = null;
        ResumeMovement();
    }

    public void TakeDamage(float damage, Vector3 knockbackDirection)
    {
        TakeDamage(damage, knockbackDirection, true, null, null);
    }

    public void TakeDamage(float damage, Vector3 knockbackDirection, bool applyHitReaction)
    {
        TakeDamage(damage, knockbackDirection, applyHitReaction, null, null);
    }

    /// <summary>Shared damage entry point with optional category/class profile and attacker actor.</summary>
    public void TakeDamage(float damage, Vector3 knockbackDirection, bool applyHitReaction, CombatAttackProfile incomingProfile, Transform attacker)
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
        if (actualDamage > 0f) PlayCombatSound(hurtSound, combatSoundVolume);

        if (currentHealth <= 0f)
        {
            Die();
            if (applyHitReaction)
                ApplyHitKnockback(knockbackDirection, normalHitKnockbackForce, normalHitUpwardForce,
                    CombatFeedbackManager.GetEffectiveHitStunDuration(incomingProfile, normalHitStunDuration));
            return;
        }

        // A nearby hit immediately draws aggro away from the Core; this also registers combat state.
        FindTargets();
        ChooseTarget(false);
        CombatFeedbackManager.ReportPursuit(transform, currentTarget);

        if (applyHitReaction && canInterrupt)
        {
            if (isAttacking)
            {
                StopAllCoroutines();
                isAttacking = false;
                activeAttackProfile = null;
            }
            ApplyHitKnockback(knockbackDirection, normalHitKnockbackForce, normalHitUpwardForce,
                CombatFeedbackManager.GetEffectiveHitStunDuration(incomingProfile, normalHitStunDuration));
        }
    }

    /// <summary>Periodic status damage reduces health without creating repeated hit-stop/stun loops.</summary>
    public void TakeStatusDamage(float damage)
    {
        if (isDead || damage <= 0f) return;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        if (currentHealth <= 0f) Die();
    }

    public void ApplyHitKnockback(Vector3 direction)
    {
        ApplyHitKnockback(direction, Mathf.Max(normalHitKnockbackForce, 4.2f),
            Mathf.Max(normalHitUpwardForce, 1.35f), Mathf.Max(normalHitStunDuration, 0.35f));
    }

    public void ApplyHitKnockback(Vector3 direction, float horizontalForce, float upwardForce, float stunDuration)
    {
        // Keep the historical force floors, but honour an explicitly configured hit-stun duration.
        ApplyDiveImpactKnockback(direction, Mathf.Max(horizontalForce, 4.2f),
            Mathf.Max(upwardForce, 1.35f), Mathf.Max(0f, stunDuration));
    }

    /// <summary>
    /// Launches an enemy vertically and away from the Doll when hit by her dive impact.
    /// NavMesh-driven enemies temporarily switch to Rigidbody motion, then return to their
    /// nearest NavMesh position after landing. Dead bodies can also receive the impulse.
    /// </summary>
    public void ApplyDiveImpactKnockback(
        Vector3 horizontalDirection,
        float horizontalForce,
        float upwardForce,
        float stunDuration,
        CombatAttackProfile incomingProfile = null
    )
    {
        if (incomingProfile != null)
            stunDuration = CombatFeedbackManager.GetEffectiveHitStunDuration(incomingProfile, stunDuration);
        if (isAttacking && !CombatFeedbackManager.ShouldInterrupt(activeAttackProfile, incomingProfile))
            return;
        if (isAttacking)
        {
            StopAllCoroutines();
            isAttacking = false;
            activeAttackProfile = null;
        }
        if (body == null)
            body = GetComponent<Rigidbody>();

        // Some prefabs have a NavMeshAgent but no physical body. The hit reaction needs a real
        // Rigidbody and a convex collider; non-convex imported mesh colliders cannot fly safely.
        if (body == null)
        {
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }

        MeshCollider[] meshColliders = GetComponentsInChildren<MeshCollider>(true);
        foreach (MeshCollider meshCollider in meshColliders)
            if (meshCollider != null && !meshCollider.convex) meshCollider.enabled = false;

        bool hasUsableCollider = false;
        Collider[] existingColliders = GetComponentsInChildren<Collider>(true);
        foreach (Collider existingCollider in existingColliders)
        {
            if (existingCollider != null && existingCollider.enabled && !existingCollider.isTrigger)
            {
                hasUsableCollider = true;
                break;
            }
        }
        if (!hasUsableCollider)
        {
            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule == null) capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.6f;
            capsule.radius = 0.35f;
            capsule.center = Vector3.up * 0.8f;
        }

        horizontalDirection.y = 0f;
        if (horizontalDirection.sqrMagnitude < 0.001f)
            horizontalDirection = -transform.forward;
        horizontalDirection.Normalize();

        Vector3 launchVelocity =
            horizontalDirection * Mathf.Max(0f, horizontalForce) +
            Vector3.up * Mathf.Max(0f, upwardForce);

        if (isDead)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = launchVelocity;
            body.WakeUp();
            return;
        }

        bool restoreAgentAfterLanding;
        int navAreaMask;

        // Preserve the original NavMesh state if the Doll hits an enemy again while
        // it is still airborne; otherwise a second impact could strand the agent disabled.
        if (isKnockedUp)
        {
            restoreAgentAfterLanding = restoreNavMeshAfterKnockback;
            navAreaMask = knockbackNavAreaMask;
        }
        else
        {
            restoreAgentAfterLanding = agent != null && agent.enabled && agent.isOnNavMesh;
            navAreaMask = agent != null ? agent.areaMask : NavMesh.AllAreas;
            restoreNavMeshAfterKnockback = restoreAgentAfterLanding;
            knockbackNavAreaMask = navAreaMask;
        }

        bool agentWasEnabled = agent != null && agent.enabled;

        if (diveKnockbackRoutine != null)
            StopCoroutine(diveKnockbackRoutine);
        StopAllCoroutines();

        isAttacking = false;
        isKnockedUp = true;
        desiredMoveDirection = Vector3.zero;

        if (agentWasEnabled)
        {
            if (agent.isOnNavMesh)
                agent.isStopped = true;
            agent.enabled = false;
        }

        body.isKinematic = false;
        body.useGravity = true;
        body.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.linearVelocity = launchVelocity;
        body.WakeUp();

        diveKnockbackRoutine = StartCoroutine(
            RecoverFromDiveKnockback(
                restoreAgentAfterLanding,
                navAreaMask,
                Mathf.Max(0.1f, stunDuration)
            )
        );
    }

    private IEnumerator RecoverFromDiveKnockback(
        bool restoreAgentAfterLanding,
        int navAreaMask,
        float minimumStunDuration
    )
    {
        float elapsed = 0f;
        float maximumWait = minimumStunDuration + 2.5f;
        bool grounded = false;

        while (elapsed < maximumWait)
        {
            yield return new WaitForFixedUpdate();
            if (CombatFeedbackManager.IsActorInHitStop(transform))
                continue;
            elapsed += Time.fixedDeltaTime;

            if (elapsed >= minimumStunDuration && IsGroundedAfterKnockback())
            {
                grounded = true;
                break;
            }
        }

        if (grounded && body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;

            // Keep the enemy fully disabled for a short, visible recovery after touching the ground.
            float landingElapsed = 0f;
            while (landingElapsed < postLandingStunDuration)
            {
                yield return new WaitForFixedUpdate();
                if (CombatFeedbackManager.IsActorInHitStop(transform))
                    continue;
                landingElapsed += Time.fixedDeltaTime;
                if (body != null)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
        }

        if (restoreAgentAfterLanding && grounded && agent != null && body != null)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 2.5f, navAreaMask))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                body.useGravity = false;
                transform.position = navHit.position;
                agent.enabled = true;

                bool warped = agent.Warp(navHit.position);
                if (warped && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                }
                else
                {
                    agent.enabled = false;
                    body.isKinematic = false;
                    body.useGravity = true;
                }
            }
            // If there is no NavMesh nearby, leave the Rigidbody as the movement fallback.
        }

        if (body != null && !body.isKinematic && (agent == null || !agent.enabled))
            body.useGravity = true;
        isKnockedUp = false;
        diveKnockbackRoutine = null;
        restoreNavMeshAfterKnockback = false;
    }

    private bool IsGroundedAfterKnockback()
    {
        if (body == null || body.linearVelocity.y > 0.25f)
            return false;

        Collider ownCollider = GetComponent<Collider>();
        if (ownCollider == null)
            ownCollider = GetComponentInChildren<Collider>();

        float bottomY = ownCollider != null ? ownCollider.bounds.min.y : transform.position.y;
        Vector3 rayOrigin = new Vector3(transform.position.x, bottomY + 0.08f, transform.position.z);
        return Physics.Raycast(
            rayOrigin,
            Vector3.down,
            0.35f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;
        float previousHealth = currentHealth;
        currentHealth = Mathf.Min(currentHealth + amount, maxHealth);
        CombatFeedbackManager.ReportHealingApplied(transform, currentHealth - previousHealth, maxHealth);
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        PlayCombatSound(deathSound, combatSoundVolume);
        isAttacking = false;
        activeAttackProfile = null;
        StopAllCoroutines();
        StopMoving();
        corpseConsumed = false;
        if (lootPickup != null)
            lootPickup.InitializeFlesh(fleshReward);
        else
            Debug.LogWarning(name + ": LootPickup manquant ; la chair reste récupérable par les serviteurs, mais ajoute LootPickup pour la collecte par la dolle.", this);

        EnemyDrop drop = GetComponent<EnemyDrop>();
        if (drop != null) drop.Drop();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.enabled = false;
        ApplyFleshCorpseMaterial();
        if (agent != null) agent.enabled = false;
        if (body == null)
        {
            // Some imported enemy prefabs only had a NavMeshAgent. Give the corpse a
            // simple physical root so it can settle on the terrain instead of freezing mid-air.
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            // A non-convex MeshCollider cannot participate in a dynamic Rigidbody. Disable such
            // render-mesh colliders on the corpse and give the root a reliable capsule instead.
            MeshCollider[] meshColliders = GetComponentsInChildren<MeshCollider>(true);
            foreach (MeshCollider meshCollider in meshColliders)
                if (meshCollider != null && !meshCollider.convex) meshCollider.enabled = false;
            CapsuleCollider rootCapsule = GetComponent<CapsuleCollider>();
            if (rootCapsule == null)
            {
                rootCapsule = gameObject.AddComponent<CapsuleCollider>();
                rootCapsule.height = 1.6f;
                rootCapsule.radius = 0.35f;
                rootCapsule.center = Vector3.up * 0.8f;
            }
        }
        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.constraints &= ~(RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ);
            body.WakeUp();
        }
        if (dollExperience != null) dollExperience.AddXP(xpReward);
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave) SaveManager.Instance.RequestSave();
    }

    public bool ShouldPersistAsCorpse => isDead && !corpseConsumed && (lootPickup == null || lootPickup.IsAvailable());

    /// <summary>
    /// Marks a corpse as consumed before its reward is granted. Resource managers can
    /// save immediately, so this state change must precede AddFlesh to avoid duplicating it.
    /// </summary>
    public bool TryConsumeCorpse(out int fleshRewardAmount)
    {
        fleshRewardAmount = 0;
        if (!ShouldPersistAsCorpse)
            return false;

        corpseConsumed = true;
        if (lootPickup != null) lootPickup.SetAvailable(false);
        fleshRewardAmount = Mathf.Max(0, fleshReward);
        return true;
    }

    public void WriteToSave(EnemySaveState data)
    {
        if (data == null) return;
        Vector3 p = transform.position;
        Vector3 s = transform.localScale;
        data.type = (int)enemyType;
        data.x = p.x; data.y = p.y; data.z = p.z;
        data.yaw = transform.eulerAngles.y;
        data.scaleX = s.x; data.scaleY = s.y; data.scaleZ = s.z;
        data.health = currentHealth;
        data.dead = isDead;
        data.hasCooldownState = true;
        data.attackCooldownRemaining = Mathf.Max(0f, attackCooldownTimer);
        data.healCooldownRemaining = Mathf.Max(0f, healCooldownTimer);
        data.hasWaveSpawnContext = hasWaveSpawnContext;
        data.spawnWaveNumber = spawnWaveNumber;
        data.spawnX = spawnAnchor.x; data.spawnY = spawnAnchor.y; data.spawnZ = spawnAnchor.z;
        data.isRetreatingToSpawn = isRetreatingToSpawn;
    }

    public void RestoreFromSave(EnemySaveState data)
    {
        if (data == null) return;
        restoringSnapshot = true;
        transform.position = new Vector3(data.x, data.y, data.z);
        transform.rotation = Quaternion.Euler(0f, data.yaw, 0f);
        transform.localScale = new Vector3(data.scaleX, data.scaleY, data.scaleZ);
        currentHealth = Mathf.Clamp(data.health, 0f, maxHealth);
        isDead = data.dead || currentHealth <= 0f;
        corpseConsumed = false;
        attackCooldownTimer = data.hasCooldownState ? Mathf.Max(0f, data.attackCooldownRemaining) : 0f;
        healCooldownTimer = data.hasCooldownState ? Mathf.Max(0f, data.healCooldownRemaining) : 0f;
        if (data.hasWaveSpawnContext)
        {
            spawnWaveNumber = Mathf.Max(0, data.spawnWaveNumber);
            spawnAnchor = new Vector3(data.spawnX, data.spawnY, data.spawnZ);
            hasWaveSpawnContext = waveManager != null && spawnWaveNumber > 0;
            isRetreatingToSpawn = data.isRetreatingToSpawn;
        }
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        restoringSnapshot = false;
        if (isDead) RestoreDeadAppearance();
        else
        {
            RestoreOriginalFleshMaterials();
            if (lootPickup != null) lootPickup.SetAvailable(false);
            FindTargets();
            ChooseTarget(true);
            if (agent != null && agent.enabled)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, agent.areaMask)) agent.Warp(hit.position);
                if (agent.isOnNavMesh) agent.isStopped = false;
            }
        }
    }

    private void RestoreDeadAppearance()
    {
        isAttacking = false;
        corpseConsumed = false;
        if (lootPickup != null) lootPickup.InitializeFlesh(fleshReward);
        if (agent != null) agent.enabled = false;
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.enabled = false;
        ApplyFleshCorpseMaterial();
        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.constraints &= ~(RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ);
        }
    }

    public float GetCurrentHealth() => currentHealth;
    public float GetMaxHealth() => maxHealth;
    public bool IsDead() => isDead;
    public int GetFleshReward() => fleshReward;
    public EnemyType GetEnemyType() => enemyType;
}
