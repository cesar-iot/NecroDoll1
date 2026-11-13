using UnityEngine;

public class UpgradeManager : MonoBehaviour
{
    public static UpgradeManager Instance { get; private set; }

    [Header("COSTS")]
    [SerializeField, Min(0)] private int princessDamageBaseCost = 30;
    [SerializeField, Min(0)] private int princessHealthBaseCost = 30;
    [SerializeField, Min(0)] private int servantDamageBaseCost = 40;
    [SerializeField, Min(0)] private int servantHealthBaseCost = 40;
    [SerializeField, Min(0)] private int servantCapacityBaseCost = 60;

    [Header("COST MULTIPLIER")]
    [SerializeField, Min(1.01f)] private float costMultiplier = 1.5f;

    [Header("UPGRADE LEVELS")]
    [SerializeField, Min(0)] private int princessDamageLevel;
    [SerializeField, Min(0)] private int princessHealthLevel;
    [SerializeField, Min(0)] private int servantDamageLevel;
    [SerializeField, Min(0)] private int servantHealthLevel;
    [SerializeField, Min(0)] private int servantCapacityLevel;

    [Header("UPGRADE VALUES")]
    [SerializeField] private float princessDamageBonus = 5f;
    [SerializeField] private float princessHealthBonus = 20f;
    [SerializeField] private float servantDamageBonus = 5f;
    [SerializeField] private float servantHealthBonus = 15f;

    private bool loadedFromSave;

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
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave &&
            SaveManager.Instance.CurrentSave != null)
        {
            LoadFromSave(SaveManager.Instance.CurrentSave);
        }
        else
        {
            ResetUpgradeLevels();
            loadedFromSave = true;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null || loadedFromSave)
            return;

        if (data.hasUpgradeProgress)
        {
            princessDamageLevel = Mathf.Max(0, data.upgradePrincessDamageLevel);
            princessHealthLevel = Mathf.Max(0, data.upgradePrincessHealthLevel);
            servantDamageLevel = Mathf.Max(0, data.upgradeServantDamageLevel);
            servantHealthLevel = Mathf.Max(0, data.upgradeServantHealthLevel);
            servantCapacityLevel = Mathf.Max(0, data.upgradeServantCapacityLevel);
        }
        else
        {
            // These levels were not genuinely saved by the old SaveManager.
            ResetUpgradeLevels();
        }

        loadedFromSave = true;
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null || !loadedFromSave)
            return;

        data.hasUpgradeProgress = true;
        data.upgradePrincessDamageLevel = princessDamageLevel;
        data.upgradePrincessHealthLevel = princessHealthLevel;
        data.upgradeServantDamageLevel = servantDamageLevel;
        data.upgradeServantHealthLevel = servantHealthLevel;
        data.upgradeServantCapacityLevel = servantCapacityLevel;
    }

    public void ResetForNewGame()
    {
        ResetUpgradeLevels();
        loadedFromSave = true;
    }

    private void ResetUpgradeLevels()
    {
        princessDamageLevel = 0;
        princessHealthLevel = 0;
        servantDamageLevel = 0;
        servantHealthLevel = 0;
        servantCapacityLevel = 0;
    }

    public bool BuyPrincessDamage()
    {
        if (!SpendFlesh(GetCost(princessDamageBaseCost, princessDamageLevel)))
            return false;

        princessDamageLevel++;
        SaveProgress();
        Debug.Log("Princess Damage upgraded to level " + princessDamageLevel);
        return true;
    }

    public bool BuyPrincessHealth()
    {
        if (!SpendFlesh(GetCost(princessHealthBaseCost, princessHealthLevel)))
            return false;

        princessHealthLevel++;
        PrincessHealth health = FindAnyObjectByType<PrincessHealth>();
        if (health != null)
            health.RefreshUpgrades();

        SaveProgress();
        Debug.Log("Princess Health upgraded to level " + princessHealthLevel);
        return true;
    }

    public bool BuyServantDamage()
    {
        if (!SpendFlesh(GetCost(servantDamageBaseCost, servantDamageLevel)))
            return false;

        servantDamageLevel++;
        SaveProgress();
        Debug.Log("Servant Damage upgraded to level " + servantDamageLevel);
        return true;
    }

    public bool BuyServantHealth()
    {
        if (!SpendFlesh(GetCost(servantHealthBaseCost, servantHealthLevel)))
            return false;

        servantHealthLevel++;
        SaveProgress();
        Debug.Log("Servant Health upgraded to level " + servantHealthLevel);
        return true;
    }

    public bool BuyServantCapacity()
    {
        if (!SpendFlesh(GetCost(servantCapacityBaseCost, servantCapacityLevel)))
            return false;

        servantCapacityLevel++;
        SaveProgress();
        Debug.Log("Servant Capacity upgraded to level " + servantCapacityLevel);
        return true;
    }

    private bool SpendFlesh(int amount)
    {
        return FleshManager.Instance != null && FleshManager.Instance.RemoveFlesh(amount);
    }

    private void SaveProgress()
    {
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    private int GetCost(int baseCost, int level)
    {
        return Mathf.RoundToInt(baseCost * Mathf.Pow(Mathf.Max(1.01f, costMultiplier), level));
    }

    public int GetPrincessDamageLevel() => princessDamageLevel;
    public int GetPrincessHealthLevel() => princessHealthLevel;
    public int GetServantDamageLevel() => servantDamageLevel;
    public int GetServantHealthLevel() => servantHealthLevel;
    public int GetServantCapacityLevel() => servantCapacityLevel;

    public float GetPrincessDamageBonus() => princessDamageLevel * princessDamageBonus;
    public float GetPrincessHealthBonus() => princessHealthLevel * princessHealthBonus;
    public float GetServantDamageBonus() => servantDamageLevel * servantDamageBonus;
    public float GetServantHealthBonus() => servantHealthLevel * servantHealthBonus;

    public int GetPrincessDamageCost() => GetCost(princessDamageBaseCost, princessDamageLevel);
    public int GetPrincessHealthCost() => GetCost(princessHealthBaseCost, princessHealthLevel);
    public int GetServantDamageCost() => GetCost(servantDamageBaseCost, servantDamageLevel);
    public int GetServantHealthCost() => GetCost(servantHealthBaseCost, servantHealthLevel);
    public int GetServantCapacityCost() => GetCost(servantCapacityBaseCost, servantCapacityLevel);
}
