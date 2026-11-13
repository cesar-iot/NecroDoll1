using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// A non-AI, recruitable body placed/crafted in the world. It remains physically simulated
/// (gravity/collisions) until the player spends Flesh nearby to convert it into a live servant.
/// </summary>
public class CorruptibleObject : MonoBehaviour
{
    [Header("TYPE / INTERACTION")]
    [SerializeField] private ServantController.ServantType servantType = ServantController.ServantType.Axe;
    [Tooltip("Si activé, le type peut être déduit du nom de l'objet (Umbrella, Shovel, Teddy, Axe, Heal, Range). Décochez pour que le type de l'Inspector soit toujours respecté.")]
    [SerializeField] private bool inferTypeFromName = true;
    [SerializeField] private int fleshRequired = 10;
    [SerializeField] private float interactionRange = 3f;

    [Header("BODY ROOT / PHYSICS")]
    [Tooltip("Leave empty when this component is on the body's root GameObject.")]
    [SerializeField] private Transform bodyRoot;
    [Tooltip("Enable gravity and dynamic rigidbodies so the inert body falls and settles naturally.")]
    [SerializeField] private bool enableBodyPhysics = true;

    [Header("SERVANT CREATED")]
    [SerializeField] private GameObject servantPrefab;
    [SerializeField] private Vector3 servantSpawnOffset = new Vector3(0f, 0.1f, 0f);

    private PrincessController princess;
    private bool hasBeenCorrupted;
    private Transform bodyRootOverride;
    private Transform physicsConfiguredRoot;
    private static int lastCorruptionInputFrame = -1;

    private void Awake()
    {
        bodyRootOverride = bodyRoot != null ? bodyRoot : transform;
        InferTypeFromObjectNameIfNeeded();
    }

    private void Start()
    {
        princess = FindAnyObjectByType<PrincessController>();
        ResolveServantPrefab();
        if (enableBodyPhysics) ConfigureBodyPhysics();
    }

    private void ConfigureBodyPhysics()
    {
        Transform root = GetBodyRootTransform();
        if (root == null || root == physicsConfiguredRoot) return;
        EnableBodyPhysics(root);
        physicsConfiguredRoot = root;
    }

    /// <summary>Turns the inert model into one dynamic physical prop without enabling AI.</summary>
    private static void EnableBodyPhysics(Transform root)
    {
        if (root == null) return;

        // An inert recruitable body is a single prop, not a living AI or a running animation.
        // Disable movement/animation components accidentally copied from a live servant prefab.
        NavMeshAgent[] agents = root.GetComponentsInChildren<NavMeshAgent>(true);
        foreach (NavMeshAgent agent in agents)
            if (agent != null && agent.enabled) agent.enabled = false;
        CharacterController[] controllers = root.GetComponentsInChildren<CharacterController>(true);
        foreach (CharacterController controller in controllers)
            if (controller != null && controller.enabled) controller.enabled = false;
        Animator[] animators = root.GetComponentsInChildren<Animator>(true);
        foreach (Animator anim in animators)
            if (anim != null) anim.enabled = false;

        // Use exactly one dynamic Rigidbody on the body's root. Dynamically simulating every
        // imported bone Rigidbody without a matching joint hierarchy can make the body explode apart.
        Rigidbody rootBody = root.GetComponent<Rigidbody>();
        if (rootBody == null) rootBody = root.gameObject.AddComponent<Rigidbody>();
        Rigidbody[] childBodies = root.GetComponentsInChildren<Rigidbody>(true);
        foreach (Rigidbody body in childBodies)
        {
            if (body == null || body == rootBody) continue;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            // Remove child Rigidbody components (not their GameObjects). Their colliders then
            // become part of the root body's collision hierarchy, so the inert model falls as one prop.
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = false;
            Object.Destroy(body);
        }

        MeshCollider[] meshColliders = root.GetComponentsInChildren<MeshCollider>(true);
        foreach (MeshCollider mesh in meshColliders)
        {
            if (mesh == null || mesh.convex) continue;
            // A non-convex MeshCollider cannot be attached to a dynamic Rigidbody.
            mesh.enabled = false;
        }

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        bool hasSolidCollider = false;
        foreach (Collider col in colliders)
        {
            if (col == null || !col.enabled || col.isTrigger) continue;
            if (col is MeshCollider mesh && !mesh.convex) continue;
            hasSolidCollider = true;
            break;
        }

        if (!hasSolidCollider)
        {
            CapsuleCollider capsule = root.GetComponent<CapsuleCollider>();
            if (capsule == null) capsule = root.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.center = new Vector3(0f, 0.5f, 0f);
            capsule.radius = 0.28f;
            capsule.height = 1f;
            capsule.isTrigger = false;
            capsule.enabled = true;
        }

        rootBody.isKinematic = false;
        rootBody.useGravity = true;
        rootBody.detectCollisions = true;
        rootBody.constraints &= ~(RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezePositionZ);
        rootBody.interpolation = RigidbodyInterpolation.Interpolate;
        rootBody.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rootBody.linearVelocity = Vector3.zero;
        rootBody.angularVelocity = Vector3.zero;
        rootBody.WakeUp();
        Physics.SyncTransforms();
    }

    private void Update()
    {
        if (hasBeenCorrupted || Time.timeScale <= 0f || !IsCorruptionInputAllowed())
            return;

        // Input is handled once globally, then routed to the closest interactable body.
        // This avoids relying on whichever body's Update happens to run first and prevents
        // multiple bodies consuming the same key press.
        if (lastCorruptionInputFrame == Time.frameCount)
            return;
        if (!GameInputBindings.WasPressedThisFrame(GameplayAction.CorruptBody))
            return;

        lastCorruptionInputFrame = Time.frameCount;
        if (princess == null) princess = FindAnyObjectByType<PrincessController>();
        if (princess == null) return;

        CorruptibleObject nearest = FindNearestBodyInRange(princess.transform.position);
        if (nearest != null)
            nearest.TryCorrupt();
    }

    private static bool IsCorruptionInputAllowed()
    {
        // Corruption shares the same interaction key as other gameplay actions. Do not let it
        // fire while TAB is assigning guard zones or while a blocking overlay owns that input.
        return !PauseManager.IsPaused && !GameOverManager.IsGameOver &&
               !CathedralMenuUI.IsOpen && !InventoryUI.IsOpen && !CoffinResourceInvestment.IsMenuOpen &&
               !ServantSystem.IsCommandMode && !BedSleepInteraction.IsMenuOpen;
    }

    private float GetInteractionDistance(Vector3 from)
    {
        Collider[] colliders = GetBodyRootTransform().GetComponentsInChildren<Collider>(true);
        float nearest = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger) continue;
            found = true;
            nearest = Mathf.Min(nearest, Vector3.Distance(from, col.ClosestPoint(from)));
        }
        return found ? nearest : Vector3.Distance(from, GetBodyRootTransform().position);
    }

    private CorruptibleObject FindNearestBodyInRange(Vector3 origin)
    {
        CorruptibleObject[] bodies = FindObjectsByType<CorruptibleObject>(FindObjectsSortMode.None);
        CorruptibleObject nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (CorruptibleObject body in bodies)
        {
            if (body == null || body.hasBeenCorrupted) continue;
            float distance = body.GetInteractionDistance(origin);
            if (distance <= body.interactionRange && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = body;
            }
        }
        return nearest;
    }

    private void TryCorrupt()
    {
        if (hasBeenCorrupted) return;
        ServantSystem system = ServantSystem.Instance;
        if (system == null)
        {
            Debug.LogWarning("Aucun ServantSystem actif dans la scène : impossible de corrompre ce corps.", this);
            return;
        }

        if (system.TryCorruptBody(this, out ServantController recruitedServant) && recruitedServant != null)
            Debug.Log(GetBodyTypeDisplayName() + " a été corrompu : " + recruitedServant.name + " a rejoint l'escouade.");
    }

    /// <summary>Called by ServantSystem after the servant has been created and the cost paid.</summary>
    public void CompleteCorruption()
    {
        if (hasBeenCorrupted) return;
        hasBeenCorrupted = true;
        Transform root = GetBodyRootTransform();
        if (root != null) Destroy(root.gameObject);
    }

    private void ResolveServantPrefab()
    {
        ResolveServantPrefabForConversion();
    }

    /// <summary>Resolves the exact live prefab from the body, ServantSystem, or Core registry.</summary>
    public GameObject ResolveServantPrefabForConversion()
    {
        if (servantPrefab != null)
            return servantPrefab;

        if (ServantSystem.Instance != null)
            servantPrefab = ServantSystem.Instance.GetRegisteredServantPrefab(servantType);

        if (servantPrefab == null)
        {
            CathedralCore core = FindAnyObjectByType<CathedralCore>();
            if (core != null)
                servantPrefab = core.GetServantPrefabForType(servantType);
        }

        // Keep the inert body's type authoritative; do not silently mask an incorrectly
        // assigned live prefab. ServantSystem validates the pairing before consuming Flesh.
        return servantPrefab;
    }

    private void InferTypeFromObjectNameIfNeeded()
    {
        if (!inferTypeFromName) return;
        string original = bodyRootOverride != null ? bodyRootOverride.name : name;
        string label = original.ToLowerInvariant();
        // Distinctive words may appear inside a longer name; short/ambiguous ones (axe, heal,
        // range) must be whole words, otherwise "Orange" or "Maxed" would change the type.
        if (label.Contains("umbrella") || NameHasWord(original, "heal")) servantType = ServantController.ServantType.Umbrella;
        else if (label.Contains("shovel") || NameHasWord(original, "range")) servantType = ServantController.ServantType.Shovel;
        else if (label.Contains("teddy") || NameHasWord(original, "axe")) servantType = ServantController.ServantType.Axe;
        // The type comes from this inert body's configuration/name, not from a possibly
        // misassigned live prefab reference.
    }

    /// <summary>True when the name contains the word as a whole token (split on non-letters and camelCase).</summary>
    private static bool NameHasWord(string objectName, string word)
    {
        if (string.IsNullOrEmpty(objectName) || string.IsNullOrEmpty(word)) return false;
        System.Text.StringBuilder token = new System.Text.StringBuilder();
        for (int i = 0; i <= objectName.Length; i++)
        {
            char c = i < objectName.Length ? objectName[i] : ' ';
            bool isLetter = char.IsLetter(c);
            bool startsNewWord = isLetter && char.IsUpper(c) && token.Length > 0 && char.IsLower(token[token.Length - 1]);
            if (!isLetter || startsNewWord)
            {
                if (token.Length > 0 && string.Equals(token.ToString(), word, System.StringComparison.OrdinalIgnoreCase))
                    return true;
                token.Length = 0;
            }
            if (isLetter) token.Append(c);
        }
        return false;
    }

    public void SetBodyRoot(Transform root)
    {
        if (root == null) return;
        bodyRootOverride = root;
        if (enableBodyPhysics) ConfigureBodyPhysics();
    }

    public Transform GetBodyRootTransform()
    {
        return bodyRootOverride != null ? bodyRootOverride : (bodyRoot != null ? bodyRoot : transform);
    }

    public void SetServantPrefab(GameObject prefab)
    {
        if (prefab == null || hasBeenCorrupted) return;
        servantPrefab = prefab;
        // Preserve this body's type. A wrong live prefab is rejected by ServantSystem before
        // the player pays any Flesh.
        Transform bodyRootTransform = GetBodyRootTransform();
        if (bodyRootTransform != null) bodyRootTransform.name = "Corruptible " + GetBodyTypeDisplayName();
    }

    /// <summary>Reinitializes a spawned inert body when its matching servant has been defeated.</summary>
    public void InitializeFromDefeatedServant(ServantController.ServantType type, GameObject matchingServantPrefab)
    {
        servantType = type;
        hasBeenCorrupted = false;
        if (matchingServantPrefab != null) servantPrefab = matchingServantPrefab;
        bodyRootOverride = bodyRoot != null ? bodyRoot : transform;
        ResolveServantPrefabForConversion();
        if (bodyRootOverride != null)
            bodyRootOverride.name = "Corruptible " + GetBodyTypeDisplayName();
        if (enableBodyPhysics) ConfigureBodyPhysics();
    }

    public string GetBodyTypeDisplayName()
    {
        switch (servantType)
        {
            case ServantController.ServantType.Shovel: return "Shovel";
            case ServantController.ServantType.Umbrella: return "Umbrella";
            default: return "Axe";
        }
    }

    public ServantController.ServantType GetServantType() => servantType;
    public bool IsCorrupted() => hasBeenCorrupted;
    public GameObject GetServantPrefab() => ResolveServantPrefabForConversion();
    public int GetFleshRequired() => Mathf.Max(0, fleshRequired);
    public float GetInteractionRange() => Mathf.Max(0.1f, interactionRange);
    public Vector3 GetServantSpawnOffset() => servantSpawnOffset;
}
