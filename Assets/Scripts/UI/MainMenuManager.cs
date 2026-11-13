
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenuManager : MonoBehaviour
{
    [Header("Scene")]
    [SerializeField] private string gameSceneName = "Main";
    [SerializeField] private string characterCreatorSceneName = "DollCreator_Standalone";

    [Header("Menu Buttons")]
    [SerializeField] private Button startButton;
    [SerializeField] private Button newGameButton;
    [SerializeField] private Button settingsButton;

    [Header("Confirmation Panel")]
    [SerializeField] private GameObject confirmationPanel;
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button cancelButton;
    [SerializeField] private CanvasGroup confirmationPanelCanvasGroup;

    private void Awake()
    {
        if (startButton != null)
            startButton.onClick.AddListener(StartGame);

        if (newGameButton != null)
            newGameButton.onClick.AddListener(ShowConfirmation);

        if (settingsButton != null)
            settingsButton.onClick.AddListener(OpenSettings);

        if (confirmButton != null)
            confirmButton.onClick.AddListener(ConfirmNewGame);

        if (cancelButton != null)
            cancelButton.onClick.AddListener(HideConfirmation);

        if (confirmationPanel != null)
            UIPanelVisibility.Prepare(confirmationPanel, ref confirmationPanelCanvasGroup, false);
    }

    private void Start()
    {
        RefreshButtons();
    }

    private void RefreshButtons()
    {
        if (SaveManager.Instance == null)
        {
            Debug.LogError("SaveManager is missing from the MainMenu scene.");
            if (startButton != null)
                startButton.interactable = false;
            return;
        }

        if (startButton != null)
            startButton.interactable = SaveManager.Instance.HasSave;
    }

    public void StartGame()
    {
        if (SaveManager.Instance == null || !SaveManager.Instance.HasSave)
        {
            Debug.LogWarning("No saved game is available.");
            RefreshButtons();
            return;
        }

        SaveManager.Instance.LoadGame();
        LoadGameScene();
    }

    public void ShowConfirmation()
    {
        if (confirmationPanel != null)
            UIPanelVisibility.SetVisible(confirmationPanel, ref confirmationPanelCanvasGroup, true);
        else
            Debug.LogWarning("Confirmation Panel is not assigned.");
    }

    public void HideConfirmation()
    {
        if (confirmationPanel != null)
            UIPanelVisibility.SetVisible(confirmationPanel, ref confirmationPanelCanvasGroup, false);
    }

    public void ConfirmNewGame()
    {
        if (SaveManager.Instance == null)
        {
            Debug.LogError("SaveManager is missing.");
            return;
        }

        // CreateNewGame replaces the whole snapshot instead of capturing stale scene state.
        SaveManager.Instance.DeleteSave();
        SaveManager.Instance.CreateNewGame();
        GameOverManager.ClearForNewGame();
        PauseManager.ResetPauseStateForNewGame();

        HideConfirmation();
        LoadCharacterCreatorScene();
    }

    public void OpenSettings()
    {
        Debug.Log("Settings menu will be added soon.");
    }

    private void OnDestroy()
    {
        if (startButton != null) startButton.onClick.RemoveListener(StartGame);
        if (newGameButton != null) newGameButton.onClick.RemoveListener(ShowConfirmation);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OpenSettings);
        if (confirmButton != null) confirmButton.onClick.RemoveListener(ConfirmNewGame);
        if (cancelButton != null) cancelButton.onClick.RemoveListener(HideConfirmation);
    }

    private void LoadCharacterCreatorScene()
    {
        Time.timeScale = 1f;
        MenuInputController.EnsureExistsForMenus();
        if (Application.CanStreamedLevelBeLoaded(characterCreatorSceneName))
        {
            SceneManager.LoadScene(characterCreatorSceneName);
        }
        else
        {
            Debug.LogError(
                "Scene '" + characterCreatorSceneName +
                "' was not found. Check Build Profiles > Scene List."
            );
        }
    }

    private void LoadGameScene()
    {
        Time.timeScale = 1f;
        MenuInputController.EnsureExistsForMenus();
        if (Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            SceneManager.LoadScene(gameSceneName);
        }
        else
        {
            Debug.LogError(
                "Scene '" + gameSceneName +
                "' was not found. Check Build Profiles > Scene List."
            );
        }
    }
}
