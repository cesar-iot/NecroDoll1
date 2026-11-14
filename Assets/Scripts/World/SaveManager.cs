using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the save file and gathers the current scene into a versioned snapshot.
/// Save data is kept in persistentDataPath/savegame.json with a backup file.
/// </summary>
public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance { get; private set; }

    [Header("Save Settings")]
    [SerializeField, Min(5f)] private float autoSaveIntervalSeconds = 30f;
    [SerializeField] private bool logSuccessfulSaves = false;
    [Tooltip("Délai maximal avant l'écriture disque d'une sauvegarde demandée par un événement fréquent (soin, dégâts, loot, mort d'ennemi).")]
    [SerializeField, Min(1f)] private float deferredSaveDelaySeconds = 4f;

    public SaveData CurrentSave { get; private set; }
    public bool HasSave { get; private set; }
    public bool IsRestoringScene { get; private set; }

    private string SavePath => Path.Combine(Application.persistentDataPath, "savegame.json");
    private string BackupPath => SavePath + ".bak";
    private string TempPath => SavePath + ".tmp";
    private string RetryCheckpointPath => Path.Combine(Application.persistentDataPath, "savegame.retry-checkpoint.json");

    private float autoSaveTimer;
    private bool deferredSaveRequested;
    private float deferredSaveDueTime;
    private Coroutine sceneRestoreRoutine;
    private bool pendingNewGameInitialization;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        // DontDestroyOnLoad only accepts root objects. Detach just this manager instead of
        // persisting an entire parent container (which might contain scene-specific objects).
        if (transform.parent != null)
            transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
        LoadGame();
    }

    private void Update()
    {
        ProcessDeferredSave();

        if (!HasSave || CurrentSave == null || IsRestoringScene || GameOverManager.IsGameOver)
            return;

        // Do not count title/GameOver time toward the gameplay checkpoint interval.
        if (FindAnyObjectByType<DollController>() == null)
        {
            autoSaveTimer = 0f;
            return;
        }

        autoSaveTimer += Time.unscaledDeltaTime;
        if (autoSaveTimer >= Mathf.Max(5f, autoSaveIntervalSeconds))
        {
            autoSaveTimer = 0f;
            SavePeriodicCheckpoint();
        }
    }

    /// <summary>
    /// Saves gameplay at the configured interval and updates a separate retry checkpoint.
    /// Event-triggered SaveGame calls (including death) intentionally never replace this checkpoint.
    /// </summary>
    private void SavePeriodicCheckpoint()
    {
        if (!CanCaptureSafeGameplayCheckpoint()) return;

        SaveGameInternal(true);
        if (HasSave && IsSafeRetryState(CurrentSave))
            WriteRetryCheckpoint(CurrentSave);
    }

    private bool CanCaptureSafeGameplayCheckpoint()
    {
        if (IsRestoringScene || GameOverManager.IsGameOver)
            return false;

        DollController doll = FindAnyObjectByType<DollController>();
        if (doll == null) return false;

        DollHealth dollHealth = doll.GetComponent<DollHealth>();
        if (dollHealth != null && dollHealth.IsDead()) return false;

        CathedralCore core = FindAnyObjectByType<CathedralCore>();
        if (core != null && core.IsDestroyed()) return false;

        return true;
    }

    private static bool IsSafeRetryState(SaveData data)
    {
        if (data == null) return false;
        if (data.hasDollHealth && (data.dollWasDead || data.dollCurrentHealth <= 0f)) return false;
        if (data.hasCoreState && (data.coreDestroyed || data.coreCurrentHealth <= 0f)) return false;
        return true;
    }

    private bool WriteRetryCheckpoint(SaveData data)
    {
        if (!IsSafeRetryState(data)) return false;
        string temp = RetryCheckpointPath + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonUtility.ToJson(data, true));
            if (File.Exists(RetryCheckpointPath))
            {
                try
                {
                    File.Replace(temp, RetryCheckpointPath, null);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Copy(temp, RetryCheckpointPath, true);
                    File.Delete(temp);
                }
                catch (IOException)
                {
                    File.Copy(temp, RetryCheckpointPath, true);
                    File.Delete(temp);
                }
            }
            else
            {
                File.Move(temp, RetryCheckpointPath);
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Impossible d'écrire le checkpoint Retry : " + e.Message);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return false;
        }
    }

    /// <summary>Loads the last periodic checkpoint, never the save written by a death event.</summary>
    private bool IsRetryCheckpointFileSafe()
    {
        if (!File.Exists(RetryCheckpointPath)) return false;
        try
        {
            SaveData candidate = DeserializeSaveData(File.ReadAllText(RetryCheckpointPath));
            if (candidate == null) return false;
            MigrateSaveIfNeeded(candidate);
            NormalizeSave(candidate);
            return IsSafeRetryState(candidate);
        }
        catch { return false; }
    }

    public bool LoadRetryCheckpoint()
    {
        // Upgrade path for players who have a stale/invalid retry file from an older version,
        // or a previous .bak but haven't generated a periodic checkpoint yet. Never accept a
        // backup unless its saved health explicitly describes a living game state.
        if (!IsRetryCheckpointFileSafe() && File.Exists(BackupPath))
        {
            try
            {
                SaveData fallback = DeserializeSaveData(File.ReadAllText(BackupPath));
                if (fallback != null)
                {
                    MigrateSaveIfNeeded(fallback);
                    NormalizeSave(fallback);
                    if (IsSafeRetryState(fallback)) WriteRetryCheckpoint(fallback);
                }
            }
            catch (Exception e) { Debug.LogWarning("Impossible de récupérer un checkpoint depuis le backup : " + e.Message); }
        }

        if (!IsRetryCheckpointFileSafe())
        {
            Debug.LogError("Aucun checkpoint Retry sain n'est disponible. Lance une partie sans mourir au démarrage pour créer le premier checkpoint.");
            return false;
        }

        try
        {
            SaveData checkpoint = DeserializeSaveData(File.ReadAllText(RetryCheckpointPath));
            if (checkpoint == null) throw new Exception("Le fichier checkpoint est vide ou invalide.");
            MigrateSaveIfNeeded(checkpoint);
            NormalizeSave(checkpoint);
            if (!IsSafeRetryState(checkpoint))
            {
                Debug.LogError("Le checkpoint Retry contient déjà un état de mort ; il n'a pas été chargé.");
                return false;
            }

            StopSceneRestore();
            if (!WriteFile(checkpoint)) return false;
            CurrentSave = checkpoint;
            HasSave = true;
            pendingNewGameInitialization = false;
            autoSaveTimer = 0f;
            IsRestoringScene = false;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Échec du chargement du checkpoint Retry : " + e.Message);
            return false;
        }
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        Instance = null;
    }

    /// <summary>Creates a genuinely fresh profile without snapshotting old scene objects.</summary>
    public void CreateNewGame()
    {
        TryCreateNewGame();
    }

    public bool TryCreateNewGame()
    {
        StopSceneRestore();
        deferredSaveRequested = false;
        deferredSaveDueTime = 0f;
        if (!TryDeleteSaveFiles())
            return false;

        CurrentSave = new SaveData();
        HasSave = false;
        autoSaveTimer = 0f;
        pendingNewGameInitialization = true;
        if (!WriteFile(CurrentSave))
        {
            pendingNewGameInitialization = false;
            return false;
        }

        HasSave = true;
        Time.timeScale = 1f;
        Debug.Log("Nouvelle partie créée : progression et état du monde réinitialisés.");
        return true;
    }

    private bool TryDeleteSaveFiles()
    {
        try
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
            if (File.Exists(BackupPath)) File.Delete(BackupPath);
            if (File.Exists(TempPath)) File.Delete(TempPath);
            if (File.Exists(RetryCheckpointPath)) File.Delete(RetryCheckpointPath);
            if (File.Exists(RetryCheckpointPath + ".tmp")) File.Delete(RetryCheckpointPath + ".tmp");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Impossible de nettoyer les fichiers de sauvegarde avant le reset : " + e.Message);
            return false;
        }
    }

    public void SaveGame()
    {
        SaveGameInternal(true);
    }

    /// <summary>
    /// Debounced SaveGame for frequent gameplay events (heals, hits, kills, loot, flesh).
    /// The in-memory CurrentSave stays up to date; only the disk write is delayed, and at most
    /// one write happens per delay window. Rare/critical actions (sleep, investment, pause,
    /// death, quit) still call SaveGame() for an immediate write.
    /// </summary>
    public void RequestSave()
    {
        if (IsRestoringScene) return;
        if (deferredSaveRequested) return;
        deferredSaveRequested = true;
        deferredSaveDueTime = Time.unscaledTime + Mathf.Max(1f, deferredSaveDelaySeconds);
    }

    private void ProcessDeferredSave()
    {
        if (!deferredSaveRequested) return;

        if (GameOverManager.IsGameOver)
        {
            // The death save already wrote the final state; do not overwrite it afterwards.
            deferredSaveRequested = false;
            return;
        }

        if (IsRestoringScene || Time.unscaledTime < deferredSaveDueTime) return;
        SaveGameInternal(true);
    }

    private void SaveGameInternal(bool captureLiveScene)
    {
        // Any full save satisfies a pending deferred request.
        if (captureLiveScene) deferredSaveRequested = false;

        if (!HasSave && CurrentSave == null)
            CurrentSave = new SaveData();
        else if (CurrentSave == null)
            CurrentSave = new SaveData();

        CurrentSave.version = SaveData.CurrentVersion;

        // Do not capture an empty/non-gameplay scene (for example MainTitle).
        // Otherwise an autosave from the title screen could erase the saved world-loot snapshot.
        bool gameplaySceneLoaded = FindAnyObjectByType<DollController>() != null;
        if (captureLiveScene && !IsRestoringScene && gameplaySceneLoaded)
        {
            CaptureDollTransform();
            CaptureDollCamera();
            CaptureFlesh();
            CaptureInventory();
            CaptureCoreState();
            CaptureDollExperience();
            CaptureDollHealth();
            CaptureUpgradeProgress();
            CaptureWaveProgress();
            CaptureWorldTime();
            CaptureCathedralMenuProgress();
            CaptureDanger();
            CaptureServants();
            CaptureLooseLoot();
        }

        if (WriteFile(CurrentSave))
            HasSave = true;
    }

    private bool WriteFile(SaveData data)
    {
        if (data == null)
            return false;

        try
        {
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(TempPath, json);

            if (File.Exists(SavePath))
            {
                // First keep a recoverable copy. Then replace the primary file atomically where
                // supported; never delete the only valid save before the new file is ready.
                File.Copy(SavePath, BackupPath, true);
                try
                {
                    File.Replace(TempPath, SavePath, null);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Copy(TempPath, SavePath, true);
                    File.Delete(TempPath);
                }
                catch (IOException)
                {
                    // Some Unity targets/filesystems do not implement File.Replace reliably.
                    // The backup remains intact if the copy fails.
                    File.Copy(TempPath, SavePath, true);
                    File.Delete(TempPath);
                }
            }
            else
            {
                File.Move(TempPath, SavePath);
            }
            if (logSuccessfulSaves)
                Debug.Log("Partie sauvegardée : " + SavePath);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Échec de sauvegarde : " + e.Message);
            try { if (File.Exists(TempPath)) File.Delete(TempPath); }
            catch (Exception cleanupError) { Debug.LogWarning(cleanupError.Message); }
            return false;
        }
    }

    public void LoadGame()
    {
        StopSceneRestore();
        string sourcePath = File.Exists(SavePath) ? SavePath : (File.Exists(BackupPath) ? BackupPath : null);
        if (sourcePath == null)
        {
            CurrentSave = new SaveData();
            HasSave = false;
            Debug.Log("Aucune sauvegarde trouvée.");
            return;
        }

        try
        {
            SaveData loaded = DeserializeSaveData(File.ReadAllText(sourcePath));
            if (loaded == null)
                throw new Exception("Le fichier de sauvegarde est vide ou invalide.");

            MigrateSaveIfNeeded(loaded);
            NormalizeSave(loaded);
            CurrentSave = loaded;
            HasSave = true;
            pendingNewGameInitialization = false;
            if (IsSafeRetryState(CurrentSave))
                WriteRetryCheckpoint(CurrentSave);
            Debug.Log("Partie chargée (version " + CurrentSave.version + ").");
        }
        catch (Exception e)
        {
            if (sourcePath == SavePath && File.Exists(BackupPath))
            {
                try
                {
                    SaveData backup = DeserializeSaveData(File.ReadAllText(BackupPath));
                    if (backup == null) throw new Exception("Sauvegarde de secours invalide.");
                    MigrateSaveIfNeeded(backup);
                    NormalizeSave(backup);
                    CurrentSave = backup;
                    HasSave = true;
                    pendingNewGameInitialization = false;
                    if (IsSafeRetryState(CurrentSave))
                        WriteRetryCheckpoint(CurrentSave);
                    Debug.LogWarning("Le fichier principal est invalide ; chargement de la sauvegarde de secours.");
                    return;
                }
                catch (Exception backupError) { Debug.LogError("Sauvegarde principale et secours illisibles : " + backupError.Message); }
            }

            CurrentSave = new SaveData();
            HasSave = false;
            Debug.LogError("Échec du chargement : " + e.Message);
        }
    }

    // Reads both the current Doll save keys and the legacy Princess keys.
    // This keeps existing local saves compatible while the gameplay code is renamed.
    private static SaveData DeserializeSaveData(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        string[,] legacyKeys =
        {
            { "hasPrincessPosition", "hasDollPosition" },
            { "princessX", "dollX" },
            { "princessY", "dollY" },
            { "princessZ", "dollZ" },
            { "princessYaw", "dollYaw" },
            { "hasPrincessExperience", "hasDollExperience" },
            { "hasPrincessHealth", "hasDollHealth" },
            { "princessCurrentHealth", "dollCurrentHealth" },
            { "princessWasDead", "dollWasDead" },
            { "upgradePrincessDamageLevel", "upgradeDollDamageLevel" },
            { "upgradePrincessHealthLevel", "upgradeDollHealthLevel" }
        };

        for (int i = 0; i < legacyKeys.GetLength(0); i++)
        {
            json = json.Replace("\"" + legacyKeys[i, 0] + "\"", "\"" + legacyKeys[i, 1] + "\"");
        }

        return JsonUtility.FromJson<SaveData>(json);
    }

    private void MigrateSaveIfNeeded(SaveData data)
    {
        if (data.version < 2)
        {
            data.hasDollExperience = false;
            data.playerLevel = 1;
            data.playerExperience = 0f;
            data.playerRequiredXP = 100f;
            data.hasDollHealth = false;
            data.hasCoreState = false;
            data.hasUpgradeProgress = false;
            data.hasCathedralMenuProgress = false;
            data.hasWaveProgress = false;
            data.currentWave = 0;
            data.waveInProgress = false;
            data.hasWorldTime = false;
        }

        // Version 3 adds scene entity snapshots, danger progression, and yaw/health-death state.
        if (data.version < 3)
        {
            data.hasEnemySnapshot = false;
            data.enemies = new EnemySaveState[0];
            data.hasServantSnapshot = false;
            data.servants = new ServantSaveState[0];
            data.hasLootSnapshot = false;
            data.worldLoot = new LootSaveState[0];
            data.hasCorruptibleObjectSnapshot = false;
            data.corruptibleBodies = new CorruptibleBodySaveState[0];
            data.hasDanger = false;
            data.danger = 0f;
            data.dollWasDead = false;
            data.coreDestroyed = false;
        }
        // Version 4 added combat cooldown snapshots. Missing fields stay false/zero,
        // so older saves resume their AI without an artificial long cooldown.
        if (data.version < 5)
        {
            data.hasCameraView = false;
            // JSON created before v5 did not store servant/body/loot scales. A zeroed
            // scale triple is treated as missing; valid runtime scales are non-zero.
            if (data.servants != null)
                foreach (ServantSaveState servant in data.servants)
                    if (servant != null && servant.scaleX == 0f && servant.scaleY == 0f && servant.scaleZ == 0f)
                        servant.scaleX = servant.scaleY = servant.scaleZ = 1f;
            if (data.corruptibleBodies != null)
                foreach (CorruptibleBodySaveState body in data.corruptibleBodies)
                    if (body != null && body.scaleX == 0f && body.scaleY == 0f && body.scaleZ == 0f)
                        body.scaleX = body.scaleY = body.scaleZ = 1f;
            if (data.worldLoot != null)
                foreach (LootSaveState loot in data.worldLoot)
                    if (loot != null && loot.scaleX == 0f && loot.scaleY == 0f && loot.scaleZ == 0f)
                        loot.scaleX = loot.scaleY = loot.scaleZ = 1f;
        }
        if (data.version < 6)
        {
            // Legacy files always stored these values, even though they did not have
            // explicit presence flags. Preserve them during migration.
            data.hasFleshState = true;
            data.hasInventoryState = true;
        }
        if (data.version < 7)
        {
            // Wave-spawn context is an additive snapshot field. Old saves default to no saved
            // retreat state and WaveManager reconstructs a reasonable spawn anchor on load.
            if (data.enemies != null)
            {
                foreach (EnemySaveState enemy in data.enemies)
                {
                    if (enemy == null) continue;
                    enemy.hasWaveSpawnContext = false;
                    enemy.isRetreatingToSpawn = false;
                }
            }
        }
        if (data.version < 12)
        {
            data.hasWorldDayCount = false;
            data.worldDayCount = 1;
        }

        data.version = SaveData.CurrentVersion;
    }

    private void NormalizeSave(SaveData data)
    {
        if (data.hasWorldDayCount) data.worldDayCount = Mathf.Max(1, data.worldDayCount);
        data.playerLevel = Mathf.Max(1, data.playerLevel);
        data.playerExperience = Mathf.Max(0f, data.playerExperience);
        data.playerRequiredXP = Mathf.Max(1f, data.playerRequiredXP);
        data.flesh = Mathf.Max(0, data.flesh);
        data.teddyMaterials = Mathf.Max(0, data.teddyMaterials);
        data.shovelMaterials = Mathf.Max(0, data.shovelMaterials);
        data.umbrellaMaterials = Mathf.Max(0, data.umbrellaMaterials);
        data.coffinPendingFleshReturn = Mathf.Max(0, data.coffinPendingFleshReturn);
        data.coffinPendingAxeReturn = Mathf.Max(0, data.coffinPendingAxeReturn);
        data.coffinPendingShovelReturn = Mathf.Max(0, data.coffinPendingShovelReturn);
        data.coffinPendingUmbrellaReturn = Mathf.Max(0, data.coffinPendingUmbrellaReturn);
        if(data.coffinInvestments==null)data.coffinInvestments=new CoffinInvestmentSaveState[0];
        else foreach(CoffinInvestmentSaveState e in data.coffinInvestments)
        {
            if(e==null)continue;
            if(e.coffinId==null)e.coffinId=string.Empty;
            e.resourceKind=Mathf.Clamp(e.resourceKind,0,3);
            e.returnAmount=Mathf.Max(0,e.returnAmount);
        }
        if (data.enemies == null) data.enemies = new EnemySaveState[0];
        if (data.servants == null) data.servants = new ServantSaveState[0];
        if (data.worldLoot == null) data.worldLoot = new LootSaveState[0];
        if (data.corruptibleBodies == null) data.corruptibleBodies = new CorruptibleBodySaveState[0];
        if (data.waveSpawnQueue == null) data.waveSpawnQueue = new int[0];

        // Unity's JsonUtility can leave newly introduced value fields at zero in older saves.
        // A zero scale would make a restored actor or pickup invisible, so normalize safely.
        if (data.enemies != null)
            foreach (EnemySaveState state in data.enemies)
                if (state != null) NormalizeScale(ref state.scaleX, ref state.scaleY, ref state.scaleZ);
        if (data.servants != null)
            foreach (ServantSaveState state in data.servants)
                if (state != null) NormalizeScale(ref state.scaleX, ref state.scaleY, ref state.scaleZ);
        if (data.worldLoot != null)
            foreach (LootSaveState state in data.worldLoot)
                if (state != null) NormalizeScale(ref state.scaleX, ref state.scaleY, ref state.scaleZ);
        if (data.corruptibleBodies != null)
            foreach (CorruptibleBodySaveState state in data.corruptibleBodies)
                if (state != null) NormalizeScale(ref state.scaleX, ref state.scaleY, ref state.scaleZ);
    }

    private static void NormalizeScale(ref float x, ref float y, ref float z)
    {
        if (Mathf.Abs(x) < 0.0001f) x = 1f;
        if (Mathf.Abs(y) < 0.0001f) y = 1f;
        if (Mathf.Abs(z) < 0.0001f) z = 1f;
    }

    public void DeleteSave()
    {
        StopSceneRestore();
        deferredSaveRequested = false;
        deferredSaveDueTime = 0f;
        if (!TryDeleteSaveFiles())
            return;

        CurrentSave = new SaveData();
        HasSave = false;
        pendingNewGameInitialization = false;
        autoSaveTimer = 0f;
        Debug.Log("Sauvegarde supprimée.");
    }

    public void SaveDollPosition(Vector3 position)
    {
        if (CurrentSave == null) CurrentSave = new SaveData();
        CurrentSave.dollX = position.x;
        CurrentSave.dollY = position.y;
        CurrentSave.dollZ = position.z;
        CurrentSave.hasDollPosition = true;
        SaveGameInternal(false);
    }

    public Vector3 GetSavedDollPosition()
    {
        if (CurrentSave == null) return Vector3.zero;
        return new Vector3(CurrentSave.dollX, CurrentSave.dollY, CurrentSave.dollZ);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // A pending deferred write belongs to the previous scene; CurrentSave in memory keeps its data.
        deferredSaveRequested = false;
        Time.timeScale = 1f;
        IsRestoringScene = HasSave && CurrentSave != null;
        if (!IsRestoringScene) return;

        if (sceneRestoreRoutine != null) StopCoroutine(sceneRestoreRoutine);
        sceneRestoreRoutine = StartCoroutine(RestoreSceneAfterInitialization());
    }

    private IEnumerator RestoreSceneAfterInitialization()
    {
        // Allow scene Start methods to load local stats before placing the player.
        yield return null;
        yield return null;

        if (!HasSave || CurrentSave == null)
        {
            IsRestoringScene = false;
            yield break;
        }

        DollController doll = FindAnyObjectByType<DollController>();
        if (doll == null)
        {
            // A menu/title scene has no live player. Keep a pending new-game reset for
            // the next gameplay scene instead of consuming it on the wrong scene.
            IsRestoringScene = false;
            sceneRestoreRoutine = null;
            yield break;
        }

        if (CurrentSave.hasDollPosition && !pendingNewGameInitialization)
        {
            Vector3 p = GetSavedDollPosition();
            Quaternion savedRotation = Quaternion.Euler(0f, CurrentSave.dollYaw, 0f);
            CharacterController characterController = doll.GetComponent<CharacterController>();
            Rigidbody legacyBody = doll.GetComponent<Rigidbody>();
            bool controllerWasEnabled = characterController != null && characterController.enabled;
            if (characterController != null) characterController.enabled = false;

            // CharacterController teleports must update the Transform while the controller is
            // disabled, then re-enable it so its collision state is rebuilt at the saved pose.
            if (legacyBody != null && !legacyBody.isKinematic)
            {
                legacyBody.position = p;
                legacyBody.rotation = savedRotation;
                legacyBody.linearVelocity = Vector3.zero;
                legacyBody.angularVelocity = Vector3.zero;
                legacyBody.WakeUp();
            }
            else
            {
                doll.transform.SetPositionAndRotation(p, savedRotation);
                // In this branch the legacy body is either absent or kinematic. Do not assign
                // velocity to a kinematic Rigidbody; dynamic bodies were handled above.
            }

            if (characterController != null) characterController.enabled = controllerWasEnabled;
            doll.SyncFacingYawFromCurrentRotation();
            Physics.SyncTransforms();
        }
        else
        {
            // New Game must reset live HP explicitly as well as clearing the JSON flag.
            // This also covers a Doll object that a project happens to keep alive across scenes.
            if (pendingNewGameInitialization)
            {
                if (UpgradeManager.Instance != null) UpgradeManager.Instance.ResetForNewGame();
                DollExperience experience = doll.GetComponent<DollExperience>();
                if (experience != null) experience.ResetForNewGame();
                DollHealth health = doll.GetComponent<DollHealth>();
                if (health != null) health.ResetForNewGame();
            }
            CaptureDollTransform();
            WriteFile(CurrentSave);
        }

        // Rebuild transient locomotion and Animator state after any scene restore/teleport.
        // This prevents a saved mid-jump or interrupted attack from leaving Doll in a stale pose.
        Physics.SyncTransforms();
        doll.ResetAfterSceneRestore();

        // WaveManager finishes entity reconciliation at about 0.8 seconds; don't release
        // save capture earlier, or an action could overwrite a partially restored snapshot.
        yield return new WaitForSecondsRealtime(0.95f);
        pendingNewGameInitialization = false;
        IsRestoringScene = false;
        sceneRestoreRoutine = null;

        // First safe checkpoint is created shortly after gameplay initializes, so Retry also
        // works if the player dies before the first 30-second autosave.
        if (CanCaptureSafeGameplayCheckpoint())
        {
            SaveGameInternal(true);
            if (HasSave && IsSafeRetryState(CurrentSave))
                WriteRetryCheckpoint(CurrentSave);
        }
    }

    private void StopSceneRestore()
    {
        if (sceneRestoreRoutine != null)
        {
            StopCoroutine(sceneRestoreRoutine);
            sceneRestoreRoutine = null;
        }
        IsRestoringScene = false;
    }

    private void CaptureDollTransform()
    {
        if (CurrentSave == null) return;
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll == null) return;
        Vector3 p = doll.transform.position;
        CurrentSave.dollX = p.x; CurrentSave.dollY = p.y; CurrentSave.dollZ = p.z;
        CurrentSave.dollYaw = doll.transform.eulerAngles.y;
        CurrentSave.hasDollPosition = true;
    }

    private void CaptureDollCamera()
    {
        if (CurrentSave == null) return;
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null) doll.WriteCameraToSave(CurrentSave);
    }

    private void CaptureFlesh()
    {
        if (FleshManager.Instance != null)
        {
            CurrentSave.flesh = FleshManager.Instance.GetFlesh();
            CurrentSave.hasFleshState = true;
        }
    }
    private void CaptureInventory()
    {
        if (InventoryManager.Instance != null) InventoryManager.Instance.WriteToSave(CurrentSave);
    }
    private void CaptureCoreState()
    {
        CathedralCore core = FindAnyObjectByType<CathedralCore>();
        if (core != null) core.WriteToSave(CurrentSave);
    }
    private void CaptureDollExperience()
    {
        DollExperience experience = FindAnyObjectByType<DollExperience>();
        if (experience != null) experience.WriteToSave(CurrentSave);
    }
    private void CaptureDollHealth()
    {
        DollHealth health = FindAnyObjectByType<DollHealth>();
        if (health != null) health.WriteToSave(CurrentSave);
    }
    private void CaptureUpgradeProgress()
    {
        if (UpgradeManager.Instance != null) UpgradeManager.Instance.WriteToSave(CurrentSave);
    }
    private void CaptureWaveProgress()
    {
        WaveManager manager = FindAnyObjectByType<WaveManager>();
        if (manager != null) manager.WriteToSave(CurrentSave);
    }
    private void CaptureWorldTime()
    {
        DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle != null) cycle.WriteToSave(CurrentSave);
    }
    private void CaptureCathedralMenuProgress()
    {
        CathedralMenuUI menu = FindAnyObjectByType<CathedralMenuUI>();
        if (menu != null) menu.WriteToSave(CurrentSave);
    }
    private void CaptureDanger()
    {
        if (DangerManager.Instance != null) DangerManager.Instance.WriteToSave(CurrentSave);
    }
    private void CaptureServants()
    {
        if (ServantSystem.Instance != null) ServantSystem.Instance.WriteToSave(CurrentSave);
    }
    private void CaptureLooseLoot()
    {
        List<LootSaveState> states = new List<LootSaveState>();
        LootPickup[] pickups = FindObjectsByType<LootPickup>(FindObjectsSortMode.None);
        foreach (LootPickup pickup in pickups)
        {
            if (pickup == null || !pickup.isActiveAndEnabled || !pickup.IsAvailable()) continue;
            // Flesh attached to an enemy corpse is recreated together with the corpse.
            if (pickup.GetComponentInParent<EnemyHealth>() != null) continue;
            if (pickup.GetLootType() != LootPickup.LootType.Material) continue;
            Vector3 p = pickup.transform.position;
            Vector3 r = pickup.transform.eulerAngles;
            Vector3 scale = pickup.transform.localScale;
            states.Add(new LootSaveState { lootType = (int)pickup.GetLootType(), materialType = (int)pickup.GetMaterialType(), amount = pickup.GetAmount(), x = p.x, y = p.y, z = p.z, rotX = r.x, rotY = r.y, rotZ = r.z, scaleX = scale.x, scaleY = scale.y, scaleZ = scale.z, displayName = pickup.GetDisplayName() });
        }
        MaterialLootPickup[] legacyPickups = FindObjectsByType<MaterialLootPickup>(FindObjectsSortMode.None);
        foreach (MaterialLootPickup pickup in legacyPickups)
        {
            if (pickup == null || !pickup.isActiveAndEnabled || !pickup.IsAvailable()) continue;
            if (pickup.GetComponent<EnemyHealth>() != null || pickup.GetComponentInParent<EnemyHealth>() != null) continue;
            // Avoid double saving an object whose unified LootPickup is already captured.
            if (pickup.GetComponent<LootPickup>() != null || pickup.GetComponentInParent<LootPickup>() != null) continue;
            Vector3 p = pickup.transform.position;
            Vector3 r = pickup.transform.eulerAngles;
            Vector3 scale = pickup.transform.localScale;
            states.Add(new LootSaveState { lootType = (int)LootPickup.LootType.Material, materialType = (int)pickup.GetMaterialType(), amount = pickup.GetAmount(), x = p.x, y = p.y, z = p.z, rotX = r.x, rotY = r.y, rotZ = r.z, scaleX = scale.x, scaleY = scale.y, scaleZ = scale.z, displayName = pickup.GetMaterialType().ToString() });
        }
        CurrentSave.hasLootSnapshot = true;
        CurrentSave.worldLoot = states.ToArray();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && HasSave && !IsRestoringScene) SaveGame();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && HasSave && !IsRestoringScene) SaveGame();
    }

    private void OnApplicationQuit()
    {
        if (HasSave && !IsRestoringScene) SaveGame();
    }
}
