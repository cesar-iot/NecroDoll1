using UnityEngine;

public class PrincessExperience : MonoBehaviour
{
    [Header("LEVEL")]
    [SerializeField, Min(1)] private int startingLevel = 1;
    [SerializeField, Min(1f)] private float startingRequiredXP = 100f;
    [SerializeField, Min(1f)] private float xpGrowth = 1.35f;

    private int currentLevel;
    private float currentXP;
    private float requiredXP;

    private PrincessHealth princessHealth;
    private bool loadedFromSave;

    private void Awake()
    {
        currentLevel = Mathf.Max(1, startingLevel);
        currentXP = 0f;
        requiredXP = Mathf.Max(1f, startingRequiredXP);
        princessHealth = GetComponent<PrincessHealth>();
    }

    private void Start()
    {
        if (SaveManager.Instance != null &&
            SaveManager.Instance.HasSave &&
            SaveManager.Instance.CurrentSave != null)
        {
            LoadFromSave(SaveManager.Instance.CurrentSave);
        }
        else
        {
            loadedFromSave = true;
        }
    }

    public void AddXP(float amount)
    {
        if (amount <= 0f)
            return;

        currentXP += amount;
        Debug.Log("Gained " + amount + " XP.");

        while (currentXP >= requiredXP)
        {
            currentXP -= requiredXP;
            LevelUp();
        }

        SaveProgress();
    }

    private void LevelUp()
    {
        currentLevel++;
        requiredXP *= Mathf.Max(1.01f, xpGrowth);
        Debug.Log("LEVEL UP! Princess is now level " + currentLevel);

        if (princessHealth != null)
            princessHealth.RefreshUpgrades();
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null || loadedFromSave)
            return;

        if (data.hasPrincessExperience)
        {
            currentLevel = Mathf.Max(Mathf.Max(1, startingLevel), data.playerLevel);
            currentXP = Mathf.Max(0f, data.playerExperience);

            float calculatedRequiredXP = Mathf.Max(1f, startingRequiredXP) *
                Mathf.Pow(Mathf.Max(1.01f, xpGrowth), Mathf.Max(0, currentLevel - startingLevel));
            requiredXP = data.playerRequiredXP > 0f ? data.playerRequiredXP : calculatedRequiredXP;

            // Defend against malformed or hand-edited save files.
            while (currentXP >= requiredXP)
            {
                currentXP -= requiredXP;
                currentLevel++;
                requiredXP *= Mathf.Max(1.01f, xpGrowth);
            }
        }
        else
        {
            currentLevel = Mathf.Max(1, startingLevel);
            currentXP = 0f;
            requiredXP = Mathf.Max(1f, startingRequiredXP);
        }

        loadedFromSave = true;
    }

    public void ResetForNewGame()
    {
        currentLevel = Mathf.Max(1, startingLevel);
        currentXP = 0f;
        requiredXP = Mathf.Max(1f, startingRequiredXP);
        loadedFromSave = true;
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null || !loadedFromSave)
            return;

        data.hasPrincessExperience = true;
        data.playerLevel = currentLevel;
        data.playerExperience = currentXP;
        data.playerRequiredXP = requiredXP;
    }

    private void SaveProgress()
    {
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.RequestSave();
    }

    public int GetLevel() => currentLevel;
    public float GetCurrentXP() => currentXP;
    public float GetRequiredXP() => requiredXP;
}
