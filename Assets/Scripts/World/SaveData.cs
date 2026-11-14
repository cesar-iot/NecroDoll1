using System;

/// <summary>Versioned, plain-data snapshot. No Unity object references are written to disk.</summary>
[Serializable]
public class SaveData
{
    public const int CurrentVersion = 12;
    public int version = CurrentVersion;

    public bool hasDollPosition;
    public float dollX, dollY, dollZ;
    public float dollYaw;
    public bool hasCameraView;
    public float cameraYaw;
    public float cameraPitch = 15f;

    public bool hasDollExperience;
    public int playerLevel = 1;
    public float playerExperience;
    public float playerRequiredXP = 100f;

    public bool hasDollHealth;
    public float dollCurrentHealth = 100f;
    public bool dollWasDead;

    public bool hasWaveProgress;
    public int currentWave;
    public bool waveInProgress;
    public int waveEnemiesRemainingToSpawn;
    public float waveSpawnDelayRemaining;
    public float waveCountdownRemaining;
    public int[] waveSpawnQueue = new int[0];
    public bool hasEnemySnapshot;
    public EnemySaveState[] enemies = new EnemySaveState[0];

    public bool hasFleshState;
    public bool hasInventoryState;
    public int flesh;
    public int teddyMaterials;
    public int shovelMaterials;
    public int umbrellaMaterials;

    // Version 9: persist the position of each material stack in the MMORPG-style inventory grid.
    public bool hasInventoryLayout;
    public int inventoryAxeSlot;
    public int inventoryShovelSlot;
    public int inventoryUmbrellaSlot;

    // Payouts waiting for the next dawn after resource investments in a coffin.
    public bool hasCoffinInvestmentState;
    public int coffinPendingFleshReturn;
    public int coffinPendingAxeReturn;
    public int coffinPendingShovelReturn;
    public int coffinPendingUmbrellaReturn;
    public CoffinInvestmentSaveState[] coffinInvestments = new CoffinInvestmentSaveState[0];

    public int coreTeddyMaterials;
    public int coreShovelMaterials;
    public int coreUmbrellaMaterials;

    public bool hasCoreState;
    public float coreCurrentHealth = 500f;
    public float coreStoredFlesh;
    public int coreFarmLevel = 1;
    public int coreUpgradeCost = 50;
    public float coreBonusMaxHealth;
    public float coreDamageReduction;
    public bool coreDestroyed;
    public bool hasCorruptibleObjectSnapshot;
    public CorruptibleBodySaveState[] corruptibleBodies = new CorruptibleBodySaveState[0];

    public bool hasUpgradeProgress;
    public int upgradeDollDamageLevel;
    public int upgradeDollHealthLevel;
    public int upgradeServantDamageLevel;
    public int upgradeServantHealthLevel;
    public int upgradeServantCapacityLevel;

    public bool hasCathedralMenuProgress;
    public int coreHealthUpgradeLevel;
    public int coreWallUpgradeLevel;
    public int coreProductionUpgradeLevel;
    public float bonusCoreMaxHealth;
    public float currentDamageReduction;
    public bool crowUnlocked;

    public bool hasWorldTime;
    public float worldTimeOfDay = 0.35f;
    public bool hasWorldDayCount;
    public int worldDayCount = 1;
    public bool hasDanger;
    public float danger;

    public bool hasServantSnapshot;
    public ServantSaveState[] servants = new ServantSaveState[0];

    public bool hasLootSnapshot;
    public LootSaveState[] worldLoot = new LootSaveState[0];
}

[Serializable]
public class CoffinInvestmentSaveState
{
    public string coffinId;
    public int resourceKind;
    public int returnAmount;
}

[Serializable]
public class EnemySaveState
{
    public int type;
    public float x, y, z, yaw;
    public float scaleX = 1f, scaleY = 1f, scaleZ = 1f;
    public float health;
    public bool dead;
    public bool hasCooldownState;
    public float attackCooldownRemaining;
    public float healCooldownRemaining;
    // Version 7 persists spawn regrouping/retreat state so retreating enemies do not resume
    // attacking immediately after loading a save between waves.
    public bool hasWaveSpawnContext;
    public int spawnWaveNumber;
    public float spawnX, spawnY, spawnZ;
    public bool isRetreatingToSpawn;
}

[Serializable]
public class ServantSaveState
{
    public int type;
    public float x, y, z, yaw;
    public float health;
    public float scaleX = 1f, scaleY = 1f, scaleZ = 1f;
    public int mode;
    public float guardX, guardY, guardZ;
    public float corruptionMultiplier = 1f;
    public bool hasCooldownState;
    public float attackCooldownRemaining;
    public float shovelThrowCooldownRemaining;
}

[Serializable]
public class CorruptibleBodySaveState
{
    public int servantType;
    public float x, y, z, yaw;
    public float scaleX = 1f, scaleY = 1f, scaleZ = 1f;
}

[Serializable]
public class LootSaveState
{
    public int lootType;
    public int materialType;
    public int amount;
    public float x, y, z;
    public float rotX, rotY, rotZ;
    public float scaleX = 1f, scaleY = 1f, scaleZ = 1f;
    public string displayName;
}
