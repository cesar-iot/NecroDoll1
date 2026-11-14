using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayTimeManager : MonoBehaviour
{
    public static PlayTimeManager Instance { get; private set; }

    [SerializeField] private string titleSceneName = "Title";
    [SerializeField, Min(1f)] private float saveInterval = 10f;

    private string SavePath =>
        Path.Combine(Application.persistentDataPath, "playtime.json");
    private string BackupPath => SavePath + ".bak";
    private string TempPath => SavePath + ".tmp";

    [Serializable]
    private class PlayTimeData
    {
        public double totalSeconds;
    }

    private double savedSeconds;
    private double sessionSeconds;
    private float saveTimer;
    private bool isTiming;
    private bool applicationPaused;
    private bool applicationFocused = true;
    private bool skipNextDelta = true;

    public double TotalSeconds => savedSeconds + sessionSeconds;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null) transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);

        applicationFocused = Application.isFocused;
        LoadTime();
        SceneManager.sceneLoaded += OnSceneLoaded;
        UpdateTimingForScene(SceneManager.GetActiveScene().name);
    }

    private void Update()
    {
        if (!isTiming || applicationPaused || !applicationFocused || Time.timeScale <= 0f)
        {
            skipNextDelta = true;
            return;
        }

        float delta = Time.unscaledDeltaTime;
        if (delta <= 0f || skipNextDelta)
        {
            skipNextDelta = false;
            return;
        }

        sessionSeconds += delta;
        saveTimer += delta;
        if (saveTimer >= Mathf.Max(1f, saveInterval))
        {
            SaveTime();
            saveTimer = 0f;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        UpdateTimingForScene(scene.name);
    }

    private void UpdateTimingForScene(string sceneName)
    {
        // Only playable scenes contribute. Character creation, title and GameOver do not.
        bool isTitleScene = sceneName == titleSceneName || sceneName == "Title" || sceneName == "MainTitle";
        bool isGameplayScene = sceneName == "Main" || sceneName == "Tutorial";
        bool shouldTime = isGameplayScene && !isTitleScene && !applicationPaused && applicationFocused;

        if (shouldTime && !isTiming)
        {
            sessionSeconds = 0d;
            saveTimer = 0f;
            skipNextDelta = true;
            isTiming = true;
        }
        else if (!shouldTime && isTiming)
        {
            SaveTime();
            isTiming = false;
            sessionSeconds = 0d;
            saveTimer = 0f;
            skipNextDelta = true;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        applicationPaused = paused;
        if (paused && isTiming)
        {
            SaveTime();
            isTiming = false;
            sessionSeconds = 0d;
            saveTimer = 0f;
        }
        else if (!paused)
        {
            UpdateTimingForScene(SceneManager.GetActiveScene().name);
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        applicationFocused = hasFocus;
        if (!hasFocus && isTiming)
        {
            SaveTime();
            isTiming = false;
            sessionSeconds = 0d;
            saveTimer = 0f;
        }
        else if (hasFocus)
        {
            UpdateTimingForScene(SceneManager.GetActiveScene().name);
        }
    }

    public string GetFormattedPlayTime()
    {
        TimeSpan time = TimeSpan.FromSeconds(Math.Max(0d, TotalSeconds));

        if (time.TotalHours >= 1)
            return $"Temps de jeu : {(int)time.TotalHours:D2} h {time.Minutes:D2} min";

        return $"Temps de jeu : {time.Minutes:D2} min {time.Seconds:D2} s";
    }

    public void SaveTime()
    {
        if (isTiming)
        {
            savedSeconds += Math.Max(0d, sessionSeconds);
            sessionSeconds = 0d;
        }

        if (double.IsNaN(savedSeconds) || double.IsInfinity(savedSeconds) || savedSeconds < 0d)
            savedSeconds = 0d;

        try
        {
            File.WriteAllText(TempPath, JsonUtility.ToJson(new PlayTimeData { totalSeconds = savedSeconds }, true));
            if (File.Exists(SavePath))
            {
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
                    File.Copy(TempPath, SavePath, true);
                    File.Delete(TempPath);
                }
            }
            else
            {
                File.Move(TempPath, SavePath);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Sauvegarde du temps impossible : {e.Message}");
            try { if (File.Exists(TempPath)) File.Delete(TempPath); } catch { }
        }
    }

    private void LoadTime()
    {
        double loadedSeconds;
        if (TryReadTimeFile(SavePath, out loadedSeconds))
        {
            savedSeconds = loadedSeconds;
            return;
        }

        if (File.Exists(BackupPath) && TryReadTimeFile(BackupPath, out loadedSeconds))
        {
            savedSeconds = loadedSeconds;
            try { File.Copy(BackupPath, SavePath, true); }
            catch (Exception e) { Debug.LogWarning($"Récupération du temps de jeu incomplète : {e.Message}"); }
            return;
        }

        savedSeconds = 0d;
    }

    private bool TryReadTimeFile(string path, out double seconds)
    {
        seconds = 0d;
        if (!File.Exists(path))
            return false;

        try
        {
            PlayTimeData data = JsonUtility.FromJson<PlayTimeData>(File.ReadAllText(path));
            if (data == null || double.IsNaN(data.totalSeconds) || double.IsInfinity(data.totalSeconds))
                return false;

            seconds = Math.Max(0d, data.totalSeconds);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Chargement du temps impossible ({Path.GetFileName(path)}) : {e.Message}");
            return false;
        }
    }

    private void OnApplicationQuit()
    {
        SaveTime();
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SaveTime();
        isTiming = false;
        Instance = null;
    }
}
