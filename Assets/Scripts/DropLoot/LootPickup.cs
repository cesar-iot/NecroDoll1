
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Events;

public class LootPickup : MonoBehaviour
{
    public enum LootType
    {
        Material,
        Flesh,
        Custom
    }

    [Header("LOOT")]
    [SerializeField] private LootType lootType = LootType.Material;
    [SerializeField] private MaterialType materialType;
    [SerializeField] private int amount = 1;
    [SerializeField] private string displayName = "Loot";

    [Header("INTERACTION")]
    [Tooltip("Portée horizontale mesurée depuis le collider le plus proche, comme les interactions du lit, du cercueil et du Core.")]
    [SerializeField, Min(0f)] private float pickupRange = 3f;
    [Tooltip("Écart vertical maximal entre les pieds de Princess et le pivot du pickup.")]
    [SerializeField, Min(0f)] private float verticalPickupRange = 1.25f;
    [SerializeField] private bool availableAtStart = true;

    [Header("VISUAL")]
    [SerializeField] private bool rotateLoot = true;
    [SerializeField] private float rotationSpeed = 45f;

    [Header("CUSTOM REWARD")]
    [SerializeField] private UnityEvent onCollected;

    private static readonly List<LootPickup> allLoot = new List<LootPickup>();
    private static Transform player;
    private static LootPickup currentTarget;
    public static bool HasCurrentTarget => currentTarget != null && currentTarget.isActiveAndEnabled &&
                                           currentTarget.available && !currentTarget.collected;

    private bool available;
    private bool collected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        allLoot.Clear();
        player = null;
        currentTarget = null;
    }

    private void Awake()
    {
        available = availableAtStart;
        amount = Mathf.Max(1, amount);
    }

    private void OnEnable()
    {
        if (!allLoot.Contains(this))
            allLoot.Add(this);
    }

    private void OnDisable()
    {
        allLoot.Remove(this);

        if (currentTarget == this)
            SetCurrentTarget(null);
        else
            PickupPrompt.HideHintFor(this);
    }

    private void Update()
    {
        if (collected)
        {
            if (currentTarget == this) SetCurrentTarget(null);
            return;
        }

        // Hide world-interaction prompts behind menus, then let the nearest pickup be selected again
        // after gameplay resumes. The shared prompt manager keeps Bed/Core prompts independent.
        if (MenuInputController.ShouldBlockPlayerControls || PauseManager.IsPaused || GameOverManager.IsGameOver || Time.timeScale <= 0f)
        {
            if (currentTarget != null) SetCurrentTarget(null);
            else PickupPrompt.HideHintFor(this);
            return;
        }

        if (available && rotateLoot)
            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime);

        FindPlayer();

        if (player == null)
        {
            SetCurrentTarget(null);
            return;
        }

        LootPickup nearest = FindNearestLoot();

        if (nearest != currentTarget)
            SetCurrentTarget(nearest);

        if (currentTarget == this &&
            Keyboard.current != null &&
            !BedSleepInteraction.ShouldReserveInteractKey &&
            GameInputBindings.WasPressedThisFrame(GameplayAction.CollectCoreFlesh))
        {
            Collect();
        }
    }

    private static void FindPlayer()
    {
        if (player != null)
            return;

        PrincessController princess = FindAnyObjectByType<PrincessController>();

        if (princess != null)
        {
            player = princess.transform;
            return;
        }

        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");

        if (playerObject != null)
            player = playerObject.transform;
    }

    private static LootPickup FindNearestLoot()
    {
        if (player == null)
            return null;

        LootPickup nearest = null;
        float nearestDistanceSqr = float.PositiveInfinity;
        Vector3 playerFeet = WorldInteractionUtility.GetFeetPoint(player);

        allLoot.RemoveAll(loot => loot == null);

        foreach (LootPickup loot in allLoot)
        {
            if (loot == null || !loot.isActiveAndEnabled || !loot.available || loot.collected)
                continue;

            if (!WorldInteractionUtility.IsWithinRange(player, loot.transform,
                    Mathf.Max(0f, loot.pickupRange), Mathf.Max(0f, loot.verticalPickupRange)))
                continue;

            Vector3 targetPoint = WorldInteractionUtility.GetTargetPoint(loot.transform, playerFeet);
            Vector3 delta = targetPoint - playerFeet;
            float distanceSqr = delta.sqrMagnitude;
            if (distanceSqr < nearestDistanceSqr)
            {
                nearestDistanceSqr = distanceSqr;
                nearest = loot;
            }
        }

        // Legacy material drops participate in the same global nearest-pickup choice. This prevents
        // one key press from collecting a LootPickup and a MaterialLootPickup at the same time.
        float nearestLegacyDistanceSqr = MaterialLootPickup.GetNearestCandidateDistance(player);
        if (nearestLegacyDistanceSqr < nearestDistanceSqr)
            return null;

        return nearest;
    }

    public static float GetNearestCandidateDistance(Transform actor)
    {
        if (actor == null) return float.PositiveInfinity;
        float nearestDistanceSqr = float.PositiveInfinity;
        Vector3 feet = WorldInteractionUtility.GetFeetPoint(actor);
        allLoot.RemoveAll(loot => loot == null);
        foreach (LootPickup loot in allLoot)
        {
            if (loot == null || !loot.isActiveAndEnabled || !loot.available || loot.collected) continue;
            if (!WorldInteractionUtility.IsWithinRange(actor, loot.transform,
                    Mathf.Max(0f, loot.pickupRange), Mathf.Max(0f, loot.verticalPickupRange))) continue;
            Vector3 delta = WorldInteractionUtility.GetTargetPoint(loot.transform, feet) - feet;
            nearestDistanceSqr = Mathf.Min(nearestDistanceSqr, delta.sqrMagnitude);
        }
        return nearestDistanceSqr;
    }

    private static void SetCurrentTarget(LootPickup target)
    {
        LootPickup previousTarget = currentTarget;
        currentTarget = target;

        if (previousTarget != null)
            PickupPrompt.HideHintFor(previousTarget);

        if (currentTarget == null)
            return;

        PickupPrompt.ShowHintFor(
            currentTarget,
            "[" + GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh)) + "] RAMASSER " +
            currentTarget.displayName +
            " x" +
            currentTarget.amount,
            10,
            currentTarget.transform
        );
    }

    private void Collect()
    {
        if (collected || !available || player == null || currentTarget != this ||
            !WorldInteractionUtility.IsWithinRange(player, transform,
                Mathf.Max(0f, pickupRange), Mathf.Max(0f, verticalPickupRange)))
            return;

        // Validate the destination before changing state or granting rewards.
        // Resource managers save immediately, so mark the loot unavailable first.
        if (lootType == LootType.Material && InventoryManager.Instance == null)
        {
            Debug.LogError("LootPickup: InventoryManager.Instance est null.");
            return;
        }
        if (lootType == LootType.Flesh && FleshManager.Instance == null)
        {
            Debug.LogError("LootPickup: FleshManager.Instance est null.");
            return;
        }
        if (lootType == LootType.Custom && onCollected == null)
        {
            Debug.LogWarning("LootPickup: aucune action configurée pour " + displayName);
            return;
        }

        // Only one pickup can consume the shared R action per frame, even when both legacy and
        // unified pickup components were in range and update in a different order.
        if (!WorldInteractionUtility.TryClaimCollectActionThisFrame()) return;

        // Prevent AddFlesh/AddMaterial's immediate SaveGame call from saving this
        // just-collected pickup or its corpse, which would duplicate loot on reload.
        collected = true;
        available = false;
        if (currentTarget == this)
            SetCurrentTarget(null);

        bool succeeded = true;
        switch (lootType)
        {
            case LootType.Material:
                succeeded = AddMaterial();
                break;
            case LootType.Flesh:
                FleshManager.Instance.AddFlesh(amount);
                break;
            case LootType.Custom:
                onCollected.Invoke();
                break;
        }

        if (!succeeded)
        {
            collected = false;
            available = true;
            return;
        }

        Debug.Log("Loot récupéré : " + displayName + " x" + amount);
        Destroy(transform.root.gameObject);
    }

    private bool AddMaterial()
    {
        if (InventoryManager.Instance == null)
        {
            Debug.LogError(
                "LootPickup: InventoryManager.Instance est null."
            );
            return false;
        }

        switch (materialType)
        {
            case MaterialType.AxeMaterial:
                InventoryManager.Instance.AddAxeMaterial(amount);
                break;

            case MaterialType.ShovelMaterial:
                InventoryManager.Instance.AddShovelMaterial(amount);
                break;

            case MaterialType.UmbrellaMaterial:
                InventoryManager.Instance.AddUmbrellaMaterial(amount);
                break;

            default:
                Debug.LogError(
                    "LootPickup: type de matériau inconnu."
                );
                return false;
        }

        return true;
    }

    public void InitializeMaterial(MaterialType type, int quantity)
    {
        lootType = LootType.Material;
        materialType = type;
        amount = Mathf.Max(1, quantity);
        displayName = MaterialTypeDisplayName(type);
        available = true;
        collected = false;
    }

    public void InitializeFlesh(int quantity)
    {
        lootType = LootType.Flesh;
        amount = Mathf.Max(1, quantity);
        displayName = "Chair";
        available = true;
        collected = false;
    }


    public bool IsAvailable() => available && !collected;
    public LootType GetLootType() => lootType;
    public MaterialType GetMaterialType() => materialType;
    public int GetAmount() => amount;
    public string GetDisplayName() => displayName;

    public void RestoreMaterial(MaterialType type, int quantity, string restoredDisplayName = null)
    {
        lootType = LootType.Material;
        materialType = type;
        amount = Mathf.Max(1, quantity);
        displayName = string.IsNullOrEmpty(restoredDisplayName) ? MaterialTypeDisplayName(type) : restoredDisplayName;
        available = true;
        collected = false;
        availableAtStart = true;
    }

    private static string MaterialTypeDisplayName(MaterialType type)
    {
        switch (type)
        {
            case MaterialType.AxeMaterial: return "Axe";
            case MaterialType.ShovelMaterial: return "Shovel";
            case MaterialType.UmbrellaMaterial: return "Umbrella";
            default: return type.ToString();
        }
    }

    public void SetAvailable(bool value)
    {
        available = value;

        if (!available && currentTarget == this)
            SetCurrentTarget(null);
    }
}
