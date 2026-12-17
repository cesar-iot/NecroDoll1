using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.AI;

/// <summary>
/// Safely binds a gameplay controller to one Animator and writes shared parameters.
/// For rigs with more than one Animator, assign Target Animator explicitly in the Inspector.
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterAnimatorBridge : MonoBehaviour
{
    [Header("ANIMATOR CIBLE")]
    [Tooltip("Assignez ici l'Animator principal du rig animé. Important si le personnage possède aussi un Animator secondaire/jiggle.")]
    [SerializeField] private Animator targetAnimator;
    [Tooltip("Le déplacement est contrôlé par les scripts : désactive uniquement Apply Root Motion sur Target Animator.")]
    [SerializeField] private bool forceRootMotionOff = true;
    [Tooltip("À activer uniquement si une restauration de scène exige un Rebind complet de l'Animator.")]
    [SerializeField] private bool rebindAnimatorOnSceneRestore = false;
    [Tooltip("Affiche une seule fois un avertissement si un paramètre explicitement utilisé par le script est absent ou du mauvais type.")]
    [SerializeField] private bool warnOnMissingParameters = true;
    [Tooltip("Diagnostic temporaire : journalise les changements de Bool/Int et les triggers envoyés. Désactivez-le après vérification.")]
    [SerializeField] private bool debugParameterChanges = false;
    [Tooltip("À activer UNIQUEMENT après avoir migré le Controller Animator de Doll vers la liste compacte du README. Désactivé par défaut pour garder les transitions existantes opérationnelles.")]
    [FormerlySerializedAs("useMinimalParameterSetForPrincess")]
    [SerializeField] private bool useMinimalParameterSetForDoll = false;

    private readonly Dictionary<int, AnimatorControllerParameterType> parameterTypes =
        new Dictionary<int, AnimatorControllerParameterType>();
    private readonly HashSet<int> warnedParameterHashes = new HashSet<int>();
    private RuntimeAnimatorController cachedController;
    private Animator cachedAnimator;
    private NavMeshAgent navMeshAgent;
    private Rigidbody rootRigidbody;
    private CharacterController characterController;
    private Vector3 previousPosition;
    private bool hasPreviousPosition;
    private bool warnedNoAnimator;
    private bool warnedNoController;

    public Animator TargetAnimator => targetAnimator;
    public bool IsAnimatorReady => targetAnimator != null && targetAnimator.runtimeAnimatorController != null;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int WorldSpeedHash = Animator.StringToHash("WorldSpeed");
    private static readonly int VerticalSpeedHash = Animator.StringToHash("VerticalSpeed");
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsInAirHash = Animator.StringToHash("IsInAir");
    private static readonly int IsRisingHash = Animator.StringToHash("IsRising");
    private static readonly int IsFallingHash = Animator.StringToHash("IsFalling");
    private static readonly int HitStunHash = Animator.StringToHash("HitStun");
    private static readonly int IsDashingHash = Animator.StringToHash("IsDashing");
    private static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");
    private static readonly int IsSpecialAttackingHash = Animator.StringToHash("IsSpecialAttacking");
    private static readonly int IsDiveAttackingHash = Animator.StringToHash("IsDiveAttacking");
    private static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");

    private void Awake()
    {
        DollController dollOwner = GetComponentInParent<DollController>();
        if (dollOwner != null && dollOwner.transform != transform)
        {
            Debug.LogError("CharacterAnimatorBridge : le bridge de Doll doit être sur la racine qui porte DollController, pas sur l'Animator enfant. Déplace ce composant sur la racine pour éviter plusieurs écritures concurrentes.", this);
            enabled = false;
            return;
        }

        // A second bridge anywhere under the Doll rig can overwrite parameters later in the
        // same frame with a different Animator/velocity source. Keep one writer at the root.
        if (dollOwner != null)
        {
            CharacterAnimatorBridge[] nestedBridges = dollOwner.GetComponentsInChildren<CharacterAnimatorBridge>(true);
            foreach (CharacterAnimatorBridge other in nestedBridges)
            {
                if (other == null || other == this || !other.enabled) continue;
                Debug.LogWarning("CharacterAnimatorBridge : désactivation du bridge secondaire '" + other.name + "'. Doll ne doit avoir qu'un bridge sur sa racine.", other);
                other.enabled = false;
            }
        }

        navMeshAgent = GetComponent<NavMeshAgent>();
        rootRigidbody = GetComponent<Rigidbody>();
        characterController = GetComponent<CharacterController>();
        ResolveAnimator();
        previousPosition = transform.position;
        hasPreviousPosition = true;
    }

    private void OnEnable()
    {
        // Resolve again if an Animator/controller was added or changed while this component was disabled.
        ResolveAnimator();
    }

    private void ResolveAnimator()
    {
        // The legacy Doll prefab has an explicitly assigned Animator on an empty sibling object.
        // Such an Animator cannot animate the FBX rig. Prefer the Animator that owns the
        // SkinnedMeshRenderer hierarchy, transferring the gameplay controller if needed.
        if (targetAnimator != null && !HasSkinnedMeshRendererInHierarchy(targetAnimator))
        {
            Animator[] modelCandidates = GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < modelCandidates.Length; i++)
            {
                Animator candidate = modelCandidates[i];
                if (candidate == null || candidate == targetAnimator ||
                    !HasSkinnedMeshRendererInHierarchy(candidate))
                    continue;

                if (candidate.runtimeAnimatorController == null)
                    candidate.runtimeAnimatorController = targetAnimator.runtimeAnimatorController;

                if ((candidate.avatar == null || !candidate.avatar.isValid) &&
                    targetAnimator.avatar != null && targetAnimator.avatar.isValid)
                    candidate.avatar = targetAnimator.avatar;

                targetAnimator = candidate;
                Debug.Log("[CharacterAnimatorBridge] Animator cible redirigé vers le rig du modèle : " +
                    targetAnimator.name, targetAnimator);
                break;
            }
        }

        // Never replace an explicitly assigned Animator unless it cannot control the visible model.
        // Automatic discovery is a fallback only.
        if (targetAnimator == null)
        {
            Animator rootAnimator = GetComponent<Animator>();
            if (rootAnimator != null && rootAnimator.runtimeAnimatorController != null)
            {
                targetAnimator = rootAnimator;
            }
            else
            {
                Animator[] candidates = GetComponentsInChildren<Animator>(true);
                Animator best = null;
                int bestScore = int.MinValue;
                int controlledCount = 0;

                for (int i = 0; i < candidates.Length; i++)
                {
                    Animator candidate = candidates[i];
                    if (candidate == null || candidate.runtimeAnimatorController == null)
                        continue;

                    controlledCount++;
                    int score = 0;
                    if (candidate.avatar != null && candidate.avatar.isValid) score += 30;
                    if (candidate.isHuman) score += 100; // Prefer the main Humanoid rig over generic jiggle rigs.
                    if (candidate.enabled) score += 5;
                    if (candidate.gameObject.activeInHierarchy) score += 5;

                    string candidateName = candidate.name.ToLowerInvariant();
                    if (candidateName.Contains("jiggle") || candidateName.Contains("secondary") ||
                        candidateName.Contains("physics") || candidateName.Contains("spring"))
                        score -= 100;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }

                targetAnimator = best;
                if (controlledCount > 1 && targetAnimator != null)
                {
                    Debug.LogWarning(
                        "CharacterAnimatorBridge sur '" + name + "' a trouvé plusieurs Animators avec un Controller. " +
                        "Il a choisi '" + targetAnimator.name + "' comme candidat le plus probable, mais assigne Target Animator " +
                        "manuellement sur le prefab pour un résultat fiable.", this);
                }
            }
        }

        if (targetAnimator == null)
        {
            if (!warnedNoAnimator)
            {
                Debug.LogWarning("CharacterAnimatorBridge sur '" + name + "' ne trouve aucun Animator avec un Runtime Animator Controller. " +
                    "Ajoute CharacterAnimatorBridge sur la racine du personnage et assigne Target Animator.", this);
                warnedNoAnimator = true;
            }
            return;
        }

        RuntimeAnimatorController currentController = targetAnimator.runtimeAnimatorController;
        if (cachedAnimator != targetAnimator || cachedController != currentController)
        {
            cachedAnimator = targetAnimator;
            cachedController = currentController;
            CacheParameters();
            warnedParameterHashes.Clear();
            warnedNoController = false;
        }

        if (currentController == null)
        {
            if (!warnedNoController)
            {
                Debug.LogWarning("CharacterAnimatorBridge : l'Animator cible '" + targetAnimator.name +
                    "' n'a pas de Runtime Animator Controller assigné.", targetAnimator);
                warnedNoController = true;
            }
            return;
        }

        if (forceRootMotionOff && targetAnimator.applyRootMotion)
            targetAnimator.applyRootMotion = false;
    }

    private static bool HasSkinnedMeshRendererInHierarchy(Animator animator)
    {
        return animator != null &&
               animator.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
    }

    private void CacheParameters()
    {
        parameterTypes.Clear();
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
            parameterTypes[parameters[i].nameHash] = parameters[i].type;
    }

    private bool IsDollBridge()
    {
        return GetComponentInParent<DollController>() != null;
    }

    private bool UsesMinimalSetForDoll()
    {
        if (!useMinimalParameterSetForDoll || !IsDollBridge())
            return false;

        // Old Animator Controllers may serialize this checkbox as true from an earlier
        // script version. Keep feeding their aliases until the Controller itself is migrated
        // and those aliases are gone; this prevents transitions from silently reading frozen values.
        return !HasLegacyDollAliases();
    }

    private bool HasLegacyDollAliases()
    {
        return parameterTypes.ContainsKey(WorldSpeedHash) ||
               parameterTypes.ContainsKey(IsMovingHash) ||
               parameterTypes.ContainsKey(IsInAirHash) ||
               parameterTypes.ContainsKey(IsRisingHash) ||
               parameterTypes.ContainsKey(IsFallingHash) ||
               parameterTypes.ContainsKey(IsAttackingHash) ||
               parameterTypes.ContainsKey(IsSpecialAttackingHash) ||
               parameterTypes.ContainsKey(IsDiveAttackingHash) ||
               parameterTypes.ContainsKey(Animator.StringToHash("Dash"));
    }

    /// <summary>Call from DollController.LateUpdate to refresh shared locomotion/combat parameters.</summary>
    public void Refresh(
        float referenceMoveSpeed,
        bool grounded,
        bool dashing,
        bool attacking,
        bool specialAttacking,
        bool diveAttacking,
        int attackIndex,
        bool hitStun = false,
        float verticalSpeedOverride = float.NaN)
    {
        ResolveAnimator();
        // Do not use Animator.enabled as a reason to skip writes: parameters should stay coherent
        // even while animation playback is temporarily disabled. A missing controller is the real blocker.
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        Vector3 velocity = ReadWorldVelocity();
        float worldSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;
        float verticalSpeed = float.IsNaN(verticalSpeedOverride) ? velocity.y : verticalSpeedOverride;
        float divisor = Mathf.Max(0.01f, referenceMoveSpeed);

        SetFloatByHash(SpeedHash, Mathf.Clamp01(worldSpeed / divisor), true);
        SetFloatByHash(VerticalSpeedHash, verticalSpeed, true);
        SetBoolByHash(IsGroundedHash, grounded, true);
        SetBoolByHash(HitStunHash, hitStun, true);
        SetBoolByHash(IsDashingHash, dashing, true);

        if (!UsesMinimalSetForDoll())
        {
            // Mirror legacy aliases from the canonical values until the Animator Controller graph is migrated.
            SetFloatByHash(WorldSpeedHash, worldSpeed, false);
            SetBoolByHash(IsMovingHash, Mathf.Clamp01(worldSpeed / divisor) > 0.1f, false);
            SetBoolByHash(IsInAirHash, !grounded, false);
            SetBoolByHash(IsRisingHash, !grounded && verticalSpeed > 0.05f, false);
            SetBoolByHash(IsFallingHash, !grounded && verticalSpeed < -0.05f, false);
            SetBoolByHash(IsAttackingHash, attacking, false);
            SetBoolByHash(IsSpecialAttackingHash, specialAttacking, false);
            SetBoolByHash(IsDiveAttackingHash, diveAttacking, false);
            // Legacy/NPC controllers may use the continuous integer supplied to Refresh.
            // Doll keeps AttackIndex stable from attack start until the next attack/restore.
            if (!IsDollBridge())
                SetIntByHash(AttackIndexHash, Mathf.Clamp(attackIndex, 0, 3), false);
        }
        // Doll AttackIndex is written only at attack start by DollController. Keep it
        // stable through the animation; resetting it from a short gameplay hit-window made states flicker.
    }

    private Vector3 ReadWorldVelocity()
    {
        if (navMeshAgent == null) navMeshAgent = GetComponent<NavMeshAgent>();
        if (rootRigidbody == null) rootRigidbody = GetComponent<Rigidbody>();
        if (characterController == null) characterController = GetComponent<CharacterController>();

        Vector3 currentPosition = transform.position;
        Vector3 fallbackVelocity = Vector3.zero;
        if (hasPreviousPosition && Time.deltaTime > 0.0001f)
            fallbackVelocity = (currentPosition - previousPosition) / Time.deltaTime;
        previousPosition = currentPosition;
        hasPreviousPosition = true;

        if (navMeshAgent != null && navMeshAgent.enabled && navMeshAgent.isOnNavMesh)
            return navMeshAgent.velocity;
        if (rootRigidbody != null && !rootRigidbody.isKinematic)
            return rootRigidbody.linearVelocity;
        if (characterController != null && characterController.enabled)
            return characterController.velocity;
        return fallbackVelocity;
    }

    public void SetTrigger(string parameterName)
    {
        ResolveAnimator();
        // Compatibility mode can still drive an existing Controller that enters Dash from
        // a Trigger. Once Doll is switched to the compact parameter set, IsDashing owns
        // both entry and exit and the old Dash Trigger is intentionally ignored.
        if (parameterName == "Dash" && UsesMinimalSetForDoll()) return;
        // Dash is a transitional compatibility trigger: if an asset has already removed it,
        // IsDashing still runs the state and this legacy call should be a silent no-op.
        bool warnIfMissing = parameterName != "Dash";
        if (!CanWrite(parameterName, AnimatorControllerParameterType.Trigger, warnIfMissing)) return;
        targetAnimator.SetTrigger(parameterName);
        if (debugParameterChanges)
            Debug.Log("[AnimatorBridge] " + targetAnimator.name + " : Trigger " + parameterName, targetAnimator);
    }

    public void ResetTrigger(string parameterName)
    {
        ResolveAnimator();
        if (CanWrite(parameterName, AnimatorControllerParameterType.Trigger, false))
            targetAnimator.ResetTrigger(parameterName);
    }

    public void SetInteger(string parameterName, int value)
    {
        ResolveAnimator();
        bool isOptionalMoveset = parameterName == "MovesetIndex";
        if (!CanWrite(parameterName, AnimatorControllerParameterType.Int, !isOptionalMoveset)) return;
        int hash = Animator.StringToHash(parameterName);
        int oldValue = targetAnimator.GetInteger(hash);
        if (oldValue == value) return;
        targetAnimator.SetInteger(hash, value);
        if (debugParameterChanges && oldValue != value)
            Debug.Log("[AnimatorBridge] " + targetAnimator.name + " : " + parameterName + " " + oldValue + " -> " + value, targetAnimator);
    }

    public void SetBool(string parameterName, bool value)
    {
        ResolveAnimator();
        if (!CanWrite(parameterName, AnimatorControllerParameterType.Bool, true)) return;
        int hash = Animator.StringToHash(parameterName);
        bool oldValue = targetAnimator.GetBool(hash);
        if (oldValue == value) return;
        targetAnimator.SetBool(hash, value);
        if (debugParameterChanges && oldValue != value)
            Debug.Log("[AnimatorBridge] " + targetAnimator.name + " : " + parameterName + " " + oldValue + " -> " + value, targetAnimator);
    }

    /// <summary>Resets transient animation state after a scene restore or saved-position teleport.</summary>
    public void ResetAfterSceneRestore(int movesetIndex, bool grounded)
    {
        ResolveAnimator();
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        ResetTrigger("Jump");
        if (!UsesMinimalSetForDoll()) ResetTrigger("Dash");
        ResetTrigger("Attack");
        ResetTrigger("SpecialAttack");
        ResetTrigger("DiveAttack");
        if (rebindAnimatorOnSceneRestore)
            targetAnimator.Rebind();

        previousPosition = transform.position;
        hasPreviousPosition = true;
        SetInteger("MovesetIndex", movesetIndex);
        SetFloatByHash(SpeedHash, 0f, false);
        SetFloatByHash(VerticalSpeedHash, 0f, false);
        SetBoolByHash(IsGroundedHash, grounded, false);
        SetBoolByHash(HitStunHash, false, false);
        SetBoolByHash(IsDashingHash, false, false);
        SetIntByHash(AttackIndexHash, 0, false);
        if (!UsesMinimalSetForDoll())
        {
            SetFloatByHash(WorldSpeedHash, 0f, false);
            SetBoolByHash(IsMovingHash, false, false);
            SetBoolByHash(IsInAirHash, !grounded, false);
            SetBoolByHash(IsRisingHash, false, false);
            SetBoolByHash(IsFallingHash, !grounded, false);
            SetBoolByHash(IsAttackingHash, false, false);
            SetBoolByHash(IsSpecialAttackingHash, false, false);
            SetBoolByHash(IsDiveAttackingHash, false, false);
        }
    }

    private void SetFloatByHash(int hash, float value, bool warnIfMissing)
    {
        if (!HasParameter(hash, AnimatorControllerParameterType.Float, warnIfMissing)) return;
        targetAnimator.SetFloat(hash, value);
    }

    private void SetBoolByHash(int hash, bool value, bool warnIfMissing)
    {
        if (!HasParameter(hash, AnimatorControllerParameterType.Bool, warnIfMissing)) return;
        bool oldValue = targetAnimator.GetBool(hash);
        if (oldValue == value) return;
        targetAnimator.SetBool(hash, value);
        if (debugParameterChanges && oldValue != value)
            Debug.Log("[AnimatorBridge] " + targetAnimator.name + " : " + NameForHash(hash) + " " + oldValue + " -> " + value, targetAnimator);
    }

    private void SetIntByHash(int hash, int value, bool warnIfMissing)
    {
        if (!HasParameter(hash, AnimatorControllerParameterType.Int, warnIfMissing)) return;
        int oldValue = targetAnimator.GetInteger(hash);
        if (oldValue == value) return;
        targetAnimator.SetInteger(hash, value);
        if (debugParameterChanges && oldValue != value)
            Debug.Log("[AnimatorBridge] " + targetAnimator.name + " : " + NameForHash(hash) + " " + oldValue + " -> " + value, targetAnimator);
    }

    private bool CanWrite(string parameterName, AnimatorControllerParameterType expectedType, bool warnIfMissing)
    {
        if (targetAnimator == null || string.IsNullOrEmpty(parameterName)) return false;
        return HasParameter(Animator.StringToHash(parameterName), expectedType, warnIfMissing);
    }

    private bool HasParameter(int hash, AnimatorControllerParameterType expectedType, bool warnIfMissing)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return false;

        if (!parameterTypes.TryGetValue(hash, out AnimatorControllerParameterType actualType))
        {
            if (warnIfMissing && warnOnMissingParameters) WarnParameter(hash, expectedType, "absent du Controller");
            return false;
        }

        if (actualType != expectedType)
        {
            if (warnIfMissing && warnOnMissingParameters) WarnParameter(hash, expectedType, "est de type " + actualType);
            return false;
        }
        return true;
    }

    private void WarnParameter(int hash, AnimatorControllerParameterType expectedType, string reason)
    {
        if (!warnedParameterHashes.Add(hash)) return;
        Debug.LogWarning("CharacterAnimatorBridge : le paramètre Animator '" + NameForHash(hash) + "' " + reason +
            " (type attendu : " + expectedType + "). Vérifie le Controller assigné à '" +
            (targetAnimator != null ? targetAnimator.name : name) + "'.", this);
    }

    private string NameForHash(int hash)
    {
        if (hash == SpeedHash) return "Speed";
        if (hash == WorldSpeedHash) return "WorldSpeed";
        if (hash == VerticalSpeedHash) return "VerticalSpeed";
        if (hash == IsMovingHash) return "IsMoving";
        if (hash == IsGroundedHash) return "IsGrounded";
        if (hash == IsInAirHash) return "IsInAir";
        if (hash == IsRisingHash) return "IsRising";
        if (hash == IsFallingHash) return "IsFalling";
        if (hash == HitStunHash) return "HitStun";
        if (hash == IsDashingHash) return "IsDashing";
        if (hash == IsAttackingHash) return "IsAttacking";
        if (hash == IsSpecialAttackingHash) return "IsSpecialAttacking";
        if (hash == IsDiveAttackingHash) return "IsDiveAttacking";
        if (hash == AttackIndexHash) return "AttackIndex";
        return "hash " + hash;
    }

    [ContextMenu("Diagnostiquer les paramètres Animator")]
    private void DiagnoseAnimatorParameters()
    {
        ResolveAnimator();
        if (targetAnimator == null)
        {
            Debug.LogError("[AnimatorBridge] Aucun Animator cible. Assigne Target Animator dans l'Inspector.", this);
            return;
        }
        if (targetAnimator.runtimeAnimatorController == null)
        {
            Debug.LogError("[AnimatorBridge] Aucun Runtime Animator Controller sur '" + targetAnimator.name + "'.", targetAnimator);
            return;
        }

        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        StringBuilder report = new StringBuilder();
        report.AppendLine("[AnimatorBridge] Cible : " + GetPath(targetAnimator.transform));
        report.AppendLine("Controller : " + targetAnimator.runtimeAnimatorController.name);
        report.AppendLine("Animator enabled : " + targetAnimator.enabled + " | Active in Hierarchy : " + targetAnimator.gameObject.activeInHierarchy);
        report.AppendLine("Paramètres réellement exposés par ce Controller :");
        for (int i = 0; i < parameters.Length; i++)
        {
            AnimatorControllerParameter p = parameters[i];
            report.Append(" - ").Append(p.name).Append(" (").Append(p.type).Append(")");
            if (p.type == AnimatorControllerParameterType.Float)
                report.Append(" = ").Append(targetAnimator.GetFloat(p.nameHash).ToString("0.###"));
            else if (p.type == AnimatorControllerParameterType.Bool)
                report.Append(" = ").Append(targetAnimator.GetBool(p.nameHash));
            else if (p.type == AnimatorControllerParameterType.Int)
                report.Append(" = ").Append(targetAnimator.GetInteger(p.nameHash));
            report.AppendLine();
        }
        report.AppendLine();
        report.AppendLine("Vérification des paramètres attendus par les scripts :");
        bool minimalDollSet = UsesMinimalSetForDoll();
        report.AppendLine(minimalDollSet ? "Mode : Doll (paramètres simplifiés)" : "Mode : compatibilité (paramètres historiques)");
        AppendExpectedParameter(report, "Speed", AnimatorControllerParameterType.Float);
        AppendExpectedParameter(report, "VerticalSpeed", AnimatorControllerParameterType.Float);
        AppendExpectedParameter(report, "IsGrounded", AnimatorControllerParameterType.Bool);
        AppendExpectedParameter(report, "HitStun", AnimatorControllerParameterType.Bool);
        AppendExpectedParameter(report, "IsDashing", AnimatorControllerParameterType.Bool);
        AppendExpectedParameter(report, "AttackIndex", AnimatorControllerParameterType.Int);
        AppendExpectedParameter(report, "Jump", AnimatorControllerParameterType.Trigger);
        AppendExpectedParameter(report, "Attack", AnimatorControllerParameterType.Trigger);
        AppendExpectedParameter(report, "SpecialAttack", AnimatorControllerParameterType.Trigger);
        AppendExpectedParameter(report, "DiveAttack", AnimatorControllerParameterType.Trigger);
        int movesetHash = Animator.StringToHash("MovesetIndex");
        if (parameterTypes.TryGetValue(movesetHash, out AnimatorControllerParameterType movesetType))
        {
            if (movesetType == AnimatorControllerParameterType.Int)
                report.AppendLine(" - OK : MovesetIndex (Int, optionnel)");
            else
                report.AppendLine(" - TYPE INCORRECT : MovesetIndex = " + movesetType + " (attendu Int si utilisé)");
        }
        else
        {
            report.AppendLine(" - OPTIONNEL : MovesetIndex absent ; aucun moveset visuel piloté par Int");
        }
        if (!minimalDollSet)
        {
            AppendExpectedParameter(report, "WorldSpeed", AnimatorControllerParameterType.Float);
            AppendExpectedParameter(report, "IsMoving", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsInAir", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsRising", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsFalling", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsAttacking", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsSpecialAttacking", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "IsDiveAttacking", AnimatorControllerParameterType.Bool);
            AppendExpectedParameter(report, "Dash", AnimatorControllerParameterType.Trigger);
        }
        Debug.Log(report.ToString(), targetAnimator);
    }

    private void AppendExpectedParameter(StringBuilder report, string parameterName, AnimatorControllerParameterType expectedType)
    {
        int hash = Animator.StringToHash(parameterName);
        if (!parameterTypes.TryGetValue(hash, out AnimatorControllerParameterType actualType))
        {
            report.AppendLine(" - MANQUANT : ").Append(parameterName).Append(" (attendu ").Append(expectedType).AppendLine(")");
        }
        else if (actualType != expectedType)
        {
            report.Append(" - TYPE INCORRECT : ").Append(parameterName).Append(" = ").Append(actualType)
                .Append(" (attendu ").Append(expectedType).AppendLine(")");
        }
        else
        {
            report.Append(" - OK : ").Append(parameterName).Append(" (").Append(expectedType).AppendLine(")");
        }
    }

    private static string GetPath(Transform current)
    {
        if (current == null) return "<null>";
        string path = current.name;
        while (current.parent != null)
        {
            current = current.parent;
            path = current.name + "/" + path;
        }
        return path;
    }
}
