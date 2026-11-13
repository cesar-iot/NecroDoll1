using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Legacy-compatible material pickup. It shares the world-range utility and central prompt with
/// LootPickup and participates in one nearest-target choice, so a press cannot collect two drops.
/// </summary>
public class MaterialLootPickup : MonoBehaviour
{
    [Header("LOOT")]
    [SerializeField] private MaterialType materialType;
    [SerializeField] private int amount = 1;

    [Header("INTERACTION")]
    [Tooltip("Portée horizontale mesurée depuis le collider le plus proche, comme les autres interactions.")]
    [SerializeField, Min(0f)] private float pickupRange = 3f;
    [Tooltip("Écart vertical maximal entre les pieds de Princess et le pivot du pickup.")]
    [SerializeField, Min(0f)] private float verticalPickupRange = 1.25f;
    [SerializeField] private Transform player;

    [Header("VISUAL")]
    [SerializeField] private bool rotateLoot = true;
    [SerializeField] private float rotationSpeed = 45f;

    private static readonly List<MaterialLootPickup> allLegacyPickups = new List<MaterialLootPickup>();
    private static MaterialLootPickup currentTarget;
    public static bool HasCurrentTarget => currentTarget != null && currentTarget.isActiveAndEnabled && !currentTarget.collected;
    private bool collected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        allLegacyPickups.Clear();
        currentTarget = null;
    }

    public void Initialize(MaterialType type, int quantity)
    {
        materialType = type;
        amount = Mathf.Max(1, quantity);
        collected = false;
    }

    public bool IsAvailable() => !collected;
    public MaterialType GetMaterialType() => materialType;
    public int GetAmount() => amount;
    public void RestoreMaterial(MaterialType type, int quantity)
    {
        materialType = type;
        amount = Mathf.Max(1, quantity);
        collected = false;
    }

    private void OnEnable()
    {
        if (!allLegacyPickups.Contains(this)) allLegacyPickups.Add(this);
    }

    private void OnDisable()
    {
        allLegacyPickups.Remove(this);
        if (currentTarget == this) SetCurrentTarget(null);
        else PickupPrompt.HideHintFor(this);
    }

    private void Update()
    {
        // Unified LootPickup owns this object if both scripts are present.
        if (GetComponent<LootPickup>() != null || GetComponentInParent<LootPickup>() != null)
        {
            if (currentTarget == this) SetCurrentTarget(null);
            return;
        }

        if (collected || MenuInputController.ShouldBlockPlayerControls || PauseManager.IsPaused ||
            GameOverManager.IsGameOver || Time.timeScale <= 0f)
        {
            if (currentTarget == this) SetCurrentTarget(null);
            else PickupPrompt.HideHintFor(this);
            return;
        }

        if (player == null) FindPlayer();
        if (player == null || Keyboard.current == null)
        {
            if (currentTarget == this) SetCurrentTarget(null);
            return;
        }

        if (rotateLoot) transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime);

        MaterialLootPickup nearestLegacy = FindNearestLegacyPickup(player);
        float legacyDistance = nearestLegacy != null ? GetDistanceSqr(player, nearestLegacy) : float.PositiveInfinity;
        float primaryDistance = LootPickup.GetNearestCandidateDistance(player);
        if (primaryDistance <= legacyDistance) nearestLegacy = null;
        if (nearestLegacy != currentTarget) SetCurrentTarget(nearestLegacy);

        if (currentTarget == this && !BedSleepInteraction.ShouldReserveInteractKey &&
            GameInputBindings.WasPressedThisFrame(GameplayAction.CollectCoreFlesh))
            Collect();
    }

    private void FindPlayer()
    {
        PrincessController princess = FindAnyObjectByType<PrincessController>();
        if (princess != null)
        {
            player = princess.transform;
            return;
        }
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null) player = playerObject.transform;
    }

    private static MaterialLootPickup FindNearestLegacyPickup(Transform actor)
    {
        if (actor == null) return null;
        allLegacyPickups.RemoveAll(item => item == null);
        MaterialLootPickup nearest = null;
        float nearestDistanceSqr = float.PositiveInfinity;
        foreach (MaterialLootPickup item in allLegacyPickups)
        {
            if (item == null || !item.isActiveAndEnabled || item.collected ||
                item.GetComponent<LootPickup>() != null || item.GetComponentInParent<LootPickup>() != null)
                continue;
            if (!WorldInteractionUtility.IsWithinRange(actor, item.transform,
                    Mathf.Max(0f, item.pickupRange), Mathf.Max(0f, item.verticalPickupRange)))
                continue;
            float distanceSqr = GetDistanceSqr(actor, item);
            if (distanceSqr < nearestDistanceSqr)
            {
                nearestDistanceSqr = distanceSqr;
                nearest = item;
            }
        }
        return nearest;
    }

    public static float GetNearestCandidateDistance(Transform actor)
    {
        if (actor == null) return float.PositiveInfinity;
        MaterialLootPickup nearest = FindNearestLegacyPickup(actor);
        return nearest != null ? GetDistanceSqr(actor, nearest) : float.PositiveInfinity;
    }

    private static float GetDistanceSqr(Transform actor, MaterialLootPickup item)
    {
        if (actor == null || item == null) return float.PositiveInfinity;
        Vector3 feet = WorldInteractionUtility.GetFeetPoint(actor);
        Vector3 point = WorldInteractionUtility.GetTargetPoint(item.transform, feet);
        return (point - feet).sqrMagnitude;
    }

    private static void SetCurrentTarget(MaterialLootPickup target)
    {
        MaterialLootPickup previous = currentTarget;
        currentTarget = target;
        if (previous != null) PickupPrompt.HideHintFor(previous);
        if (currentTarget == null) return;
        PickupPrompt.ShowHintFor(currentTarget,
            "[" + GameInputBindings.GetKeyDisplayName(GameInputBindings.GetKey(GameplayAction.CollectCoreFlesh)) +
            "] RAMASSER " + GetMaterialDisplayName(currentTarget.materialType) + " x" + currentTarget.amount, 10, currentTarget.transform);
    }

    private void Collect()
    {
        if (collected || currentTarget != this || player == null ||
            !WorldInteractionUtility.IsWithinRange(player, transform,
                Mathf.Max(0f, pickupRange), Mathf.Max(0f, verticalPickupRange)) ||
            MenuInputController.ShouldBlockPlayerControls || PauseManager.IsPaused || Time.timeScale <= 0f)
            return;

        if (InventoryManager.Instance == null)
        {
            Debug.LogError("Loot: InventoryManager.Instance is null.");
            return;
        }
        if (materialType != MaterialType.AxeMaterial && materialType != MaterialType.ShovelMaterial &&
            materialType != MaterialType.UmbrellaMaterial)
        {
            Debug.LogError("Loot: Unknown material type.");
            return;
        }

        if (!WorldInteractionUtility.TryClaimCollectActionThisFrame()) return;

        // Mark unavailable before inventory mutation can trigger a save.
        collected = true;
        SetCurrentTarget(null);
        switch (materialType)
        {
            case MaterialType.AxeMaterial: InventoryManager.Instance.AddAxeMaterial(amount); break;
            case MaterialType.ShovelMaterial: InventoryManager.Instance.AddShovelMaterial(amount); break;
            case MaterialType.UmbrellaMaterial: InventoryManager.Instance.AddUmbrellaMaterial(amount); break;
        }
        Debug.Log("Loot collected: " + materialType + " x" + amount);
        Destroy(transform.root.gameObject);
    }

    private static string GetMaterialDisplayName(MaterialType type)
    {
        switch (type)
        {
            case MaterialType.AxeMaterial: return "Axe";
            case MaterialType.ShovelMaterial: return "Shovel";
            case MaterialType.UmbrellaMaterial: return "Umbrella";
            default: return type.ToString();
        }
    }
}
