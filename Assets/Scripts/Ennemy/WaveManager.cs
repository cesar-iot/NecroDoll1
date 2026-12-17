using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controls wave schedules and persists both the active enemies and the remaining spawn queue.
/// A standard six-enemy pack is 3 melee, 2 ranged, 1 healer.
/// </summary>
public class WaveManager : MonoBehaviour
{
    public static WaveManager Instance { get; private set; }

    [Header("ENEMY PREFABS")]
    [SerializeField] private GameObject meleeEnemyPrefab;
    [SerializeField] private GameObject rangedEnemyPrefab;
    [SerializeField] private GameObject healerEnemyPrefab;

    [Header("SPAWN POINTS")]
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField, Min(0f)] private float spawnScatterRadius = 1.25f;

    [Header("WAVES")]
    [SerializeField, Min(6)] private int startingEnemies = 6;
    [SerializeField, Min(0)] private int additionalEnemiesPerWave = 2;

    [Header("TIMING")]
    [SerializeField, Min(0f)] private float firstWaveDelay = 3f;
    [SerializeField, Min(0f)] private float timeBetweenWaves = 150f;
    [SerializeField, Min(0.01f)] private float spawnInterval = 1.5f;
    [SerializeField, Min(0.1f)] private float daytimeSpawnMultiplier = 0.75f;
    [SerializeField, Min(0.1f)] private float nighttimeSpawnMultiplier = 1.5f;

    [Header("DIFFICULTY")]
    [SerializeField, Min(0f)] private float enemyScaleIncrease = 0.04f;
    [SerializeField, Min(0.01f)] private float daytimeEnemyCountMultiplier = 1f;
    [SerializeField, Min(0.01f)] private float nighttimeEnemyCountMultiplier = 0.8f;

    [Header("GROUPING / RETREAT TACTICS")]
    [Tooltip("Number of enemies that should have spawned before this wave leaves its spawn staging phase.")]
    [SerializeField, Min(2)] private int baseGroupSizeToEngage = 3;
    [Tooltip("Adds this many to the engagement group requirement for each subsequent wave.")]
    [SerializeField, Min(0)] private int additionalGroupSizePerWave = 1;
    [SerializeField, Min(2)] private int maximumGroupSizeToEngage = 12;
    [Tooltip("Temps maximal pendant lequel les ennemis attendent leur groupe au point de spawn.")]
    [SerializeField, Min(0f)] private float maximumGroupStagingTime = 6f;
    [Tooltip("Radius around the Core (or Doll if the Core is unavailable) used to compare local attackers against defenders.")]
    [SerializeField, Min(1f)] private float retreatPerimeterRadius = 22f;
    [SerializeField, Min(0.1f)] private float retreatEvaluationInterval = 0.75f;
    [SerializeField, Min(0f)] private float minimumRetreatDuration = 5f;
    [SerializeField, Min(1)] private int retreatReleaseAdvantage = 1;

    private int currentWave;
    private bool waveInProgress;
    private bool initialized;
    private bool restoring;
    private bool warnedAboutSpawnFallback;
    private float firstWaveTimer;
    private float nextWaveTimer;
    private float spawnTimer;
    private float retreatEvaluationTimer;
    private float groupStagingDeadline;
    private int spawnedEnemiesThisWave;
    private readonly List<int> spawnQueue = new List<int>();
    private readonly List<EnemyHealth> restoredEnemies = new List<EnemyHealth>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Plusieurs WaveManager sont présents. Le doublon est désactivé pour éviter des vagues/spawns en double.", this);
            enabled = false;
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        RegisterDropPrefabs();
        ValidateReferences();
        SaveData data = SaveManager.Instance != null && SaveManager.Instance.HasSave
            ? SaveManager.Instance.CurrentSave : null;
        if (data != null) LoadFromSave(data);
        StartCoroutine(InitializeAfterSceneStart(data));
    }

    private IEnumerator InitializeAfterSceneStart(SaveData data)
    {
        // Wait for local scene objects and their Start methods before reconciling snapshots.
        yield return null;
        yield return null;

        if (data != null && data.hasEnemySnapshot)
        {
            restoring = true;
            RestoreSavedEnemies(data.enemies);
            RestoreSavedLoot(data);
            restoring = false;

            if (waveInProgress)
            {
                if (spawnQueue.Count == 0 && CountLivingEnemies() == 0)
                    CompleteWave();
            }
            else if (currentWave <= 0)
            {
                firstWaveTimer = Mathf.Max(0f, firstWaveDelay);
            }
            else if (nextWaveTimer <= 0f)
            {
                nextWaveTimer = timeBetweenWaves;
            }
        }
        else if (data == null || !data.hasWaveProgress)
        {
            firstWaveTimer = Mathf.Max(0f, firstWaveDelay);
        }
        else
        {
            // Legacy saves had no per-enemy snapshot: resume the wave with the standard roster.
            if (waveInProgress)
            {
                BuildSpawnQueue(Mathf.Max(startingEnemies, startingEnemies + (currentWave - 1) * additionalEnemiesPerWave));
                spawnTimer = 0.5f;
            }
            else if (currentWave > 0) nextWaveTimer = Mathf.Max(0f, nextWaveTimer > 0f ? nextWaveTimer : timeBetweenWaves);
        }

        spawnedEnemiesThisWave = CountLivingEnemies();
        if (waveInProgress)
            groupStagingDeadline = Time.time + Mathf.Max(0f, maximumGroupStagingTime);
        initialized = true;
        // Save only after all saveable managers have had time to restore their own entities.
        yield return new WaitForSecondsRealtime(0.8f);
        SaveProgress();
    }

    private void RegisterDropPrefabs()
    {
        EnemyDrop.RegisterLootPrefab(meleeEnemyPrefab);
        EnemyDrop.RegisterLootPrefab(rangedEnemyPrefab);
        EnemyDrop.RegisterLootPrefab(healerEnemyPrefab);
    }

    private void ValidateReferences()
    {
        if (meleeEnemyPrefab == null) Debug.LogError("WaveManager: prefab ennemi mêlée non assigné.", this);
        if (rangedEnemyPrefab == null) Debug.LogError("WaveManager: prefab ennemi distance non assigné.", this);
        if (healerEnemyPrefab == null) Debug.LogError("WaveManager: prefab soigneur non assigné.", this);
        if (spawnPoints == null || spawnPoints.Length == 0) Debug.LogWarning("WaveManager: aucun point de spawn assigné ; la position du WaveManager servira de secours.", this);
    }

    private void Update()
    {
        if (!initialized || Time.timeScale <= 0f || PauseManager.IsPaused || GameOverManager.IsGameOver)
            return;

        if (firstWaveTimer > 0f)
        {
            firstWaveTimer -= Time.deltaTime;
            if (firstWaveTimer <= 0f && currentWave <= 0) StartNextWave();
            return;
        }

        if (nextWaveTimer > 0f)
        {
            nextWaveTimer -= Time.deltaTime;
            if (nextWaveTimer <= 0f) StartNextWave();
            return;
        }

        if (!waveInProgress) return;

        if (spawnQueue.Count > 0)
        {
            spawnTimer -= Time.deltaTime;
            if (spawnTimer <= 0f)
            {
                int type = spawnQueue[0];
                spawnQueue.RemoveAt(0);
                SpawnEnemy(type);
                spawnTimer = GetEffectiveSpawnInterval();
                SaveProgress();
            }
            return;
        }

        EvaluateRetreatOrders();
        bool allLivingEnemiesRetreating = AreAllLivingEnemiesRetreating(out int livingEnemies);
        if (livingEnemies == 0 || allLivingEnemiesRetreating)
            CompleteWave();
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null || !data.hasWaveProgress) return;
        currentWave = Mathf.Max(0, data.currentWave);
        waveInProgress = data.waveInProgress;
        firstWaveTimer = currentWave <= 0 ? Mathf.Max(0f, data.waveCountdownRemaining) : 0f;
        nextWaveTimer = !waveInProgress && currentWave > 0 ? Mathf.Max(0f, data.waveCountdownRemaining) : 0f;
        spawnTimer = Mathf.Max(0f, data.waveSpawnDelayRemaining);
        spawnQueue.Clear();
        if (data.waveSpawnQueue != null)
            spawnQueue.AddRange(data.waveSpawnQueue);
        else if (data.waveEnemiesRemainingToSpawn > 0)
            for (int i = 0; i < data.waveEnemiesRemainingToSpawn; i++) spawnQueue.Add((int)EnemyHealth.EnemyType.Melee);
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;
        data.hasWaveProgress = true;
        data.currentWave = currentWave;
        data.waveInProgress = waveInProgress;
        data.waveEnemiesRemainingToSpawn = spawnQueue.Count;
        data.waveSpawnDelayRemaining = Mathf.Max(0f, spawnTimer);
        data.waveCountdownRemaining = firstWaveTimer > 0f ? firstWaveTimer : nextWaveTimer;
        data.waveSpawnQueue = spawnQueue.ToArray();

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        List<EnemySaveState> states = new List<EnemySaveState>(enemies.Length);
        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null) continue;
            // A collected corpse is already gone at the end of the frame; do not recreate it on reload.
            if (enemy.IsDead() && !enemy.ShouldPersistAsCorpse) continue;
            EnemySaveState state = new EnemySaveState();
            enemy.WriteToSave(state);
            states.Add(state);
        }
        data.hasEnemySnapshot = true;
        data.enemies = states.ToArray();
    }

    private void RestoreSavedEnemies(EnemySaveState[] states)
    {
        EnemyHealth[] sceneEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        List<EnemyHealth> available = new List<EnemyHealth>(sceneEnemies);
        restoredEnemies.Clear();

        if (states != null)
        {
            foreach (EnemySaveState state in states)
            {
                if (state == null) continue;
                EnemyHealth.EnemyType type = (EnemyHealth.EnemyType)Mathf.Clamp(state.type, 0, 2);
                EnemyHealth instance = null;

                // Reuse an authored scene instance of the same type where possible, otherwise spawn the corresponding wave prefab.
                for (int i = 0; i < available.Count; i++)
                {
                    if (available[i] != null && (int)available[i].GetEnemyType() == (int)type)
                    {
                        instance = available[i];
                        available.RemoveAt(i);
                        break;
                    }
                }

                if (instance == null)
                {
                    GameObject prefab = GetPrefab(type);
                    if (prefab == null)
                    {
                        Debug.LogError("WaveManager: impossible de restaurer un ennemi " + type + " car son prefab est absent.", this);
                        continue;
                    }
                    Vector3 pos = new Vector3(state.x, state.y, state.z);
                    instance = Instantiate(prefab, pos, Quaternion.Euler(0f, state.yaw, 0f)).GetComponent<EnemyHealth>();
                    if (instance == null)
                    {
                        Debug.LogError("Le prefab ennemi doit avoir EnemyHealth sur son objet racine.", this);
                        continue;
                    }
                }

                Vector3 savedPosition = new Vector3(state.x, state.y, state.z);
                instance.ConfigureWaveSpawn(this, currentWave, GetClosestSpawnAnchor(savedPosition));
                instance.RestoreFromSave(state);
                restoredEnemies.Add(instance);
            }
        }

        // Remove extra scene enemies that do not exist in the snapshot (no drops or rewards are generated).
        foreach (EnemyHealth extra in available)
            if (extra != null) Destroy(extra.gameObject);
    }

    private void RestoreSavedLoot(SaveData data)
    {
        LootPickup[] existing = FindObjectsByType<LootPickup>(FindObjectsSortMode.None);
        foreach (LootPickup pickup in existing)
        {
            if (pickup == null || pickup.GetComponentInParent<EnemyHealth>() != null) continue;
            Destroy(pickup.transform.root.gameObject);
        }

        MaterialLootPickup[] legacyExisting = FindObjectsByType<MaterialLootPickup>(FindObjectsSortMode.None);
        foreach (MaterialLootPickup pickup in legacyExisting)
        {
            if (pickup == null || pickup.GetComponentInParent<EnemyHealth>() != null) continue;
            if (pickup.GetComponent<LootPickup>() != null || pickup.GetComponentInParent<LootPickup>() != null) continue;
            Destroy(pickup.transform.root.gameObject);
        }

        if (data == null || !data.hasLootSnapshot || data.worldLoot == null) return;
        foreach (LootSaveState state in data.worldLoot)
        {
            if (state == null) continue;
            MaterialType material = (MaterialType)Mathf.Clamp(state.materialType, 0, 2);
            GameObject prefab = EnemyDrop.GetLootPrefab(material);
            if (prefab == null)
            {
                Debug.LogWarning("WaveManager: impossible de restaurer le loot " + material + " : vérifie EnemyDrop et son prefab de loot.", this);
                continue;
            }
            Vector3 position = new Vector3(state.x, state.y, state.z);
            Quaternion rotation = Quaternion.Euler(state.rotX, state.rotY, state.rotZ);
            GameObject loot = Instantiate(prefab, position, rotation);
            LootPickup component = loot.GetComponent<LootPickup>();
            if (component == null) component = loot.GetComponentInChildren<LootPickup>(true);
            if (component != null)
            {
                component.transform.SetPositionAndRotation(position, rotation);
                component.transform.localScale = new Vector3(state.scaleX, state.scaleY, state.scaleZ);
                component.RestoreMaterial(material, state.amount, state.displayName);
                continue;
            }

            MaterialLootPickup legacy = loot.GetComponent<MaterialLootPickup>();
            if (legacy == null) legacy = loot.GetComponentInChildren<MaterialLootPickup>(true);
            if (legacy != null)
            {
                legacy.transform.SetPositionAndRotation(position, rotation);
                legacy.transform.localScale = new Vector3(state.scaleX, state.scaleY, state.scaleZ);
                legacy.RestoreMaterial(material, state.amount);
            }
            else Destroy(loot);
        }
    }

    private GameObject GetPrefab(EnemyHealth.EnemyType type)
    {
        switch (type)
        {
            case EnemyHealth.EnemyType.Ranged: return rangedEnemyPrefab;
            case EnemyHealth.EnemyType.Healer: return healerEnemyPrefab;
            default: return meleeEnemyPrefab;
        }
    }

    private void StartNextWave()
    {
        if (waveInProgress) return;
        nextWaveTimer = 0f;
        firstWaveTimer = 0f;
        currentWave = Mathf.Max(0, currentWave) + 1;
        spawnedEnemiesThisWave = 0;
        EnemyHealth[] existingEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth enemy in existingEnemies)
            if (enemy != null) enemy.ReleaseForNextWave(currentWave);

        int count = Mathf.Max(6, startingEnemies + (currentWave - 1) * additionalEnemiesPerWave);
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle != null)
        {
            float countMultiplier = cycle.IsNight() ? nighttimeEnemyCountMultiplier : daytimeEnemyCountMultiplier;
            count = Mathf.Max(6, Mathf.RoundToInt(count * countMultiplier));
        }
        BuildSpawnQueue(count);
        waveInProgress = true;
        groupStagingDeadline = Time.time + Mathf.Max(0f, maximumGroupStagingTime);
        spawnTimer = 0.1f;
        Debug.Log("Vague " + currentWave + " : " + count + " ennemis (mêlée, distance et soigneur).", this);
        AnnouncementManager.Announce(AnnouncementEvent.WaveIncoming, currentWave.ToString());
        SaveProgress();
    }

    private void BuildSpawnQueue(int count)
    {
        spawnQueue.Clear();
        count = Mathf.Max(1, count);
        int meleeCount = Mathf.RoundToInt(count * 0.5f);
        int rangedCount = Mathf.RoundToInt(count / 3f);
        int healerCount = Mathf.Max(0, count - meleeCount - rangedCount);

        // Guarantee at least one of each type in the core six-enemy pack.
        if (count >= 6)
        {
            meleeCount = Mathf.Max(3, meleeCount);
            rangedCount = Mathf.Max(2, rangedCount);
            healerCount = Mathf.Max(1, count - meleeCount - rangedCount);
            while (meleeCount + rangedCount + healerCount > count)
            {
                if (meleeCount > 3) meleeCount--;
                else if (rangedCount > 2) rangedCount--;
                else break;
            }
            while (meleeCount + rangedCount + healerCount < count) meleeCount++;
        }
        for (int i = 0; i < meleeCount; i++) spawnQueue.Add((int)EnemyHealth.EnemyType.Melee);
        for (int i = 0; i < rangedCount; i++) spawnQueue.Add((int)EnemyHealth.EnemyType.Ranged);
        for (int i = 0; i < healerCount; i++) spawnQueue.Add((int)EnemyHealth.EnemyType.Healer);

        // Spread healers and ranged enemies through the assault instead of spawning one clump per type.
        for (int i = 0; i < spawnQueue.Count; i++)
        {
            int j = Random.Range(i, spawnQueue.Count);
            int temp = spawnQueue[i]; spawnQueue[i] = spawnQueue[j]; spawnQueue[j] = temp;
        }
    }

    private void SpawnEnemy(int typeValue)
    {
        GameObject prefab = GetPrefab((EnemyHealth.EnemyType)Mathf.Clamp(typeValue, 0, 2));
        if (prefab == null) return;

        // Ignore empty slots in the Inspector array. If no usable spawn point exists, use the
        // manager position as a safe fallback instead of indexing an empty/null spawn array.
        Transform spawnPoint = PickUsableSpawnPoint();
        Vector3 basePosition = spawnPoint != null ? spawnPoint.position : transform.position;
        Quaternion rotation = spawnPoint != null ? spawnPoint.rotation : transform.rotation;
        if (spawnPoint == null && !warnedAboutSpawnFallback)
        {
            warnedAboutSpawnFallback = true;
            Debug.LogWarning("WaveManager : aucun point de spawn valide. Les ennemis apparaîtront à la position du WaveManager jusqu'à ce qu'un point soit assigné.", this);
        }

        Vector2 offset = Random.insideUnitCircle * spawnScatterRadius;
        Vector3 position = basePosition + new Vector3(offset.x, 0f, offset.y);
        GameObject enemy = Instantiate(prefab, position, rotation);
        float scale = 1f + Mathf.Max(0, currentWave - 1) * enemyScaleIncrease;
        enemy.transform.localScale *= scale;

        EnemyHealth enemyHealth = enemy.GetComponent<EnemyHealth>();
        if (enemyHealth == null)
            Debug.LogError("WaveManager : le prefab ennemi doit avoir EnemyHealth sur son objet racine.", enemy);
        else
        {
            enemyHealth.ConfigureWaveSpawn(this, currentWave, GetSpawnStagingPosition(basePosition, spawnedEnemiesThisWave));
            spawnedEnemiesThisWave++;
        }

        // Snap the root down to the terrain if a collider can be found below the spawn point.
        GroundMovementUtility.SnapToGround(enemy.transform, 4f, 12f);
    }

    public bool ShouldEnemyWaitForGroup(int enemyWaveNumber)
    {
        if (!waveInProgress || enemyWaveNumber <= 0 || enemyWaveNumber != currentWave ||
            spawnQueue.Count == 0 || Time.time >= groupStagingDeadline)
            return false;

        int requiredGroupSize = Mathf.Min(
            Mathf.Max(2, maximumGroupSizeToEngage),
            Mathf.Max(2, baseGroupSizeToEngage + Mathf.Max(0, currentWave - 1) * additionalGroupSizePerWave));
        return spawnedEnemiesThisWave < requiredGroupSize;
    }

    private void EvaluateRetreatOrders()
    {
        if (Time.time < retreatEvaluationTimer || !waveInProgress) return;
        retreatEvaluationTimer = Time.time + Mathf.Max(0.1f, retreatEvaluationInterval);
        if (ShouldEnemyWaitForGroup(currentWave)) return;

        CathedralCore core = FindAnyObjectByType<CathedralCore>();
        DollController doll = FindAnyObjectByType<DollController>();
        Vector3 center;
        if (core != null && !core.IsDestroyed()) center = core.transform.position;
        else if (doll != null) center = doll.transform.position;
        else return;

        float radiusSquared = Mathf.Max(1f, retreatPerimeterRadius);
        radiusSquared *= radiusSquared;
        EnemyHealth[] allEnemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        List<EnemyHealth> waveEnemies = new List<EnemyHealth>();
        foreach (EnemyHealth enemy in allEnemies)
            if (enemy != null && !enemy.IsDead() && enemy.HasWaveSpawnContext() &&
                enemy.GetSpawnWaveNumber() == currentWave) waveEnemies.Add(enemy);
        if (waveEnemies.Count == 0) return;

        int defenders = 0;
        ServantController[] servants = FindObjectsByType<ServantController>(FindObjectsSortMode.None);
        foreach (ServantController servant in servants)
            if (servant != null && !servant.IsDead() &&
                PlanarDistanceSquared(servant.transform.position, center) <= radiusSquared) defenders++;
        DollHealth dollHealth = doll != null ? doll.GetComponent<DollHealth>() : null;
        if (doll != null && (dollHealth == null || !dollHealth.IsDead()) &&
            PlanarDistanceSquared(doll.transform.position, center) <= radiusSquared) defenders++;

        bool defendersHaveAdvantage = defenders > waveEnemies.Count;
        bool waveHasAdvantage = waveEnemies.Count >= defenders + Mathf.Max(1, retreatReleaseAdvantage);
        foreach (EnemyHealth enemy in waveEnemies)
        {
            if (enemy == null || enemy.IsDead()) continue;
            if (defendersHaveAdvantage && !enemy.IsRetreatingToSpawn())
            {
                if (!enemy.HasWaveSpawnContext())
                    enemy.ConfigureWaveSpawn(this, currentWave, GetClosestSpawnAnchor(enemy.transform.position));
                Debug.Log("Retraite ordonnée : défenseurs " + defenders + ", ennemis de la vague " + waveEnemies.Count + ".", enemy);
                enemy.OrderRetreatToSpawn();
            }
            else if (waveHasAdvantage && enemy.TryReleaseRetreatToCombat(minimumRetreatDuration))
                Debug.Log("Retraite annulée : la vague reprend l’avantage (" + waveEnemies.Count + " contre " + defenders + ").", enemy);
        }
    }

    private Vector3 GetSpawnStagingPosition(Vector3 anchor, int groupIndex)
    {
        const float goldenAngle = 2.39996323f;
        float radius = Mathf.Max(2.5f, spawnScatterRadius * 2f);
        float angle = Mathf.Max(0, groupIndex) * goldenAngle;
        return anchor + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
    }

    private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return (a - b).sqrMagnitude;
    }

    private Vector3 GetClosestSpawnAnchor(Vector3 position)
    {
        Transform closest = null;
        float closestDistance = float.PositiveInfinity;
        if (spawnPoints != null)
        {
            foreach (Transform spawnPoint in spawnPoints)
            {
                if (spawnPoint == null) continue;
                float distance = PlanarDistanceSquared(spawnPoint.position, position);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = spawnPoint;
                }
            }
        }
        return closest != null ? closest.position : transform.position;
    }

    private Transform PickUsableSpawnPoint()
    {
        if (spawnPoints == null || spawnPoints.Length == 0) return null;
        int start = Random.Range(0, spawnPoints.Length);
        for (int offset = 0; offset < spawnPoints.Length; offset++)
        {
            int index = (start + offset) % spawnPoints.Length;
            if (index < 0 || index >= spawnPoints.Length) continue;
            if (spawnPoints[index] != null) return spawnPoints[index];
        }
        return null;
    }

    private float GetEffectiveSpawnInterval()
    {
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        float multiplier = cycle != null && cycle.IsNight() ? nighttimeSpawnMultiplier : daytimeSpawnMultiplier;
        if (DangerManager.Instance != null)
            multiplier *= DangerManager.Instance.GetSpawnPressureMultiplier();
        return Mathf.Max(0.05f, spawnInterval * multiplier);
    }

    private int CountLivingEnemies()
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        int living = 0;
        foreach (EnemyHealth enemy in enemies) if (enemy != null && !enemy.IsDead()) living++;
        return living;
    }

    private bool AreAllLivingEnemiesRetreating(out int livingEnemies)
    {
        livingEnemies = 0;
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);

        foreach (EnemyHealth enemy in enemies)
        {
            if (enemy == null || enemy.IsDead() || !enemy.HasWaveSpawnContext() ||
                enemy.GetSpawnWaveNumber() != currentWave)
                continue;

            livingEnemies++;
            if (!enemy.IsRetreatingToSpawn())
                return false;
        }

        return livingEnemies > 0;
    }

    private void CompleteWave()
    {
        if (!waveInProgress) return;
        waveInProgress = false;
        spawnQueue.Clear();
        groupStagingDeadline = 0f;
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        nextWaveTimer = timeBetweenWaves * (cycle != null && cycle.IsNight() ? 1.5f : 0.85f);
        Debug.Log("Vague " + currentWave + " terminée. Prochaine vague dans " + Mathf.CeilToInt(nextWaveTimer) + " s.", this);
        AnnouncementManager.Announce(AnnouncementEvent.WaveCompleted, currentWave.ToString());
        SaveProgress();
    }

    private void SaveProgress()
    {
        if (!restoring && SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    public int GetCurrentWave() => currentWave;
    public bool IsWaveInProgress() => waveInProgress;
}
