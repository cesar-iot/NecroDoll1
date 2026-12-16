using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class CathedralCore : MonoBehaviour
{
    private bool hasAnnouncedUnderAttack;
    private bool hasAnnouncedCriticalHealth;
    [Header("CORE HEALTH")]
    [SerializeField] private float maxHealth = 500f;

    [Header("FLESH FARM")]
    [SerializeField] private float startingProductionPerSecond = 1f;
    [SerializeField] private float productionPerLevel = 0.5f;
    [SerializeField] private int startingStorageCapacity = 50;
    [SerializeField] private int storagePerLevel = 25;

    [Header("FLESH FARM UPGRADE")]
    [SerializeField] private int startingUpgradeCost = 50;
    [SerializeField] private float upgradeCostMultiplier = 1.5f;

    [Header("CRAFTING — CORRUPTIBLE BODY PREFABS (one prefab per type)")]
    [Tooltip("All three type-specific body prefabs are required. Each prefab needs a CorruptibleObject component.")]
    [SerializeField, InspectorName("Corruptible Axe Prefab")] private GameObject corruptibleAxePrefab;
    [SerializeField, InspectorName("Corruptible Shovel Prefab")] private GameObject corruptibleRangePrefab;
    [SerializeField, InspectorName("Corruptible Umbrella Prefab")] private GameObject corruptibleHealPrefab;
    // Legacy serialized slot kept hidden only so older scene data can be inspected/migrated safely.
    // It is intentionally never used as a shared fallback: crafting always requires the correct type-specific prefab.
    [SerializeField, HideInInspector] private GameObject corruptibleObjectPrefab;
    [Tooltip("Optional location around which bodies will spawn. If empty, the Core's fallback offset is used.")]
    [SerializeField] private Transform corruptibleSpawnPoint;
    [SerializeField] private Vector3 fallbackSpawnOffset = new Vector3(2f, 0.2f, 0f);
    [SerializeField, Min(0f)] private float spawnScatterRadius = 0.8f;

    [Header("SERVANT PREFABS — AXE / SHOVEL / UMBRELLA")]
    [SerializeField, InspectorName("Axe Servant Prefab")] private GameObject teddyServantPrefab;
    [SerializeField] private GameObject shovelServantPrefab;
    [SerializeField] private GameObject umbrellaServantPrefab;

    [Header("CORRUPTIBLE BODY COSTS")]
    [Tooltip("A number of Axe materials is spent to craft one Corruptible Axe body.")]
    [SerializeField, Min(1)] private int axeMaterialsPerBody = 10;
    [Tooltip("A number of Shovel materials is spent to craft one Corruptible Shovel body.")]
    [SerializeField, InspectorName("Shovel Materials Per Body"), Min(1)] private int rangeMaterialsPerBody = 10;
    [Tooltip("A number of Umbrella materials is spent to craft one Corruptible Umbrella body.")]
    [SerializeField, InspectorName("Umbrella Materials Per Body"), Min(1)] private int healMaterialsPerBody = 10;

    private float currentHealth;
    private float storedFlesh;
    private int farmLevel = 1;
    private int currentUpgradeCost;
    private bool destroyed;
    private DollController doll;

    // Material stock stored inside the Core, not in the player's carried inventory.
    private int storedTeddyMaterials;
    private int storedShovelMaterials;
    private int storedUmbrellaMaterials;
    private bool materialStockLoaded;
    private bool coreStateLoaded;
    private CathedralMenuUI cathedralMenuUI;

    // These values are used by the existing Core upgrade UI.
    private float bonusMaxHealth;
    private float damageReduction;

    private void Awake()
    {
        currentHealth = maxHealth;
        currentUpgradeCost = startingUpgradeCost;
    }

    private void Start()
    {
        cathedralMenuUI = GetComponent<CathedralMenuUI>();
        doll = FindAnyObjectByType<DollController>();
        if (SaveManager.Instance != null &&
            SaveManager.Instance.HasSave &&
            SaveManager.Instance.CurrentSave != null)
        {
            LoadFromSave(SaveManager.Instance.CurrentSave);
        }
        else
        {
            // Start from the Inspector defaults in a genuinely new game.
            materialStockLoaded = true;
            coreStateLoaded = true;
        }

        if (ServantSystem.Instance != null)
        {
            ServantSystem.Instance.RegisterServantPrefab(ServantController.ServantType.Axe, teddyServantPrefab);
            ServantSystem.Instance.RegisterServantPrefab(ServantController.ServantType.Shovel, shovelServantPrefab);
            ServantSystem.Instance.RegisterServantPrefab(ServantController.ServantType.Umbrella, umbrellaServantPrefab);
        }

        ValidateCraftingPrefabs();
        StartCoroutine(RestoreCorruptibleBodiesAfterInitialization());
    }

    private void Update()
    {
        if (destroyed)
            return;

        ProduceFlesh();
        HandleInteraction();
    }

    private void ValidateCraftingPrefabs()
    {
        if (corruptibleObjectPrefab != null &&
            corruptibleAxePrefab == null && corruptibleRangePrefab == null && corruptibleHealPrefab == null)
            Debug.LogWarning("CathedralCore : l'ancien champ partagé 'Corruptible Object Prefab' est ignoré. Assigne les 3 prefabs spécifiques Axe, Shovel et Umbrella dans la section CRAFTING.", this);

        ValidateCraftingSlot("Axe", corruptibleAxePrefab, teddyServantPrefab, ServantController.ServantType.Axe);
        ValidateCraftingSlot("Shovel", corruptibleRangePrefab, shovelServantPrefab, ServantController.ServantType.Shovel);
        ValidateCraftingSlot("Umbrella", corruptibleHealPrefab, umbrellaServantPrefab, ServantController.ServantType.Umbrella);
    }

    private void ValidateCraftingSlot(string label, GameObject bodyPrefab, GameObject servantPrefab,
        ServantController.ServantType expectedType)
    {
        if (bodyPrefab == null)
        {
            Debug.LogWarning("CathedralCore : assigne le champ Corruptible " + label + " Prefab dans l'Inspector.", this);
        }
        else if (bodyPrefab.GetComponentInChildren<CorruptibleObject>(true) == null)
        {
            Debug.LogError("CathedralCore : le prefab de corps " + label + " n'a pas CorruptibleObject.", bodyPrefab);
        }
        else if (!TryGetBodyPrefabType(bodyPrefab, out ServantController.ServantType bodyType) || bodyType != expectedType)
        {
            Debug.LogError("CathedralCore : le prefab Corruptible " + label + " ne correspond pas au type attendu. Vérifie le nom du prefab et CorruptibleObject > Servant Type.", bodyPrefab);
        }

        if (servantPrefab == null)
        {
            Debug.LogWarning("CathedralCore : assigne le champ " + label + " Servant Prefab dans l'Inspector.", this);
            return;
        }
        ServantController liveDefinition = servantPrefab.GetComponent<ServantController>();
        if (liveDefinition == null)
        {
            bool nested = servantPrefab.GetComponentInChildren<ServantController>(true) != null;
            Debug.LogError("CathedralCore : le prefab vivant " + servantPrefab.name + (nested
                ? " doit avoir ServantController sur sa racine, pas sur un enfant."
                : " doit avoir ServantController sur sa racine."), servantPrefab);
        }
        else if (liveDefinition.GetServantType() != expectedType)
        {
            Debug.LogError("CathedralCore : le prefab vivant du slot " + label + " est typé " + liveDefinition.GetServantType() + ". Vérifie ServantController > Servant Type.", servantPrefab);
        }
    }

    private void ProduceFlesh()
    {
        float capacity = GetStorageCapacity();
        if (storedFlesh >= capacity)
            return;

        storedFlesh += GetProductionPerSecond() * Time.deltaTime;
        storedFlesh = Mathf.Min(storedFlesh, capacity);
    }

    private void HandleInteraction()
    {
        // A nearby bed reserves only the shared Collect/R key through GameInputBindings.
        // Do not block unrelated Core actions such as the U upgrade key.
        if (!MenuInputController.CanUseWorldInteractions)
            return;

        if (doll == null)
            doll = FindAnyObjectByType<DollController>();

        if (doll == null)
            return;

        if (cathedralMenuUI == null)
            cathedralMenuUI = GetComponent<CathedralMenuUI>();

        // CathedralMenuUI is the only source of Core interaction range. No hidden fallback
        // radius, collider-distance rule, or alternate interaction point is used here.
        if (cathedralMenuUI == null)
            return;

        if (!cathedralMenuUI.IsPlayerWithinInteractionRange())
            return;

        if (Keyboard.current == null)
            return;

        // The bed owns the shared Collect/R action while it has interaction priority. The Core
        // may still accept its distinct upgrade key when both objects are nearby.
        float standardPickupDistanceSqr = LootPickup.GetNearestCandidateDistance(doll.transform);
        float legacyPickupDistanceSqr = MaterialLootPickup.GetNearestCandidateDistance(doll.transform);
        bool pickupInRange = !float.IsInfinity(standardPickupDistanceSqr) && !float.IsNaN(standardPickupDistanceSqr);
        bool legacyPickupInRange = !float.IsInfinity(legacyPickupDistanceSqr) && !float.IsNaN(legacyPickupDistanceSqr);
        bool anotherPickupOwnsCollectKey = BedSleepInteraction.ShouldReserveInteractKey || pickupInRange || legacyPickupInRange;
        if (GameInputBindings.WasPressedThisFrame(GameplayAction.CollectCoreFlesh) &&
            !anotherPickupOwnsCollectKey && WorldInteractionUtility.TryClaimCollectActionThisFrame())
            CollectStoredFlesh();

        if (GameInputBindings.WasPressedThisFrame(GameplayAction.UpgradeCoreFarm))
            UpgradeFarm();
    }

    public bool CanCollectStoredFlesh()
    {
        return !destroyed && storedFlesh >= 1f && FleshManager.Instance != null;
    }

    public void CollectStoredFleshFromMenu() => CollectStoredFlesh();

    private void CollectStoredFlesh()
    {
        if (storedFlesh <= 0f || FleshManager.Instance == null)
            return;

        int amount = Mathf.FloorToInt(storedFlesh);
        if (amount <= 0)
            return;

        // Update Core storage before AddFlesh triggers an immediate save.
        storedFlesh -= amount;
        FleshManager.Instance.AddFlesh(amount);
        Debug.Log("Collected " + amount + " Flesh from the Cathedral Core.");
    }

    private void UpgradeFarm()
    {
        if (FleshManager.Instance == null)
            return;

        if (!FleshManager.Instance.RemoveFlesh(currentUpgradeCost))
        {
            Debug.Log("Not enough Flesh to upgrade the Cathedral Core.");
            return;
        }

        TryUpgradeFarmWithoutPayment();
    }

    /// <summary>Deposits all carried enemy materials into the Core's stored material stock.</summary>
    public bool DepositMaterialsFromInventory()
    {
        if (destroyed)
            return false;

        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null)
        {
            Debug.LogWarning("Cathedral Core: InventoryManager is missing.");
            return false;
        }

        int teddy = inventory.GetAxeMaterial();
        int shovel = inventory.GetShovelMaterial();
        int umbrella = inventory.GetUmbrellaMaterial();

        if (teddy <= 0 && shovel <= 0 && umbrella <= 0)
        {
            Debug.Log("You are not carrying any materials to deposit.");
            return false;
        }

        if (!inventory.TryRemoveMaterials(teddy, shovel, umbrella, false))
        {
            Debug.LogWarning("Cathedral Core: inventory changed before the deposit could complete.");
            return false;
        }

        storedTeddyMaterials += teddy;
        storedShovelMaterials += shovel;
        storedUmbrellaMaterials += umbrella;
        SaveMaterialStock();

        Debug.Log("Matériaux transférés à la réserve du noyau : Axe " + teddy + ", Shovel " + shovel + ", Umbrella " + umbrella + ".");
        return true;
    }

    // Crafting consumes ONLY resources stored in the Core. Carried materials are
    // automatically transferred into the Core when its menu opens (no separate deposit button).
    public bool TryCraftAxeObject() => TryCraftSingleMaterialBody("Axe", ServantController.ServantType.Axe, teddyServantPrefab, MaterialType.AxeMaterial, GetAxeBodyCost());
    public bool TryCraftRangeObject() => TryCraftSingleMaterialBody("Shovel", ServantController.ServantType.Shovel, shovelServantPrefab, MaterialType.ShovelMaterial, GetRangeBodyCost());
    public bool TryCraftHealObject() => TryCraftSingleMaterialBody("Umbrella", ServantController.ServantType.Umbrella, umbrellaServantPrefab, MaterialType.UmbrellaMaterial, GetHealBodyCost());

    // Backward-compatible wrappers for existing scene/prefab scripts.
    public bool TryCraftTeddyObject() => TryCraftAxeObject();
    public bool TryCraftShovelObject() => TryCraftRangeObject();
    public bool TryCraftUmbrellaObject() => TryCraftHealObject();

    private GameObject GetCorruptiblePrefab(ServantController.ServantType type)
    {
        switch (type)
        {
            case ServantController.ServantType.Shovel: return corruptibleRangePrefab;
            case ServantController.ServantType.Umbrella: return corruptibleHealPrefab;
            default: return corruptibleAxePrefab;
        }
    }

    private GameObject GetAnyCorruptiblePrefab()
    {
        if (corruptibleAxePrefab != null) return corruptibleAxePrefab;
        if (corruptibleRangePrefab != null) return corruptibleRangePrefab;
        return corruptibleHealPrefab;
    }

    private static bool TryGetBodyPrefabType(GameObject prefab, out ServantController.ServantType type)
    {
        type = ServantController.ServantType.Axe;
        if (prefab == null) return false;
        CorruptibleObject definition = prefab.GetComponentInChildren<CorruptibleObject>(true);
        if (definition == null) return false;

        // Match the name root that CorruptibleObject itself uses during Awake. Do not infer from
        // the prefab asset name if its component is on a generic child; that can hide a bad setup.
        string label = definition.GetBodyRootTransform().name.ToLowerInvariant();
        bool saysUmbrella = label.Contains("umbrella") || label.Contains("heal");
        bool saysShovel = label.Contains("shovel") || label.Contains("range");
        bool saysAxe = label.Contains("axe") || label.Contains("teddy");
        int matches = (saysUmbrella ? 1 : 0) + (saysShovel ? 1 : 0) + (saysAxe ? 1 : 0);
        if (matches == 1)
        {
            if (saysUmbrella) type = ServantController.ServantType.Umbrella;
            else if (saysShovel) type = ServantController.ServantType.Shovel;
            else type = ServantController.ServantType.Axe;
            return true;
        }
        if (matches > 1) return false;

        type = definition.GetServantType();
        return true;
    }

    public static bool TryValidateCorruptiblePrefabType(GameObject prefab, ServantController.ServantType expectedType)
    {
        return TryGetBodyPrefabType(prefab, out ServantController.ServantType configuredType) &&
               configuredType == expectedType;
    }

    /// <summary>Returns the configured inert body prefab matching a servant type.</summary>
    public GameObject GetCorruptibleBodyPrefab(ServantController.ServantType type)
    {
        return GetCorruptiblePrefab(type);
    }

    /// <summary>Returns the registered authored servant prefab used by corruption and death recovery.</summary>
    public GameObject GetServantPrefabForType(ServantController.ServantType type)
    {
        return GetServantPrefab(type);
    }

    private bool TryCraftSingleMaterialBody(
        string bodyType,
        ServantController.ServantType servantType,
        GameObject servantPrefab,
        MaterialType materialType,
        int cost)
    {
        if (destroyed)
        {
            Debug.LogWarning("Impossible de fabriquer un corps : le noyau est détruit.");
            return false;
        }

        GameObject bodyPrefab = GetCorruptiblePrefab(servantType);
        if (bodyPrefab == null)
        {
            Debug.LogError("CathedralCore : assigne le prefab de corps corruptible spécifique " + bodyType + " dans la section CRAFTING de l'Inspector.");
            return false;
        }
        if (servantPrefab == null)
        {
            Debug.LogError("CathedralCore : prefab du serviteur " + bodyType + " manquant.");
            return false;
        }
        ServantController liveDefinition = servantPrefab.GetComponent<ServantController>();
        if (liveDefinition == null)
        {
            ServantController nestedController = servantPrefab.GetComponentInChildren<ServantController>(true);
            if (nestedController != null)
                Debug.LogError("CathedralCore : déplace ServantController sur la racine du prefab vivant " + servantPrefab.name + " (actuellement sur un enfant). La fabrication est annulée.", nestedController);
            else
                Debug.LogError("CathedralCore : le prefab vivant " + servantPrefab.name + " doit contenir ServantController sur sa racine. La fabrication est annulée.", this);
            return false;
        }
        if (liveDefinition.GetServantType() != servantType)
        {
            Debug.LogError("CathedralCore : le prefab vivant assigné au slot " + bodyType + " est de type " + liveDefinition.GetServantType() + ". Vérifie les slots AXE / SHOVEL / UMBRELLA dans l'Inspector. Fabrication annulée.", servantPrefab);
            return false;
        }
        if (!TryGetBodyPrefabType(bodyPrefab, out ServantController.ServantType bodyPrefabType))
        {
            Debug.LogError("Le prefab de corps " + bodyType + " doit contenir un CorruptibleObject avec un nom/type identifiable.", bodyPrefab);
            return false;
        }
        if (bodyPrefabType != servantType)
        {
            Debug.LogError("CathedralCore : le prefab de corps assigné au slot " + bodyType + " est configuré pour " + bodyPrefabType + ". Corrige le champ Servant Type du prefab ou son nom, puis réessaie.", bodyPrefab);
            return false;
        }

        cost = Mathf.Max(1, cost);
        int coreStock = GetCoreStoredMaterial(materialType);
        if (coreStock < cost)
        {
            Debug.Log("Le noyau doit contenir " + cost + " matériaux " + GetMaterialDisplayName(materialType) + " pour fabriquer un corps " + bodyType + ". Stock actuel : " + coreStock + ".");
            return false;
        }

        Vector3 basePosition = corruptibleSpawnPoint != null
            ? corruptibleSpawnPoint.position
            : transform.position + transform.TransformDirection(fallbackSpawnOffset);
        Quaternion rotation = corruptibleSpawnPoint != null ? corruptibleSpawnPoint.rotation : transform.rotation;
        Vector2 scatter = Random.insideUnitCircle * spawnScatterRadius;
        Vector3 spawnPosition = basePosition + new Vector3(scatter.x, 0f, scatter.y);

        GameObject bodyInstance = Instantiate(bodyPrefab, spawnPosition, rotation);
        Physics.SyncTransforms();
        CorruptibleObject body = bodyInstance.GetComponent<CorruptibleObject>();
        if (body == null) body = bodyInstance.GetComponentInChildren<CorruptibleObject>(true);
        if (body == null)
        {
            Destroy(bodyInstance);
            Debug.LogError("Le prefab instancié ne contient pas de CorruptibleObject.");
            return false;
        }

        body.SetBodyRoot(bodyInstance.transform);
        if (body.GetServantType() != servantType)
        {
            Destroy(bodyInstance);
            Debug.LogError("CathedralCore : le corps instancié est typé " + body.GetServantType() + " au lieu de " + servantType + ". Vérifie CorruptibleObject > Servant Type et Body Root dans le prefab " + bodyPrefab.name + ". Aucun matériau n'a été consommé.", bodyPrefab);
            return false;
        }
        body.SetServantPrefab(servantPrefab);
        bodyInstance.name = "Corruptible " + bodyType;
        GroundMovementUtility.TrySnapToGround(bodyInstance.transform, 10f, 35f, 0.025f, 2.5f);

        // Charge only the Core stock, after successful creation/validation.
        if (GetCoreStoredMaterial(materialType) < cost)
        {
            Destroy(bodyInstance);
            Debug.LogWarning("Le stock du noyau a changé pendant la fabrication ; aucun matériau n'a été consommé.");
            return false;
        }
        SetCoreStoredMaterial(materialType, GetCoreStoredMaterial(materialType) - cost);
        SaveMaterialStock();
        Debug.Log("Corruptible " + bodyType + " créé. Le noyau a dépensé " + cost + " matériaux " + GetMaterialDisplayName(materialType) + ". Approche-toi du corps et appuie sur G en dépensant de la chair pour le recruter.");
        return true;
    }

    // Legacy API retained for compatibility; resource availability for crafting means the Core's own reserve only.
    public int GetAvailableMaterial(MaterialType type) => GetCoreStoredMaterial(type);

    public int GetCarriedMaterial(MaterialType type)
    {
        InventoryManager inventory = InventoryManager.Instance;
        if (inventory == null) return 0;
        switch (type)
        {
            case MaterialType.AxeMaterial: return inventory.GetAxeMaterial();
            case MaterialType.ShovelMaterial: return inventory.GetShovelMaterial();
            case MaterialType.UmbrellaMaterial: return inventory.GetUmbrellaMaterial();
            default: return 0;
        }
    }

    public int GetCoreStoredMaterial(MaterialType type)
    {
        switch (type)
        {
            case MaterialType.AxeMaterial: return storedTeddyMaterials;
            case MaterialType.ShovelMaterial: return storedShovelMaterials;
            case MaterialType.UmbrellaMaterial: return storedUmbrellaMaterials;
            default: return 0;
        }
    }

    private void SetCoreStoredMaterial(MaterialType type, int amount)
    {
        amount = Mathf.Max(0, amount);
        switch (type)
        {
            case MaterialType.AxeMaterial: storedTeddyMaterials = amount; break;
            case MaterialType.ShovelMaterial: storedShovelMaterials = amount; break;
            case MaterialType.UmbrellaMaterial: storedUmbrellaMaterials = amount; break;
        }
    }

    public static string GetMaterialDisplayName(MaterialType type)
    {
        switch (type)
        {
            case MaterialType.AxeMaterial: return "Axe";
            case MaterialType.ShovelMaterial: return "Shovel";
            case MaterialType.UmbrellaMaterial: return "Umbrella";
            default: return "inconnu";
        }
    }

    public int GetAxeBodyCost() => Mathf.Max(1, axeMaterialsPerBody);
    public int GetRangeBodyCost() => Mathf.Max(1, rangeMaterialsPerBody);
    public int GetHealBodyCost() => Mathf.Max(1, healMaterialsPerBody);

    /// <summary>Reads the flesh price from the matching inert-body prefab so the UI describes the actual recipe.</summary>
    public int GetFleshRequiredForBody(ServantController.ServantType type)
    {
        GameObject prefab = GetCorruptiblePrefab(type);
        CorruptibleObject body = prefab != null ? prefab.GetComponentInChildren<CorruptibleObject>(true) : null;
        return body != null ? Mathf.Max(0, body.GetFleshRequired()) : 10;
    }

    public bool CanCraftAxeObject() => CanCraftSingleMaterialBody(GetCorruptiblePrefab(ServantController.ServantType.Axe), teddyServantPrefab, ServantController.ServantType.Axe, MaterialType.AxeMaterial, GetAxeBodyCost());
    public bool CanCraftRangeObject() => CanCraftSingleMaterialBody(GetCorruptiblePrefab(ServantController.ServantType.Shovel), shovelServantPrefab, ServantController.ServantType.Shovel, MaterialType.ShovelMaterial, GetRangeBodyCost());
    public bool CanCraftHealObject() => CanCraftSingleMaterialBody(GetCorruptiblePrefab(ServantController.ServantType.Umbrella), umbrellaServantPrefab, ServantController.ServantType.Umbrella, MaterialType.UmbrellaMaterial, GetHealBodyCost());
    public bool CanCraftTeddyObject() => CanCraftAxeObject();
    public bool CanCraftShovelObject() => CanCraftRangeObject();
    public bool CanCraftUmbrellaObject() => CanCraftHealObject();
    public bool CanDepositMaterials() => InventoryManager.Instance != null && (InventoryManager.Instance.GetAxeMaterial() > 0 || InventoryManager.Instance.GetShovelMaterial() > 0 || InventoryManager.Instance.GetUmbrellaMaterial() > 0);

    private bool CanCraftSingleMaterialBody(GameObject bodyPrefab, GameObject servantPrefab,
        ServantController.ServantType expectedType, MaterialType type, int cost)
    {
        if (destroyed || bodyPrefab == null || servantPrefab == null)
            return false;
        if (!TryGetBodyPrefabType(bodyPrefab, out ServantController.ServantType bodyType) || bodyType != expectedType)
            return false;

        ServantController definition = servantPrefab.GetComponent<ServantController>();
        return definition != null && definition.GetServantType() == expectedType &&
               GetCoreStoredMaterial(type) >= cost;
    }

    public string GetAxeRecipeLabel() => "CORPS CORRUPTIBLE AXE — " + GetAxeBodyCost() + " MATÉRIAUX AXE (réserve du noyau : " + GetCoreStoredMaterial(MaterialType.AxeMaterial) + ")";
    public string GetRangeRecipeLabel() => "CORPS CORRUPTIBLE SHOVEL — " + GetRangeBodyCost() + " MATÉRIAUX SHOVEL (réserve du noyau : " + GetCoreStoredMaterial(MaterialType.ShovelMaterial) + ")";
    public string GetHealRecipeLabel() => "CORPS CORRUPTIBLE UMBRELLA — " + GetHealBodyCost() + " MATÉRIAUX UMBRELLA (réserve du noyau : " + GetCoreStoredMaterial(MaterialType.UmbrellaMaterial) + ")";
    public string GetTeddyRecipeLabel() => GetAxeRecipeLabel();
    public string GetShovelRecipeLabel() => GetRangeRecipeLabel();
    public string GetUmbrellaRecipeLabel() => GetHealRecipeLabel();
    public int GetTeddyRecipeTotal() => GetAxeBodyCost();
    public int GetShovelRecipeTotal() => GetRangeBodyCost();
    public int GetUmbrellaRecipeTotal() => GetHealBodyCost();
    public int GetStoredAxeMaterials() => storedTeddyMaterials;
    public int GetStoredRangeMaterials() => storedShovelMaterials;
    public int GetStoredHealMaterials() => storedUmbrellaMaterials;
    public int GetStoredTeddyMaterials() => storedTeddyMaterials;
    public int GetStoredShovelMaterials() => storedShovelMaterials;
    public int GetStoredUmbrellaMaterials() => storedUmbrellaMaterials;

    public void LoadFromSave(SaveData data)
    {
        if (data == null)
        {
            materialStockLoaded = true;
            coreStateLoaded = true;
            return;
        }

        // Keep player-carried materials and Core storage as separate inventories.
        storedTeddyMaterials = Mathf.Max(0, data.coreTeddyMaterials);
        storedShovelMaterials = Mathf.Max(0, data.coreShovelMaterials);
        storedUmbrellaMaterials = Mathf.Max(0, data.coreUmbrellaMaterials);
        materialStockLoaded = true;

        if (data.hasCoreState)
        {
            farmLevel = Mathf.Max(1, data.coreFarmLevel);
            currentUpgradeCost = data.coreUpgradeCost > 0
                ? data.coreUpgradeCost
                : startingUpgradeCost;
            bonusMaxHealth = Mathf.Max(0f, data.coreBonusMaxHealth);
            damageReduction = Mathf.Clamp(data.coreDamageReduction, 0f, 0.75f);

            currentHealth = Mathf.Clamp(data.coreCurrentHealth, 0f, GetEffectiveMaxHealth());
            storedFlesh = Mathf.Clamp(data.coreStoredFlesh, 0f, GetStorageCapacity());
            destroyed = data.coreDestroyed || currentHealth <= 0f;
        }
        else
        {
            // Older saves never captured these values. Preserve the configured defaults.
            currentHealth = maxHealth;
            storedFlesh = 0f;
            farmLevel = 1;
            currentUpgradeCost = startingUpgradeCost;
            bonusMaxHealth = 0f;
            damageReduction = 0f;
            destroyed = false;
        }

        coreStateLoaded = true;
    }

    // Backward-compatible name used by earlier versions of the production integration.
    public void LoadMaterialStockFromSave(SaveData data)
    {
        LoadFromSave(data);
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null || !coreStateLoaded || !materialStockLoaded)
            return;

        data.coreTeddyMaterials = storedTeddyMaterials;
        data.coreShovelMaterials = storedShovelMaterials;
        data.coreUmbrellaMaterials = storedUmbrellaMaterials;

        data.hasCoreState = true;
        data.coreCurrentHealth = currentHealth;
        data.coreStoredFlesh = storedFlesh;
        data.coreFarmLevel = farmLevel;
        data.coreUpgradeCost = currentUpgradeCost;
        data.coreBonusMaxHealth = bonusMaxHealth;
        data.coreDamageReduction = damageReduction;
        data.coreDestroyed = destroyed;

        List<CorruptibleBodySaveState> bodies = new List<CorruptibleBodySaveState>();
        CorruptibleObject[] existingBodies = FindObjectsByType<CorruptibleObject>(FindObjectsSortMode.None);
        foreach (CorruptibleObject body in existingBodies)
        {
            if (body == null || body.IsCorrupted()) continue;
            GameObject servantPrefab = body.GetServantPrefab();
            ServantController servantDefinition = servantPrefab != null ? servantPrefab.GetComponentInChildren<ServantController>(true) : null;
            if (servantDefinition == null) continue;
            Transform bodyRoot = body.GetBodyRootTransform();
            if (bodyRoot == null) bodyRoot = body.transform;
            Vector3 p = bodyRoot.position;
            Vector3 scale = bodyRoot.localScale;
            bodies.Add(new CorruptibleBodySaveState { servantType = (int)servantDefinition.GetServantType(), x = p.x, y = p.y, z = p.z, yaw = bodyRoot.eulerAngles.y, scaleX = scale.x, scaleY = scale.y, scaleZ = scale.z });
        }
        data.hasCorruptibleObjectSnapshot = true;
        data.corruptibleBodies = bodies.ToArray();
    }

    private System.Collections.IEnumerator RestoreCorruptibleBodiesAfterInitialization()
    {
        yield return null;
        yield return null;

        SaveData data = SaveManager.Instance != null && SaveManager.Instance.HasSave
            ? SaveManager.Instance.CurrentSave : null;

        if (data != null && data.hasCorruptibleObjectSnapshot && GetAnyCorruptiblePrefab() != null)
        {
            CorruptibleObject[] existing = FindObjectsByType<CorruptibleObject>(FindObjectsSortMode.None);
            foreach (CorruptibleObject body in existing)
            {
                if (body != null && !body.IsCorrupted())
                {
                    Transform bodyRoot = body.GetBodyRootTransform();
                    if (bodyRoot == null) bodyRoot = body.transform;
                    Destroy(bodyRoot.gameObject);
                }
            }

            if (data.corruptibleBodies != null)
            {
                foreach (CorruptibleBodySaveState state in data.corruptibleBodies)
                {
                    if (state == null) continue;
                    ServantController.ServantType type = (ServantController.ServantType)Mathf.Clamp(state.servantType, 0, 2);
                    GameObject servantPrefab = GetServantPrefab(type);
                    GameObject bodyPrefab = GetCorruptiblePrefab(type);
                    if (servantPrefab == null || bodyPrefab == null) continue;

                    Vector3 position = new Vector3(state.x, state.y, state.z);
                    GameObject instance = Instantiate(bodyPrefab, position, Quaternion.Euler(0f, state.yaw, 0f));
                    CorruptibleObject body = instance.GetComponent<CorruptibleObject>();
                    if (body == null) body = instance.GetComponentInChildren<CorruptibleObject>(true);
                    if (body == null)
                    {
                        Destroy(instance);
                        continue;
                    }

                    body.SetBodyRoot(instance.transform);
                    body.SetServantPrefab(servantPrefab);
                    instance.name = "Corruptible " + body.GetBodyTypeDisplayName();
                    Vector3 savedScale = new Vector3(state.scaleX, state.scaleY, state.scaleZ);
                    if (Mathf.Abs(savedScale.x) < 0.001f || Mathf.Abs(savedScale.y) < 0.001f || Mathf.Abs(savedScale.z) < 0.001f)
                        savedScale = bodyPrefab.transform.localScale;
                    instance.transform.localScale = savedScale;
                    Physics.SyncTransforms();
                    // CorruptibleObject uses dynamic Rigidbody physics. Leave the saved spawn
                    // height intact so the body falls and settles naturally instead of teleporting.
                }
            }
        }

        if (destroyed)
        {
            yield return null;
            GameOverManager.TriggerGameOver("Le noyau de la cathédrale a été détruit.");
        }
    }

    private GameObject GetServantPrefab(ServantController.ServantType type)
    {
        switch (type)
        {
            case ServantController.ServantType.Shovel: return shovelServantPrefab;
            case ServantController.ServantType.Umbrella: return umbrellaServantPrefab;
            default: return teddyServantPrefab;
        }
    }

    // Backward-compatible name used by earlier versions of the production integration.
    public void WriteMaterialStockToSave(SaveData data)
    {
        if (data == null || !materialStockLoaded)
            return;

        data.coreTeddyMaterials = storedTeddyMaterials;
        data.coreShovelMaterials = storedShovelMaterials;
        data.coreUmbrellaMaterials = storedUmbrellaMaterials;
    }

    private void SaveMaterialStock()
    {
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    public void TryUpgradeFarmWithoutPayment()
    {
        farmLevel++;
        currentUpgradeCost = Mathf.CeilToInt(currentUpgradeCost * upgradeCostMultiplier);
        Debug.Log("Cathedral Core upgraded to level " + farmLevel + ".");

        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    public void Heal(float amount)
    {
        if (destroyed || amount <= 0f)
            return;

        currentHealth = Mathf.Min(currentHealth + amount, GetEffectiveMaxHealth());
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    public void SetBonusMaxHealth(float bonus)
    {
        bonusMaxHealth = Mathf.Max(0f, bonus);
        currentHealth = Mathf.Min(currentHealth, GetEffectiveMaxHealth());
    }

    public void IncreaseBonusMaxHealth(float amount, bool alsoHeal)
    {
        if (destroyed || amount <= 0f) return;
        SetBonusMaxHealth(bonusMaxHealth + amount);
        if (alsoHeal) currentHealth = Mathf.Min(GetEffectiveMaxHealth(), currentHealth + amount);
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    public void SetDamageReduction(float reduction)
    {
        damageReduction = Mathf.Clamp(reduction, 0f, 0.75f);
    }

    public float GetEffectiveMaxHealth()
    {
        return maxHealth + bonusMaxHealth;
    }

    public float GetHealthPercent()
    {
        float maximum = GetEffectiveMaxHealth();
        return maximum <= 0f ? 0f : Mathf.Clamp01(currentHealth / maximum);
    }

    public void TakeDamage(float damage)
    {
        TakeDamage(damage, null, null);
    }

    public void TakeDamage(float damage, CombatAttackProfile attackProfile, Transform attacker)
    {
        if (destroyed || damage <= 0f)
            return;

        CombatDamageModifiers.Resolution resolution =
            CombatDamageModifiers.ResolveDamage(damage, attacker, transform, attackProfile);
        float previousHealth = currentHealth;
        float postResistanceDamage = resolution.finalDamage * (1f - Mathf.Clamp01(damageReduction));
        currentHealth = Mathf.Max(0f, currentHealth - postResistanceDamage);
        float actualDamage = previousHealth - currentHealth;
        CombatFeedbackManager.ReportSuccessfulDamage(attacker, transform, actualDamage, attackProfile,
            true, true, true, resolution.isCritical,
            resolution.totalMultiplier * (1f - Mathf.Clamp01(damageReduction)));

        Debug.Log("Cathedral Core HP: " + currentHealth + "/" + GetEffectiveMaxHealth());

        // Only announce real, non-lethal damage. A lethal hit should produce the
        // dedicated destruction alert instead of a misleading "under attack" alert.
        if (actualDamage > 0f && currentHealth > 0f)
        {
            if (!hasAnnouncedUnderAttack)
            {
                hasAnnouncedUnderAttack = true;
                AnnouncementManager.Announce(AnnouncementEvent.CathedralUnderAttack, null, AnnouncementPriority.Important);
            }

            if (!hasAnnouncedCriticalHealth && GetEffectiveMaxHealth() > 0f &&
                currentHealth / GetEffectiveMaxHealth() <= 0.25f)
            {
                hasAnnouncedCriticalHealth = true;
                AnnouncementManager.Announce(AnnouncementEvent.CathedralCoreCritical, null, AnnouncementPriority.Critical);
            }
        }

        if (currentHealth <= 0f)
            DestroyCore();
        else if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    private void DestroyCore()
    {
        destroyed = true;
        currentHealth = 0f;
        AnnouncementManager.Announce(AnnouncementEvent.CathedralCoreDestroyed, null, AnnouncementPriority.Critical);
        Debug.Log("The Cathedral Core has been destroyed.");
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave) SaveManager.Instance.SaveGame();

        if (GameStateManager.Instance != null)
            GameStateManager.Instance.DefeatPlayer("Le noyau de la cathédrale a été détruit.");
        else
            GameOverManager.TriggerGameOver("Le noyau de la cathédrale a été détruit.");
    }

    [ContextMenu("Diagnostics/Log Core State")]
    private void LogCoreDiagnostics()
    {
        Debug.Log(
            "[CathedralCore Diagnostics] " + name +
            " | destroyed=" + destroyed +
            " | health=" + currentHealth.ToString("0.0") + "/" + GetEffectiveMaxHealth().ToString("0.0") +
            " | flesh=" + storedFlesh.ToString("0.0") + "/" + GetStorageCapacity().ToString("0.0") +
            " | production/s=" + GetProductionPerSecond().ToString("0.00") +
            " | farmLevel=" + farmLevel +
            " | stock(Axe/Shovel/Umbrella)=" + storedTeddyMaterials + "/" + storedShovelMaterials + "/" + storedUmbrellaMaterials +
            " | loaded(core/stock)=" + coreStateLoaded + "/" + materialStockLoaded +
            " | prefabs(Axe/Shovel/Umbrella)=" + (teddyServantPrefab != null) + "/" + (shovelServantPrefab != null) + "/" + (umbrellaServantPrefab != null) +
            " | bodies(Axe/Shovel/Umbrella)=" + (corruptibleAxePrefab != null) + "/" + (corruptibleRangePrefab != null) + "/" + (corruptibleHealPrefab != null),
            this);
    }

    public float GetCurrentHealth() => currentHealth;
    public float GetMaxHealth() => maxHealth;
    public bool IsDestroyed() => destroyed;
    public int GetFarmLevel() => farmLevel;
    public float GetStoredFlesh() => storedFlesh;

    public float GetStorageCapacity()
    {
        return startingStorageCapacity + (farmLevel - 1) * storagePerLevel;
    }

    public float GetProductionPerSecond()
    {
        return startingProductionPerSecond + (farmLevel - 1) * productionPerLevel;
    }

    public float GetFarmProductionIncrement() => Mathf.Max(0f, productionPerLevel);

    public int GetUpgradeCost() => currentUpgradeCost;

    public float GetStoragePercent()
    {
        float capacity = GetStorageCapacity();
        if (capacity <= 0f)
            return 0f;

        return storedFlesh / capacity;
    }
}
