using UnityEngine;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }

    [Header("MATERIALS")]
    [SerializeField, InspectorName("Axe Material")] private int teddyMaterial = 0;
    [SerializeField, InspectorName("Shovel Material")] private int shovelMaterial = 0;
    [SerializeField, InspectorName("Umbrella Material")] private int umbrellaMaterial = 0;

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

        teddyMaterial += amount;
        SaveInventory();

        Debug.Log("Matériau Axe obtenu x" + amount);
    }

    public void AddShovelMaterial(int amount)
    {
        if (amount <= 0) return;

        shovelMaterial += amount;
        SaveInventory();

        Debug.Log("Matériau Shovel obtenu x" + amount);
    }

    public void AddUmbrellaMaterial(int amount)
    {
        if (amount <= 0) return;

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

    /// <summary>Atomically removes the requested material quantities if all are available.</summary>
    /// <summary>Adds materials without writing the save; call SaveManager.SaveGame once after the transaction.</summary>
    public void AddMaterialsWithoutImmediateSave(int axeAmount, int shovelAmount, int umbrellaAmount)
    {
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
    // GetShovelMaterial and GetUmbrellaMaterial are declared above; avoid duplicate members.
    // Legacy getters remain wrappers for scene scripts outside this Scripts folder.
    public int GetRangeMaterial() => GetShovelMaterial();
    public int GetHealMaterial() => GetUmbrellaMaterial();

    public void LoadFromSave(SaveData data)
    {
        if (data == null) return;

        teddyMaterial = Mathf.Max(0, data.teddyMaterials);
        shovelMaterial = Mathf.Max(0, data.shovelMaterials);
        umbrellaMaterial = Mathf.Max(0, data.umbrellaMaterials);
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;

        data.teddyMaterials = teddyMaterial;
        data.shovelMaterials = shovelMaterial;
        data.umbrellaMaterials = umbrellaMaterial;
        data.hasInventoryState = true;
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
