using UnityEngine;

public class DangerManager : MonoBehaviour
{
    public static DangerManager Instance { get; private set; }
    [Header("DANGER")]
    [SerializeField, Min(0f)] private float startingDanger = 0f;
    [SerializeField, Min(0f)] private float dangerIncreasePerMinute = 5f;
    [SerializeField, Min(1f)] private float maxDanger = 100f;
    [SerializeField, Min(0f)] private float daytimeDangerMultiplier = 1.5f;
    [SerializeField, Min(0f)] private float nighttimeDangerMultiplier = 0.35f;

    private float danger;
    private DayNightCycle dayNightCycle;
    private bool loaded;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        danger = Mathf.Clamp(startingDanger, 0f, maxDanger);
    }

    private void Start()
    {
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave && SaveManager.Instance.CurrentSave != null)
            LoadFromSave(SaveManager.Instance.CurrentSave);
        dayNightCycle = FindAnyObjectByType<DayNightCycle>();
        loaded = true;
    }

    private void Update()
    {
        if (!loaded || Time.timeScale <= 0f || GameOverManager.IsGameOver) return;
        float multiplier = dayNightCycle != null && dayNightCycle.IsNight()
            ? nighttimeDangerMultiplier
            : daytimeDangerMultiplier;
        danger = Mathf.Clamp(danger + dangerIncreasePerMinute / 60f * multiplier * Time.deltaTime, 0f, maxDanger);
    }

    public void AddDanger(float amount)
    {
        if (amount <= 0f) return;
        danger = Mathf.Clamp(danger + amount, 0f, maxDanger);
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null) return;
        danger = data.hasDanger ? Mathf.Clamp(data.danger, 0f, maxDanger) : Mathf.Clamp(startingDanger, 0f, maxDanger);
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;
        data.hasDanger = true;
        data.danger = danger;
    }

    public float GetDanger() => danger;
    public float GetDangerPercent() => maxDanger <= 0f ? 0f : danger / maxDanger;

    /// <summary>Slowly escalating pressure shared by enemy damage and spawn pacing.</summary>
    public float GetEnemyPressureMultiplier() => 1f + GetDangerPercent() * 0.2f;
    public float GetSpawnPressureMultiplier() => 1f - GetDangerPercent() * 0.18f;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
