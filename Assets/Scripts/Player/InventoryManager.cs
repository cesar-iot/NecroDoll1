using UnityEngine;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }
    public const int InventorySlotCount = 24;

    [Header("MATERIALS")]
    [SerializeField, InspectorName("Axe Material")] private int teddyMaterial = 0;
    [SerializeField, InspectorName("Shovel Material")] private int shovelMaterial = 0;
    [SerializeField, InspectorName("Umbrella Material")] private int umbrellaMaterial = 0;

    [Header("INVENTORY LAYOUT")]
    [SerializeField, Range(0, InventorySlotCount - 1)] private int axeMaterialSlot = 0;
    [SerializeField, Range(0, InventorySlotCount - 1)] private int shovelMaterialSlot = 1;
    [SerializeField, Range(0, InventorySlotCount - 1)] private int umbrellaMaterialSlot = 2;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        // Start runs after scene Awake methods, so SaveManager has had a chance to load JSON.
        if (SaveManager.Instance != null &&
            SaveManager.Instance.HasSave &&
            SaveManager.Instance.CurrentSave != null &&
            SaveManager.Instance.CurrentSave.hasInventoryState)
        {
            LoadFromSave(SaveManager.Instance.CurrentSave);
        }
        else
        {
            // A new game must not inherit values left in the scene during testing.
            teddyMaterial = 0;
            shovelMaterial = 0;
            umbrellaMaterial = 0;
            ResetInventoryLayout();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void AddTeddyMaterial(int amount)
    {
        if (amount <= 0) return;
        EnsureStackCanBePlaced(0);
        teddyMaterial += amount;
        SaveInventory();
        Debug.Log("Matériau Axe obtenu x" + amount);
    }

    public void AddShovelMaterial(int amount)
    {
        if (amount <= 0) return;
        EnsureStackCanBePlaced(1);
        shovelMaterial += amount;
        SaveInventory();
        Debug.Log("Matériau Shovel obtenu x" + amount);
    }

    public void AddUmbrellaMaterial(int amount)
    {
        if (amount <= 0) return;
        EnsureStackCanBePlaced(2);
        umbrellaMaterial += amount;
        SaveInventory();
        Debug.Log("Matériau Umbrella obtenu x" + amount);
    }

    public bool RemoveTeddyMaterial(int amount)
    {
        if (amount < 0 || teddyMaterial < amount)
            return false;

        teddyMaterial -= amount;
        SaveInventory();
        return true;
    }

    public bool RemoveShovelMaterial(int amount)
    {
        if (amount < 0 || shovelMaterial < amount)
            return false;

        shovelMaterial -= amount;
        SaveInventory();
        return true;
    }

    public bool RemoveUmbrellaMaterial(int amount)
    {
        if (amount < 0 || umbrellaMaterial < amount)
            return false;

        umbrellaMaterial -= amount;
        SaveInventory();
        return true;
    }

    /// <summary>Adds materials without writing the save; call SaveManager.SaveGame once after the transaction.</summary>
    public void AddMaterialsWithoutImmediateSave(int axeAmount, int shovelAmount, int umbrellaAmount)
    {
        if (axeAmount > 0) EnsureStackCanBePlaced(0);
        if (shovelAmount > 0) EnsureStackCanBePlaced(1);
        if (umbrellaAmount > 0) EnsureStackCanBePlaced(2);

        teddyMaterial += Mathf.Max(0, axeAmount);
        shovelMaterial += Mathf.Max(0, shovelAmount);
        umbrellaMaterial += Mathf.Max(0, umbrellaAmount);
    }

    public bool TryRemoveMaterials(
        int teddyAmount,
        int shovelAmount,
        int umbrellaAmount,
        bool saveImmediately = true)
    {
        if (teddyAmount < 0 || shovelAmount < 0 || umbrellaAmount < 0)
            return false;

        if (teddyMaterial < teddyAmount ||
            shovelMaterial < shovelAmount ||
            umbrellaMaterial < umbrellaAmount)
            return false;

        teddyMaterial -= teddyAmount;
        shovelMaterial -= shovelAmount;
        umbrellaMaterial -= umbrellaAmount;

        if (saveImmediately)
            SaveInventory();

        return true;
    }

    public int GetTeddyMaterial() => teddyMaterial;
    public int GetShovelMaterial() => shovelMaterial;
    public int GetUmbrellaMaterial() => umbrellaMaterial;

    // New terminology API. Legacy methods remain as wrappers so scene scripts outside this folder stay compatible.
    public void AddAxeMaterial(int amount) => AddTeddyMaterial(amount);
    public void AddRangeMaterial(int amount) => AddShovelMaterial(amount);
    public void AddHealMaterial(int amount) => AddUmbrellaMaterial(amount);
    public bool RemoveAxeMaterial(int amount) => RemoveTeddyMaterial(amount);
    public bool RemoveRangeMaterial(int amount) => RemoveShovelMaterial(amount);
    public bool RemoveHealMaterial(int amount) => RemoveUmbrellaMaterial(amount);
    public int GetAxeMaterial() => teddyMaterial;
    public int GetRangeMaterial() => GetShovelMaterial();
    public int GetHealMaterial() => GetUmbrellaMaterial();

    /// <summary>Returns 0 for Axe, 1 for Shovel, 2 for Umbrella, or -1 for an empty slot.</summary>
    public int GetMaterialKindAtSlot(int slot)
    {
        if (slot < 0 || slot >= InventorySlotCount) return -1;
        if (teddyMaterial > 0 && axeMaterialSlot == slot) return 0;
        if (shovelMaterial > 0 && shovelMaterialSlot == slot) return 1;
        if (umbrellaMaterial > 0 && umbrellaMaterialSlot == slot) return 2;
        return -1;
    }

    public int GetMaterialCount(int kind)
    {
        switch (kind)
        {
            case 0: return teddyMaterial;
            case 1: return shovelMaterial;
            case 2: return umbrellaMaterial;
            default: return 0;
        }
    }

    public string GetMaterialName(int kind)
    {
        switch (kind)
        {
            case 0: return "Matériau d'arme — Axe";
            case 1: return "Matériau d'outil — Shovel";
            case 2: return "Matériau de soin — Umbrella";
            default: return "Objet inconnu";
        }
    }

    public string GetMaterialAbbreviation(int kind)
    {
        switch (kind)
        {
            case 0: return "AXE";
            case 1: return "PEL";
            case 2: return "UMB";
            default: return string.Empty;
        }
    }

    /// <summary>Moves a stack into an empty slot or swaps it with the stack already there.</summary>
    public bool MoveMaterialStack(int sourceSlot, int targetSlot)
    {
        if (sourceSlot == targetSlot ||
            sourceSlot < 0 || sourceSlot >= InventorySlotCount ||
            targetSlot < 0 || targetSlot >= InventorySlotCount)
            return false;

        int sourceKind = GetMaterialKindAtSlot(sourceSlot);
        if (sourceKind < 0) return false;

        int targetKind = GetMaterialKindAtSlot(targetSlot);
        int originalSourceSlot = GetSlotForKind(sourceKind);

        SetSlotForKind(sourceKind, targetSlot);
        if (targetKind >= 0)
            SetSlotForKind(targetKind, originalSourceSlot);

        SaveInventory();
        return true;
    }

    private int GetSlotForKind(int kind)
    {
        switch (kind)
        {
            case 0: return axeMaterialSlot;
            case 1: return shovelMaterialSlot;
            case 2: return umbrellaMaterialSlot;
            default: return -1;
        }
    }

    private void SetSlotForKind(int kind, int slot)
    {
        slot = Mathf.Clamp(slot, 0, InventorySlotCount - 1);
        switch (kind)
        {
            case 0: axeMaterialSlot = slot; break;
            case 1: shovelMaterialSlot = slot; break;
            case 2: umbrellaMaterialSlot = slot; break;
        }
    }

    private void EnsureStackCanBePlaced(int kind)
    {
        int currentSlot = GetSlotForKind(kind);
        for (int otherKind = 0; otherKind < 3; otherKind++)
        {
            if (otherKind == kind || GetMaterialCount(otherKind) <= 0)
                continue;

            if (GetSlotForKind(otherKind) == currentSlot)
            {
                SetSlotForKind(kind, FindFirstFreeSlot(kind));
                return;
            }
        }
    }

    private int FindFirstFreeSlot(int excludedKind)
    {
        for (int slot = 0; slot < InventorySlotCount; slot++)
        {
            bool occupied = false;
            for (int kind = 0; kind < 3; kind++)
            {
                if (kind == excludedKind || GetMaterialCount(kind) <= 0)
                    continue;
                if (GetSlotForKind(kind) == slot) { occupied = true; break; }
            }
            if (!occupied) return slot;
        }
        return 0;
    }

    private void NormalizeInventoryLayout()
    {
        bool[] used = new bool[InventorySlotCount];
        for (int kind = 0; kind < 3; kind++)
        {
            if (GetMaterialCount(kind) <= 0) continue;

            int slot = GetSlotForKind(kind);
            if (slot < 0 || slot >= InventorySlotCount || used[slot])
                slot = FindFirstFreeSlot(kind);

            SetSlotForKind(kind, slot);
            used[slot] = true;
        }
    }

    private void ResetInventoryLayout()
    {
        axeMaterialSlot = 0;
        shovelMaterialSlot = 1;
        umbrellaMaterialSlot = 2;
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null) return;

        teddyMaterial = Mathf.Max(0, data.teddyMaterials);
        shovelMaterial = Mathf.Max(0, data.shovelMaterials);
        umbrellaMaterial = Mathf.Max(0, data.umbrellaMaterials);

        if (data.hasInventoryLayout)
        {
            axeMaterialSlot = data.inventoryAxeSlot;
            shovelMaterialSlot = data.inventoryShovelSlot;
            umbrellaMaterialSlot = data.inventoryUmbrellaSlot;
            NormalizeInventoryLayout();
        }
        else
        {
            ResetInventoryLayout();
            NormalizeInventoryLayout();
        }
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;

        data.teddyMaterials = teddyMaterial;
        data.shovelMaterials = shovelMaterial;
        data.umbrellaMaterials = umbrellaMaterial;
        data.hasInventoryState = true;

        data.hasInventoryLayout = true;
        data.inventoryAxeSlot = axeMaterialSlot;
        data.inventoryShovelSlot = shovelMaterialSlot;
        data.inventoryUmbrellaSlot = umbrellaMaterialSlot;
    }

    private void SaveInventory()
    {
        if (SaveManager.Instance == null ||
            !SaveManager.Instance.HasSave ||
            SaveManager.Instance.CurrentSave == null)
            return;

        WriteToSave(SaveManager.Instance.CurrentSave);
        SaveManager.Instance.RequestSave();
    }
}
