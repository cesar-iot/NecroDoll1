using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central death-state controller. It loads the game's authored GameOver scene and never
/// creates its own replacement Canvas. The manager persists through that scene transition.
/// </summary>
public class GameOverManager : MonoBehaviour
{
    public static GameOverManager Instance { get; private set; }
    public static bool IsGameOver { get; private set; }
    public static string CurrentReason { get; private set; } = string.Empty;

    [Header("SCENE NAMES — must be present in Build Profiles > Scene List")]
    [SerializeField] private string gameOverSceneName = "GameOver";
    [SerializeField] private string gameplaySceneName = "Main";
    [SerializeField] private string mainMenuSceneName = "MainTitle";

    // Kept serialized for compatibility with older scene objects. The current system uses
    // the dedicated GameOver scene instead of enabling this legacy panel.
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private CanvasGroup legacyGameOverPanelCanvasGroup;

    private bool loadingGameOverScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static GameOverManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        GameOverManager found = FindAnyObjectByType<GameOverManager>();
        if (found != null) return found;
        GameObject host = new GameObject("GameOverManager (Runtime)");
        return host.AddComponent<GameOverManager>();
    }

    public static void TriggerGameOver(string reason = null)
    {
        GameOverManager manager = EnsureInstance();
        if (manager != null) manager.GameOver(reason);
    }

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
        MenuInputController.EnsureExistsForMenus();
        if (gameOverPanel != null) UIPanelVisibility.Prepare(gameOverPanel, ref legacyGameOverPanelCanvasGroup, false);
    }

    public void GameOver() => GameOver(null);

    public void GameOver(string reason)
    {
        if (IsGameOver || loadingGameOverScene)
            return;

        loadingGameOverScene = true;
        IsGameOver = true;
        CurrentReason = string.IsNullOrWhiteSpace(reason)
            ? "La princesse ou le noyau de la cathédrale a été détruit."
            : reason;

        // Commit the death state while the gameplay scene and its health components still exist.
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();

        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshCursorPolicy();

        if (Application.CanStreamedLevelBeLoaded(gameOverSceneName))
        {
            // Reset time before loading the authored scene so any UI animation or input
            // code there cannot inherit a paused gameplay time scale.
            Time.timeScale = 1f;
            // Load the scene authored by the game designer. No fallback Canvas is generated.
            SceneManager.LoadScene(gameOverSceneName, LoadSceneMode.Single);
            return;
        }

        // Better a clear Console error than a second, mismatched UI screen that hides the
        // actual problem. The gameplay is still frozen and GameOver remains true.
        Time.timeScale = 0f;
        loadingGameOverScene = false;
        Debug.LogError("GameOverManager : la scène existante '" + gameOverSceneName +
            "' n'a pas pu être chargée. Vérifie son nom et sa présence dans Build Profiles > Scene List. Aucun Canvas de remplacement ne sera créé.", this);
    }

    /// <summary>Button callback for the authored GameOver scene.</summary>
    public void RestartAsNewGame()
    {
        if (SaveManager.Instance != null)
        {
            SaveManager.Instance.DeleteSave();
            SaveManager.Instance.CreateNewGame();
        }

        ClearForNewGame();
        PauseManager.ResetPauseStateForNewGame();
        LoadSceneIfAvailable(gameplaySceneName);
    }

    /// <summary>Button callback for the authored GameOver scene.</summary>
    public void ReturnToMainMenu()
    {
        ClearForMenuNavigation();
        LoadSceneIfAvailable(mainMenuSceneName);
    }

    private void LoadSceneIfAvailable(string sceneName)
    {
        if (Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }
        else
        {
            Time.timeScale = 1f;
            Debug.LogError("Scène '" + sceneName + "' introuvable. Vérifie Build Profiles > Scene List.", this);
        }
    }

    public static void ClearForNewGame()
    {
        IsGameOver = false;
        CurrentReason = string.Empty;
        if (Instance != null)
        {
            Instance.loadingGameOverScene = false;
            if (Instance.gameOverPanel != null) UIPanelVisibility.SetVisible(Instance.gameOverPanel, ref Instance.legacyGameOverPanelCanvasGroup, false);
        }
        Time.timeScale = 1f;
        MenuInputController.RefreshTimeScalePolicy();
    }

    /// <summary>Clears only the in-memory lock so the title menu works; the death save remains intact.</summary>
    public static void ClearForMenuNavigation()
    {
        IsGameOver = false;
        if (Instance != null) Instance.loadingGameOverScene = false;
        Time.timeScale = 1f;
        MenuInputController.RefreshTimeScalePolicy();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        // Do not reset IsGameOver merely because a scene unloads. This singleton is persistent,
        // and scene transitions must not accidentally reopen gameplay after a defeat.
    }
}
