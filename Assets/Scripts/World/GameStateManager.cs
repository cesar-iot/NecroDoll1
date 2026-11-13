using UnityEngine;

/// <summary>Single source of truth for victory/defeat. Defeat always opens a Game Over screen.</summary>
public class GameStateManager : MonoBehaviour
{
    public static GameStateManager Instance { get; private set; }
    public enum GameState { Playing, Victory, Defeat, Paused }
    private GameState currentState = GameState.Playing;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        currentState = GameState.Playing;
    }

    public void DefeatPlayer()
    {
        DefeatPlayer("La princesse ou le noyau de la cathédrale a été détruit.");
    }

    public void DefeatPlayer(string reason)
    {
        // The first cause is preserved so the designer's GameOver scene displays a useful,
        // specific message rather than a generic one from an earlier callback.
        currentState = GameState.Defeat;
        GameOverManager.TriggerGameOver(reason);
    }

    public void Victory()
    {
        if (currentState != GameState.Playing) return;
        currentState = GameState.Victory;
        Debug.Log("VICTOIRE");
    }

    public void ResetForNewGame() { currentState = GameState.Playing; GameOverManager.ClearForNewGame(); }
    public GameState GetState() => currentState;
    public bool IsPlaying() => currentState == GameState.Playing;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
