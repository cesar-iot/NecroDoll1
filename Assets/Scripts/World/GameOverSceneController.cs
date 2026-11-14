using System;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Controls the existing GameOver scene UI. It does not create any Canvas or UI objects.
/// Uses the project's existing GameOverManager and SaveManager.
/// </summary>
public class GameOverSceneController : MonoBehaviour
{
    [Header("Existing UI — drag your objects here")]
    [SerializeField] private TMP_Text causeTMPText;
    [SerializeField] private Text causeLegacyText;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button quitButton;

    [Header("Cause labels")]
    [SerializeField] private string coreDiedText = "Core died";
    [FormerlySerializedAs("princessDiedText")]
    [SerializeField] private string dollDiedText = "Doll died";
    [SerializeField] private string unknownCauseText = "Game Over";

    [Header("Scene names — must match Build Profiles > Scene List")]
    [SerializeField] private string mainMenuSceneName = "MainTitle";
    [SerializeField] private string gameplaySceneName = "Main";

    private bool actionStarted;

    private void Awake()
    {
        ResolveCauseText();
        ResolveButtons();
        WireButtons();
    }

    private void Start()
    {
        Time.timeScale = 1f;
        MenuInputController.EnsureExistsForMenus();
        MenuInputController.RefreshCursorPolicy();
        UpdateCauseText(GameOverManager.CurrentReason);
    }

    private void ResolveCauseText()
    {
        if (causeTMPText != null || causeLegacyText != null)
            return;

        Transform[] children = GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            string n = child.name.ToLowerInvariant();
            bool looksLikeCause = n.Contains("cause") || n.Contains("reason") || n.Contains("raison") ||
                                  n.Contains("defeat") || n.Contains("gameover") || n.Contains("game over");
            if (!looksLikeCause)
                continue;

            causeTMPText = child.GetComponent<TMP_Text>();
            if (causeTMPText != null)
                return;

            causeLegacyText = child.GetComponent<Text>();
            if (causeLegacyText != null)
                return;
        }
    }

    private void ResolveButtons()
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button == null)
                continue;

            string key = (button.name + " " + GetButtonLabel(button)).ToLowerInvariant();
            key = key.Replace("_", " ").Replace("-", " ");

            if (mainMenuButton == null &&
                (key.Contains("main menu") || key.Contains("mainmenu") || key.Contains("menu principal") ||
                 key.Contains("accueil") || key.Contains("title")))
                mainMenuButton = button;
            else if (retryButton == null &&
                     (key.Contains("retry") || key.Contains("try again") || key.Contains("recommencer") ||
                      key.Contains("checkpoint") || key.Contains("retry button")))
                retryButton = button;
            else if (quitButton == null &&
                     (key.Contains("quit") || key.Contains("exit") || key.Contains("quitter") || key.Contains("close game")))
                quitButton = button;
        }
    }

    private void WireButtons()
    {
        if (mainMenuButton != null)
            mainMenuButton.onClick.AddListener(GoToMainMenu);
        if (retryButton != null)
            retryButton.onClick.AddListener(RetryFromPreviousSave);
        if (quitButton != null)
            quitButton.onClick.AddListener(QuitGame);

        if (mainMenuButton == null || retryButton == null || quitButton == null)
            Debug.LogWarning("GameOverSceneController : assigne les trois boutons dans l'Inspector (Main Menu, Retry, Quit).", this);
    }

    private static string GetButtonLabel(Button button)
    {
        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
            return tmp.text;

        Text legacy = button.GetComponentInChildren<Text>(true);
        return legacy != null ? legacy.text : string.Empty;
    }

    private void UpdateCauseText(string rawReason)
    {
        string displayReason = unknownCauseText;
        string reason = rawReason ?? string.Empty;

        if (ContainsAny(reason, "core", "noyau", "cathedral"))
            displayReason = coreDiedText;
        else if (ContainsAny(reason, "doll", "dolle"))
            displayReason = dollDiedText;
        else if (!string.IsNullOrWhiteSpace(reason))
            displayReason = reason;

        if (causeTMPText != null)
            causeTMPText.text = displayReason;
        if (causeLegacyText != null)
            causeLegacyText.text = displayReason;
    }

    private static bool ContainsAny(string value, params string[] keywords)
    {
        foreach (string keyword in keywords)
        {
            if (value.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    public void GoToMainMenu()
    {
        if (actionStarted) return;
        if (!Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            Debug.LogError("GameOver : scène du menu principal introuvable : '" + mainMenuSceneName + "'. Vérifie Build Profiles > Scene List.", this);
            return;
        }

        actionStarted = true;
        GameOverManager.ClearForMenuNavigation();
        Time.timeScale = 1f;
        MenuInputController.EnsureExistsForMenus();
        SceneManager.LoadScene(mainMenuSceneName, LoadSceneMode.Single);
    }

    public void RetryFromPreviousSave()
    {
        if (actionStarted) return;
        if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            Debug.LogError("GameOver : scène de jeu introuvable : '" + gameplaySceneName + "'. Vérifie Build Profiles > Scene List.", this);
            return;
        }

        SaveManager saveManager = SaveManager.Instance;
        if (saveManager == null)
        {
            Debug.LogError("GameOver : SaveManager.Instance est null. Vérifie qu'il existe déjà dans le projet.", this);
            return;
        }

        // This is a dedicated 30-second checkpoint maintained by SaveManager. Do not load
        // savegame.json.bak here: death routines themselves save several times and can make
        // that backup contain a dead player/core.
        if (!saveManager.LoadRetryCheckpoint())
            return;

        actionStarted = true;
        GameOverManager.ClearForNewGame(); // Clears the death lock; it does not delete the checkpoint.
        Time.timeScale = 1f;
        MenuInputController.EnsureExistsForMenus();
        SceneManager.LoadScene(gameplaySceneName, LoadSceneMode.Single);
    }

    public void QuitGame()
    {
        if (actionStarted) return;
        actionStarted = true;
        Time.timeScale = 1f;
        Application.Quit();
#if UNITY_EDITOR
        Debug.Log("GameOver : Quit ferme la build du jeu. Dans l'éditeur Unity, le Play Mode reste ouvert.", this);
#endif
    }
}
