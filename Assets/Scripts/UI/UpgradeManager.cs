using UnityEngine;
using UnityEngine.Serialization;

public class UpgradeManager : MonoBehaviour
{
    public static UpgradeManager Instance { get; private set; }

    [Header("COSTS")]
    [FormerlySerializedAs("princessDamageBaseCost")]
    [SerializeField, Min(0)] private int dollDamageBaseCost = 30;
    [FormerlySerializedAs("princessHealthBaseCost")]
    [SerializeField, Min(0)] private int dollHealthBaseCost = 30;
    [SerializeField, Min(0)] private int servantDamageBaseCost = 40;
    [SerializeField, Min(0)] private int servantHealthBaseCost = 40;
    [SerializeField, Min(0)] private int servantCapacityBaseCost = 60;

    [Header("COST MULTIPLIER")]
    [SerializeField, Min(1.01f)] private float costMultiplier = 1.5f;

    [Header("UPGRADE LEVELS")]
    [FormerlySerializedAs("princessDamageLevel")]
    [SerializeField, Min(0)] private int dollDamageLevel;
    [FormerlySerializedAs("princessHealthLevel")]
    [SerializeField, Min(0)] private int dollHealthLevel;
    [SerializeField, Min(0)] private int servantDamageLevel;
    [SerializeField, Min(0)] private int servantHealthLevel;
    [SerializeField, Min(0)] private int servantCapacityLevel;

    [Header("UPGRADE VALUES")]
    [FormerlySerializedAs("princessDamageBonus")]
    [SerializeField] private float dollDamageBonus = 5f;
    [FormerlySerializedAs("princessHealthBonus")]
    [SerializeField] private float dollHealthBonus = 20f;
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
            dollDamageLevel = Mathf.Max(0, data.upgradeDollDamageLevel);
            dollHealthLevel = Mathf.Max(0, data.upgradeDollHealthLevel);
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
        data.upgradeDollDamageLevel = dollDamageLevel;
        data.upgradeDollHealthLevel = dollHealthLevel;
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
        dollDamageLevel = 0;
        dollHealthLevel = 0;
        servantDamageLevel = 0;
        servantHealthLevel = 0;
        servantCapacityLevel = 0;
    }

    public bool BuyDollDamage()
    {
        if (!SpendFlesh(GetCost(dollDamageBaseCost, dollDamageLevel)))
            return false;

        dollDamageLevel++;
        SaveProgress();
        Debug.Log("Doll Damage upgraded to level " + dollDamageLevel);
        return true;
    }

    public bool BuyDollHealth()
    {
        if (!SpendFlesh(GetCost(dollHealthBaseCost, dollHealthLevel)))
            return false;

        dollHealthLevel++;
        DollHealth health = FindAnyObjectByType<DollHealth>();
        if (health != null)
            health.RefreshUpgrades();

        SaveProgress();
        Debug.Log("Doll Health upgraded to level " + dollHealthLevel);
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

    public int GetDollDamageLevel() => dollDamageLevel;
    public int GetDollHealthLevel() => dollHealthLevel;
    public int GetServantDamageLevel() => servantDamageLevel;
    public int GetServantHealthLevel() => servantHealthLevel;
    public int GetServantCapacityLevel() => servantCapacityLevel;

    public float GetDollDamageBonus() => dollDamageLevel * dollDamageBonus;
    public float GetDollHealthBonus() => dollHealthLevel * dollHealthBonus;
    public float GetServantDamageBonus() => servantDamageLevel * servantDamageBonus;
    public float GetServantHealthBonus() => servantHealthLevel * servantHealthBonus;

    public int GetDollDamageCost() => GetCost(dollDamageBaseCost, dollDamageLevel);
    public int GetDollHealthCost() => GetCost(dollHealthBaseCost, dollHealthLevel);
    public int GetServantDamageCost() => GetCost(servantDamageBaseCost, servantDamageLevel);
    public int GetServantHealthCost() => GetCost(servantHealthBaseCost, servantHealthLevel);
    public int GetServantCapacityCost() => GetCost(servantCapacityBaseCost, servantCapacityLevel);
}
