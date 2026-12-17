
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

[RequireComponent(typeof(CharacterController))]
public class DollController : MonoBehaviour
{
    [Header("MOVEMENT")]
    [SerializeField, Min(0f)] private float moveSpeed = 7f;
    [SerializeField, Min(0f)] private float rotationSpeed = 12f;
    [SerializeField] private float gravity = -20f;
    [Header("MOVEMENT FEEL — ACCELERATION / BRAKING")]
    [Tooltip("Acceleration horizontale en unités/s². Une valeur plus élevée rend la réponse plus directe.")]
    [SerializeField, Min(0.1f)] private float movementAcceleration = 28f;
    [Tooltip("Freinage horizontal en unités/s² quand aucune direction n'est maintenue.")]
    [SerializeField, Min(0.1f)] private float movementBraking = 34f;
    [Tooltip("Accélération utilisée lors d'un demi-tour ou d'un changement de direction marqué.")]
    [SerializeField, Min(0.1f)] private float movementTurnAcceleration = 42f;

    [Header("JUMP")]
    [SerializeField] private float jumpForce = 8f;
    [SerializeField] private int maxJumps = 2;

    [Header("LEDGE GRAB / MANTLE — Espace pour remonter")]
    [SerializeField] private bool enableLedgeGrab = true;
    [Tooltip("Couches de géométrie autorisées pour l'accrochage et la recherche du dessus.")]
    [SerializeField] private LayerMask ledgeLayerMask = ~0;
    [SerializeField, Min(0.1f)] private float ledgeForwardCheckDistance = 0.75f;
    [SerializeField, Min(0.1f)] private float ledgeMinimumHeight = 0.45f;
    [SerializeField, Min(0.2f)] private float ledgeMaximumHeight = 2.6f;
    [Tooltip("Hauteur des pieds sous le dessus du rebord pendant la suspension.")]
    [SerializeField, Min(0.2f)] private float ledgeHangDrop = 1.0f;
    [SerializeField, Min(0.05f)] private float ledgeMantleDuration = 0.32f;
    [SerializeField, Min(0f)] private float ledgeLandingClearance = 0.04f;
    [SerializeField] private bool allowLedgeDropWithBackward = true;

    [Header("CAMERA")]
    [SerializeField] private Transform cameraTransform;
    [Tooltip("La rotation suit directement le delta souris : cette entrée n'est pas amortie.")]
    [SerializeField, Min(0f)] private float mouseSensitivity = 0.05f;
    [SerializeField, Min(0.5f)] private float cameraDistance = 5f;
    [SerializeField] private float cameraHeight = 2.5f;
    [Header("CAMERA — FOLLOW FLUIDE / CADRAGE LIBRE")]
    [Tooltip("Temps de suivi de la position de Doll. 0 = suivi immédiat ; les rotations souris restent immédiates dans tous les cas.")]
    [SerializeField, Min(0f)] private float cameraFollowSmoothTime = 0.12f;
    [Tooltip("Décalage de cadrage fixe en espace monde. Un Y positif place Doll un peu plus bas dans l'image.")]
    [SerializeField] private Vector3 cameraFocusOffset = new Vector3(0f, 0.25f, 0f);
    [Tooltip("La caméra regarde légèrement devant Doll dans le sens du mouvement, sans verrouillage au centre de l'écran. 0 désactive l'anticipation.")]
    [SerializeField, Min(0f)] private float cameraLookAheadDistance = 0.85f;
    [SerializeField, Min(0f)] private float cameraLookAheadSmoothTime = 0.18f;
    [Header("CAMERA CONTEXTUELLE — CIBLE / COMBAT")]
    [Tooltip("Quand une cible est verrouillée, le cadrage se décale doucement vers elle et la caméra recule légèrement. L'exploration sans verrouillage n'est pas affectée.")]
    [SerializeField] private bool adaptCameraForLockedTarget = true;
    [SerializeField, Min(0f)] private float lockedTargetCameraDistanceBonus = 1.1f;
    [SerializeField, Min(0f)] private float lockedTargetFocusShift = 0.9f;
    [SerializeField, Min(0f)] private float cameraContextBlendSpeed = 4.5f;
    [Header("CIBLAGE COMBAT OPTIONNEL — clic molette")]
    [SerializeField] private bool enableOptionalTargetLock = true;
    [SerializeField, Min(1f)] private float targetLockMaximumDistance = 18f;
    [SerializeField] private LayerMask targetLockLayerMask = ~0;
    [SerializeField] private GameObject targetLockVisualPrefab;
    [SerializeField] private Vector3 targetLockVisualLocalOffset = new Vector3(0f, 0.1f, 0f);
    [Header("CROSSHAIR — PREFAB UI OPTIONNEL")]
    [Tooltip("Prefab UI (RectTransform + Image conseillé). Il est centré à l'écran pendant le gameplay et masqué lorsqu'un menu est ouvert ou que le curseur est libéré.")]
    [SerializeField] private GameObject crosshairPrefab;
    [Tooltip("Canvas Screen Space optionnel. Si vide, un Canvas Overlay dédié est créé automatiquement pour le crosshair.")]
    [SerializeField] private Canvas crosshairCanvas;
    [SerializeField, Min(0)] private int crosshairSortingOrder = 1000;
    private GameObject crosshairInstance;
    private GameObject runtimeCrosshairCanvasObject;
    private CanvasGroup crosshairCanvasGroup;
    [Header("TAB — CAMÉRA / ZOOM")]
    [SerializeField, Min(1f)] private float commandZoomMinDistance = 3f;
    [SerializeField, Min(2f)] private float commandZoomMaxDistance = 12f;
    [SerializeField, Min(0.05f)] private float commandZoomSpeed = 0.35f;
    [Header("TAB — EFFET VISUEL MODE COMMANDE")]
    [Tooltip("Prefab facultatif activé pendant TAB. Un Empty avec particules, anneau ou aura convient.")]
    [SerializeField] private GameObject commandModeVisualPrefab;
    [SerializeField] private Vector3 commandModeVisualLocalOffset = Vector3.zero;
    [Header("CAMERA — LIMITES VERTICALES")]
    [Tooltip("Active la limite verticale de la caméra. Désactivez-la pour pouvoir tourner librement en hauteur.")]
    [SerializeField] private bool limitVerticalCameraRotation = true;
    [SerializeField, Range(-89f, 0f)] private float minPitch = -20f;
    [SerializeField, Range(0f, 89f)] private float maxPitch = 60f;

    [Header("CAMERA — COLLISIONS")]
    [Tooltip("Empêche la caméra de traverser les colliders en réduisant sa distance au mur.")]
    [SerializeField] private bool preventCameraClipping = true;
    [Tooltip("Couches qui peuvent bloquer la caméra. Retirez Player si votre personnage utilise une couche dédiée.")]
    [SerializeField] private LayerMask cameraCollisionMask = ~0;
    [SerializeField, Min(0.01f)] private float cameraCollisionRadius = 0.18f;
    [SerializeField, Min(0f)] private float cameraCollisionPadding = 0.12f;
    [SerializeField, Min(0f)] private float cameraCollisionReturnSpeed = 12f;
    [Header("CAMERA — COMBAT HIT IMPULSE")]
    [SerializeField, Min(0.01f)] private float combatCameraShakeDuration = 0.12f;
    [SerializeField, Min(0f)] private float lightHitCameraShake = 0.04f;
    [SerializeField, Min(0f)] private float heavyHitCameraShake = 0.085f;
    [SerializeField, Min(0f)] private float criticalHitCameraShakeBonus = 0.035f;
    private float combatCameraShakeStrength;
    private float combatCameraShakeStartRealtime;
    private float combatCameraShakeEndRealtime;
    private Vector2 combatCameraShakeSeed;

    [Header("DASH")]
    [SerializeField] private float dashDistance = 5f;
    [SerializeField] private float dashDuration = 0.15f;
    [SerializeField] private float dashCooldown = 0.5f;
    [Tooltip("I-frames du début du dash : seuls les dégâts directs sont évités pendant cette courte fenêtre.")]
    [SerializeField, Min(0f)] private float dodgeInvulnerabilityDuration = 0.12f;
    [Tooltip("Fenêtre initiale récompensée comme esquive parfaite, incluse dans les i-frames.")]
    [SerializeField, Min(0f)] private float perfectDodgeWindow = 0.10f;
    [SerializeField] private Color perfectDodgeFeedbackColor = new Color(0.25f, 0.9f, 1f, 1f);
    [SerializeField] private GameObject perfectDodgeVfxPrefab;
    [SerializeField] private AudioClip perfectDodgeSound;
    [Header("AUDIO GAMEPLAY — CLIPS ASSIGNABLES")]
    [SerializeField] private AudioSource gameplayAudioSource;
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField, Min(0.05f)] private float footstepInterval = 0.34f;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.65f;
    [SerializeField] private AudioClip lightAttackSound;
    [SerializeField] private AudioClip heavyAttackSound;
    [SerializeField] private AudioClip dashSound;
    [SerializeField, Range(0f, 1f)] private float combatSoundVolume = 0.8f;

    [Header("COMBO")]
    [SerializeField] private float comboWindow = 0.8f;

    [Header("ATTACK 1")]
    [SerializeField] private float attack1Move = 0.7f;
    [SerializeField] private float attack1Duration = 0.12f;
    [SerializeField] private float attack1Cooldown = 0.18f;
    [SerializeField] private float attack1Damage = 10f;
    [SerializeField] private float attack1Range = 1.5f;

    [Header("ATTACK 2")]
    [SerializeField] private float attack2Move = 0.9f;
    [SerializeField] private float attack2Duration = 0.14f;
    [SerializeField] private float attack2Cooldown = 0.2f;
    [SerializeField] private float attack2Damage = 12f;
    [SerializeField] private float attack2Range = 1.6f;

    [Header("ATTACK 3 - HEAVY")]
    [SerializeField] private float attack3Move = 1.5f;
    [SerializeField] private float attack3Duration = 0.22f;
    [SerializeField] private float attack3Cooldown = 0.55f;
    [SerializeField] private float attack3Damage = 25f;
    [SerializeField] private float attack3Range = 1.9f;

    [Header("ATTACK HITBOX")]
    [SerializeField] private LayerMask enemyLayer;
    [SerializeField] private float attackHeight = 1f;
    [SerializeField] private float attackRadius = 0.8f;
    [SerializeField] private float hitboxVisualDuration = 0.12f;
    [Tooltip("Legacy per-attack vertical tolerance for regular melee hits.")]
    [SerializeField, Min(0.1f)] private float meleeHitVerticalTolerance = 0.95f;
    [Tooltip("Strict vertical cap for regular melee and ground-special damage. Prevents older serialized values from hitting through ledges.")]
    [SerializeField, Min(0.1f)] private float strictGroundCombatVerticalTolerance = 0.65f;

    [Header("COMBAT HIT REACTION")]
    [SerializeField, Min(0f)] private float hitKnockbackForce = 3.8f;
    [SerializeField, Min(0f)] private float hitKnockbackUpwardForce = 1.0f;
    [SerializeField, Min(0.05f)] private float hitStunDuration = 0.32f;
    [SerializeField, Min(0f)] private float hitKnockbackFriction = 12f;

    [Header("V ATTACK - AIR DIVE / GROUND LAUNCH")]
    [SerializeField, Min(0.1f)] private float diveHorizontalSpeed = 9f;
    [SerializeField, Min(0.1f)] private float diveVerticalSpeed = 14f;
    [SerializeField, Min(0.5f)] private float diveMaxDuration = 3f;
    [SerializeField, Min(0f)] private float diveCooldown = 1.25f;
    [SerializeField, Min(0f)] private float diveImpactDamage = 35f;
    [SerializeField, Min(0.5f)] private float diveImpactRadius = 4.5f;
    [SerializeField, Min(0f)] private float diveImpactHitboxHeight = 0.7f;
    [SerializeField, Min(0f)] private float diveHorizontalKnockback = 6.5f;
    [SerializeField, Min(0f)] private float diveVerticalKnockback = 8.5f;
    [SerializeField, Min(0f)] private float diveStunDuration = 0.9f;
    [SerializeField, Min(0f)] private float diveLandingRecovery = 0.25f;

    [Header("V AU SOL - COUP DEVANT ET PROJECTION")]
    [SerializeField, Min(0f)] private float groundVImpactDamage = 22f;
    [SerializeField, Min(0.5f)] private float groundVImpactRadius = 2.2f;
    [SerializeField, Min(0.1f)] private float groundVForwardOffset = 1.45f;
    [SerializeField, Min(0f)] private float groundVHorizontalKnockback = 4.5f;
    [SerializeField, Min(0f)] private float groundVVerticalKnockback = 11f;
    [SerializeField, Min(0f)] private float groundVStunDuration = 0.35f;
    [SerializeField, Min(0f)] private float groundVStartup = 0.08f;
    [SerializeField, Min(0f)] private float groundVRecovery = 0.22f;
    [Tooltip("Vertical tolerance for the ground special attack area.")]
    [SerializeField, Min(0.1f)] private float groundVVerticalTolerance = 1.1f;
    [Tooltip("Maximum vertical height difference for the dive impact. Prevents hitting targets on another floor.")]
    [SerializeField, Min(0.1f)] private float diveImpactVerticalTolerance = 1.25f;

    [Header("COMBAT PROFILES — ASSIGNABLE ASSETS")]
    [Tooltip("Optional ScriptableObject profiles per move. Empty fields use CombatFeedbackManager's default profile when present.")]
    [SerializeField] private CombatAttackProfile attack1CombatProfile;
    [SerializeField] private CombatAttackProfile attack2CombatProfile;
    [SerializeField] private CombatAttackProfile attack3CombatProfile;
    [SerializeField] private CombatAttackProfile groundSpecialCombatProfile;
    [SerializeField] private CombatAttackProfile diveCombatProfile;

    [Header("LIFESTEAL")]
    [SerializeField, Range(0f, 1f)] private float lifeStealPercent = 0.15f;

    [Header("MOVESETS — BASE / AXE / SHOVEL / UMBRELLA")]
    [Tooltip("Default moveset selector. With no profile assigned, existing Inspector combat values are preserved.")]
    [SerializeField] private DollMovesetType startingMoveset = DollMovesetType.Base;
    [SerializeField] private DollMovesetDefinition baseMovesetProfile;
    [SerializeField] private DollMovesetDefinition axeMovesetProfile;
    [SerializeField] private DollMovesetDefinition shovelMovesetProfile;
    [SerializeField] private DollMovesetDefinition umbrellaMovesetProfile;
    public DollMovesetType CurrentMoveset => currentMoveset;
    private DollMovesetType currentMoveset = DollMovesetType.Base;
    private CombatTuning inspectorCombatTuning;
    private bool hasCapturedInspectorCombatTuning;

    private struct CombatTuning
    {
        public float a1Move, a1Duration, a1Cooldown, a1Damage, a1Range;
        public float a2Move, a2Duration, a2Cooldown, a2Damage, a2Range;
        public float a3Move, a3Duration, a3Cooldown, a3Damage, a3Range;
        public float hitboxHeight, hitboxRadius;
        public float diveHorizontal, diveVertical, diveMaxDuration, diveCooldown, diveDamage, diveRadius;
        public float groundDamage, groundRadius, groundOffset, groundKnockbackH, groundKnockbackV, groundStun, groundStartup, groundRecovery;
    }

    // CharacterController is the sole root movement/collision authority.
    // Vertical and planar motion are integrated here so gameplay retains jump/dash/knockback.
    private CharacterController characterController;
    private Rigidbody legacyRootBody;
    private Vector3 desiredMoveVelocity;
    private Vector3 planarVelocity;
    private float verticalVelocity;
    private Quaternion desiredFacingRotation;
    private bool hasDesiredFacingRotation;
    private GameObject commandModeVisualInstance;
    private GameObject commandModeVisualRoot;
    private float controlledYaw;
    private bool isGrounded;
    private bool isTouchingGround;
    [Header("CHARACTER CONTROLLER / SOL")]
    [SerializeField, Min(0.03f)] private float groundProbeDistance = 0.18f;

    private float cameraYaw;
    private float cameraPitch = 15f;
    private Vector3 smoothedCameraTarget;
    private Vector3 cameraTargetSmoothVelocity;
    private Vector3 smoothedCameraLookAhead;
    private Vector3 cameraLookAheadSmoothVelocity;
    private float cameraCombatBlend;
    private bool hasSmoothedCameraTarget;

    private bool isDashing;
    private bool isAttacking;
    private bool isDiving;
    private bool isSpecialAttacking;
    private CombatAttackProfile activeAttackProfile;
    [Header("ANIMATION BRIDGE")]
    [Tooltip("Si activé, DollController ajoute CharacterAnimatorBridge au runtime s'il est absent. Décochez cette option si vous préférez ajouter le bridge vous-même sur le prefab et lui assigner l'Animator exact.")]
    [SerializeField] private bool autoAddAnimatorBridge = true;
    private CharacterAnimatorBridge animatorBridge;
    private readonly RaycastHit[] cameraCollisionHits = new RaycastHit[32];
    private float currentCameraDistance;
    private bool hasResolvedCameraDistance;
    private float hitStunTimer;
    private bool wasInCommandMode;
    private Vector3 commandModeLockedPosition;

    private bool isLedgeHanging;
    private bool isLedgeMantling;
    private Coroutine ledgeMantleCoroutine;
    private Vector3 ledgeHangRootPosition;
    private Vector3 ledgeLandingRootPosition;
    private Vector3 ledgeWallDirection;
    private int ledgeGrabbedFrame = -1;
    private EnemyHealth lockedEnemy;
    private GameObject targetLockVisualInstance;
    private float dashStartedAt = -100f;
    private bool perfectDodgeFeedbackPlayed;
    private float footstepTimer;

    private float dashCooldownTimer;
    private float attackCooldownTimer;
    private float diveCooldownTimer;

    private int jumpsUsed;
    private bool hasAirDash;

    private int comboStep;
    private float comboTimer;
    private bool hasHitThisAttack;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        if (characterController == null)
            characterController = gameObject.AddComponent<CharacterController>();

        legacyRootBody = GetComponent<Rigidbody>();
        CapsuleCollider legacyCapsule = GetComponent<CapsuleCollider>();

        // CharacterController is the authoritative capsule and its Inspector values are kept.
        // Do not overwrite a tuned CharacterController with stale CapsuleCollider dimensions:
        // those legacy dimensions were one source of mismatched feet/root positions.
        if (legacyCapsule != null)
        {
            if (Mathf.Abs(legacyCapsule.height - characterController.height) > 0.1f ||
                Mathf.Abs(legacyCapsule.radius - characterController.radius) > 0.05f ||
                (legacyCapsule.center - characterController.center).sqrMagnitude > 0.01f)
            {
                Debug.LogWarning("DollController : un ancien CapsuleCollider a des dimensions différentes du CharacterController. Le CharacterController de l'Inspector est conservé ; ajuste Center/Height/Radius dessus si nécessaire. Le CapsuleCollider hérité va être retiré.", this);
            }
            legacyCapsule.enabled = false;
            Destroy(legacyCapsule);
        }

        if (legacyRootBody != null)
        {
            if (!legacyRootBody.isKinematic)
            {
                legacyRootBody.linearVelocity = Vector3.zero;
                legacyRootBody.angularVelocity = Vector3.zero;
            }
            legacyRootBody.useGravity = false;
            legacyRootBody.isKinematic = true;
            Destroy(legacyRootBody);
        }

        characterController.enabled = true;
        characterController.minMoveDistance = 0f;
        controlledYaw = transform.eulerAngles.y;
        verticalVelocity = 0f;

        // Locomotion is owned by CharacterController. Do not forcibly change every Animator
        // below Doll: a separate jiggle/secondary rig may have its own Animator. Root Motion
        // policy is handled only by the explicitly resolved Animator on CharacterAnimatorBridge.

        // Keep the root CharacterController as the Doll's single body collider.
        // Non-convex child mesh colliders can interfere with the character hull, so preserve
        // the earlier cleanup for those legacy model colliders. Child Rigidbody components
        // are deliberately left alone for optional jiggle/secondary-animation systems.
        MeshCollider[] meshColliders = GetComponentsInChildren<MeshCollider>(true);
        for (int i = 0; i < meshColliders.Length; i++)
        {
            MeshCollider meshCollider = meshColliders[i];
            if (meshCollider == null || meshCollider.convex) continue;
            Rigidbody attachedBody = meshCollider.GetComponentInParent<Rigidbody>();
            if (attachedBody == null || attachedBody == legacyRootBody)
                meshCollider.enabled = false;
        }

        CreateCommandModeVisual();

        animatorBridge = GetComponent<CharacterAnimatorBridge>();
        if (animatorBridge == null && autoAddAnimatorBridge)
            animatorBridge = gameObject.AddComponent<CharacterAnimatorBridge>();

        // The gameplay prefab may contain a preconfigured but disabled bridge.
        // Re-enable it so its OnEnable can resolve the Animator on the visible FBX rig.
        if (animatorBridge != null && !animatorBridge.enabled)
            animatorBridge.enabled = true;

        inspectorCombatTuning = CaptureCombatTuning();
        hasCapturedInspectorCombatTuning = true;
        currentMoveset = startingMoveset;
        ApplyMovesetProfile(currentMoveset);
    }

    private CombatTuning CaptureCombatTuning()
    {
        return new CombatTuning
        {
            a1Move = attack1Move, a1Duration = attack1Duration, a1Cooldown = attack1Cooldown, a1Damage = attack1Damage, a1Range = attack1Range,
            a2Move = attack2Move, a2Duration = attack2Duration, a2Cooldown = attack2Cooldown, a2Damage = attack2Damage, a2Range = attack2Range,
            a3Move = attack3Move, a3Duration = attack3Duration, a3Cooldown = attack3Cooldown, a3Damage = attack3Damage, a3Range = attack3Range,
            hitboxHeight = attackHeight, hitboxRadius = attackRadius,
            diveHorizontal = diveHorizontalSpeed, diveVertical = diveVerticalSpeed, diveMaxDuration = diveMaxDuration,
            diveCooldown = diveCooldown, diveDamage = diveImpactDamage, diveRadius = diveImpactRadius,
            groundDamage = groundVImpactDamage, groundRadius = groundVImpactRadius, groundOffset = groundVForwardOffset,
            groundKnockbackH = groundVHorizontalKnockback, groundKnockbackV = groundVVerticalKnockback,
            groundStun = groundVStunDuration, groundStartup = groundVStartup, groundRecovery = groundVRecovery
        };
    }

    private void ApplyCombatTuning(CombatTuning value)
    {
        attack1Move = value.a1Move; attack1Duration = value.a1Duration; attack1Cooldown = value.a1Cooldown;
        attack1Damage = value.a1Damage; attack1Range = value.a1Range;
        attack2Move = value.a2Move; attack2Duration = value.a2Duration; attack2Cooldown = value.a2Cooldown;
        attack2Damage = value.a2Damage; attack2Range = value.a2Range;
        attack3Move = value.a3Move; attack3Duration = value.a3Duration; attack3Cooldown = value.a3Cooldown;
        attack3Damage = value.a3Damage; attack3Range = value.a3Range;
        attackHeight = value.hitboxHeight; attackRadius = value.hitboxRadius;
        diveHorizontalSpeed = value.diveHorizontal; diveVerticalSpeed = value.diveVertical;
        diveMaxDuration = value.diveMaxDuration; diveCooldown = value.diveCooldown;
        diveImpactDamage = value.diveDamage; diveImpactRadius = value.diveRadius;
        groundVImpactDamage = value.groundDamage; groundVImpactRadius = value.groundRadius;
        groundVForwardOffset = value.groundOffset; groundVHorizontalKnockback = value.groundKnockbackH;
        groundVVerticalKnockback = value.groundKnockbackV; groundVStunDuration = value.groundStun;
        groundVStartup = value.groundStartup; groundVRecovery = value.groundRecovery;
    }

    private DollMovesetDefinition GetMovesetProfile(DollMovesetType moveset)
    {
        switch (moveset)
        {
            case DollMovesetType.Axe: return axeMovesetProfile;
            case DollMovesetType.Shovel: return shovelMovesetProfile;
            case DollMovesetType.Umbrella: return umbrellaMovesetProfile;
            default: return baseMovesetProfile;
        }
    }

    private void ApplyMovesetProfile(DollMovesetType moveset)
    {
        if (hasCapturedInspectorCombatTuning)
            ApplyCombatTuning(inspectorCombatTuning);

        DollMovesetDefinition profile = GetMovesetProfile(moveset);
        if (profile != null && profile.MovesetType != moveset)
            Debug.LogWarning("DollController: le profil assigné au slot " + moveset + " est marqué " + profile.MovesetType + ". Vérifie les références Moveset Profile dans l'Inspector.", this);
        if (profile != null)
        {
            attack1Move = profile.Attack1Move; attack1Duration = profile.Attack1Duration;
            attack1Cooldown = profile.Attack1Cooldown; attack1Damage = profile.Attack1Damage; attack1Range = profile.Attack1Range;
            attack2Move = profile.Attack2Move; attack2Duration = profile.Attack2Duration;
            attack2Cooldown = profile.Attack2Cooldown; attack2Damage = profile.Attack2Damage; attack2Range = profile.Attack2Range;
            attack3Move = profile.Attack3Move; attack3Duration = profile.Attack3Duration;
            attack3Cooldown = profile.Attack3Cooldown; attack3Damage = profile.Attack3Damage; attack3Range = profile.Attack3Range;
            attackHeight = profile.AttackHeight; attackRadius = profile.AttackRadius;
            diveHorizontalSpeed = profile.DiveHorizontalSpeed; diveVerticalSpeed = profile.DiveVerticalSpeed;
            diveMaxDuration = profile.DiveMaxDuration; diveCooldown = profile.DiveCooldown;
            diveImpactDamage = profile.DiveImpactDamage; diveImpactRadius = profile.DiveImpactRadius;
            groundVImpactDamage = profile.GroundVImpactDamage; groundVImpactRadius = profile.GroundVImpactRadius;
            groundVForwardOffset = profile.GroundVForwardOffset; groundVHorizontalKnockback = profile.GroundVHorizontalKnockback;
            groundVVerticalKnockback = profile.GroundVVerticalKnockback; groundVStunDuration = profile.GroundVStunDuration;
            groundVStartup = profile.GroundVStartup; groundVRecovery = profile.GroundVRecovery;
        }

        if (animatorBridge != null)
            animatorBridge.SetInteger("MovesetIndex", (int)moveset);
    }

    /// <summary>Public hook for future weapon/material logic; unassigned profiles preserve current Inspector tuning.</summary>
    public void SetMoveset(DollMovesetType moveset)
    {
        if (currentMoveset == moveset) return;
        currentMoveset = moveset;
        comboStep = 0;
        comboTimer = 0f;
        isAttacking = false;
        isSpecialAttacking = false;
        isDiving = false;
        isDashing = false;
        hasHitThisAttack = false;
        ApplyMovesetProfile(currentMoveset);
        if (animatorBridge != null)
        {
            animatorBridge.ResetTrigger("Jump");
            animatorBridge.ResetTrigger("Dash");
            animatorBridge.ResetTrigger("Attack");
            animatorBridge.ResetTrigger("SpecialAttack");
            animatorBridge.ResetTrigger("DiveAttack");
        }
    }

    /// <summary>Resets movement/animation transients after a saved position or a scene reload.</summary>
    public void ResetAfterSceneRestore()
    {
        StopAllCoroutines();
        desiredMoveVelocity = Vector3.zero;
        planarVelocity = Vector3.zero;
        verticalVelocity = -2f;
        hitStunTimer = 0f;
        dashCooldownTimer = 0f;
        attackCooldownTimer = 0f;
        diveCooldownTimer = 0f;
        comboTimer = 0f;
        comboStep = 0;
        jumpsUsed = 0;
        hasAirDash = true;
        isDashing = false;
        isAttacking = false;
        isDiving = false;
        isSpecialAttacking = false;
        hasHitThisAttack = false;

        if (characterController == null) characterController = GetComponent<CharacterController>();
        if (characterController != null && !characterController.enabled)
            characterController.enabled = true;
        Physics.SyncTransforms();
        isGrounded = ProbeGrounded();
        isTouchingGround = isGrounded;
        if (isGrounded) verticalVelocity = -2f;

        if (animatorBridge == null) animatorBridge = GetComponent<CharacterAnimatorBridge>();
        if (animatorBridge != null)
        {
            animatorBridge.ResetAfterSceneRestore((int)currentMoveset, isGrounded);
            // If a save captured Doll in the air, re-enter the air state instead of
            // replaying stale jump triggers/attack state from the previous scene.
            if (!isGrounded)
                animatorBridge.SetTrigger("Jump");
        }
    }

    private void Start()
    {
        if (cameraTransform == null)
        {
            Camera mainCamera = Camera.main;

            if (mainCamera != null)
                cameraTransform = mainCamera.transform;
        }

        if (cameraTransform == null)
        {
            Debug.LogError(
                "DollController: Assign Camera Transform in the Inspector."
            );
            enabled = false;
            return;
        }

        cameraYaw = transform.eulerAngles.y;
        SaveData save = SaveManager.Instance != null && SaveManager.Instance.HasSave
            ? SaveManager.Instance.CurrentSave : null;
        if (save != null && save.hasCameraView)
        {
            cameraYaw = save.cameraYaw;
            cameraPitch = save.cameraPitch;
            ApplyVerticalCameraLimit();
        }

        commandZoomMinDistance = Mathf.Max(1f, commandZoomMinDistance);
        commandZoomMaxDistance = Mathf.Max(commandZoomMinDistance + 0.5f, commandZoomMaxDistance);
        cameraDistance = Mathf.Clamp(cameraDistance, commandZoomMinDistance, commandZoomMaxDistance);

        // MenuInputController owns the cursor lock/visibility for every scene overlay.
        MenuInputController.EnsureExistsForMenus();
        InitializeCrosshair();
        Physics.SyncTransforms();
        isGrounded = ProbeGrounded();
        UpdateCamera();
    }

    private void Update()
    {
        // Update the crosshair before any pause/menu early-return so it never remains visible
        // for a frame (or indefinitely while timeScale is zero) after the cursor is released.
        RefreshCrosshairVisibility();
        RefreshCommandModeVisual();

        // Freeze Doll at the exact world position captured when TAB command mode opens.
        // No normal movement/gravity is integrated during this period.
        bool commandModeNow = ServantSystem.IsCommandMode;
        if (commandModeNow && !wasInCommandMode)
        {
            // A mantle coroutine writes Transform.position directly, so cancel it before
            // capturing TAB's exact XYZ lock. Do not leave a delayed coroutine teleporting
            // Doll to a ledge after command mode closes.
            if (isLedgeMantling && ledgeMantleCoroutine != null)
                StopCoroutine(ledgeMantleCoroutine);
            ledgeMantleCoroutine = null;
            isLedgeMantling = false;
            isLedgeHanging = false;
            wasInCommandMode = true;
            commandModeLockedPosition = transform.position;
            verticalVelocity = 0f;
            planarVelocity = Vector3.zero;
            desiredMoveVelocity = Vector3.zero;
        }
        else if (!commandModeNow && wasInCommandMode)
        {
            wasInCommandMode = false;
            verticalVelocity = 0f; // Resume from rest and let gravity act after TAB closes.
            isGrounded = ProbeGrounded();
            isTouchingGround = isGrounded;
        }

        if (PauseManager.IsPaused || GameOverManager.IsGameOver || Time.timeScale <= 0f)
        {
            desiredMoveVelocity = Vector3.zero;
            return;
        }

        if (cameraTransform == null || characterController == null || !characterController.enabled)
            return;

        // Menus stop horizontal input but CharacterController still needs gravity
        // integration so Doll remains grounded and does not float while an overlay is open.
        // Exception: while TAB is active her height stays locked, so gravity must not run.
        if (CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen || CoffinResourceInvestment.IsMenuOpen || WorldMapOverlay.IsOpen)
        {
            desiredMoveVelocity = Vector3.zero;
            if (ServantSystem.IsCommandMode)
                HoldCommandModePosition();
            else
                ApplyCharacterMovement();
            return;
        }

        HandleCamera();
        if (CombatFeedbackManager.IsActorInHitStop(transform))
        {
            desiredMoveVelocity = Vector3.zero;
            return;
        }
        HandleTargetLockInput();
        UpdateLockedTargetFacing();

        // TAB has priority over every traversal state so Doll never moves while issuing orders.
        if (ServantSystem.IsCommandMode)
        {
            HoldCommandModePosition();
            return;
        }

        if (HandleLedgeTraversal())
            return;

        if (hitStunTimer > 0f)
        {
            desiredMoveVelocity = Vector3.zero;
            HandleHitStunMovement();
            HandleTimers();
            ApplyCharacterMovement();
            return;
        }

        HandleJump();
        HandleDiveAttack();
        HandleMovement();
        HandleDash();
        HandleAttack();
        HandleTimers();
        ApplyCharacterMovement();
    }

    /// <summary>
    /// TAB command mode: freezes the complete world position (X/Y/Z), not only height.
    /// Normal character movement, gravity, dash and attack-driven movement are skipped while
    /// command mode is active. Hit-stun time still advances so the Animator cannot remain stuck.
    /// </summary>
    private void HoldCommandModePosition()
    {
        desiredMoveVelocity = Vector3.zero;
        planarVelocity = Vector3.zero;
        verticalVelocity = 0f;
        if (hitStunTimer > 0f)
            hitStunTimer = Mathf.Max(0f, hitStunTimer - Time.deltaTime);

        RestoreCommandModePosition();
    }

    private void RestoreCommandModePosition()
    {
        if (!ServantSystem.IsCommandMode || !wasInCommandMode)
            return;

        // Correct direct Transform/Coroutine movement from other gameplay scripts as well as
        // CharacterController motion. Only sync physics if a displacement actually occurred.
        Vector3 delta = commandModeLockedPosition - transform.position;
        if (delta.sqrMagnitude <= 0.000001f)
            return;

        transform.position = commandModeLockedPosition;
        Physics.SyncTransforms();
    }

    private void ApplyCharacterMovement()
    {
        if (characterController == null || !characterController.enabled || Time.deltaTime <= 0f)
            return;

        float dt = Time.deltaTime;
        bool horizontalControlBlocked = ServantSystem.IsCommandMode || PauseManager.IsPaused ||
            GameOverManager.IsGameOver || CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen || CoffinResourceInvestment.IsMenuOpen || WorldMapOverlay.IsOpen;

        if (horizontalControlBlocked)
            SetPlanarVelocity(Vector3.zero);
        else if (hitStunTimer <= 0f && !isDashing && !isDiving && !isAttacking)
            SmoothPlanarVelocity(desiredMoveVelocity, dt);

        bool hasFacingIntent = desiredMoveVelocity.sqrMagnitude > 0.01f ||
            (lockedEnemy != null && !lockedEnemy.IsDead());
        bool shouldTurnFromMovement = !horizontalControlBlocked && hitStunTimer <= 0f &&
            !isDashing && !isDiving && !isAttacking && hasDesiredFacingRotation && hasFacingIntent;

        if (shouldTurnFromMovement)
        {
            Quaternion current = Quaternion.Euler(0f, controlledYaw, 0f);
            Quaternion target = Quaternion.Euler(0f, desiredFacingRotation.eulerAngles.y, 0f);
            current = Quaternion.Slerp(current, target, Mathf.Max(0f, rotationSpeed) * dt);
            controlledYaw = current.eulerAngles.y;
            transform.rotation = current;
        }

        bool groundedBeforeMove = ProbeGrounded();
        if (groundedBeforeMove && verticalVelocity <= 0f)
        {
            verticalVelocity = -2f;
            jumpsUsed = 0;
            hasAirDash = true;
        }

        verticalVelocity += gravity * dt;
        Vector3 displacementVelocity = planarVelocity + Vector3.up * verticalVelocity;
        CollisionFlags flags = characterController.Move(displacementVelocity * dt);
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        isTouchingGround = (flags & CollisionFlags.Below) != 0 || characterController.isGrounded;
        isGrounded = isTouchingGround;
        if (isTouchingGround && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
            jumpsUsed = 0;
            hasAirDash = true;
        }
    }

    private void CreateCommandModeVisual()
    {
        if (commandModeVisualPrefab == null) return;

        // Instantiate the effect under an inactive wrapper. This prevents ParticleSystems with
        // Play On Awake from appearing for a frame before we hide them outside TAB mode.
        commandModeVisualRoot = new GameObject(commandModeVisualPrefab.name + " (TAB Visual Root)");
        commandModeVisualRoot.transform.SetParent(transform, false);
        commandModeVisualRoot.transform.localPosition = commandModeVisualLocalOffset;
        commandModeVisualRoot.transform.localRotation = Quaternion.identity;
        commandModeVisualRoot.transform.localScale = Vector3.one;
        commandModeVisualRoot.SetActive(false);

        commandModeVisualInstance = Instantiate(commandModeVisualPrefab, commandModeVisualRoot.transform, false);
        commandModeVisualInstance.name = commandModeVisualPrefab.name + " (TAB Visual)";
        commandModeVisualInstance.transform.localPosition = Vector3.zero;
        commandModeVisualInstance.transform.localRotation = Quaternion.identity;
    }

    private void RefreshCommandModeVisual()
    {
        if (commandModeVisualRoot == null) return;
        bool shouldShow = ServantSystem.IsCommandMode &&
                          !PauseManager.IsPaused && !GameOverManager.IsGameOver &&
                          !CathedralMenuUI.IsOpen && !InventoryUI.IsOpen && !BedSleepInteraction.IsMenuOpen &&
                          !CoffinResourceInvestment.IsMenuOpen && !WorldMapOverlay.IsOpen &&
                          !SettingsControlsUI.IsWaitingForRebind && Time.timeScale > 0f;
        if (commandModeVisualRoot.activeSelf != shouldShow)
            commandModeVisualRoot.SetActive(shouldShow);
    }

    private bool ProbeGrounded()
    {
        isTouchingGround = false;
        if (characterController == null || !characterController.enabled)
            return false;

        if (characterController.isGrounded)
        {
            isTouchingGround = true;
            return true;
        }

        // Fallback probe is useful at scene start, before CharacterController.Move has run.
        Bounds bounds = characterController.bounds;
        Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + 0.06f, bounds.center.z);
        float distance = Mathf.Max(0.03f, groundProbeDistance);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, distance + 0.06f, ~0,
            QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null || hitCollider.isTrigger || IsDollOrUnitCollider(hitCollider)) continue;
            if (hits[i].normal.y < 0.45f) continue;
            float footGap = bounds.min.y - hits[i].point.y;
            // A nearby floor is not the same as grounded. The former 0.22 m acceptance
            // returned true while isTouchingGround remained false, which made jumps and
            // Animator grounded/air transitions alternate around the floor.
            if (footGap < -0.1f || footGap > 0.08f) continue;
            isTouchingGround = true;
            return true;
        }
        return false;
    }

    private static bool IsDollOrUnitCollider(Collider col)
    {
        if (col == null) return true;
        Transform hitTransform = col.transform;
        return hitTransform.GetComponentInParent<DollController>() != null ||
               hitTransform.GetComponentInParent<ServantController>() != null ||
               hitTransform.GetComponentInParent<EnemyHealth>() != null ||
               hitTransform.GetComponentInParent<CorruptibleObject>() != null ||
               hitTransform.GetComponentInParent<LootPickup>() != null ||
               hitTransform.GetComponentInParent<MaterialLootPickup>() != null ||
               hitTransform.GetComponentInParent<CathedralCore>() != null;
    }

    private void SetPlanarVelocity(Vector3 newPlanarVelocity)
    {
        planarVelocity = new Vector3(newPlanarVelocity.x, 0f, newPlanarVelocity.z);
    }

    private void SmoothPlanarVelocity(Vector3 targetVelocity, float deltaTime)
    {
        targetVelocity.y = 0f;
        Vector3 currentVelocity = planarVelocity;
        float acceleration = targetVelocity.sqrMagnitude <= 0.0001f
            ? movementBraking : movementAcceleration;

        // Give explicit direction reversals a responsive turn-in without snapping velocity.
        if (targetVelocity.sqrMagnitude > 0.0001f && currentVelocity.sqrMagnitude > 0.25f &&
            Vector3.Dot(currentVelocity.normalized, targetVelocity.normalized) < 0.2f)
            acceleration = movementTurnAcceleration;

        float maxDelta = Mathf.Max(0.1f, acceleration) * Mathf.Max(0f, deltaTime);
        SetPlanarVelocity(Vector3.MoveTowards(currentVelocity, targetVelocity, maxDelta));
    }

    private void LateUpdate()
    {
        RefreshCrosshairVisibility();
        UpdateFootstepAudio();
        if (ServantSystem.IsCommandMode && wasInCommandMode)
            RestoreCommandModePosition();

        if (animatorBridge != null)
        {
            bool groundedForAnimator = isGrounded && !isDiving;
            animatorBridge.Refresh(moveSpeed, groundedForAnimator, isDashing, isAttacking,
                isSpecialAttacking, isDiving, isAttacking && !isSpecialAttacking ? comboStep : 0,
                hitStunTimer > 0f, verticalVelocity);
        }

        // Update the follow camera after CharacterController movement to reduce visible jitter.
        if (cameraTransform != null && !PauseManager.IsPaused && !GameOverManager.IsGameOver && Time.timeScale > 0f)
            UpdateCamera();
    }

    private void InitializeCrosshair()
    {
        if (crosshairPrefab == null) return;

        if (crosshairCanvas == null)
        {
            runtimeCrosshairCanvasObject = new GameObject(
                "Doll Crosshair Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            crosshairCanvas = runtimeCrosshairCanvasObject.GetComponent<Canvas>();
            crosshairCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            crosshairCanvas.overrideSorting = true;
            crosshairCanvas.sortingOrder = crosshairSortingOrder;
            CanvasScaler scaler = runtimeCrosshairCanvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }
        else if (crosshairCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            Debug.LogWarning("DollController : Crosshair Canvas devrait être en Screen Space - Overlay. Un crosshair dans un Canvas World Space peut ne pas rester centré à l'écran.", this);
        }

        crosshairInstance = Instantiate(crosshairPrefab, crosshairCanvas.transform, false);
        crosshairInstance.name = crosshairPrefab.name + " (Crosshair Runtime)";
        RectTransform rect = crosshairInstance.GetComponent<RectTransform>();
        if (rect == null)
        {
            Debug.LogError("DollController : Crosshair Prefab doit être un élément UI avec RectTransform.", crosshairPrefab);
            Destroy(crosshairInstance);
            crosshairInstance = null;
            return;
        }
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;

        crosshairCanvasGroup = crosshairInstance.GetComponent<CanvasGroup>();
        if (crosshairCanvasGroup == null) crosshairCanvasGroup = crosshairInstance.AddComponent<CanvasGroup>();
        crosshairCanvasGroup.alpha = 0f;
        crosshairCanvasGroup.interactable = false;
        crosshairCanvasGroup.blocksRaycasts = false;
        Graphic[] graphics = crosshairInstance.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
            if (graphics[i] != null) graphics[i].raycastTarget = false;
    }

    private void RefreshCrosshairVisibility()
    {
        if (crosshairInstance == null || crosshairCanvasGroup == null) return;
        // Cursor policy is centralised in MenuInputController. During gameplay it locks/hides
        // the system cursor; all overlays and TAB command mode release it.
        bool visible = !MenuInputController.IsGameplayOverlayOpen &&
                       Time.timeScale > 0f && Cursor.lockState == CursorLockMode.Locked && !Cursor.visible;
        crosshairCanvasGroup.alpha = visible ? 1f : 0f;
    }

    private void OnDestroy()
    {
        ClearLockedTarget();
        if (crosshairInstance != null && (runtimeCrosshairCanvasObject == null || crosshairInstance.transform.parent != runtimeCrosshairCanvasObject.transform))
            Destroy(crosshairInstance);
        if (runtimeCrosshairCanvasObject != null) Destroy(runtimeCrosshairCanvasObject);
    }

    private void HandleCamera()
    {

        if (Mouse.current == null)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        // The scroll wheel only changes the follow-camera distance during TAB command mode.
        if (ServantSystem.IsCommandMode)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                float steps = Mathf.Abs(scroll) > 10f ? scroll / 120f : scroll;
                cameraDistance = Mathf.Clamp(
                    cameraDistance - steps * commandZoomSpeed,
                    Mathf.Max(1f, commandZoomMinDistance),
                    Mathf.Max(commandZoomMinDistance + 0.5f, commandZoomMaxDistance));
            }
        }

        cameraYaw += mouseDelta.x * mouseSensitivity;
        cameraPitch -= mouseDelta.y * mouseSensitivity;

        ApplyVerticalCameraLimit();

        // Rotate immediately for this frame's movement input. The smoothed focus point is
        // advanced in LateUpdate only, after the CharacterController has moved.
        UpdateCamera(false);
    }

    private void ApplyVerticalCameraLimit()
    {
        if (!limitVerticalCameraRotation)
            return;

        float safeMin = Mathf.Min(minPitch, maxPitch);
        float safeMax = Mathf.Max(minPitch, maxPitch);
        cameraPitch = Mathf.Clamp(cameraPitch, safeMin, safeMax);
    }

    private void UpdateCamera(bool advanceFollow = true)
    {
        if (cameraTransform == null)
            return;

        Quaternion rotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        Vector3 planarMotion = new Vector3(planarVelocity.x, 0f, planarVelocity.z);
        Vector3 desiredLookAhead = Vector3.zero;
        if (cameraLookAheadDistance > 0f && planarMotion.sqrMagnitude > 0.04f)
        {
            float speedFactor = Mathf.Clamp01(planarMotion.magnitude / Mathf.Max(0.1f, moveSpeed));
            desiredLookAhead = planarMotion.normalized * cameraLookAheadDistance * speedFactor;
        }

        if (advanceFollow || !hasSmoothedCameraTarget)
        {
            float smoothDeltaTime = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            float targetCombatBlend = adaptCameraForLockedTarget && lockedEnemy != null && !lockedEnemy.IsDead() ? 1f : 0f;
            cameraCombatBlend = Mathf.MoveTowards(cameraCombatBlend, targetCombatBlend,
                Mathf.Max(0f, cameraContextBlendSpeed) * smoothDeltaTime);
            Vector3 desiredTarget = transform.position + Vector3.up * cameraHeight + cameraFocusOffset;
            if (cameraCombatBlend > 0.001f && lockedEnemy != null && !lockedEnemy.IsDead())
            {
                Vector3 towardTarget = lockedEnemy.transform.position - transform.position;
                towardTarget.y *= 0.25f; // Only a gentle height adjustment; avoid looking steeply up/down.
                if (towardTarget.sqrMagnitude > 0.001f)
                    desiredTarget += Vector3.ClampMagnitude(towardTarget.normalized * lockedTargetFocusShift, lockedTargetFocusShift) * cameraCombatBlend;
            }
            if (cameraLookAheadSmoothTime <= 0.0001f)
                smoothedCameraLookAhead = desiredLookAhead;
            else
                smoothedCameraLookAhead = Vector3.SmoothDamp(
                    smoothedCameraLookAhead, desiredLookAhead, ref cameraLookAheadSmoothVelocity,
                    cameraLookAheadSmoothTime, Mathf.Infinity, smoothDeltaTime);

            desiredTarget += smoothedCameraLookAhead;
            if (!hasSmoothedCameraTarget)
            {
                smoothedCameraTarget = desiredTarget;
                cameraTargetSmoothVelocity = Vector3.zero;
                hasSmoothedCameraTarget = true;
            }
            else if (cameraFollowSmoothTime <= 0.0001f)
            {
                smoothedCameraTarget = desiredTarget;
                cameraTargetSmoothVelocity = Vector3.zero;
            }
            else
            {
                smoothedCameraTarget = Vector3.SmoothDamp(
                    smoothedCameraTarget, desiredTarget, ref cameraTargetSmoothVelocity,
                    cameraFollowSmoothTime, Mathf.Infinity, smoothDeltaTime);
            }
        }

        Vector3 target = hasSmoothedCameraTarget ? smoothedCameraTarget :
            (transform.position + Vector3.up * cameraHeight + cameraFocusOffset);
        float contextualDistance = cameraDistance + (adaptCameraForLockedTarget ? lockedTargetCameraDistanceBonus * cameraCombatBlend : 0f);
        Vector3 desiredOffset = rotation * new Vector3(0f, 0f, -contextualDistance);
        float desiredDistance = desiredOffset.magnitude;
        float resolvedDistance = desiredDistance;

        if (preventCameraClipping && desiredDistance > 0.01f)
        {
            Vector3 castDirection = desiredOffset / desiredDistance;
            int hitCount = Physics.SphereCastNonAlloc(
                target,
                Mathf.Max(0.01f, cameraCollisionRadius),
                castDirection,
                cameraCollisionHits,
                desiredDistance,
                cameraCollisionMask,
                QueryTriggerInteraction.Ignore);

            float nearestDistance = desiredDistance;
            bool foundObstacle = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = cameraCollisionHits[i];
                if (hit.collider == null || IsCameraSelfCollider(hit.collider))
                    continue;

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    foundObstacle = true;
                }
            }

            if (foundObstacle)
                resolvedDistance = Mathf.Max(0.05f, nearestDistance - cameraCollisionPadding);

            if (!hasResolvedCameraDistance)
            {
                currentCameraDistance = resolvedDistance;
                hasResolvedCameraDistance = true;
            }
            else if (resolvedDistance < currentCameraDistance)
            {
                // Move toward the player immediately when an obstacle blocks the camera.
                currentCameraDistance = resolvedDistance;
            }
            else
            {
                // Ease back to the requested distance after the obstacle is no longer in the way.
                currentCameraDistance = Mathf.MoveTowards(
                    currentCameraDistance,
                    resolvedDistance,
                    cameraCollisionReturnSpeed * Time.unscaledDeltaTime);
            }

            resolvedDistance = Mathf.Clamp(currentCameraDistance, 0.05f, Mathf.Max(0.05f, desiredDistance));
        }
        else
        {
            currentCameraDistance = desiredDistance;
            hasResolvedCameraDistance = true;
        }

        Vector3 finalOffset = rotation * new Vector3(0f, 0f, -resolvedDistance);
        cameraTransform.position = target + finalOffset + rotation * GetCombatCameraShakeOffset();
        cameraTransform.LookAt(target);
    }

    public void ApplyCombatCameraShake(bool heavyHit, bool critical)
    {
        if (cameraTransform == null) return;
        float now = Time.realtimeSinceStartup;
        float strength = heavyHit ? heavyHitCameraShake : lightHitCameraShake;
        if (critical) strength += criticalHitCameraShakeBonus;
        combatCameraShakeStrength = Mathf.Max(combatCameraShakeStrength, strength);
        combatCameraShakeStartRealtime = now;
        combatCameraShakeEndRealtime = now + Mathf.Max(0.01f, combatCameraShakeDuration);
        combatCameraShakeSeed = new Vector2(Random.value * 100f, Random.value * 100f);
    }

    private Vector3 GetCombatCameraShakeOffset()
    {
        float now = Time.realtimeSinceStartup;
        if (combatCameraShakeStrength <= 0f || now >= combatCameraShakeEndRealtime)
        {
            combatCameraShakeStrength = 0f;
            return Vector3.zero;
        }

        float duration = Mathf.Max(0.01f, combatCameraShakeEndRealtime - combatCameraShakeStartRealtime);
        float normalized = Mathf.Clamp01((now - combatCameraShakeStartRealtime) / duration);
        float envelope = Mathf.Sin(normalized * Mathf.PI);
        float sample = now * 32f;
        float x = (Mathf.PerlinNoise(combatCameraShakeSeed.x, sample) - 0.5f) * 2f;
        float y = (Mathf.PerlinNoise(combatCameraShakeSeed.y, sample) - 0.5f) * 2f;
        return new Vector3(x, y, 0f) * combatCameraShakeStrength * envelope;
    }

    private bool IsCameraSelfCollider(Collider candidate)
    {
        if (candidate == null)
            return true;

        Transform candidateTransform = candidate.transform;
        if (candidateTransform == transform || candidateTransform.IsChildOf(transform))
            return true;

        return cameraTransform != null &&
               (candidateTransform == cameraTransform || candidateTransform.IsChildOf(cameraTransform));
    }

    private void HandleMovement()
    {
        desiredMoveVelocity = Vector3.zero;
        if (isDashing || isDiving || isAttacking || Keyboard.current == null)
            return;

        float horizontal = 0f;
        float vertical = 0f;

        // Physical AZERTY ZQSD keys.
        if (GameInputBindings.IsPressed(GameplayAction.MoveForward)) vertical += 1f;
        if (GameInputBindings.IsPressed(GameplayAction.MoveBackward)) vertical -= 1f;
        if (GameInputBindings.IsPressed(GameplayAction.MoveLeft)) horizontal -= 1f;
        if (GameInputBindings.IsPressed(GameplayAction.MoveRight)) horizontal += 1f;

        Vector3 input = Vector3.ClampMagnitude(new Vector3(horizontal, 0f, vertical), 1f);
        if (input.sqrMagnitude < 0.01f)
            return;

        Vector3 forward = cameraTransform.forward;
        Vector3 right = cameraTransform.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 direction = (forward * input.z + right * input.x).normalized;
        desiredMoveVelocity = direction * moveSpeed * CombatStatusController.GetMovementSpeedMultiplier(transform);

        desiredFacingRotation = Quaternion.LookRotation(direction);
        hasDesiredFacingRotation = true;
    }

    private void HandleJump()
    {
        if (isDiving || isLedgeHanging || isLedgeMantling || Keyboard.current == null ||
            !GameInputBindings.WasPressedThisFrame(GameplayAction.Jump))
            return;

        if (isGrounded)
        {
            jumpsUsed = 0;
            hasAirDash = true;
        }

        if (jumpsUsed < maxJumps)
        {
            verticalVelocity = jumpForce;
            isGrounded = false;
            jumpsUsed++;
            if (animatorBridge != null) animatorBridge.SetTrigger("Jump");
        }
    }

    private void HandleDash()
    {
        if (Keyboard.current == null ||
            !GameInputBindings.WasPressedThisFrame(GameplayAction.Dash) ||
            isDashing ||
            isDiving ||
            isAttacking ||
            dashCooldownTimer > 0f)
            return;

        if (isGrounded)
        {
            StartCoroutine(DashCoroutine());
        }
        else if (hasAirDash)
        {
            hasAirDash = false;
            StartCoroutine(DashCoroutine());
        }
    }

    private void HandleDiveAttack()
    {
        if (Keyboard.current == null ||
            !GameInputBindings.WasPressedThisFrame(GameplayAction.DiveAttack) ||
            characterController == null || !characterController.enabled ||
            isDiving ||
            isDashing ||
            isAttacking ||
            CombatStatusController.PreventsAttacksFor(transform) ||
            hitStunTimer > 0f ||
            diveCooldownTimer > 0f)
            return;

        diveCooldownTimer = diveCooldown;
        if (isGrounded)
            StartCoroutine(GroundVAttackCoroutine());
        else
            StartCoroutine(DiveAttackCoroutine());
    }

    private IEnumerator GroundVAttackCoroutine()
    {
        isAttacking = true;
        isSpecialAttacking = true;
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(groundSpecialCombatProfile);
        if (animatorBridge != null) animatorBridge.SetTrigger("SpecialAttack");
        hasHitThisAttack = false;
        desiredMoveVelocity = Vector3.zero;
        SetPlanarVelocity(Vector3.zero);

        float startup = 0f;
        while (startup < groundVStartup)
        {
            if (PauseManager.IsPaused || Time.timeScale <= 0f)
            {
                yield return null;
                continue;
            }
            startup += Time.deltaTime;
            yield return null;
        }

        ApplyGroundVImpact();

        float recovery = 0f;
        while (recovery < groundVRecovery)
        {
            if (PauseManager.IsPaused || Time.timeScale <= 0f)
            {
                yield return null;
                continue;
            }
            recovery += Time.deltaTime;
            yield return null;
        }

        isAttacking = false;
        isSpecialAttacking = false;
        hasHitThisAttack = false;
        activeAttackProfile = null;
        attackCooldownTimer = Mathf.Max(attackCooldownTimer, groundVRecovery);
    }

    private void ApplyGroundVImpact()
    {
        Vector3 impactCenter = transform.position + Vector3.up * diveImpactHitboxHeight + transform.forward * groundVForwardOffset;
        AttackHitboxVisualizer.ShowDiveImpact(impactCenter, groundVImpactRadius, 0.2f);

        int mask = enemyLayer.value == 0 ? Physics.DefaultRaycastLayers : enemyLayer.value;
        Collider[] hits = Physics.OverlapSphere(impactCenter, groundVImpactRadius, mask, QueryTriggerInteraction.Collide);
        HashSet<EnemyHealth> affected = new HashSet<EnemyHealth>();
        float damageBonus = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetDollDamageBonus() : 0f;
        float damage = Mathf.Max(0f, groundVImpactDamage + damageBonus);

        foreach (Collider hit in hits)
        {
            EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
            if (enemy == null || enemy.IsDead() || !affected.Add(enemy)) continue;

            Vector3 fromDoll = enemy.transform.position - transform.position;
            fromDoll.y = 0f;
            if (fromDoll.sqrMagnitude > 0.01f && Vector3.Dot(transform.forward, fromDoll.normalized) < 0.05f)
                continue;
            // The sphere already tests the real 3D hit volume. Compare collider feet, not prefab pivots,
            // so character models with offset roots can still be hit on the same floor.
            if (CombatVerticalUtility.FootHeightDifference(enemy.transform, transform) > groundVVerticalTolerance)
                continue;

            Vector3 launchDirection = fromDoll.sqrMagnitude > 0.01f ? fromDoll.normalized : transform.forward;
            float healthBefore = enemy.GetCurrentHealth();
            enemy.TakeDamage(damage, launchDirection, false, activeAttackProfile, transform);
            HealFromDamage(Mathf.Min(healthBefore, damage));
            enemy.ApplyDiveImpactKnockback(launchDirection, groundVHorizontalKnockback, groundVVerticalKnockback,
                Mathf.Max(0.1f, groundVStunDuration), activeAttackProfile);
        }
    }

    private void HealFromDamage(float actualDamage)
    {
        if (actualDamage <= 0f || lifeStealPercent <= 0f) return;
        DollHealth health = GetComponent<DollHealth>();
        if (health != null) health.Heal(actualDamage * lifeStealPercent);
    }

    private IEnumerator DiveAttackCoroutine()
    {
        isDiving = true;
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(diveCombatProfile);
        if (animatorBridge != null) animatorBridge.SetTrigger("DiveAttack");
        desiredMoveVelocity = Vector3.zero;

        Vector3 horizontalDirection = transform.forward;
        horizontalDirection.y = 0f;
        if (horizontalDirection.sqrMagnitude < 0.001f)
            horizontalDirection = Vector3.forward;
        horizontalDirection.Normalize();

        SetPlanarVelocity(horizontalDirection * diveHorizontalSpeed);
        verticalVelocity = -diveVerticalSpeed;
        isGrounded = false;
        isTouchingGround = false;

        float elapsed = 0f;
        bool landed = false;
        while (elapsed < diveMaxDuration)
        {
            if (GameOverManager.IsGameOver)
            {
                isDiving = false;
                activeAttackProfile = null;
                yield break;
            }

            if (PauseManager.IsPaused || Time.timeScale <= 0f)
            {
                yield return null;
                continue;
            }

            if (MenuInputController.ShouldBlockPlayerControls || ServantSystem.IsCommandMode)
            {
                SetPlanarVelocity(Vector3.zero);
                isDiving = false;
                activeAttackProfile = null;
                yield break;
            }

            elapsed += Time.deltaTime;
            if (isTouchingGround && verticalVelocity <= 0.15f)
            {
                landed = true;
                break;
            }
            yield return null;
        }

        if (landed)
        {
            verticalVelocity = 0f;
            SetPlanarVelocity(Vector3.zero);
            ApplyDiveImpact();

            float recoveryElapsed = 0f;
            while (recoveryElapsed < diveLandingRecovery)
            {
                if (PauseManager.IsPaused || Time.timeScale <= 0f)
                {
                    yield return null;
                    continue;
                }
                SetPlanarVelocity(Vector3.zero);
                recoveryElapsed += Time.deltaTime;
                yield return null;
            }
        }
        // On timeout the CharacterController continues to integrate gravity and returns naturally to the floor.
        isDiving = false;
        if (!isAttacking) activeAttackProfile = null;
    }

    private void ApplyDiveImpact()
    {
        Vector3 impactCenter = transform.position + Vector3.up * diveImpactHitboxHeight;
        AttackHitboxVisualizer.ShowDiveImpact(impactCenter, diveImpactRadius, 0.22f);

        int mask = enemyLayer.value == 0 ? Physics.DefaultRaycastLayers : enemyLayer.value;
        Collider[] hits = Physics.OverlapSphere(
            impactCenter,
            diveImpactRadius,
            mask,
            QueryTriggerInteraction.Collide
        );

        HashSet<EnemyHealth> affectedEnemies = new HashSet<EnemyHealth>();
        float damageBonus = UpgradeManager.Instance != null
            ? UpgradeManager.Instance.GetDollDamageBonus()
            : 0f;
        float finalDamage = Mathf.Max(0f, diveImpactDamage + damageBonus);

        foreach (Collider hit in hits)
        {
            EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !affectedEnemies.Add(enemy))
                continue;

            Vector3 direction = enemy.transform.position - transform.position;
            direction.y = 0f;
            float distance = direction.magnitude;

            // A broad 180-degree area in front of the Doll, not behind her.
            if (distance > diveImpactRadius)
                continue;
            if (distance > 0.15f && Vector3.Dot(transform.forward, direction.normalized) < 0f)
                continue;

            if (CombatVerticalUtility.FootHeightDifference(enemy.transform, transform) > diveImpactVerticalTolerance)
                continue;

            if (direction.sqrMagnitude < 0.01f)
                direction = transform.forward;
            else
                direction.Normalize();

            float healthBefore = enemy.GetCurrentHealth();
            enemy.TakeDamage(finalDamage, direction, false, activeAttackProfile, transform);
            HealFromDamage(Mathf.Min(healthBefore, finalDamage));
            enemy.ApplyDiveImpactKnockback(
                direction,
                diveHorizontalKnockback,
                diveVerticalKnockback,
                diveStunDuration,
                activeAttackProfile
            );
        }
    }

    private IEnumerator DashCoroutine()
    {
        isDashing = true;
        dashStartedAt = Time.time;
        perfectDodgeFeedbackPlayed = false;
        PlayGameplaySound(dashSound, combatSoundVolume);
        // While the Animator graph is still in compatibility mode, this fires its legacy
        // Dash Trigger. In compact mode the bridge ignores it and IsDashing drives the state.
        if (animatorBridge != null) animatorBridge.SetTrigger("Dash");
        desiredMoveVelocity = Vector3.zero;
        dashCooldownTimer = dashCooldown;

        Vector3 direction = transform.forward;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) direction = Vector3.forward;
        direction.Normalize();
        float elapsed = 0f;
        float safeDuration = Mathf.Max(dashDuration, 0.01f);
        Vector3 dashVelocity = direction * (dashDistance / safeDuration);

        while (elapsed < dashDuration)
        {
            if (PauseManager.IsPaused || Time.timeScale <= 0f || CathedralMenuUI.IsOpen ||
                InventoryUI.IsOpen || ServantSystem.IsCommandMode || CoffinResourceInvestment.IsMenuOpen)
            {
                SetPlanarVelocity(Vector3.zero);
                yield return null;
                continue;
            }

            SetPlanarVelocity(dashVelocity);
            elapsed += Time.deltaTime;
            yield return null;
        }

        SetPlanarVelocity(Vector3.zero);
        isDashing = false;
    }

    private void HandleAttack()
    {
        if (Mouse.current == null ||
            !Mouse.current.leftButton.wasPressedThisFrame ||
            isDashing ||
            isDiving ||
            isAttacking ||
            CombatStatusController.PreventsAttacksFor(transform) ||
            attackCooldownTimer > 0f)
            return;

        if (comboTimer <= 0f)
            comboStep = 0;

        comboStep++;

        if (comboStep > 3)
            comboStep = 1;

        comboTimer = comboWindow;
        if (lockedEnemy != null && !lockedEnemy.IsDead()) FaceLockedTargetImmediately();
        PlayGameplaySound(comboStep == 3 ? heavyAttackSound : lightAttackSound, combatSoundVolume);

        StartCoroutine(AttackCoroutine(comboStep));
    }

    private IEnumerator AttackCoroutine(int attackNumber)
    {
        isAttacking = true;
        activeAttackProfile = CombatFeedbackManager.ResolveAttackProfile(GetCombatProfileForAttack(attackNumber));
        if (animatorBridge != null)
        {
            animatorBridge.SetInteger("AttackIndex", attackNumber);
            animatorBridge.SetTrigger("Attack");
        }
        hasHitThisAttack = false;
        desiredMoveVelocity = Vector3.zero;

        float movement = 0f;
        float duration = 0f;
        float cooldown = 0f;
        float damage = 0f;
        float range = 0f;

        float damageBonus = 0f;

        if (UpgradeManager.Instance != null)
            damageBonus = UpgradeManager.Instance.GetDollDamageBonus();

        switch (attackNumber)
        {
            case 1:
                movement = attack1Move;
                duration = attack1Duration;
                cooldown = attack1Cooldown;
                damage = attack1Damage;
                range = attack1Range;
                break;

            case 2:
                movement = attack2Move;
                duration = attack2Duration;
                cooldown = attack2Cooldown;
                damage = attack2Damage;
                range = attack2Range;
                break;

            case 3:
                movement = attack3Move;
                duration = attack3Duration;
                cooldown = attack3Cooldown;
                damage = attack3Damage;
                range = attack3Range;
                break;
        }

        damage += damageBonus;

        Vector3 direction = transform.forward;
        float elapsed = 0f;
        duration = Mathf.Max(duration, 0.01f);

        while (elapsed < duration)
        {
            if (CathedralMenuUI.IsOpen || InventoryUI.IsOpen || ServantSystem.IsCommandMode || CoffinResourceInvestment.IsMenuOpen)
            {
                SetPlanarVelocity(Vector3.zero);
                yield return null;
                continue;
            }

            SetPlanarVelocity(direction * (movement / duration));

            if (!hasHitThisAttack)
                CheckAttackHit(damage, range);

            elapsed += Time.deltaTime;
            yield return null;
        }

        isAttacking = false;
        activeAttackProfile = null;
        attackCooldownTimer = cooldown;

        if (attackNumber == 3)
        {
            comboStep = 0;
            comboTimer = 0f;
        }
    }

    private void CheckAttackHit(float damage, float range)
    {
        Vector3 attackCenter =
            transform.position +
            Vector3.up * attackHeight +
            transform.forward * range;

        AttackHitboxVisualizer.ShowDollHitbox(
            attackCenter,
            attackRadius,
            hitboxVisualDuration
        );

        // A missing LayerMask previously made the normal combo's query use mask 0 (Nothing),
        // even though the special attacks had a fallback. Keep attacks usable with an unassigned mask.
        int attackMask = enemyLayer.value == 0 ? Physics.DefaultRaycastLayers : enemyLayer.value;
        Collider[] hits = Physics.OverlapSphere(
            attackCenter, attackRadius, attackMask, QueryTriggerInteraction.Collide
        );

        foreach (Collider hit in hits)
        {
            EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();

            if (enemy == null)
                continue;
            if (CombatVerticalUtility.FootHeightDifference(enemy.transform, transform) >
                Mathf.Min(meleeHitVerticalTolerance, strictGroundCombatVerticalTolerance))
                continue;

            Vector3 hitDirection = enemy.transform.position - transform.position;
            hitDirection.y = 0f;

            if (hitDirection.sqrMagnitude < 0.01f)
                hitDirection = transform.forward;

            float healthBefore = enemy.GetCurrentHealth();
            enemy.TakeDamage(damage, hitDirection.normalized, true, activeAttackProfile, transform);
            HealFromDamage(Mathf.Min(healthBefore, damage));
            AttackHitboxVisualizer.ShowSuccessfulHit(attackCenter, attackRadius, 0.08f);
            hasHitThisAttack = true;
            break;
        }
    }

    public void CancelAttackForStatus()
    {
        if (!isAttacking && !isSpecialAttacking && !isDiving) return;
        StopAllCoroutines();
        isAttacking = false;
        isDiving = false;
        isSpecialAttacking = false;
        hasHitThisAttack = false;
        activeAttackProfile = null;
        desiredMoveVelocity = Vector3.zero;
        SetPlanarVelocity(Vector3.zero);
    }

    private CombatAttackProfile GetCombatProfileForAttack(int attackNumber)
    {
        switch (attackNumber)
        {
            case 1: return attack1CombatProfile;
            case 2: return attack2CombatProfile;
            case 3: return attack3CombatProfile;
            default: return null;
        }
    }

    /// <summary>Checks interruption priority before applying a hit reaction.</summary>
    public bool TryApplyCombatHitReaction(Vector3 pushDirection, CombatAttackProfile incomingProfile)
    {
        bool executingProfiledMove = activeAttackProfile != null && (isAttacking || isDiving || isSpecialAttacking);
        if (executingProfiledMove && !CombatFeedbackManager.ShouldInterrupt(activeAttackProfile, incomingProfile))
            return false;

        float stun = CombatFeedbackManager.GetEffectiveHitStunDuration(incomingProfile, hitStunDuration);
        ApplyHitReaction(pushDirection, -1f, -1f, stun);
        return true;
    }

    /// <summary>Applies knockback through CharacterController movement and manual gravity.</summary>
    public void ApplyHitReaction(Vector3 pushDirection, float horizontalForce = -1f, float upwardForce = -1f, float stunDuration = -1f)
    {
        if (characterController == null || !characterController.enabled || GameOverManager.IsGameOver)
            return;

        pushDirection.y = 0f;
        if (pushDirection.sqrMagnitude < 0.001f)
            pushDirection = -transform.forward;
        pushDirection.Normalize();

        float horizontal = horizontalForce >= 0f ? horizontalForce : hitKnockbackForce;
        float upward = upwardForce >= 0f ? upwardForce : hitKnockbackUpwardForce;
        float stun = stunDuration >= 0f ? stunDuration : hitStunDuration;

        // TAB keeps Doll frozen in place: show the stun but apply no knockback,
        // otherwise she would be launched (or fall) the moment TAB closes.
        if (ServantSystem.IsCommandMode)
        {
            hitStunTimer = Mathf.Max(hitStunTimer, stun);
            return;
        }

        StopAllCoroutines();
        isAttacking = false;
        isDashing = false;
        isDiving = false;
        isSpecialAttacking = false;
        hasHitThisAttack = false;
        activeAttackProfile = null;
        desiredMoveVelocity = Vector3.zero;
        SetPlanarVelocity(pushDirection * horizontal);
        verticalVelocity = upward;
        hitStunTimer = Mathf.Max(hitStunTimer, stun);
    }

    private void HandleHitStunMovement()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || characterController == null || !characterController.enabled) return;

        planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.zero, hitKnockbackFriction * dt);
        hitStunTimer = Mathf.Max(0f, hitStunTimer - dt);
    }

    private void HandleTimers()
    {
        if (dashCooldownTimer > 0f)
            dashCooldownTimer -= Time.deltaTime;

        if (attackCooldownTimer > 0f)
            attackCooldownTimer -= Time.deltaTime;

        if (diveCooldownTimer > 0f)
            diveCooldownTimer -= Time.deltaTime;

        if (comboTimer > 0f)
            comboTimer -= Time.deltaTime;
    }

    private void OnDrawGizmosSelected()
    {
        // Green = the actual CharacterController capsule bounds; cyan = rendered character
        // bounds. If the mesh feet and green lower edge differ, adjust the mesh child local Y
        // or the CharacterController Inspector values, rather than snapping the art in code.
        CharacterController controller = GetComponent<CharacterController>();
        if (controller != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(controller.bounds.center, controller.bounds.size);
        }
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Bounds visualBounds = default;
        bool hasVisualBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || renderer is ParticleSystemRenderer) continue;
            if (!hasVisualBounds) { visualBounds = renderer.bounds; hasVisualBounds = true; }
            else visualBounds.Encapsulate(renderer.bounds);
        }
        if (hasVisualBounds)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(visualBounds.center, visualBounds.size);
        }

        Gizmos.color = Color.red;
        Vector3 center = transform.position + Vector3.up * attackHeight + transform.forward * attack3Range;
        Gizmos.DrawWireSphere(center, attackRadius);
    }

    /// <summary>Call after a saved transform is restored so the yaw lock uses the restored heading.</summary>
    public void SyncFacingYawFromCurrentRotation()
    {
        controlledYaw = transform.eulerAngles.y;
        transform.rotation = Quaternion.Euler(0f, controlledYaw, 0f);
    }

    public void WriteCameraToSave(SaveData data)
    {
        if (data == null) return;
        data.hasCameraView = true;
        data.cameraYaw = cameraYaw;
        data.cameraPitch = cameraPitch;
    }

    /// <summary>Returns true when direct damage should be ignored by the current dodge i-frame window.</summary>
    public bool TryAvoidIncomingDamage()
    {
        if (!isDashing) return false;
        float elapsed = Mathf.Max(0f, Time.time - dashStartedAt);
        if (elapsed > Mathf.Max(0f, dodgeInvulnerabilityDuration)) return false;

        if (elapsed <= Mathf.Min(perfectDodgeWindow, dodgeInvulnerabilityDuration) && !perfectDodgeFeedbackPlayed)
        {
            perfectDodgeFeedbackPlayed = true;
            CombatFeedbackReceiver receiver = GetComponent<CombatFeedbackReceiver>();
            if (receiver == null) receiver = gameObject.AddComponent<CombatFeedbackReceiver>();
            receiver.PlayHealingFlash(perfectDodgeFeedbackColor, 0.16f);
            if (perfectDodgeVfxPrefab != null)
            {
                GameObject vfx = Instantiate(perfectDodgeVfxPrefab, transform.position + Vector3.up, Quaternion.identity);
                Destroy(vfx, 2f);
            }
            PlayGameplaySound(perfectDodgeSound, combatSoundVolume);
        }
        return true;
    }

    public bool IsDamageInvulnerable => isDashing && Time.time - dashStartedAt <= Mathf.Max(0f, dodgeInvulnerabilityDuration);
    public bool IsPerfectDodgeWindow => isDashing && Time.time - dashStartedAt <= Mathf.Min(perfectDodgeWindow, dodgeInvulnerabilityDuration);
    public Transform LockedTarget => lockedEnemy != null && !lockedEnemy.IsDead() ? lockedEnemy.transform : null;
    public bool IsLedgeHanging => isLedgeHanging;
    public bool IsLedgeMantling => isLedgeMantling;

    private void HandleTargetLockInput()
    {
        if (lockedEnemy != null && (lockedEnemy.IsDead() ||
            (lockedEnemy.transform.position - transform.position).sqrMagnitude > targetLockMaximumDistance * targetLockMaximumDistance))
            ClearLockedTarget();

        if (!enableOptionalTargetLock || Mouse.current == null || MenuInputController.IsGameplayOverlayOpen || ServantSystem.IsCommandMode)
            return;
        if (Cursor.lockState != CursorLockMode.Locked || !Mouse.current.middleButton.wasPressedThisFrame)
            return;

        if (lockedEnemy != null)
        {
            ClearLockedTarget();
            return;
        }

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        EnemyHealth best = null;
        float bestSqr = targetLockMaximumDistance * targetLockMaximumDistance;
        int mask = targetLockLayerMask.value;
        for (int i = 0; i < enemies.Length; i++)
        {
            EnemyHealth candidate = enemies[i];
            if (candidate == null || candidate.IsDead()) continue;
            if (mask != 0 && (mask & (1 << candidate.gameObject.layer)) == 0) continue;
            Vector3 delta = candidate.transform.position - transform.position;
            float sqr = delta.sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = candidate; }
        }

        if (best == null) return;
        lockedEnemy = best;
        if (targetLockVisualPrefab != null)
        {
            targetLockVisualInstance = Instantiate(targetLockVisualPrefab, best.transform);
            targetLockVisualInstance.name = targetLockVisualPrefab.name + " (Target Lock)";
            targetLockVisualInstance.transform.localPosition = targetLockVisualLocalOffset;
            targetLockVisualInstance.transform.localRotation = Quaternion.identity;
        }
        FaceLockedTargetImmediately();
    }

    private void UpdateLockedTargetFacing()
    {
        if (lockedEnemy == null || lockedEnemy.IsDead() || isDashing || isDiving || isAttacking || isLedgeHanging || isLedgeMantling)
            return;
        Vector3 direction = lockedEnemy.transform.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        desiredFacingRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        hasDesiredFacingRotation = true;
    }

    private void FaceLockedTargetImmediately()
    {
        if (lockedEnemy == null || lockedEnemy.IsDead()) return;
        Vector3 direction = lockedEnemy.transform.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        Quaternion facing = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = facing;
        controlledYaw = facing.eulerAngles.y;
        desiredFacingRotation = facing;
        hasDesiredFacingRotation = true;
    }

    private void ClearLockedTarget()
    {
        lockedEnemy = null;
        if (targetLockVisualInstance != null) Destroy(targetLockVisualInstance);
        targetLockVisualInstance = null;
    }

    private bool HandleLedgeTraversal()
    {
        if (!enableLedgeGrab || characterController == null || !characterController.enabled)
            return false;

        if (isLedgeMantling) return true;
        if (isLedgeHanging)
        {
            // Keep the hang state stable if a non-pausing overlay is opened.
            if (ServantSystem.IsCommandMode || PauseManager.IsPaused || GameOverManager.IsGameOver ||
                CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen ||
                CoffinResourceInvestment.IsMenuOpen || WorldMapOverlay.IsOpen)
            {
                transform.position = ledgeHangRootPosition;
                verticalVelocity = 0f;
                SetPlanarVelocity(Vector3.zero);
                return true;
            }
            transform.position = ledgeHangRootPosition;
            verticalVelocity = 0f;
            SetPlanarVelocity(Vector3.zero);
            desiredMoveVelocity = Vector3.zero;

            if (allowLedgeDropWithBackward && GameInputBindings.IsPressed(GameplayAction.MoveBackward))
            {
                isLedgeHanging = false;
                verticalVelocity = -1f;
                isGrounded = false;
                return false;
            }

            // Do not let the jump press that caused the previous jump instantly mantle on grab.
            if (Time.frameCount > ledgeGrabbedFrame && GameInputBindings.WasPressedThisFrame(GameplayAction.Jump))
                ledgeMantleCoroutine = StartCoroutine(MantleFromLedgeCoroutine());
            return true;
        }

        if (ServantSystem.IsCommandMode || PauseManager.IsPaused || GameOverManager.IsGameOver ||
            CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen ||
            CoffinResourceInvestment.IsMenuOpen || WorldMapOverlay.IsOpen ||
            isGrounded || isDashing || isDiving || isAttacking || isSpecialAttacking ||
            hitStunTimer > 0f || verticalVelocity > 1.0f)
            return false;

        if (TryFindReachableLedge(out Vector3 hangPosition, out Vector3 landingPosition, out Vector3 wallDirection))
        {
            isLedgeHanging = true;
            ledgeHangRootPosition = hangPosition;
            ledgeLandingRootPosition = landingPosition;
            ledgeWallDirection = wallDirection;
            ledgeGrabbedFrame = Time.frameCount;
            transform.position = ledgeHangRootPosition;
            Vector3 face = -ledgeWallDirection;
            if (face.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(face, Vector3.up);
                controlledYaw = transform.eulerAngles.y;
            }
            verticalVelocity = 0f;
            SetPlanarVelocity(Vector3.zero);
            desiredMoveVelocity = Vector3.zero;
            Physics.SyncTransforms();
            return true;
        }
        return false;
    }

    private bool TryFindReachableLedge(out Vector3 hangPosition, out Vector3 landingPosition, out Vector3 wallDirection)
    {
        hangPosition = transform.position;
        landingPosition = transform.position;
        wallDirection = transform.forward;
        Vector3 direction = new Vector3(planarVelocity.x, 0f, planarVelocity.z);
        if (direction.sqrMagnitude < 0.04f) direction = transform.forward;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return false;
        direction.Normalize();

        float h = Mathf.Max(0.5f, characterController.height);
        Vector3 feet = WorldInteractionUtility.GetFeetPoint(transform);
        Vector3 wallOrigin = transform.position + Vector3.up * Mathf.Clamp(h * 0.68f, 0.8f, h - characterController.radius * 0.25f) + direction * 0.06f;
        RaycastHit wallHit;
        if (!TryRaycastIgnoringSelf(wallOrigin, direction, ledgeForwardCheckDistance + characterController.radius, out wallHit))
            return false;
        if (Vector3.Dot(wallHit.normal, -direction) < 0.15f) return false;

        Vector3 topOrigin = wallHit.point + direction * (characterController.radius + 0.08f) + Vector3.up * ledgeMaximumHeight;
        if (!TryRaycastIgnoringSelf(topOrigin, Vector3.down, ledgeMaximumHeight + 1.0f, out RaycastHit topHit))
            return false;
        if (topHit.normal.y < 0.55f) return false;

        float heightAboveFeet = topHit.point.y - feet.y;
        if (heightAboveFeet < ledgeMinimumHeight || heightAboveFeet > ledgeMaximumHeight)
            return false;

        float rootYForFeet = GetRootYForFeet(topHit.point.y + ledgeLandingClearance);
        landingPosition = new Vector3(topHit.point.x + direction.x * 0.08f, rootYForFeet, topHit.point.z + direction.z * 0.08f);
        if (!CanStandAtRootPosition(landingPosition, topHit.point.y + ledgeLandingClearance))
            return false;

        float safeHangDrop = Mathf.Min(ledgeHangDrop, Mathf.Max(0.15f, heightAboveFeet - 0.05f));
        float hangFeetY = topHit.point.y - safeHangDrop;
        hangPosition = transform.position;
        hangPosition.y = GetRootYForFeet(hangFeetY);
        wallDirection = direction;
        return true;
    }

    private bool TryRaycastIgnoringSelf(Vector3 origin, Vector3 direction, float distance, out RaycastHit bestHit)
    {
        bestHit = default;
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, Mathf.Max(0.01f, distance), ledgeLayerMask, QueryTriggerInteraction.Ignore);
        float closest = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null || collider.transform == transform || collider.transform.IsChildOf(transform)) continue;
            if (collider.GetComponentInParent<EnemyHealth>() != null ||
                collider.GetComponentInParent<ServantController>() != null) continue;
            if (hits[i].distance < closest) { closest = hits[i].distance; bestHit = hits[i]; found = true; }
        }
        return found;
    }

    private bool CanStandAtRootPosition(Vector3 rootPosition, float feetY)
    {
        float radius = Mathf.Max(0.05f, characterController.radius - 0.04f);
        Vector3 center = rootPosition + characterController.center;
        Vector3 bottom = center + Vector3.up * (-characterController.height * 0.5f + radius + 0.02f);
        Vector3 top = center + Vector3.up * (characterController.height * 0.5f - radius);
        Collider[] overlaps = Physics.OverlapCapsule(bottom, top, radius, ledgeLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider collider = overlaps[i];
            if (collider == null || collider.transform == transform || collider.transform.IsChildOf(transform)) continue;
            // Contact with the support floor at the feet is allowed; only volumes extending well
            // above the future feet point count as blocking head/body space.
            if (collider.bounds.max.y <= feetY + 0.05f) continue;
            return false;
        }
        return true;
    }

    private float GetRootYForFeet(float feetY)
    {
        return feetY - characterController.center.y + characterController.height * 0.5f;
    }

    private IEnumerator MantleFromLedgeCoroutine()
    {
        isLedgeHanging = false;
        isLedgeMantling = true;
        Vector3 start = transform.position;
        Vector3 end = ledgeLandingRootPosition;
        Vector3 middle = (start + end) * 0.5f + Vector3.up * Mathf.Max(0.45f, characterController.height * 0.45f);
        float elapsed = 0f;
        float duration = Mathf.Max(0.05f, ledgeMantleDuration);
        while (elapsed < duration)
        {
            if (PauseManager.IsPaused || Time.timeScale <= 0f || MenuInputController.IsGameplayOverlayOpen)
            { yield return null; continue; }
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            if (t < 0.5f) transform.position = Vector3.Lerp(start, middle, t * 2f);
            else transform.position = Vector3.Lerp(middle, end, (t - 0.5f) * 2f);
            Physics.SyncTransforms();
            yield return null;
        }
        transform.position = end;
        Physics.SyncTransforms();
        isLedgeMantling = false;
        ledgeMantleCoroutine = null;
        verticalVelocity = -2f;
        isGrounded = ProbeGrounded();
        isTouchingGround = isGrounded;
        jumpsUsed = 0;
        hasAirDash = true;
        planarVelocity = Vector3.zero;
        desiredMoveVelocity = Vector3.zero;
    }

    private void UpdateFootstepAudio()
    {
        if (Time.timeScale <= 0f || PauseManager.IsPaused || MenuInputController.IsGameplayOverlayOpen ||
            isLedgeHanging || isLedgeMantling || isDashing || isDiving || isAttacking || !isGrounded ||
            footstepClips == null || footstepClips.Length == 0 || planarVelocity.magnitude < 1.2f)
        {
            footstepTimer = 0f;
            return;
        }
        footstepTimer -= Time.deltaTime;
        if (footstepTimer > 0f) return;
        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
        PlayGameplaySound(clip, footstepVolume);
        footstepTimer = Mathf.Max(0.05f, footstepInterval);
    }

    private void PlayGameplaySound(AudioClip clip, float volume)
    {
        if (clip == null || volume <= 0f) return;
        if (gameplayAudioSource != null) gameplayAudioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        else AudioSource.PlayClipAtPoint(clip, transform.position, Mathf.Clamp01(volume));
    }

    public bool IsDashing() => isDashing;
    public bool IsAttacking() => isAttacking;
    public bool IsDiving() => isDiving;
    public int GetComboStep() => comboStep;
}
