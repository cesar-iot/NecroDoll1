using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class ServantController : MonoBehaviour
{
    // Numeric values preserve existing prefab and save mappings: 0=Axe, 1=Umbrella, 2=Shovel.
    // Legacy aliases are intentionally removed so only the three real servant types appear.
    public enum ServantType
    {
        Axe = 0,
        Shovel = 2,
        Umbrella = 1
    }

    public enum ServantMode
    {
        Follow,
        Guard
    }

    private enum AIState
    {
        Following,
        Guarding,
        Fighting,
        Collecting,
        Returning
    }

    [Header("SERVANT TYPE — AXE / SHOVEL / UMBRELLA")]
    [SerializeField]
    private ServantType servantType =
        ServantType.Axe;


    [Header("COMBAT PROFILES — ASSIGNABLE ASSETS")]
    [Tooltip("Optional profiles per attack; empty fields use CombatFeedbackManager's default profile.")]
    [SerializeField] private CombatAttackProfile meleeCombatProfile;
    [SerializeField] private CombatAttackProfile shovelMeleeCombatProfile;
    [SerializeField] private CombatAttackProfile shovelProjectileCombatProfile;
    private CombatAttackProfile activeAttackProfile;
    [Header("MOVEMENT")]
    [SerializeField] private float followDistance = 3f;
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private float rotationSpeed = 8f;

    [Header("AGGRO")]
    [SerializeField] private float aggroRange = 7f;
    [SerializeField] private float loseAggroRange = 14f;
    [SerializeField] private float returnDistance = 10f;
    [Tooltip("Intervalle minimal entre deux recherches globales de cible quand aucun ennemi n'est engagé.")]
    [SerializeField, Min(0.05f)] private float enemySearchInterval = 0.2f;
    private float enemySearchTimer;

    [Header("MELEE COMBAT")]
    [SerializeField] private float attackRange = 1.8f;
    [Tooltip("Maximum vertical difference allowed for melee combat. Reduces hits through tall ledges.")]
    [SerializeField, Min(0.1f)] private float meleeVerticalTolerance = 0.95f;
    [Tooltip("Strict vertical cap for servant melee damage, including existing prefabs with older serialized tolerances.")]
    [SerializeField, Min(0.1f)] private float strictMeleeDamageVerticalTolerance = 0.65f;
    [Tooltip("Maximum vertical difference allowed for Shovel throws and ranged approach.")]
    [SerializeField, Min(0.1f)] private float shovelVerticalTolerance = 1.25f;
    [Tooltip("Strict maximum vertical separation at the moment a Shovel projectile damages an enemy.")]
    [SerializeField, Min(0.1f)] private float shovelProjectileVerticalDamageTolerance = 0.65f;
    [Tooltip("Rayon de la vraie hitbox sphérique de chaque coup au corps-à-corps.")]
    [SerializeField, Min(0.1f)] private float servantAttackHitboxRadius = 1f;
    [Tooltip("Hauteur du centre de la hitbox de frappe par rapport aux pieds du servant.")]
    [SerializeField, Min(0f)] private float servantAttackHitboxHeight = 0.9f;
    [Tooltip("Distance vers l'avant du centre de la hitbox de frappe.")]
    [SerializeField, Min(0f)] private float servantAttackHitboxForwardOffset = 1f;
    [SerializeField] private float attackDamage = 15f;
    [SerializeField] private float attackCooldown = 1f;
    [SerializeField] private float attackDuration = 0.25f;
    [Header("AUDIO GAMEPLAY — OPTIONAL CLIPS")]
    [SerializeField] private AudioSource combatAudioSource;
    [SerializeField] private AudioClip meleeAttackSound;
    [SerializeField] private AudioClip projectileThrowSound;
    [SerializeField] private AudioClip hurtSound;
    [SerializeField] private AudioClip deathSound;
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField, Min(0.05f)] private float footstepInterval = 0.4f;
    [SerializeField, Min(0f)] private float footstepMinimumSpeed = 0.35f;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] private float combatSoundVolume = 0.75f;
    private float footstepTimer;
    private Vector3 previousFootstepPosition;
    private bool hasPreviousFootstepPosition;

    [Header("SHOVEL — PROJECTILE")]
    [SerializeField] private float shovelThrowRange = 8f;
    [SerializeField] private float shovelThrowDamage = 10f;
    [SerializeField] private float shovelThrowCooldown = 2f;
    [SerializeField] private GameObject dirtProjectilePrefab;
    [SerializeField] private Transform projectileSpawnPoint;

    [Header("SHOVEL — MÊLÉE DE SECOURS")]
    [SerializeField] private float shovelMeleeRange = 2f;
    [SerializeField] private float shovelMeleeDamage = 35f;

    [Header("SELECTION VISUAL")]
    [Tooltip("Prefab de sélection générique facultatif, utilisé si aucun prefab de type n'est assigné.")]
    [SerializeField] private GameObject selectedEffectPrefab;
    [Tooltip("Préfab facultatif dédié à chaque type ; il est prioritaire sur le prefab générique ci-dessus.")]
    [SerializeField] private GameObject axeSelectedEffectPrefab;
    [SerializeField] private GameObject umbrellaSelectedEffectPrefab;
    [SerializeField] private GameObject shovelSelectedEffectPrefab;
    [SerializeField] private Vector3 selectedEffectLocalOffset = Vector3.zero;
    [Tooltip("Quand activé, la couleur des anneaux est automatiquement choisie selon Axe / Umbrella / Shovel.")]
    [SerializeField] private bool useServantTypeVisualDefaults = true;
    [SerializeField] private Color selectionVisualColor = new Color(1f, 0.82f, 0.05f, 1f);
    [SerializeField, Range(0f, 1f)] private float selectionVisualOpacity = 1f;

    [Header("GUARD ZONE VISUAL")]
    [SerializeField] private Color guardZoneColor = new Color(1f, 0.25f, 0.55f, 1f);
    [SerializeField, Range(0f, 1f)] private float guardZoneOpacity = 0.5f;
    [SerializeField] private Color guardPreviewColor = new Color(1f, 0.6f, 0.78f, 1f);
    [SerializeField, Range(0f, 1f)] private float guardPreviewOpacity = 0.5f;

    [Header("HEALTH")]
    [SerializeField] private float maxHealth = 75f;
    [Tooltip("Facultatif : corps inerte à faire réapparaître quand ce serviteur est vaincu. Si vide, le prefab spécifique du Cathedral Core est utilisé.")]
    [SerializeField] private GameObject corruptibleBodyPrefabOnDeath;

    [Header("GUARD")]
    [SerializeField] private float guardArrivalDistance = 0.4f;
    [SerializeField, Min(2f)] private float guardZoneRadius = 7.5f;

    [Header("GROUNDING / NAVIGATION")]
    [SerializeField] private bool preferNavMeshAgent = true;
    [SerializeField, Min(0.5f)] private float navMeshSnapDistance = 4f;
    [Tooltip("Autorise les sauts en arc des OffMeshLinks définis dans le niveau. Sans lien, la navigation reste inchangée.")]
    [SerializeField] private bool enableOffMeshLinkJumping = true;
    [SerializeField, Min(1f)] private float groundProbeHeight = 3f;
    [SerializeField, Min(2f)] private float groundProbeDistance = 10f;
    [SerializeField, Min(0f)] private float gravity = 24f;

    [Header("SHOVEL — RAMASSAGE DES CORPS")]
    [SerializeField] private float corpseSearchRange = 10f;
    [SerializeField] private float corpsePickupRange = 1.8f;

    [Header("UMBRELLA — SOIN EN ZONE")]
    [Tooltip("Rayon de soin en zone d'Umbrella.")]
    [SerializeField, Min(0.5f)] private float umbrellaHealRadius = 6f;
    [Tooltip("Points de vie rendus au total par sort, répartis pendant sa durée active.")]
    [SerializeField, Min(0f)] private float umbrellaHealAmount = 12f;
    [Tooltip("Délai entre le début de deux sorts. Les anciennes valeurs de prefab inférieures à 8 s sont automatiquement ramenées à 8 s.")]
    [SerializeField, Min(8f)] private float umbrellaHealInterval = 8f;
    [Tooltip("Durée pendant laquelle la zone de soin est active.")]
    [SerializeField, Min(0.1f)] private float umbrellaHealActiveDuration = 2f;
    [Tooltip("Fréquence des impulsions de soin pendant le sort.")]
    [SerializeField, Min(0.1f)] private float umbrellaHealTickInterval = 0.5f;

    [Header("UMBRELLA — POSITION DE SOUTIEN")]
    [Tooltip("Distance de sécurité derrière le servant Axe le plus proche de la ligne de front.")]
    [SerializeField, Min(0.5f)] private float umbrellaBehindMeleeDistance = 2.5f;
    [Tooltip("Distance à laquelle Umbrella considère sa position de soutien atteinte.")]
    [SerializeField, Min(0.1f)] private float umbrellaSupportStopDistance = 0.7f;
    [Tooltip("Distance supplémentaire derrière Doll quand aucun Axe n'est disponible.")]
    [SerializeField, Min(0f)] private float umbrellaFallbackFollowDistanceBonus = 1.25f;
    [SerializeField, Min(0.05f)] private float umbrellaSupportRepathInterval = 0.25f;
    private Vector3 cachedUmbrellaSupportTarget;
    private float nextUmbrellaSupportTargetRefresh;
    private bool hasUmbrellaSupportTarget;

    [Header("UMBRELLA — FLOAT VISUEL (SANS PHYSIQUE)")]
    [Tooltip("Transform du modèle visible d'Umbrella. Si vide, le script tente de le détecter automatiquement.")]
    [SerializeField] private Transform umbrellaVisualRoot;
    [SerializeField, Min(0f)] private float umbrellaFloatAmplitude = 0.28f;
    [SerializeField, Min(0.25f)] private float umbrellaFloatCycleDuration = 1.65f;
    [SerializeField, Range(0.1f, 0.45f)] private float umbrellaFloatUpstrokeFraction = 0.22f;
    private Vector3 umbrellaVisualBaseLocalPosition;
    private float umbrellaFloatPhaseOffset;
    private bool umbrellaFloatReady;

    [Header("SELECTION")]
    [SerializeField] private GameObject selectionRing;

    private DollController doll;

    private ServantMode currentMode =
        ServantMode.Follow;

    private AIState currentState =
        AIState.Following;

    private Vector3 guardPosition;

    private EnemyHealth currentEnemy;

    private bool isSelected;
    private bool isAttacking;
    private bool isDead;

    private float currentHealth;
    private float corruptionMultiplier = 1f;
    private float attackCooldownTimer;
    private float shovelThrowCooldownTimer;
    private float umbrellaHealTimer;
    private float umbrellaHealActiveTimer;
    private float umbrellaHealPulseTimer;
    [Header("HIT REACTION")]
    [SerializeField, Min(0f)] private float hitKnockbackSpeed = 4.5f;
    [SerializeField, Min(0.05f)] private float hitStunDuration = 0.35f;
    private float hitStunTimer;
    private Vector3 hitKnockbackVelocity;

    private NavMeshAgent navAgent;
    private Rigidbody rootRigidbody;
    private CharacterController characterController;
    private bool usingNavMeshAgent;
    private float cachedGroundFootOffset;
    private float verticalSpeed;
    private Vector3 lastAgentDestination;
    private bool hasAgentDestination;
    private Vector3 lastStuckCheckPosition;
    private float navStuckTimer;
    private float nextNavStuckSampleTime;
    private float nextNavStuckRecoveryTime;
    private int consecutiveNavStuckRecoveries;
    private float nextGroundValidationTime;
    private bool groundFallbackWarningIssued;
    private GuardZoneIndicator guardZoneIndicator;
    private LineRenderer runtimeSelectionRing;
    private GameObject runtimeSelectionMarker;
    private GameObject selectedEffectInstance;
    private Material runtimeSelectionMaterial;
    private Material runtimeSelectionMarkerMaterial;

    private void Awake()
    {
        currentHealth = maxHealth;
        navAgent = GetComponent<NavMeshAgent>();
        if (navAgent != null && enableOffMeshLinkJumping && GetComponent<NavMeshAgentJumpLinkTraversal>() == null)
            gameObject.AddComponent<NavMeshAgentJumpLinkTraversal>();
        rootRigidbody = GetComponent<Rigidbody>();
        characterController = GetComponent<CharacterController>();
        if (rootRigidbody == null) rootRigidbody = gameObject.AddComponent<Rigidbody>();

        // Servant locomotion is owned by NavMeshAgent or the raycast-grounded mover, never by
        // passive gravity. Freeze all imported ragdoll bodies so a child mesh cannot detach.
        Rigidbody[] authoredBodies = GetComponentsInChildren<Rigidbody>(true);
        foreach (Rigidbody authoredBody in authoredBodies)
        {
            if (authoredBody == null) continue;
            // Clear motion only while the body is still dynamic. Unity logs a warning if
            // velocity is assigned after a Rigidbody has been made kinematic.
            if (!authoredBody.isKinematic)
            {
                authoredBody.linearVelocity = Vector3.zero;
                authoredBody.angularVelocity = Vector3.zero;
            }
            authoredBody.isKinematic = true;
            authoredBody.useGravity = false;
            authoredBody.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            authoredBody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        // A CharacterController left active while the root is moved by a NavMeshAgent/Transform
        // can contribute a second, differently-sized ground footprint. Preserve its authored
        // dimensions as a regular capsule, then disable the controller itself.
        if (characterController != null)
        {
            CapsuleCollider rootCapsule = GetComponent<CapsuleCollider>();
            if (rootCapsule == null)
            {
                rootCapsule = gameObject.AddComponent<CapsuleCollider>();
                rootCapsule.direction = 1;
                rootCapsule.center = characterController.center;
                rootCapsule.radius = Mathf.Max(0.05f, characterController.radius);
                rootCapsule.height = Mathf.Max(rootCapsule.radius * 2f, characterController.height);
                rootCapsule.sharedMaterial = characterController.sharedMaterial;
            }
            rootCapsule.isTrigger = false;
            characterController.enabled = false;
        }

        if (selectionRing == null)
        {
            Transform ring = transform.Find("SelectionRing");
            if (ring != null) selectionRing = ring.gameObject;
        }
        if (selectionRing != null) selectionRing.SetActive(false);

        guardZoneIndicator = GetComponent<GuardZoneIndicator>();
        if (guardZoneIndicator == null) guardZoneIndicator = gameObject.AddComponent<GuardZoneIndicator>();
        guardZoneIndicator.SetRadius(GetEffectiveGuardZoneRadius());
        guardZoneIndicator.SetAppearance(GetEffectiveGuardZoneColor(), guardZoneOpacity,
            GetEffectiveGuardPreviewColor(), guardPreviewOpacity);
        guardZoneIndicator.Hide();
        umbrellaHealTimer = GetUmbrellaHealCooldown();
        InitializeUmbrellaFloatVisual();
        CreateRuntimeSelectionVisuals();
        CreateSelectedEffect();
        // Like EnemyHealthBar, servant bars are authored on the servant prefab and point to
        // an existing Fill Image. Do not generate a second Canvas/HUD at runtime.
    }

    private void InitializeUmbrellaFloatVisual()
    {
        umbrellaFloatReady = false;
        if (servantType != ServantType.Umbrella) return;

        if (umbrellaVisualRoot == null || umbrellaVisualRoot == transform)
        {
            Transform best = null;
            int bestScore = 0;
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform candidate = transform.GetChild(i);
                int score = CountVisibleModelRenderers(candidate);
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }
            umbrellaVisualRoot = best;
        }

        if (umbrellaVisualRoot == null || umbrellaVisualRoot == transform)
        {
            Debug.LogWarning(name + ": modèle visuel Umbrella introuvable pour le flottement. Assigne 'Umbrella Visual Root' dans l'Inspector.", this);
            return;
        }

        umbrellaVisualBaseLocalPosition = umbrellaVisualRoot.localPosition;
        umbrellaFloatPhaseOffset = UnityEngine.Random.value;
        umbrellaFloatReady = true;
    }

    private static int CountVisibleModelRenderers(Transform candidate)
    {
        if (candidate == null) return 0;
        int score = 0;
        Renderer[] renderers = candidate.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || IsFloatExcludedVisual(renderer.transform)) continue;
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            score++;
        }
        return score;
    }

    private static bool IsFloatExcludedVisual(Transform item)
    {
        Transform current = item;
        while (current != null)
        {
            string label = current.name.ToLowerInvariant();
            if (label.Contains("health") || label.Contains("canvas") || label.Contains("selection") ||
                label.Contains("guard") || label.Contains("vfx") || label.Contains("effect") ||
                label.Contains("projectile") || label.Contains("marker") || label.Contains("ring"))
                return true;
            current = current.parent;
        }
        return false;
    }

    private void LateUpdate()
    {
        if (!umbrellaFloatReady || isDead || Time.timeScale <= 0f || PauseManager.IsPaused ||
            GameOverManager.IsGameOver || CombatFeedbackManager.IsActorInHitStop(transform))
            return;

        float cycle = Mathf.Max(0.25f, umbrellaFloatCycleDuration);
        float phase = Mathf.Repeat(Time.time / cycle + umbrellaFloatPhaseOffset, 1f);
        float upstroke = Mathf.Clamp(umbrellaFloatUpstrokeFraction, 0.1f, 0.45f);
        // Long descent, then a short upward pulse like a jellyfish.
        float pulse = phase < 1f - upstroke
            ? 1f - Mathf.SmoothStep(0f, 1f, phase / (1f - upstroke))
            : Mathf.SmoothStep(0f, 1f, (phase - (1f - upstroke)) / upstroke);

        umbrellaVisualRoot.localPosition = umbrellaVisualBaseLocalPosition +
            Vector3.up * (Mathf.Clamp01(pulse) * Mathf.Max(0f, umbrellaFloatAmplitude));
    }

    private void Start()
    {
        doll = FindAnyObjectByType<DollController>();
        currentHealth = GetMaxHealth();
        guardPosition = transform.position;
        InitializeMovement();
        lastStuckCheckPosition = transform.position;
        if (ServantSystem.Instance != null) ServantSystem.Instance.RegisterServant(this);
    }

    private void InitializeMovement()
    {
        usingNavMeshAgent = false;

        // Normalize the spawned root to the actual ground before deciding which movement mode to use.
        GroundMovementUtility.SnapToGround(transform, Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
        SnapVisualFeetToGround(2.5f);
        cachedGroundFootOffset = GetGroundFootOffset();
        Vector3 groundCheckPoint;
        Vector3 expectedFeet = GetServantFeetPosition();
        if (!GroundMovementUtility.TryGetGroundPoint(expectedFeet, transform, out groundCheckPoint,
            3f, 8f, 0.75f))
        {
            Debug.LogWarning(name + ": aucun collider de sol détecté sous le servant au recrutement. Le script ne peut pas l'ancrer de façon fiable : vérifie les colliders de Terrain/sol et les layers physiques.", this);
        }

        if (navAgent != null && navAgent.enabled && preferNavMeshAgent)
        {
            // Sample from the expected feet position and reject a nearby NavMesh on another floor.
            if (TrySampleNavMeshAtFeet(out NavMeshHit hit))
            {
                navAgent.updateRotation = false;
                navAgent.updateUpAxis = true;
                navAgent.speed = moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform);
                navAgent.angularSpeed = rotationSpeed * 45f;
                navAgent.stoppingDistance = Mathf.Max(0.15f, guardArrivalDistance);
                navAgent.acceleration = Mathf.Max(8f, moveSpeed * 4f);
                navAgent.autoBraking = true;
                navAgent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
                navAgent.baseOffset = cachedGroundFootOffset;
                if (characterController != null) characterController.enabled = false;
                navAgent.Warp(hit.position);
                usingNavMeshAgent = navAgent.isOnNavMesh;
            }
            else
            {
                navAgent.enabled = false;
                Debug.LogWarning(name + ": aucun NavMesh proche ; déplacement avec ancrage raycast au terrain.", this);
            }
        }

        if (usingNavMeshAgent)
        {
            if (rootRigidbody != null) { rootRigidbody.isKinematic = true; rootRigidbody.useGravity = false; }
        }
        else
        {
            if (navAgent != null && navAgent.enabled) navAgent.enabled = false;
            // The transform-based fallback owns translation. No active CharacterController or
            // dynamic Rigidbody should fight it; the capsule made from the old CC keeps picking.
            if (characterController != null) characterController.enabled = false;
            if (rootRigidbody != null) { rootRigidbody.isKinematic = true; rootRigidbody.useGravity = false; }
            GroundMovementUtility.SnapToGround(transform, Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
            SnapVisualFeetToGround(2.5f);
        }

        if (currentMode == ServantMode.Guard)
            guardZoneIndicator.ShowAssignedZone(guardPosition, GetEffectiveGuardZoneRadius());
    }

    private void UpdateSelectionVisualGrounding()
    {
        if (runtimeSelectionRing == null) return;
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        float lowest = transform.position.y;
        bool found = false;
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger) continue;
            if (!found || col.bounds.min.y < lowest) lowest = col.bounds.min.y;
            found = true;
        }
        Vector3 local = runtimeSelectionRing.transform.localPosition;
        local.y = (found ? lowest - transform.position.y : 0f) + 0.045f;
        runtimeSelectionRing.transform.localPosition = local;
    }

    private void CreateRuntimeSelectionVisuals()
    {
        GameObject ringObject = new GameObject("Selection Ring (Runtime)");
        ringObject.transform.SetParent(transform, false);
        ringObject.transform.localPosition = new Vector3(0f, 0.06f, 0f);
        runtimeSelectionRing = ringObject.AddComponent<LineRenderer>();
        runtimeSelectionRing.useWorldSpace = false;
        runtimeSelectionRing.loop = true;
        runtimeSelectionRing.positionCount = 49;
        runtimeSelectionRing.widthMultiplier = 0.045f;
        runtimeSelectionRing.numCornerVertices = 4;
        runtimeSelectionRing.numCapVertices = 4;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        Color selectionColor = GetSelectionVisualColor();
        if (shader != null)
        {
            runtimeSelectionMaterial = new Material(shader);
            ConfigureTransparentMaterial(runtimeSelectionMaterial);
            runtimeSelectionMaterial.color = selectionColor;
            runtimeSelectionRing.material = runtimeSelectionMaterial;
        }
        runtimeSelectionRing.startColor = selectionColor;
        runtimeSelectionRing.endColor = selectionColor;
        const float ringRadius = 0.82f;
        for (int i = 0; i < runtimeSelectionRing.positionCount; i++)
        {
            float angle = Mathf.PI * 2f * i / (runtimeSelectionRing.positionCount - 1);
            runtimeSelectionRing.SetPosition(i, new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius));
        }
        runtimeSelectionRing.enabled = false;

        runtimeSelectionMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        runtimeSelectionMarker.name = "Selected Servant Marker";
        Collider markerCollider = runtimeSelectionMarker.GetComponent<Collider>();
        if (markerCollider != null)
        {
            markerCollider.enabled = false;
            Destroy(markerCollider);
        }
        runtimeSelectionMarker.transform.SetParent(transform, false);
        runtimeSelectionMarker.transform.localPosition = Vector3.up * 2.2f;
        runtimeSelectionMarker.transform.localScale = Vector3.one * 0.18f;
        Renderer markerRenderer = runtimeSelectionMarker.GetComponent<Renderer>();
        if (markerRenderer != null && shader != null)
        {
            runtimeSelectionMarkerMaterial = new Material(shader);
            ConfigureTransparentMaterial(runtimeSelectionMarkerMaterial);
            runtimeSelectionMarkerMaterial.color = selectionColor;
            markerRenderer.material = runtimeSelectionMarkerMaterial;
        }
        runtimeSelectionMarker.SetActive(false);
    }

    private Color GetSelectionVisualColor()
    {
        Color color = selectionVisualColor;
        if (useServantTypeVisualDefaults)
        {
            switch (servantType)
            {
                case ServantType.Axe: color = new Color(1f, 0.55f, 0.12f, 1f); break; // warm amber
                case ServantType.Umbrella: color = new Color(0.20f, 0.88f, 0.95f, 1f); break; // healing cyan
                case ServantType.Shovel: color = new Color(0.48f, 0.92f, 0.28f, 1f); break; // shovel green
            }
        }
        color.a = Mathf.Clamp01(selectionVisualOpacity);
        return color;
    }

    private Color GetEffectiveGuardZoneColor()
    {
        if (!useServantTypeVisualDefaults) return guardZoneColor;
        switch (servantType)
        {
            case ServantType.Axe: return new Color(1f, 0.48f, 0.10f, 1f);
            case ServantType.Umbrella: return new Color(0.12f, 0.76f, 0.88f, 1f);
            case ServantType.Shovel: return new Color(0.36f, 0.80f, 0.20f, 1f);
            default: return guardZoneColor;
        }
    }

    private Color GetEffectiveGuardPreviewColor()
    {
        if (!useServantTypeVisualDefaults) return guardPreviewColor;
        switch (servantType)
        {
            case ServantType.Axe: return new Color(1f, 0.72f, 0.32f, 1f);
            case ServantType.Umbrella: return new Color(0.52f, 0.95f, 0.98f, 1f);
            case ServantType.Shovel: return new Color(0.70f, 0.95f, 0.48f, 1f);
            default: return guardPreviewColor;
        }
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        if (material == null) return;
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    private GameObject GetSelectedEffectPrefabForType()
    {
        GameObject typePrefab = null;
        switch (servantType)
        {
            case ServantType.Axe: typePrefab = axeSelectedEffectPrefab; break;
            case ServantType.Umbrella: typePrefab = umbrellaSelectedEffectPrefab; break;
            case ServantType.Shovel: typePrefab = shovelSelectedEffectPrefab; break;
        }
        return typePrefab != null ? typePrefab : selectedEffectPrefab;
    }

    private void CreateSelectedEffect()
    {
        GameObject prefab = GetSelectedEffectPrefabForType();
        if (prefab == null) return;
        selectedEffectInstance = Instantiate(prefab, transform, false);
        selectedEffectInstance.name = prefab.name + " (Selected Effect)";
        selectedEffectInstance.transform.localPosition = selectedEffectLocalOffset;
        selectedEffectInstance.SetActive(false);
    }

    private void Update()
    {
        UpdateSelectionVisualGrounding();
        if (Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver ||
            CombatFeedbackManager.IsActorInHitStop(transform))
            return;

        if (isDead)
            return;

        if (hitStunTimer > 0f)
        {
            UpdateHitReaction();
            return;
        }

        MaintainGrounding();
        UpdateFootstepAudio();
        if (usingNavMeshAgent && (navAgent == null || !navAgent.enabled || !navAgent.isOnNavMesh))
            RecoverNavMeshAgent();
        DetectAndRecoverNavMeshStuck();

        // Umbrella's support is passive: its cooldown and area heal run even when no enemy is
        // nearby and even if DollController is temporarily unavailable.
        if (servantType == ServantType.Umbrella)
            HandleUmbrellaHealing();

        if (doll == null)
        {
            doll = FindAnyObjectByType<DollController>();
            if (doll == null)
            {
                HandleCooldowns();
                return;
            }
        }

        HandleCooldowns();

        // Umbrella is a pure support servant: it never acquires enemies or enters melee.
        // Its destination is behind the frontline Axe so its passive zone can reach injured allies safely.
        if (servantType == ServantType.Umbrella)
        {
            currentEnemy = null;
            isAttacking = false;
            currentState = currentMode == ServantMode.Guard ? AIState.Guarding : AIState.Following;
            HandleUmbrellaSupportPosition();
            return;
        }

        if (currentEnemy != null)
        {
            CombatFeedbackManager.ReportPursuit(transform, currentEnemy.transform);
            HandleCombat();
            return;
        }

        SearchForEnemy();

        if (currentEnemy != null)
        {
            currentState = AIState.Fighting;
            CombatFeedbackManager.ReportPursuit(transform, currentEnemy.transform);
            return;
        }

        if (servantType ==
            ServantType.Shovel &&
            currentMode == ServantMode.Follow)
        {
            EnemyHealth corpse =
                FindNearestCorpse();

            if (corpse != null)
            {
                currentState =
                    AIState.Collecting;

                MoveTowards(
                    corpse.transform.position
                );

                float distance =
                    Vector3.Distance(
                        transform.position,
                        corpse.transform.position
                    );

                if (distance <=
                    corpsePickupRange)
                {
                    CollectCorpse(corpse);
                }

                return;
            }
        }

        ReturnToAssignedPosition();
    }

    private void ReturnToAssignedPosition()
    {
        if (currentMode ==
            ServantMode.Guard)
        {
            currentState =
                AIState.Guarding;

            MoveToGuardPosition();
        }
        else
        {
            currentState =
                AIState.Following;

            FollowDoll();
        }
    }

    private void FollowDoll()
    {
        Vector3 target;
        if (ServantSystem.Instance != null)
            target = ServantSystem.Instance.GetFollowTarget(this, doll.transform, followDistance);
        else
            target = doll.transform.position - doll.transform.forward * followDistance;
        MoveTowards(target);
    }

    private void MoveToGuardPosition()
    {
        Vector3 target =
            guardPosition;

        target.y =
            transform.position.y;

        float distance = PlanarDistance(transform.position, target);

        if (distance <=
            guardArrivalDistance)
        {
            return;
        }

        MoveTowards(target);
    }

    private void HandleUmbrellaSupportPosition()
    {
        if (!hasUmbrellaSupportTarget || Time.time >= nextUmbrellaSupportTargetRefresh)
        {
            cachedUmbrellaSupportTarget = CalculateUmbrellaSupportTarget();
            hasUmbrellaSupportTarget = true;
            nextUmbrellaSupportTargetRefresh = Time.time + Mathf.Max(0.05f, umbrellaSupportRepathInterval);
        }

        Vector3 target = cachedUmbrellaSupportTarget;
        if (PlanarDistance(transform.position, target) <= Mathf.Max(0.1f, umbrellaSupportStopDistance))
        {
            if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
                navAgent.isStopped = true;
            else
                SnapVisualFeetToGround(2.5f);
            return;
        }

        MoveTowards(target);
    }

    private Vector3 CalculateUmbrellaSupportTarget()
    {
        Vector3 target;
        if (currentMode == ServantMode.Guard)
        {
            // Guard orders remain authoritative; never chase a frontline outside the guard order.
            target = guardPosition;
            EnemyHealth nearbyThreat = FindNearestLivingEnemy(target);
            if (nearbyThreat != null)
            {
                Vector3 away = target - nearbyThreat.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude > 0.001f)
                    target += away.normalized * Mathf.Min(umbrellaBehindMeleeDistance * 0.5f, GetEffectiveGuardZoneRadius() * 0.2f);
                Vector3 fromGuard = target - guardPosition;
                fromGuard.y = 0f;
                float maxGuardOffset = GetEffectiveGuardZoneRadius() * 0.7f;
                if (fromGuard.magnitude > maxGuardOffset)
                    target = guardPosition + fromGuard.normalized * maxGuardOffset;
            }
        }
        else
        {
            ServantController frontline = FindFrontlineAxe();
            if (frontline != null)
            {
                EnemyHealth threat = FindNearestLivingEnemy(frontline.transform.position);
                Vector3 awayFromThreat;
                if (threat != null)
                {
                    awayFromThreat = frontline.transform.position - threat.transform.position;
                    awayFromThreat.y = 0f;
                }
                else
                {
                    // In a quiet moment, stay behind the frontline relative to Doll's facing.
                    awayFromThreat = -doll.transform.forward;
                    awayFromThreat.y = 0f;
                }
                if (awayFromThreat.sqrMagnitude < 0.001f)
                    awayFromThreat = -doll.transform.forward;
                awayFromThreat.Normalize();
                target = frontline.transform.position + awayFromThreat * Mathf.Max(0.5f, umbrellaBehindMeleeDistance);
            }
            else if (ServantSystem.Instance != null)
            {
                target = ServantSystem.Instance.GetFollowTarget(
                    this, doll.transform, followDistance + umbrellaFallbackFollowDistanceBonus);
            }
            else
            {
                target = doll.transform.position - doll.transform.forward *
                    (followDistance + umbrellaFallbackFollowDistanceBonus);
            }
        }

        Vector3 groundedTarget;
        if (GroundMovementUtility.TryGetGroundPoint(target, transform, out groundedTarget,
            Mathf.Max(groundProbeHeight, 3f), Mathf.Max(groundProbeDistance, 8f), 1.5f))
            target = groundedTarget;
        else
            target.y = transform.position.y;

        return target;
    }

    private ServantController FindFrontlineAxe()
    {
        ServantController[] allServants = FindObjectsByType<ServantController>(FindObjectsSortMode.None);
        EnemyHealth[] allEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        ServantController best = null;
        float bestScore = float.MaxValue;

        foreach (ServantController candidate in allServants)
        {
            if (candidate == null || candidate == this || candidate.IsDead() ||
                candidate.GetServantType() != ServantType.Axe)
                continue;

            float score = doll != null
                ? PlanarDistance(candidate.transform.position, doll.transform.position)
                : PlanarDistance(candidate.transform.position, transform.position);

            bool hasThreat = false;
            float threatDistance = float.MaxValue;
            foreach (EnemyHealth enemy in allEnemies)
            {
                if (enemy == null || enemy.IsDead()) continue;
                hasThreat = true;
                float distance = PlanarDistance(candidate.transform.position, enemy.transform.position);
                if (distance < threatDistance) threatDistance = distance;
            }
            // Prefer the Axe actually nearest to an enemy; otherwise prefer the one nearest the squad.
            if (hasThreat) score = threatDistance;

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    private EnemyHealth FindNearestLivingEnemy(Vector3 fromPosition)
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        EnemyHealth nearest = null;
        float bestDistance = float.MaxValue;
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy.IsDead()) continue;
            float distance = PlanarDistance(fromPosition, enemy.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = enemy;
            }
        }
        return nearest;
    }

    private void SearchForEnemy()
    {
        enemySearchTimer -= Time.deltaTime;
        if (enemySearchTimer > 0f) return;
        enemySearchTimer = Mathf.Max(0.05f, enemySearchInterval);

        EnemyHealth[] enemies =
            FindObjectsByType<EnemyHealth>(
                FindObjectsSortMode.None
            );

        EnemyHealth closest = null;

        float closestDistance =
            GetEffectiveAggroRange();

        foreach (
            EnemyHealth enemy in enemies
        )
        {
            if (enemy == null)
                continue;

            if (enemy.IsDead())
                continue;

            float distance = PlanarDistance(transform.position, enemy.transform.position);
            if (currentMode == ServantMode.Guard &&
                PlanarDistance(guardPosition, enemy.transform.position) > GetEffectiveGuardZoneRadius())
                continue;

            if (distance < closestDistance)
            {
                closestDistance =
                    distance;

                closest =
                    enemy;
            }
        }

        if (closest != null)
        {
            currentEnemy =
                closest;

            currentState =
                AIState.Fighting;
        }
    }

    private void HandleCombat()
    {
        if (currentEnemy == null ||
            currentEnemy.IsDead())
        {
            currentEnemy = null;

            return;
        }

        float enemyDistance = PlanarDistance(transform.position, currentEnemy.transform.position);
        float verticalDifference = CombatVerticalUtility.FootHeightDifference(transform, currentEnemy.transform);
        float configuredTolerance = servantType == ServantType.Shovel && enemyDistance > shovelMeleeRange
            ? shovelVerticalTolerance : meleeVerticalTolerance;
        float verticalTolerance = Mathf.Min(configuredTolerance, strictMeleeDamageVerticalTolerance);
        if (verticalDifference > verticalTolerance)
        {
            MoveTowards(currentEnemy.transform.position);
            return;
        }
        if (currentMode == ServantMode.Guard &&
            PlanarDistance(guardPosition, currentEnemy.transform.position) > GetEffectiveGuardZoneRadius())
        {
            currentEnemy = null;
            ReturnToAssignedPosition();
            return;
        }

        float dollDistance = PlanarDistance(transform.position, doll.transform.position);

        bool shouldReturn =
            enemyDistance > GetEffectiveLoseAggroRange() &&
            (currentMode == ServantMode.Guard ||
             dollDistance > returnDistance);

        if (shouldReturn)
        {
            currentEnemy = null;

            ReturnToAssignedPosition();

            return;
        }

        if (servantType ==
            ServantType.Shovel)
        {
            HandleShovelCombat(
                enemyDistance
            );

            return;
        }

        if (enemyDistance <=
            attackRange)
        {
            TryMeleeAttack();

            return;
        }

        MoveTowards(
            currentEnemy.transform.position
        );
    }

    private void HandleShovelCombat(
        float distance
    )
    {
        if (distance <=
            shovelMeleeRange)
        {
            TryShovelMeleeAttack();

            return;
        }

        if (distance <=
            GetEffectiveShovelThrowRange())
        {
            TryShovelThrow();

            return;
        }

        MoveTowards(
            currentEnemy.transform.position
        );
    }

    private void TryMeleeAttack()
    {
        if (isAttacking || CombatStatusController.PreventsAttacksFor(transform)) return;
        if (attackCooldownTimer > 0f) return;
        StartCoroutine(MeleeAttackCoroutine(GetScaledDamage(attackDamage), meleeCombatProfile));
    }

    private void TryShovelMeleeAttack()
    {
        if (isAttacking || CombatStatusController.PreventsAttacksFor(transform)) return;
        if (attackCooldownTimer > 0f) return;
        StartCoroutine(MeleeAttackCoroutine(GetScaledDamage(shovelMeleeDamage), shovelMeleeCombatProfile));
    }

    private System.Collections.IEnumerator MeleeAttackCoroutine(float damage, CombatAttackProfile requestedProfile)
    {
        if (currentEnemy == null || currentEnemy.IsDead())
            yield break;

        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(requestedProfile);
        isAttacking = true;
        attackCooldownTimer = attackCooldown;
        // Stop NavMeshAgent movement during the active hitbox so the real overlap and its
        // visual marker stay aligned. MoveTowards will resume the agent when pursuit is needed.
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.isStopped = true;
            navAgent.ResetPath();
        }
        FaceTarget(currentEnemy.transform.position);
        PlayServantSound(meleeAttackSound, combatSoundVolume);

        Vector3 attackCenter = GetServantAttackHitboxCenter();
        float radius = Mathf.Max(0.1f, servantAttackHitboxRadius);
        AttackHitboxVisualizer.ShowServantHitbox(attackCenter, radius, attackDuration);

        yield return new WaitForSeconds(Mathf.Max(0.01f, attackDuration));
        while (CombatFeedbackManager.IsActorInHitStop(transform))
            yield return null;

        if (!isDead && hitStunTimer <= 0f && Time.timeScale > 0f &&
            !PauseManager.IsPaused && !GameOverManager.IsGameOver)
        {
            // The overlap sphere is the real hitbox. A HashSet prevents multi-collider enemies
            // from taking repeated damage from the same swing.
            attackCenter = GetServantAttackHitboxCenter();
            Collider[] overlaps = Physics.OverlapSphere(
                attackCenter, radius, ~0, QueryTriggerInteraction.Collide);
            HashSet<EnemyHealth> hitEnemies = new HashSet<EnemyHealth>();

            foreach (Collider hit in overlaps)
            {
                if (hit == null) continue;
                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead() || !hitEnemies.Add(enemy)) continue;
                if (CombatVerticalUtility.FootHeightDifference(enemy.transform, transform) >
                    Mathf.Min(meleeVerticalTolerance, strictMeleeDamageVerticalTolerance)) continue;

                if (currentMode == ServantMode.Guard &&
                    PlanarDistance(guardPosition, enemy.transform.position) > GetEffectiveGuardZoneRadius())
                    continue;

                enemy.TakeDamage(damage, enemy.transform.position - transform.position, true, activeAttackProfile, transform);
                AttackHitboxVisualizer.ShowSuccessfulHit(
                    enemy.transform.position + Vector3.up * 0.8f, 0.28f, 0.08f);
            }
        }

        isAttacking = false;
        activeAttackProfile = null;
        if (hitStunTimer <= 0f && usingNavMeshAgent && navAgent != null &&
            navAgent.enabled && navAgent.isOnNavMesh)
            navAgent.isStopped = false;
    }

    private Vector3 GetServantAttackHitboxCenter()
    {
        return transform.position +
            Vector3.up * Mathf.Max(0f, servantAttackHitboxHeight) +
            transform.forward * Mathf.Max(0f, servantAttackHitboxForwardOffset);
    }

    private void TryShovelThrow()
    {
        if (isAttacking || CombatStatusController.PreventsAttacksFor(transform))
            return;

        if (shovelThrowCooldownTimer > 0f)
            return;

        if (dirtProjectilePrefab == null)
        {
            Debug.LogWarning(
                "Shovel projectile prefab is missing."
            );

            return;
        }

        isAttacking = true;
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(shovelProjectileCombatProfile);

        shovelThrowCooldownTimer =
            shovelThrowCooldown;

        FaceTarget(
            currentEnemy.transform.position
        );
        PlayServantSound(projectileThrowSound, combatSoundVolume);

        Transform spawn =
            projectileSpawnPoint != null
                ? projectileSpawnPoint
                : transform;

        GameObject projectile =
            Instantiate(
                dirtProjectilePrefab,
                spawn.position,
                spawn.rotation
            );

        ShovelProjectile dirt = projectile.GetComponent<ShovelProjectile>();
        if (dirt == null) dirt = projectile.AddComponent<ShovelProjectile>();
        dirt.Initialize(currentEnemy, GetScaledDamage(shovelThrowDamage), CombatVerticalUtility.GetFootHeight(transform),
            Mathf.Min(shovelVerticalTolerance, Mathf.Min(shovelProjectileVerticalDamageTolerance, strictMeleeDamageVerticalTolerance)),
            activeAttackProfile, transform);

        isAttacking = false;
        activeAttackProfile = null;
    }

    private EnemyHealth FindNearestCorpse()
    {
        EnemyHealth[] enemies =
            FindObjectsByType<EnemyHealth>(
                FindObjectsSortMode.None
            );

        EnemyHealth closest = null;

        float closestDistance =
            corpseSearchRange;

        foreach (
            EnemyHealth enemy in enemies
        )
        {
            if (enemy == null)
                continue;

            if (!enemy.IsDead() || !enemy.ShouldPersistAsCorpse)
                continue;

            float distance = PlanarDistance(transform.position, enemy.transform.position);

            if (distance <
                closestDistance)
            {
                closestDistance =
                    distance;

                closest =
                    enemy;
            }
        }

        return closest;
    }

    private void CollectCorpse(EnemyHealth corpse)
    {
        if (corpse == null || FleshManager.Instance == null)
            return;

        // Mark the corpse unavailable before AddFlesh: adding flesh triggers an
        // immediate save and must not snapshot the same reward for a second pickup.
        if (!corpse.TryConsumeCorpse(out int reward))
            return;

        FleshManager.Instance.AddFlesh(reward);
        Debug.Log(gameObject.name + " collected a corpse and gained " + reward + " Flesh.");
        Destroy(corpse.gameObject);
    }

    private float GetUmbrellaHealCooldown()
    {
        // Older prefab instances may still serialize the previous 3-second interval.
        return Mathf.Max(8f, umbrellaHealInterval);
    }

    private float GetUmbrellaHealDuration()
    {
        return Mathf.Clamp(umbrellaHealActiveDuration, 0.1f, 2f);
    }

    private void HandleUmbrellaHealing()
    {
        if (isDead || servantType != ServantType.Umbrella) return;

        float dt = Time.deltaTime;
        if (umbrellaHealActiveTimer <= 0f)
        {
            umbrellaHealTimer -= dt;
            if (umbrellaHealTimer <= 0f)
            {
                umbrellaHealActiveTimer = GetUmbrellaHealDuration();
                umbrellaHealPulseTimer = 0f;
                umbrellaHealTimer = GetUmbrellaHealCooldown();
                AttackHitboxVisualizer.ShowFollowingGroundZone(
                    transform, umbrellaHealRadius, Color.cyan, umbrellaHealActiveTimer);
            }
        }

        if (umbrellaHealActiveTimer <= 0f) return;

        float activeStep = Mathf.Min(dt, umbrellaHealActiveTimer);
        umbrellaHealActiveTimer -= activeStep;
        umbrellaHealPulseTimer -= activeStep;
        if (umbrellaHealPulseTimer <= 0f && activeStep > 0f)
        {
            float tick = Mathf.Max(0.1f, umbrellaHealTickInterval);
            int pulseCount = Mathf.Max(1, Mathf.CeilToInt(GetUmbrellaHealDuration() / tick));
            float amountThisPulse = Mathf.Max(0f, umbrellaHealAmount) / pulseCount;
            PulseUmbrellaHeal(amountThisPulse);
            umbrellaHealPulseTimer += tick;
        }
    }

    private void PulseUmbrellaHeal(float amount)
    {
        if (amount <= 0f) return;
        float radius = Mathf.Max(0.5f, umbrellaHealRadius);
        float radiusSquared = radius * radius;
        ServantController[] servants = FindObjectsByType<ServantController>(FindObjectsSortMode.None);
        foreach (ServantController servant in servants)
        {
            if (servant == null || servant.IsDead()) continue;
            if (PlanarDistanceSquared(transform.position, servant.transform.position) <= radiusSquared)
                servant.Heal(amount);
        }

        // The heal cycle is independent of combat state; the Doll is a valid ally whenever
        // she is alive and inside the same active zone.
        DollController nearbyDoll = doll != null ? doll : FindAnyObjectByType<DollController>();
        if (nearbyDoll != null && PlanarDistanceSquared(transform.position, nearbyDoll.transform.position) <= radiusSquared)
        {
            DollHealth dollHealth = nearbyDoll.GetComponent<DollHealth>();
            if (dollHealth != null && !dollHealth.IsDead())
                dollHealth.Heal(amount);
        }
    }

    private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return (a - b).sqrMagnitude;
    }

    private void MoveTowards(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0004f)
        {
            if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
                navAgent.isStopped = true;
            else
                SnapVisualFeetToGround(2.5f);
            return;
        }
        direction.Normalize();

        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            Vector3 destination = targetPosition;
            if (NavMesh.SamplePosition(targetPosition, out NavMeshHit hit, navMeshSnapDistance, navAgent.areaMask))
                destination = hit.position;
            navAgent.speed = moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform);
            navAgent.isStopped = false;
            if (!hasAgentDestination || (lastAgentDestination - destination).sqrMagnitude > 0.36f || !navAgent.hasPath)
            {
                if (navAgent.SetDestination(destination))
                {
                    lastAgentDestination = destination;
                    hasAgentDestination = true;
                }
            }
            Vector3 facing = navAgent.desiredVelocity;
            if (facing.sqrMagnitude < 0.01f) facing = direction;
            FaceDirection(facing.normalized);
            return;
        }

        // Raycast-anchored movement is intentionally used as the fallback when there is no baked
        // NavMesh. It grounds the pivot from the feet collider offset every move, preventing recruited
        // units from hovering because a prefab's root pivot is above its feet.
        Vector3 steered = GroundMovementUtility.SteerAroundObstacles(transform, direction, 1.1f);
        if (steered.sqrMagnitude < 0.001f)
        {
            SnapVisualFeetToGround(2.5f);
            return;
        }

        Vector3 next = transform.position + steered * moveSpeed * Time.deltaTime;
        transform.position = next;
        SnapVisualFeetToGround(2.5f);
        FaceDirection(steered);
    }

    private void DetectAndRecoverNavMeshStuck()
    {
        if (!usingNavMeshAgent || navAgent == null || !navAgent.enabled || !navAgent.isOnNavMesh ||
            navAgent.isStopped || navAgent.pathPending || !navAgent.hasPath ||
            navAgent.remainingDistance <= Mathf.Max(navAgent.stoppingDistance + 0.5f, 0.9f) ||
            navAgent.desiredVelocity.sqrMagnitude < 0.04f)
        {
            navStuckTimer = 0f;
            consecutiveNavStuckRecoveries = 0;
            lastStuckCheckPosition = transform.position;
            nextNavStuckSampleTime = Time.time + 0.45f;
            return;
        }

        if (Time.time < nextNavStuckSampleTime) return;
        nextNavStuckSampleTime = Time.time + 0.45f;

        float moved = PlanarDistance(transform.position, lastStuckCheckPosition);
        lastStuckCheckPosition = transform.position;
        if (moved >= 0.12f)
        {
            navStuckTimer = 0f;
            consecutiveNavStuckRecoveries = 0;
            return;
        }

        navStuckTimer += 0.45f;
        if (navStuckTimer < 1.35f || Time.time < nextNavStuckRecoveryTime) return;

        navStuckTimer = 0f;
        nextNavStuckRecoveryTime = Time.time + 0.75f;
        consecutiveNavStuckRecoveries++;
        navAgent.ResetPath();
        hasAgentDestination = false;

        if (consecutiveNavStuckRecoveries < 2) return;

        // Some authored collision setups let an agent remain on the NavMesh while physically
        // trapped. Fall back to the existing raycast-grounded steering mover instead of freezing.
        navAgent.isStopped = true;
        navAgent.enabled = false;
        usingNavMeshAgent = false;
        hasAgentDestination = false;
        if (characterController != null) characterController.enabled = false;
        SetRootRigidbodyKinematic();
        GroundMovementUtility.SnapToGround(transform,
            Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
        SnapVisualFeetToGround(2.5f);
        Physics.SyncTransforms();
        Debug.LogWarning(name + ": le NavMeshAgent semblait bloqué ; passage au déplacement avec évitement et ancrage au sol.", this);
    }

    private void SetRootRigidbodyKinematic()
    {
        if (rootRigidbody == null) return;
        if (!rootRigidbody.isKinematic)
        {
            rootRigidbody.linearVelocity = Vector3.zero;
            rootRigidbody.angularVelocity = Vector3.zero;
        }
        rootRigidbody.isKinematic = true;
        rootRigidbody.useGravity = false;
    }

    private void MaintainGrounding()
    {
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            // Do not blindly trust isOnNavMesh: a bad prefab pivot/baseOffset can leave the
            // visible colliders far above/below the physical floor while the agent still reports valid.
            if (Time.time >= nextGroundValidationTime)
            {
                nextGroundValidationTime = Time.time + 0.35f;
                Vector3 feet = GetServantFeetPosition();
                Vector3 groundPoint;
                if (GroundMovementUtility.TryGetGroundPoint(feet, transform, out groundPoint,
                    Mathf.Max(3f, groundProbeHeight), Mathf.Max(8f, groundProbeDistance), 1.5f))
                {
                    float verticalError = Mathf.Abs(feet.y - groundPoint.y);
                    if (verticalError > 0.18f)
                    {
                        // Fail over to the script's raycast-grounded controller instead of allowing
                        // a bad NavMeshAgent offset to keep dragging the recruited servant away.
                        navAgent.isStopped = true;
                        navAgent.ResetPath();
                        navAgent.enabled = false;
                        usingNavMeshAgent = false;
                        if (characterController != null) characterController.enabled = false;
                        SetRootRigidbodyKinematic();
                        GroundMovementUtility.SnapToGround(transform, Mathf.Max(5f, groundProbeHeight),
                            Mathf.Max(15f, groundProbeDistance), 0.025f, 2f);
                        SnapVisualFeetToGround(2.5f);
                        Physics.SyncTransforms();
                        if (!groundFallbackWarningIssued)
                        {
                            Debug.LogWarning(name + ": écart vertical détecté entre le servant et le sol (" + verticalError.ToString("F2") + " m). Bascule vers le déplacement ancré au terrain ; vérifie le pivot, les colliders et le Base Offset du NavMeshAgent du prefab.", this);
                            groundFallbackWarningIssued = true;
                        }
                    }
                }
            }

            if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
                return;
        }

        SnapVisualFeetToGround(2.5f);
    }

    private Vector3 GetServantFeetPosition()
    {
        float lowest = FindLowestFootY();
        return float.IsPositiveInfinity(lowest)
            ? transform.position - Vector3.up * Mathf.Max(0f, cachedGroundFootOffset)
            : new Vector3(transform.position.x, lowest, transform.position.z);
    }

    private float GetGroundFootOffset()
    {
        float lowest = FindLowestFootY();
        if (float.IsPositiveInfinity(lowest)) return Mathf.Max(0f, cachedGroundFootOffset);
        // Measure the offset in world units because NavMeshAgent.baseOffset is a world-space height.
        return Mathf.Max(0f, transform.position.y - lowest);
    }

    private float FindLowestFootY()
    {
        float lowest = float.PositiveInfinity;
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger ||
                col.GetComponentInParent<ServantController>() != this ||
                (servantType == ServantType.Umbrella && IsWithinTransform(col.transform, umbrellaVisualRoot)))
                continue;
            lowest = Mathf.Min(lowest, col.bounds.min.y);
        }

        // Umbrella's mesh is intentionally animated upward; its visual bob must never move the
        // gameplay root or be cancelled by mesh bounds. Keep grounding tied to physical colliders.
        if (servantType == ServantType.Umbrella)
            return lowest;

        // Some imported character meshes extend below an undersized collider. Include the visible
        // body mesh when finding the feet so recruited units don't look half-buried even if the
        // physics capsule itself already touches the floor. Ignore runtime rings and VFX.
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                renderer.GetComponentInParent<ServantController>() != this || IsNonBodyRenderer(renderer.transform))
                continue;
            lowest = Mathf.Min(lowest, renderer.bounds.min.y);
        }
        return lowest;
    }

    private static bool IsWithinTransform(Transform item, Transform parent)
    {
        return item != null && parent != null && (item == parent || item.IsChildOf(parent));
    }

    private static bool IsNonBodyRenderer(Transform item)
    {
        string label = item.name.ToLowerInvariant();
        return label.Contains("selection") || label.Contains("guardzone") || label.Contains("guard zone") ||
               label.Contains("indicator") || label.Contains("preview") ||
               label.Contains("particle") || label.Contains("projectile") ||
               label.Contains("trail") || label.Contains("vfx") || label.Contains("effect");
    }

    private bool SnapVisualFeetToGround(float maxCorrection)
    {
        Vector3 feet = GetServantFeetPosition();
        if (!GroundMovementUtility.TryGetGroundPoint(
            feet, transform, out Vector3 groundPoint,
            Mathf.Max(3f, groundProbeHeight), Mathf.Max(8f, groundProbeDistance),
            Mathf.Max(0.75f, maxCorrection)))
            return false;

        // TryGetGroundPoint already includes a small 0.035 m safety offset.
        float correction = groundPoint.y - feet.y;
        if (float.IsNaN(correction) || float.IsInfinity(correction) || Mathf.Abs(correction) > maxCorrection)
            return false;
        if (Mathf.Abs(correction) > 0.005f)
        {
            transform.position += Vector3.up * correction;
            Physics.SyncTransforms();
        }
        return true;
    }

    private bool TrySampleNavMeshAtFeet(out NavMeshHit hit)
    {
        hit = default;
        if (navAgent == null || !navAgent.enabled)
            return false;

        Vector3 expectedFeet = transform.position - Vector3.up * Mathf.Max(0f, cachedGroundFootOffset);
        if (!NavMesh.SamplePosition(expectedFeet, out hit, navMeshSnapDistance, navAgent.areaMask))
            return false;

        // NavMesh.SamplePosition can return a mesh on another storey if the search radius is large.
        // Do not warp this servant vertically to a different floor.
        return Mathf.Abs(hit.position.y - expectedFeet.y) <= 1.25f;
    }

    private void RecoverNavMeshAgent()
    {
        usingNavMeshAgent = false;
        if (navAgent == null || !preferNavMeshAgent) return;
        if (!navAgent.enabled) navAgent.enabled = true;
        GroundMovementUtility.SnapToGround(transform, Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
        SnapVisualFeetToGround(2.5f);
        cachedGroundFootOffset = GetGroundFootOffset();
        if (TrySampleNavMeshAtFeet(out NavMeshHit hit))
        {
            navAgent.baseOffset = cachedGroundFootOffset;
            navAgent.updateRotation = false;
            navAgent.updateUpAxis = true;
            navAgent.Warp(hit.position);
            usingNavMeshAgent = navAgent.isOnNavMesh;
            if (usingNavMeshAgent)
            {
                if (characterController != null) characterController.enabled = false;
                if (rootRigidbody != null) { rootRigidbody.isKinematic = true; rootRigidbody.useGravity = false; }
            }
        }
        if (!usingNavMeshAgent && navAgent.enabled) navAgent.enabled = false;
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void FaceTarget(
        Vector3 targetPosition
    )
    {
        Vector3 direction =
            targetPosition -
            transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude <
            0.01f)
            return;

        FaceDirection(
            direction.normalized
        );
    }

    private void FaceDirection(
        Vector3 direction
    )
    {
        Quaternion targetRotation =
            Quaternion.LookRotation(
                direction
            );

        transform.rotation =
            Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed *
                Time.deltaTime
            );
    }

    private void HandleCooldowns()
    {
        if (attackCooldownTimer > 0f)
        {
            attackCooldownTimer -=
                Time.deltaTime;
        }

        if (shovelThrowCooldownTimer > 0f)
        {
            shovelThrowCooldownTimer -=
                Time.deltaTime;
        }
    }

    public void CancelAttackForStatus()
    {
        if (!isAttacking) return;
        StopAllCoroutines();
        isAttacking = false;
        activeAttackProfile = null;
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            navAgent.isStopped = false;
    }

    public void TakeDamage(float damage, Vector3 attackerPosition)
    {
        TakeDamage(damage, attackerPosition, null, null);
    }

    public void TakeDamage(float damage, Vector3 attackerPosition, CombatAttackProfile incomingProfile, Transform attacker)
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
        if (actualDamage > 0f) PlayServantSound(hurtSound, combatSoundVolume);

        if (currentHealth <= 0f)
        {
            Die();
            return;
        }
        if (!canInterrupt) return; // The hit damages the servant but its attack continues.

        Vector3 push = transform.position - attackerPosition;
        push.y = 0f;
        if (push.sqrMagnitude < 0.001f) push = -transform.forward;
        hitKnockbackVelocity = push.normalized * hitKnockbackSpeed;
        float configuredStun = CombatFeedbackManager.GetEffectiveHitStunDuration(incomingProfile, hitStunDuration);
        hitStunTimer = Mathf.Max(hitStunTimer, configuredStun);
        StopAllCoroutines();
        isAttacking = false;
        activeAttackProfile = null;
        currentEnemy = null;
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.isStopped = true;
            navAgent.ResetPath();
        }
    }

    /// <summary>Periodic status damage reduces health without repeatedly interrupting an action.</summary>
    public void TakeStatusDamage(float damage)
    {
        if (isDead || damage <= 0f) return;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        if (currentHealth <= 0f) Die();
    }

    private void UpdateHitReaction()
    {
        float dt = Time.deltaTime;
        hitStunTimer = Mathf.Max(0f, hitStunTimer - dt);
        Vector3 step = hitKnockbackVelocity * dt;
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
        {
            navAgent.Move(step);
        }
        else
        {
            transform.position += step;
            GroundMovementUtility.SnapToGround(transform, Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
        }
        hitKnockbackVelocity = Vector3.MoveTowards(hitKnockbackVelocity, Vector3.zero, 16f * dt);
        if (hitStunTimer <= 0f && usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            navAgent.isStopped = false;
    }

    private void PlayServantSound(AudioClip clip, float volume, bool detached = false)
    {
        if (clip == null || volume <= 0f) return;
        if (!detached && combatAudioSource != null) combatAudioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        else AudioSource.PlayClipAtPoint(clip, transform.position, Mathf.Clamp01(volume));
    }

    private void UpdateFootstepAudio()
    {
        if (isDead || isAttacking || footstepClips == null || footstepClips.Length == 0 || footstepVolume <= 0f)
        {
            footstepTimer = 0f;
            return;
        }
        Vector3 velocity = Vector3.zero;
        if (usingNavMeshAgent && navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            velocity = navAgent.velocity;
        else
        {
            if (!hasPreviousFootstepPosition)
            {
                previousFootstepPosition = transform.position;
                hasPreviousFootstepPosition = true;
                return;
            }
            float safeDelta = Mathf.Max(0.001f, Time.deltaTime);
            velocity = (transform.position - previousFootstepPosition) / safeDelta;
            previousFootstepPosition = transform.position;
        }
        velocity.y = 0f;
        if (velocity.magnitude < Mathf.Max(0f, footstepMinimumSpeed))
        {
            footstepTimer = 0f;
            return;
        }
        footstepTimer -= Time.deltaTime;
        if (footstepTimer > 0f) return;
        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
        PlayServantSound(clip, footstepVolume);
        footstepTimer = Mathf.Max(0.05f, footstepInterval);
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;
        float previousHealth = currentHealth;
        currentHealth = Mathf.Min(currentHealth + amount, GetMaxHealth());
        CombatFeedbackManager.ReportHealingApplied(transform, currentHealth - previousHealth, GetMaxHealth());
    }

    private void Die()
    {
        if (isDead)
            return;

        isDead = true;
        AnnouncementManager.Announce(AnnouncementEvent.ServantDestroyed, GetTypeDisplayName(), AnnouncementPriority.Important);
        PlayServantSound(deathSound, combatSoundVolume, true);
        currentHealth = 0f;
        currentEnemy = null;
        isAttacking = false;
        activeAttackProfile = null;
        StopAllCoroutines();

        if (navAgent != null && navAgent.enabled)
        {
            if (navAgent.isOnNavMesh) navAgent.ResetPath();
            navAgent.enabled = false;
        }
        if (characterController != null) characterController.enabled = false;
        if (rootRigidbody != null && !rootRigidbody.isKinematic)
        {
            rootRigidbody.linearVelocity = Vector3.zero;
            rootRigidbody.angularVelocity = Vector3.zero;
        }
        if (guardZoneIndicator != null) guardZoneIndicator.Hide();
        SetSelected(false);

        Vector3 deathPosition = transform.position;
        Quaternion deathRotation = transform.rotation;
        if (ServantSystem.Instance != null)
        {
            ServantSystem.Instance.TryCreateCorruptibleBodyFromDefeatedServant(
                servantType,
                deathPosition,
                deathRotation,
                corruptibleBodyPrefabOnDeath);
        }
        else
        {
            Debug.LogError("ServantController : ServantSystem absent ; impossible de restaurer le corps corruptible du serviteur vaincu.", this);
        }

        if (ServantSystem.Instance != null)
            ServantSystem.Instance.UnregisterServant(this);

        Destroy(gameObject);
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.RequestSave();
    }

    public void SetGuardPosition(Vector3 position)
    {
        Vector3 grounded;
        guardPosition = GroundMovementUtility.TryGetGroundPoint(position, transform, out grounded, 8f, 18f)
            ? grounded : position;
        currentMode = ServantMode.Guard;
        currentEnemy = null;
        currentState = AIState.Guarding;
        hasAgentDestination = false;
        if (guardZoneIndicator != null) guardZoneIndicator.ShowAssignedZone(guardPosition, GetEffectiveGuardZoneRadius());
        SaveManager.Instance?.RequestSave();
    }

    public void SetFollowMode()
    {
        currentMode = ServantMode.Follow;
        currentEnemy = null;
        guardPosition = transform.position;
        currentState = AIState.Following;
        hasAgentDestination = false;
        if (guardZoneIndicator != null) guardZoneIndicator.Hide();
    }

    public void ShowGuardPreview(Vector3 position)
    {
        if (guardZoneIndicator == null) return;
        Vector3 grounded;
        if (GroundMovementUtility.TryGetGroundPoint(position, transform, out grounded, 8f, 18f))
            guardZoneIndicator.ShowPreview(grounded, GetEffectiveGuardZoneRadius());
    }

    public void HideGuardPreview()
    {
        if (guardZoneIndicator == null) return;
        guardZoneIndicator.HidePreview();
        if (currentMode == ServantMode.Guard)
            guardZoneIndicator.ShowAssignedZone(guardPosition, GetEffectiveGuardZoneRadius());
    }

    public void SetCorruptionMultiplier(float multiplier)
    {
        corruptionMultiplier = Mathf.Max(0f, multiplier);
    }

    public bool IsInTeam()
    {
        return !isDead && currentMode == ServantMode.Follow;
    }

    private float GetScaledDamage(float baseDamage)
    {
        float upgradeBonus = 0f;

        if (UpgradeManager.Instance != null)
            upgradeBonus = UpgradeManager.Instance.GetServantDamageBonus();

        return (baseDamage + upgradeBonus) * corruptionMultiplier;
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        if (selectionRing != null) selectionRing.SetActive(false); // The old prefab mesh is not reliable.
        if (runtimeSelectionRing != null) runtimeSelectionRing.enabled = selected;
        if (runtimeSelectionMarker != null) runtimeSelectionMarker.SetActive(selected);
        if (selectedEffectInstance != null && selectedEffectInstance.activeSelf != selected)
            selectedEffectInstance.SetActive(selected);
    }

    private void OnDestroy()
    {
        if (runtimeSelectionMaterial != null) Destroy(runtimeSelectionMaterial);
        if (runtimeSelectionMarkerMaterial != null) Destroy(runtimeSelectionMarkerMaterial);
    }

    public bool IsSelected()
    {
        return isSelected;
    }

    public bool IsDead() => isDead;

    public Vector3 GetGuardPosition() => guardPosition;
    public float GetCorruptionMultiplier() => corruptionMultiplier;

    public void RestoreFromSave(ServantSaveState data)
    {
        if (data == null) return;
        transform.position = new Vector3(data.x, data.y, data.z);
        transform.rotation = Quaternion.Euler(0f, data.yaw, 0f);
        Vector3 prefabScale = transform.localScale;
        Vector3 savedScale = new Vector3(data.scaleX, data.scaleY, data.scaleZ);
        if (Mathf.Abs(savedScale.x) < 0.001f) savedScale.x = prefabScale.x;
        if (Mathf.Abs(savedScale.y) < 0.001f) savedScale.y = prefabScale.y;
        if (Mathf.Abs(savedScale.z) < 0.001f) savedScale.z = prefabScale.z;
        transform.localScale = savedScale;
        currentHealth = Mathf.Clamp(data.health, 0f, GetMaxHealth());
        currentMode = (ServantMode)Mathf.Clamp(data.mode, 0, 1);
        currentState = currentMode == ServantMode.Guard ? AIState.Guarding : AIState.Following;
        guardPosition = new Vector3(data.guardX, data.guardY, data.guardZ);
        corruptionMultiplier = Mathf.Max(0f, data.corruptionMultiplier);
        attackCooldownTimer = data.hasCooldownState ? Mathf.Max(0f, data.attackCooldownRemaining) : 0f;
        shovelThrowCooldownTimer = data.hasCooldownState ? Mathf.Max(0f, data.shovelThrowCooldownRemaining) : 0f;
        umbrellaHealTimer = GetUmbrellaHealCooldown();
        isDead = currentHealth <= 0f;
        isAttacking = false;
        currentEnemy = null;
        hasAgentDestination = false;
        InitializeMovement();
        GroundMovementUtility.SnapToGround(transform, Mathf.Max(groundProbeHeight, 5f), Mathf.Max(groundProbeDistance, 15f), 0.025f, 2f);
        SnapVisualFeetToGround(2.5f);
        if (currentMode == ServantMode.Guard && guardZoneIndicator != null)
            guardZoneIndicator.ShowAssignedZone(guardPosition, GetEffectiveGuardZoneRadius());
        else if (guardZoneIndicator != null)
            guardZoneIndicator.Hide();
    }

    public void WriteToSave(ServantSaveState data)
    {
        if (data == null || isDead) return;
        Vector3 p = transform.position;
        Vector3 g = guardPosition;
        data.type = (int)servantType;
        data.x = p.x; data.y = p.y; data.z = p.z;
        data.yaw = transform.eulerAngles.y;
        Vector3 scale = transform.localScale;
        data.scaleX = scale.x; data.scaleY = scale.y; data.scaleZ = scale.z;
        data.health = currentHealth;
        data.mode = (int)currentMode;
        data.guardX = g.x; data.guardY = g.y; data.guardZ = g.z;
        data.corruptionMultiplier = corruptionMultiplier;
        data.hasCooldownState = true;
        data.attackCooldownRemaining = Mathf.Max(0f, attackCooldownTimer);
        data.shovelThrowCooldownRemaining = Mathf.Max(0f, shovelThrowCooldownTimer);
    }

    public ServantMode GetCurrentMode()
    {
        return currentMode;
    }

    public float GetGuardZoneRadius() => GetEffectiveGuardZoneRadius();

    private float GetEffectiveGuardZoneRadius()
    {
        // Shovel is the long-range guard, so its post and aggro area is intentionally much wider.
        return servantType == ServantType.Shovel ? Mathf.Max(guardZoneRadius, 20f) : guardZoneRadius;
    }

    private float GetEffectiveAggroRange()
    {
        return servantType == ServantType.Shovel ? Mathf.Max(aggroRange, 20f) : aggroRange;
    }

    private float GetEffectiveLoseAggroRange()
    {
        return servantType == ServantType.Shovel ? Mathf.Max(loseAggroRange, 24f) : loseAggroRange;
    }

    private float GetEffectiveShovelThrowRange()
    {
        return Mathf.Max(shovelThrowRange, 18f);
    }

    public string GetTypeDisplayName()
    {
        switch (servantType)
        {
            case ServantType.Axe: return "Axe";
            case ServantType.Shovel: return "Shovel";
            case ServantType.Umbrella: return "Umbrella";
            default: return servantType.ToString();
        }
    }

    public ServantType GetServantType()
    {
        return servantType;
    }

    public float GetCurrentHealth()
    {
        return currentHealth;
    }

    public float GetMaxHealth()
    {
        float upgradeBonus = 0f;

        if (UpgradeManager.Instance != null)
            upgradeBonus = UpgradeManager.Instance.GetServantHealthBonus();

        return maxHealth + upgradeBonus;
    }
}
