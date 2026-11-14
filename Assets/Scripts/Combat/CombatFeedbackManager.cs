using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.AI;
using TMPro;
using UnityEngine.UI;

/// <summary>
/// One scene-level combat coordinator. It tracks combat-state timeouts, applies profile/category
/// feedback after real damage, refreshes statuses (no stacking), and locally freezes only the
/// attacker and victim for a brief hit-stop. It never pauses the whole simulation.
/// </summary>
public sealed class CombatFeedbackManager : MonoBehaviour
{
    public static CombatFeedbackManager Instance { get; private set; }
    public static bool IsHitStopActive => Instance != null && Instance.localHitStopActors.Count > 0;

    [Header("DEFAULT PROFILE")]
    [Tooltip("Fallback used by attacks whose per-move profile is left empty. Leaving this empty preserves legacy combat feedback/interruption behavior.")]
    [SerializeField] private CombatAttackProfile defaultAttackProfile;

    [Header("COMBAT STATE")]
    [Tooltip("How long the In Combat state remains after the last pursuit/engagement report.")]
    [SerializeField, Min(0.1f)] private float combatStateGracePeriod = 6f;
    [Header("GLOBAL HIT STOP")]
    [SerializeField] private bool hitStopEnabled = true;
    [SerializeField, Min(0f)] private float defaultHitStopDuration = 0.055f;
    [SerializeField, Min(0f)] private float minimumDamageForHitStop = 1f;
    [Header("HEAL FEEDBACK")]
    [Tooltip("The heal must reach at least this absolute amount AND this percentage of maximum health to flash.")]
    [SerializeField, Min(0f)] private float minimumHealAmount = 5f;
    [SerializeField, Range(0f, 1f)] private float minimumHealFractionOfMax = 0.08f;
    [SerializeField] private Color healFlashColor = new Color(0.35f, 1f, 0.6f, 1f);
    [SerializeField, Min(0f)] private float healFlashDuration = 0.18f;
    [SerializeField] private GameObject healVfxPrefab;
    [SerializeField, Min(0.05f)] private float healVfxLifetime = 2f;
    [Header("HEAL FRESNEL AURA — SEPARATE THRESHOLDS")]
    [Tooltip("The healing aura appears only if BOTH this absolute heal and the max-HP fraction are reached. Small lifesteal ticks stay silent.")]
    [SerializeField, Min(0f)] private float minimumHealAuraAmount = 12f;
    [SerializeField, Range(0f, 1f)] private float minimumHealAuraFractionOfMax = 0.1f;
    [SerializeField] private Material healAuraMaterial;
    [SerializeField, ColorUsage(true, true)] private Color healAuraColor = new Color(0.25f, 1f, 0.55f, 1f);
    [SerializeField, Min(0f)] private float healAuraDuration = 0.3f;
    [SerializeField, Min(0f)] private float healAuraIntensity = 2.2f;
    [SerializeField, Min(0f)] private float healAuraShellWidth = 0.025f;
    [SerializeField, Min(0.1f)] private float healAuraFresnelPower = 2.7f;
    [SerializeField, Min(0f)] private float healAuraPulseSpeed = 8f;
    [SerializeField, Range(0f, 1f)] private float healAuraAlpha = 0.8f;
    [Header("OPTIONAL FLOATING NUMBERS — ASSIGN YOUR OWN PREFABS")]
    [SerializeField] private bool showDamageNumbers = true;
    [SerializeField] private bool showHealingNumbers = true;
    [Tooltip("Prefab world-space contenant TMP_Text (idéalement avec CombatDamageNumber). Si vide, aucun nombre n'est créé.")]
    [SerializeField] private GameObject damageNumberPrefab;
    [Tooltip("Prefab distinct facultatif pour les soins. S'il est vide, les soins réutilisent le prefab des dégâts.")]
    [SerializeField] private GameObject healingNumberPrefab;
    [SerializeField] private Vector3 floatingNumberOffset = new Vector3(0f, 0.45f, 0f);
    [SerializeField, Min(0.1f)] private float floatingNumberLifetime = 0.85f;
    [SerializeField, Min(0f)] private float floatingNumberRiseDistance = 0.9f;
    [SerializeField] private Color floatingDamageColor = new Color(1f, 0.25f, 0.2f, 1f);
    [SerializeField] private Color floatingHealingColor = new Color(0.3f, 1f, 0.55f, 1f);
    [SerializeField] private Color criticalDamageColor = new Color(1f, 0.72f, 0.12f, 1f);
    [Header("HEAL AUDIO")]
    [SerializeField] private AudioClip healSound;
    [SerializeField, Range(0f, 1f)] private float healSoundVolume = 0.75f;
    [Header("DEBUG")]
    [SerializeField] private bool logCombatEvents;
    [SerializeField] private bool diagnosticsAvailable = true;
    private bool diagnosticsVisible;
    private string lastCombatEvent = "Aucun événement récent";
    private string lastCombatProfileName = "—";
    private float lastCombatEventTime;

    private sealed class CombatActivity
    {
        public Transform actor;
        public float lastActivityTime;
    }

    private sealed class LocalHitStopState
    {
        public Transform actor;
        public float endRealtime;
        public bool captured;
        public bool refreshRequested;
        public Animator[] animators;
        public float[] animatorSpeeds;
        public NavMeshAgent[] navAgents;
        public bool[] navAgentWasEnabled;
        public bool[] navAgentWasStopped;
        public Rigidbody[] bodies;
        public bool[] bodyWasKinematic;
        public Vector3[] bodyLinearVelocities;
        public Vector3[] bodyAngularVelocities;
    }

    private readonly Dictionary<EntityId, CombatActivity> combatActors = new Dictionary<EntityId, CombatActivity>();
    private readonly Dictionary<EntityId, LocalHitStopState> localHitStopActors =
        new Dictionary<EntityId, LocalHitStopState>();

    public CombatAttackProfile DefaultAttackProfile => defaultAttackProfile;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("CombatFeedbackManager : plusieurs gestionnaires actifs. Le doublon sera désactivé ; garde-en un seul dans la scène de gameplay.", this);
            enabled = false;
            return;
        }
        Instance = this;
    }

    public static CombatAttackProfile ResolveAttackProfile(CombatAttackProfile specificProfile)
    {
        if (specificProfile != null) return specificProfile;
        return Instance != null ? Instance.defaultAttackProfile : null;
    }

    /// <summary>True if the incoming class has enough priority to cancel the active move.</summary>
    public static bool ShouldInterrupt(CombatAttackProfile activeProfile, CombatAttackProfile incomingProfile)
    {
        CombatAttackProfile active = ResolveAttackProfile(activeProfile);
        CombatAttackProfile incoming = ResolveAttackProfile(incomingProfile);
        // A missing active class keeps legacy interruptible behavior, unless it explicitly has
        // a class marked uninterruptible. A missing incoming class is treated as an ordinary hit.
        if (active == null || active.AttackClass == null) return true;
        if (active.AttackClass.Uninterruptible) return false;
        if (incoming == null || incoming.AttackClass == null) return true;
        return active.AttackClass.CanBeInterruptedBy(incoming.AttackClass);
    }

    public static float GetEffectiveHitStunDuration(CombatAttackProfile incomingProfile, float fallback)
    {
        CombatAttackProfile resolved = ResolveAttackProfile(incomingProfile);
        if (resolved != null && resolved.OverrideHitStunDuration)
            return resolved.HitStunDuration;
        CombatDamageCategory category = resolved != null ? resolved.DamageCategory : null;
        if (category != null && category.OverrideHitStunDuration)
            return category.HitStunDuration;
        return Mathf.Max(0f, fallback);
    }

    /// <summary>Call while an AI is actively targeting/pursuing. Actor and character target get refreshed together.</summary>
    public static void ReportPursuit(Transform actor, Transform target)
    {
        if (Instance == null) return;
        Instance.MarkCombatActivity(actor);
        Transform targetRoot = ResolveActorRoot(target);
        if (targetRoot != null && IsCombatCharacter(targetRoot))
            Instance.MarkCombatActivity(targetRoot);
    }

    /// <summary>Refreshes the combat state without implying that the actor is pursuing a target.</summary>
    public static void ReportCombatActivity(Transform actor)
    {
        if (Instance == null || actor == null) return;
        Instance.MarkCombatActivity(ResolveActorRoot(actor));
    }

    public static bool IsActorInCombat(Transform actor)
    {
        if (Instance == null || actor == null) return false;
        Transform root = ResolveActorRoot(actor);
        if (root == null) return false;
        EntityId id = root.GetEntityId();
        if (!Instance.combatActors.TryGetValue(id, out CombatActivity state) || state.actor == null)
            return false;
        return Time.time - state.lastActivityTime <= Instance.combatStateGracePeriod;
    }

    public static void ReportSuccessfulDamage(
        Transform attacker,
        Transform victim,
        float actualDamage,
        CombatAttackProfile attackProfile,
        bool allowHitStop = true,
        bool applyStatuses = true,
        bool playHitVisuals = true,
        bool wasCritical = false,
        float damageMultiplier = 1f)
    {
        if (Instance == null || actualDamage <= 0f) return;

        Transform attackerRoot = ResolveActorRoot(attacker);
        Transform victimRoot = ResolveActorRoot(victim);
        Instance.MarkCombatActivity(attackerRoot);
        Instance.MarkCombatActivity(victimRoot);
        Instance.lastCombatEvent = (attackerRoot != null ? attackerRoot.name : "Unknown") + " → " +
            (victimRoot != null ? victimRoot.name : "Unknown") + " : -" + actualDamage.ToString("0.##") +
            (wasCritical ? " CRIT!" : "") +
            (Mathf.Abs(damageMultiplier - 1f) >= 0.01f ? " (×" + damageMultiplier.ToString("0.##") + ")" : "");
        Instance.lastCombatEventTime = Time.unscaledTime;
        if (Instance.showDamageNumbers)
            Instance.SpawnFloatingNumber(victimRoot, actualDamage, false, wasCritical);

        CombatAttackProfile profile = ResolveAttackProfile(attackProfile);
        Instance.lastCombatProfileName = profile != null ? profile.name : "Legacy / aucun profil";
        CombatDamageCategory category = profile != null ? profile.DamageCategory : null;
        if (category != null && victimRoot != null && IsCombatCharacter(victimRoot))
        {
            if (applyStatuses && category.StatusesToApply != null)
            {
                for (int i = 0; i < category.StatusesToApply.Length; i++)
                {
                    CombatStatusDefinition status = category.StatusesToApply[i];
                    if (status != null)
                        CombatStatusController.GetOrAdd(victimRoot)?.Apply(status, attackerRoot);
                }
            }

            if (playHitVisuals && actualDamage >= category.MinimumDamageForVisualFeedback)
            {
                CombatFeedbackReceiver receiver = victimRoot.GetComponent<CombatFeedbackReceiver>();
                if (receiver == null && (category.FlashDuration > 0f || category.ImpactVfxPrefab != null || category.DamageAuraMaterial != null))
                    receiver = victimRoot.gameObject.AddComponent<CombatFeedbackReceiver>();
                if (receiver != null)
                {
                    receiver.PlayDamageFlash(category.FlashColor, category.FlashDuration);
                    if (category.DamageAuraMaterial != null)
                    {
                        receiver.PlayDamageAura(category.DamageAuraMaterial, category.DamageAuraColor,
                            category.DamageAuraDuration, category.DamageAuraIntensity, category.DamageAuraShellWidth,
                            category.DamageAuraFresnelPower, category.DamageAuraPulseSpeed, category.DamageAuraAlpha);
                    }
                }

                Vector3 effectPosition = GetFeedbackPosition(victimRoot);
                if (category.ImpactVfxPrefab != null)
                {
                    effectPosition += victimRoot.TransformDirection(category.ImpactVfxLocalOffset);
                    GameObject effect = Instantiate(category.ImpactVfxPrefab, effectPosition, Quaternion.identity);
                    Destroy(effect, Mathf.Max(0.05f, category.ImpactVfxLifetime));
                }
                if (category.ImpactSound != null)
                    AudioSource.PlayClipAtPoint(category.ImpactSound, effectPosition, category.ImpactSoundVolume);
            }
        }

        if (allowHitStop && actualDamage >= Instance.minimumDamageForHitStop)
            Instance.RequestHitStop(profile, attackerRoot, victimRoot, wasCritical);

        if (Instance.logCombatEvents)
            Debug.Log($"Combat hit: {(attackerRoot != null ? attackerRoot.name : "Unknown")} -> {(victimRoot != null ? victimRoot.name : "Unknown")}, damage={actualDamage:0.##}, profile={(profile != null ? profile.name : "Legacy")}", Instance);
    }

    public static void ReportHealingApplied(Transform target, float actualHealing, float maximumHealth)
    {
        if (Instance == null || target == null || actualHealing <= 0f || maximumHealth <= 0f) return;
        Transform initialRoot = ResolveActorRoot(target);
        if (initialRoot == null) initialRoot = target;
        Instance.lastCombatEvent = (initialRoot != null ? initialRoot.name : "Unknown") + " : +" + actualHealing.ToString("0.##") + " PV";
        Instance.lastCombatEventTime = Time.unscaledTime;
        if (Instance.showHealingNumbers)
            Instance.SpawnFloatingNumber(initialRoot, actualHealing, true);

        bool showStandardFeedback = actualHealing >= Instance.minimumHealAmount &&
                                    actualHealing / maximumHealth >= Instance.minimumHealFractionOfMax;
        bool showHealAura = Instance.healAuraMaterial != null && Instance.healAuraDuration > 0f &&
                            actualHealing >= Instance.minimumHealAuraAmount &&
                            actualHealing / maximumHealth >= Instance.minimumHealAuraFractionOfMax;
        if (!showStandardFeedback && !showHealAura) return;

        Transform root = ResolveActorRoot(target);
        if (root == null) root = target;
        CombatFeedbackReceiver receiver = root.GetComponent<CombatFeedbackReceiver>();
        if (receiver == null && ((showStandardFeedback && Instance.healFlashDuration > 0f) || showHealAura))
            receiver = root.gameObject.AddComponent<CombatFeedbackReceiver>();

        if (receiver != null)
        {
            if (showStandardFeedback)
                receiver.PlayHealingFlash(Instance.healFlashColor, Instance.healFlashDuration);
            if (showHealAura)
                receiver.PlayHealingAura(Instance.healAuraMaterial, Instance.healAuraColor, Instance.healAuraDuration,
                    Instance.healAuraIntensity, Instance.healAuraShellWidth, Instance.healAuraFresnelPower,
                    Instance.healAuraPulseSpeed, Instance.healAuraAlpha);
        }

        if (showStandardFeedback && Instance.healVfxPrefab != null)
        {
            GameObject effect = Instantiate(Instance.healVfxPrefab, GetFeedbackPosition(root), Quaternion.identity);
            Destroy(effect, Mathf.Max(0.05f, Instance.healVfxLifetime));
        }
        if (showStandardFeedback && Instance.healSound != null)
            AudioSource.PlayClipAtPoint(Instance.healSound, GetFeedbackPosition(root), Instance.healSoundVolume);
    }

    private void SpawnFloatingNumber(Transform target, float amount, bool healing, bool critical = false)
    {
        GameObject prefab = healing && healingNumberPrefab != null ? healingNumberPrefab : damageNumberPrefab;
        if (prefab == null || target == null || amount <= 0f) return;
        Vector3 position = GetFeedbackPosition(target) + floatingNumberOffset;
        GameObject instance = Instantiate(prefab, position, Quaternion.identity);
        // Some authored prefabs are intentionally inactive in the Project. Activate the whole
        // instance before resolving/initializing the animation component.
        if (instance != null && !instance.activeSelf) instance.SetActive(true);
        CombatDamageNumber number = instance != null ? instance.GetComponentInChildren<CombatDamageNumber>(true) : null;
        if (number != null)
        {
            number.Initialize(amount, healing, critical ? criticalDamageColor : floatingDamageColor,
                floatingHealingColor, floatingNumberLifetime, floatingNumberRiseDistance, critical);
        }
        else
        {
            TMP_Text tmp = instance != null ? instance.GetComponentInChildren<TMP_Text>(true) : null;
            if (tmp != null)
            {
                tmp.text = (healing ? "+" : "-") + amount.ToString("0.#") + (critical ? " CRIT!" : "");
                tmp.color = healing ? floatingHealingColor : (critical ? criticalDamageColor : floatingDamageColor);
            }
            Text legacy = instance != null ? instance.GetComponentInChildren<Text>(true) : null;
            if (legacy != null)
            {
                legacy.text = (healing ? "+" : "-") + amount.ToString("0.#") + (critical ? " CRIT!" : "");
                legacy.color = healing ? floatingHealingColor : (critical ? criticalDamageColor : floatingDamageColor);
            }
            if (instance != null) Destroy(instance, Mathf.Max(0.1f, floatingNumberLifetime));
        }
    }

    /// <summary>Finds the owning gameplay actor for colliders/child transforms.</summary>
    public static Transform ResolveActorRoot(Transform candidate)
    {
        if (candidate == null) return null;
        DollController doll = candidate.GetComponentInParent<DollController>();
        if (doll != null) return doll.transform;
        DollHealth dollHealth = candidate.GetComponentInParent<DollHealth>();
        if (dollHealth != null) return dollHealth.transform;
        EnemyHealth enemy = candidate.GetComponentInParent<EnemyHealth>();
        if (enemy != null) return enemy.transform;
        ServantController servant = candidate.GetComponentInParent<ServantController>();
        if (servant != null) return servant.transform;
        CrowController crow = candidate.GetComponentInParent<CrowController>();
        if (crow != null) return crow.transform;
        return candidate;
    }

    private static bool IsCombatCharacter(Transform actor)
    {
        if (actor == null) return false;
        return actor.GetComponent<DollController>() != null || actor.GetComponent<DollHealth>() != null ||
               actor.GetComponent<EnemyHealth>() != null || actor.GetComponent<ServantController>() != null ||
               actor.GetComponent<CrowController>() != null;
    }

    private void MarkCombatActivity(Transform actor)
    {
        if (actor == null || !IsCombatCharacter(actor)) return;
        EntityId id = actor.GetEntityId();
        if (!combatActors.TryGetValue(id, out CombatActivity activity))
        {
            activity = new CombatActivity { actor = actor };
            combatActors.Add(id, activity);
        }
        activity.actor = actor;
        activity.lastActivityTime = Time.time;
    }

    private void Update()
    {
        if (diagnosticsAvailable && Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            diagnosticsVisible = !diagnosticsVisible;

        if (combatActors.Count == 0) return;
        List<EntityId> remove = null;
        foreach (KeyValuePair<EntityId, CombatActivity> pair in combatActors)
        {
            if (pair.Value.actor == null || Time.time - pair.Value.lastActivityTime > combatStateGracePeriod)
            {
                if (remove == null) remove = new List<EntityId>();
                remove.Add(pair.Key);
            }
        }
        if (remove != null)
            for (int i = 0; i < remove.Count; i++) combatActors.Remove(remove[i]);
    }

    private void OnGUI()
    {
        if (!diagnosticsAvailable || !diagnosticsVisible) return;
        GUILayout.BeginArea(new Rect(12f, 12f, 440f, 190f), GUI.skin.box);
        GUILayout.Label("COMBAT DIAGNOSTICS  [F3]  — acteurs actifs : " + combatActors.Count);
        GUILayout.Label("Dernier impact : " + lastCombatEvent);
        GUILayout.Label("Dernier profil : " + lastCombatProfileName);
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null)
        {
            string lockInfo = doll.LockedTarget != null ? doll.LockedTarget.name : "aucune";
            GUILayout.Label("Doll : combat=" + CombatFeedbackManager.IsActorInCombat(doll.transform) +
                ", cible verrouillée=" + lockInfo + ", TAB=" + ServantSystem.IsCommandMode);
        }
        CathedralMenuUI coreUI = FindAnyObjectByType<CathedralMenuUI>();
        if (coreUI != null)
        {
            Vector3 delta = coreUI.GetInteractionDeltaForDebug();
            GUILayout.Label("Core range : horizontal=" + new Vector2(delta.x, delta.z).magnitude.ToString("0.00") +
                " m ; vertical=" + Mathf.Abs(delta.y).ToString("0.00") + " m ; inRange=" + coreUI.IsPlayerWithinInteractionRange());
        }
        GUILayout.Label("Hitboxes : voir les gizmos AttackHitboxVisualizer. Fermer : F3.");
        GUILayout.EndArea();
    }

    private void RequestHitStop(
        CombatAttackProfile profile,
        Transform attacker,
        Transform victim,
        bool wasCritical)
    {
        if (!hitStopEnabled || PauseManager.IsPaused || GameOverManager.IsGameOver ||
            CathedralMenuUI.IsOpen || InventoryUI.IsOpen || BedSleepInteraction.ShouldPauseSimulation ||
            CoffinResourceInvestment.ShouldPauseSimulation || WorldMapOverlay.IsOpen)
            return;

        float duration = profile != null && profile.OverrideHitStopDuration
            ? profile.HitStopDuration
            : defaultHitStopDuration;
        if (duration <= 0f) return;

        bool heavyHit = duration >= 0.075f;
        if (wasCritical)
            duration = Mathf.Min(0.14f, duration + 0.025f);

        FreezeCombatActor(attacker, duration);
        FreezeCombatActor(victim, duration);

        DollController cameraOwner = attacker != null ? attacker.GetComponent<DollController>() : null;
        if (cameraOwner == null && victim != null)
            cameraOwner = victim.GetComponent<DollController>();
        if (cameraOwner != null)
            cameraOwner.ApplyCombatCameraShake(heavyHit, wasCritical);
    }

    private void FreezeCombatActor(Transform actor, float duration)
    {
        Transform root = ResolveActorRoot(actor);
        if (root == null || !IsCombatCharacter(root)) return;

        EntityId id = root.GetEntityId();
        if (!localHitStopActors.TryGetValue(id, out LocalHitStopState state))
        {
            state = new LocalHitStopState { actor = root };
            localHitStopActors.Add(id, state);
        }

        state.endRealtime = Mathf.Max(state.endRealtime, Time.realtimeSinceStartup + duration);
        if (state.captured)
            state.refreshRequested = true;
    }

    public static bool IsActorInHitStop(Transform actor)
    {
        if (Instance == null || actor == null) return false;
        Transform root = ResolveActorRoot(actor);
        return root != null && Instance.localHitStopActors.ContainsKey(root.GetEntityId());
    }

    private void LateUpdate()
    {
        UpdateLocalHitStops();
    }

    private void UpdateLocalHitStops()
    {
        if (localHitStopActors.Count == 0) return;

        List<EntityId> expired = null;
        float now = Time.realtimeSinceStartup;
        foreach (KeyValuePair<EntityId, LocalHitStopState> pair in localHitStopActors)
        {
            LocalHitStopState state = pair.Value;
            if (state.actor == null)
            {
                if (expired == null) expired = new List<EntityId>();
                expired.Add(pair.Key);
                continue;
            }

            if (!state.captured)
                CaptureAndFreezeActor(state, true);
            else if (state.refreshRequested)
            {
                CaptureAndFreezeActor(state, false);
                state.refreshRequested = false;
            }

            if (now >= state.endRealtime)
            {
                RestoreFrozenActor(state);
                if (expired == null) expired = new List<EntityId>();
                expired.Add(pair.Key);
            }
        }

        if (expired != null)
            for (int i = 0; i < expired.Count; i++)
                localHitStopActors.Remove(expired[i]);
    }

    private static void CaptureAndFreezeActor(LocalHitStopState state, bool initialCapture)
    {
        Transform actor = state.actor;
        if (actor == null) return;

        if (initialCapture)
        {
            state.animators = actor.GetComponentsInChildren<Animator>(true);
            state.animatorSpeeds = new float[state.animators.Length];
            for (int i = 0; i < state.animators.Length; i++)
            {
                Animator animator = state.animators[i];
                if (animator != null) state.animatorSpeeds[i] = animator.speed;
            }

            state.navAgents = actor.GetComponentsInChildren<NavMeshAgent>(true);
            state.navAgentWasEnabled = new bool[state.navAgents.Length];
            state.navAgentWasStopped = new bool[state.navAgents.Length];
            for (int i = 0; i < state.navAgents.Length; i++)
            {
                NavMeshAgent agent = state.navAgents[i];
                if (agent == null) continue;
                state.navAgentWasEnabled[i] = agent.enabled;
                state.navAgentWasStopped[i] = agent.enabled && agent.isOnNavMesh && agent.isStopped;
            }

            state.bodies = actor.GetComponentsInChildren<Rigidbody>(true);
            state.bodyWasKinematic = new bool[state.bodies.Length];
            state.bodyLinearVelocities = new Vector3[state.bodies.Length];
            state.bodyAngularVelocities = new Vector3[state.bodies.Length];
            for (int i = 0; i < state.bodies.Length; i++)
            {
                Rigidbody body = state.bodies[i];
                if (body == null) continue;
                state.bodyWasKinematic[i] = body.isKinematic;
                if (body.isKinematic) continue;
                state.bodyLinearVelocities[i] = body.linearVelocity;
                state.bodyAngularVelocities[i] = body.angularVelocity;
            }
            state.captured = true;
        }

        for (int i = 0; i < state.animators.Length; i++)
            if (state.animators[i] != null) state.animators[i].speed = 0f;

        for (int i = 0; i < state.navAgents.Length; i++)
        {
            NavMeshAgent agent = state.navAgents[i];
            if (agent != null && agent.enabled && agent.isOnNavMesh)
                agent.isStopped = true;
        }

        for (int i = 0; i < state.bodies.Length; i++)
        {
            Rigidbody body = state.bodies[i];
            if (body == null) continue;
            if (!body.isKinematic)
            {
                state.bodyWasKinematic[i] = false;
                state.bodyLinearVelocities[i] = body.linearVelocity;
                state.bodyAngularVelocities[i] = body.angularVelocity;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }
    }

    private static void RestoreFrozenActor(LocalHitStopState state)
    {
        if (state == null || state.actor == null) return;
        for (int i = 0; state.animators != null && i < state.animators.Length; i++)
            if (state.animators[i] != null) state.animators[i].speed = state.animatorSpeeds[i];

        for (int i = 0; state.navAgents != null && i < state.navAgents.Length; i++)
        {
            NavMeshAgent agent = state.navAgents[i];
            if (agent != null && state.navAgentWasEnabled[i] && agent.enabled && agent.isOnNavMesh)
                agent.isStopped = state.navAgentWasStopped[i];
        }

        for (int i = 0; state.bodies != null && i < state.bodies.Length; i++)
        {
            Rigidbody body = state.bodies[i];
            if (body == null || state.bodyWasKinematic[i]) continue;
            if (body.isKinematic) body.isKinematic = false;
            body.linearVelocity = state.bodyLinearVelocities[i];
            body.angularVelocity = state.bodyAngularVelocities[i];
            body.WakeUp();
        }
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        foreach (LocalHitStopState state in localHitStopActors.Values)
            RestoreFrozenActor(state);
        localHitStopActors.Clear();
        Instance = null;
    }

    private static Vector3 GetFeedbackPosition(Transform target)
    {
        if (target == null) return Vector3.zero;
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(IsFinite(target.position) ? target.position : Vector3.zero, Vector3.zero);
        bool found = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || !renderers[i].enabled || renderers[i].name.EndsWith("_FresnelAuraShell")) continue;
            Bounds candidate = renderers[i].bounds;
            // A single invalid SkinnedMeshRenderer (e.g. a rig with NaN bounds) must not
            // propagate a NaN effect-spawn position to particles, sorting, or the editor.
            if (!IsFinite(candidate.center) || !IsFinite(candidate.size) ||
                candidate.size.x < 0f || candidate.size.y < 0f || candidate.size.z < 0f)
                continue;
            if (!found) { bounds = candidate; found = true; }
            else bounds.Encapsulate(candidate);
        }
        if (found && IsFinite(bounds.center)) return bounds.center;
        Vector3 fallback = target.position;
        return IsFinite(fallback) ? fallback + Vector3.up : Vector3.up;
    }

    private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private void OnEnable()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            return;
        }
        Instance = this;
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        foreach (LocalHitStopState state in localHitStopActors.Values)
            RestoreFrozenActor(state);
        localHitStopActors.Clear();
        combatActors.Clear();
        Instance = null;
    }
}
