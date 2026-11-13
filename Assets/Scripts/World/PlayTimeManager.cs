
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

    [Serializable]
    private class PlayTimeData
    {
        public double totalSeconds;
    }

    private double savedSeconds;
    private double sessionStartRealtime;
    private float saveTimer;
    private bool isTiming;

    public double TotalSeconds =>
        savedSeconds + (isTiming
            ? Math.Max(0d, Time.realtimeSinceStartupAsDouble - sessionStartRealtime)
            : 0d);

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

        LoadTime();
        SceneManager.sceneLoaded += OnSceneLoaded;
        UpdateTimingForScene(SceneManager.GetActiveScene().name);
    }

    private void Update()
    {
        if (!isTiming)
            return;

        saveTimer += Time.unscaledDeltaTime;

        if (saveTimer >= saveInterval)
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
        // Projects often call the title scene MainTitle rather than Title; never count menu time.
        bool isTitleScene = sceneName == titleSceneName || sceneName == "Title" || sceneName == "MainTitle";
        bool shouldTime = !isTitleScene;

        if (shouldTime && !isTiming)
        {
            sessionStartRealtime = Time.realtimeSinceStartupAsDouble;
            isTiming = true;
        }
        else if (!shouldTime && isTiming)
        {
            SaveTime();
            isTiming = false;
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
            savedSeconds += Math.Max(
                0d,
                Time.realtimeSinceStartupAsDouble - sessionStartRealtime
            );

            sessionStartRealtime = Time.realtimeSinceStartupAsDouble;
        }

        try
        {
            var data = new PlayTimeData { totalSeconds = savedSeconds };
            File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Sauvegarde du temps impossible : {e.Message}");
        }
    }

    private void LoadTime()
    {
        try
        {
            if (!File.Exists(SavePath))
            {
                savedSeconds = 0d;
                return;
            }

            var data = JsonUtility.FromJson<PlayTimeData>(
                File.ReadAllText(SavePath)
            );

            savedSeconds = data != null
                ? Math.Max(0d, data.totalSeconds)
                : 0d;
        }
        catch (Exception e)
        {
            savedSeconds = 0d;
            Debug.LogWarning($"Chargement du temps impossible : {e.Message}");
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            SaveTime();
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
        Instance = null;
    }
}
