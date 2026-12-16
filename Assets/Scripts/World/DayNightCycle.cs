using System;
using UnityEngine;

/// <summary>Day lasts in the middle half of the cycle; night is deliberately quieter.</summary>
public class DayNightCycle : MonoBehaviour
{
    private const float SunriseTimeOfDay = 0.25f;
    private const float SunsetTimeOfDay = 0.75f;
    private const float SunsetWarningTimeOfDay = 0.70f;

    /// <summary>Raised once whenever night ends, including a bed-driven skip to daytime.</summary>
    public static event Action DayStarted;

    [Header("TIME")]
    [SerializeField, Min(30f)] private float dayLength = 300f;
    [SerializeField, Range(0f, 1f)] private float startingTime = 0.35f;
    [Header("SUN")]
    [SerializeField] private Light sun;
    [Header("GAMEPLAY BALANCE")]
    [SerializeField, Min(0f)] private float daytimeEnemyDamageMultiplier = 1.2f;
    [SerializeField, Min(0f)] private float nighttimeEnemyDamageMultiplier = 0.65f;
    [SerializeField, Min(0.1f)] private float daytimeEnemyCooldownMultiplier = 0.85f;
    [SerializeField, Min(0.1f)] private float nighttimeEnemyCooldownMultiplier = 1.3f;

    private float timeOfDay;
    private int currentDay = 1;

    public int CurrentDay => currentDay;

    private void Start()
    {
        timeOfDay = Mathf.Repeat(startingTime, 1f);
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave && SaveManager.Instance.CurrentSave != null)
            LoadFromSave(SaveManager.Instance.CurrentSave);
        UpdateSun();
        WorldClockHUD.Attach(this);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || GameOverManager.IsGameOver) return;
        bool wasNight = IsNight();
        float previousTime = timeOfDay;
        timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime / Mathf.Max(30f, dayLength), 1f);
        UpdateSun();

        if (CrossedTime(previousTime, timeOfDay, SunsetWarningTimeOfDay))
            AnnouncementManager.Announce(AnnouncementEvent.SunsetApproaching, priority: AnnouncementPriority.Important);

        if (wasNight && IsDay()) BeginNewDay();
    }

    private void UpdateSun()
    {
        if (sun == null) return;
        float angle = timeOfDay * 360f - 90f;
        sun.transform.rotation = Quaternion.Euler(angle, 170f, 0f);
        // Peaks at noon (0.5), reaches 0 at sunrise (0.25) and sunset (0.75), matching the sun angle.
        float daylight = Mathf.Clamp01(Mathf.Sin((timeOfDay - SunriseTimeOfDay) * Mathf.PI * 2f));
        sun.intensity = Mathf.Lerp(0.08f, 1f, daylight);
    }

    public void LoadFromSave(SaveData data)
    {
        if (data == null) return;
        if (data.hasWorldTime) timeOfDay = Mathf.Repeat(data.worldTimeOfDay, 1f);
        currentDay = data.hasWorldDayCount ? Mathf.Max(1, data.worldDayCount) : 1;
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null) return;
        data.hasWorldTime = true;
        data.worldTimeOfDay = Mathf.Repeat(timeOfDay, 1f);
        data.hasWorldDayCount = true;
        data.worldDayCount = Mathf.Max(1, currentDay);
    }

    /// <summary>Skips the remaining night and places the world at early daylight.</summary>
    public void SkipNightAndStartDay()
    {
        bool wasNight = IsNight();
        // Start just inside daytime, immediately after sunrise.
        timeOfDay = SunriseTimeOfDay + 0.01f;
        UpdateSun();
        if (wasNight) BeginNewDay();
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.RequestSave();
    }

    private void BeginNewDay()
    {
        AnnouncementManager.Announce(AnnouncementEvent.Sunrise, priority: AnnouncementPriority.Important);
        if (currentDay < int.MaxValue) currentDay = Mathf.Max(1, currentDay + 1);
        DayStarted?.Invoke();
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.RequestSave();
    }

    private static bool CrossedTime(float previous, float current, float threshold)
    {
        return previous < threshold && current >= threshold || current < previous && (threshold > previous || threshold <= current);
    }

    public float GetTimeOfDay() => timeOfDay;
    public float GetNightDurationFraction() => Mathf.Repeat(SunriseTimeOfDay - SunsetTimeOfDay, 1f);
    public bool IsNight() => timeOfDay >= SunsetTimeOfDay || timeOfDay < SunriseTimeOfDay;
    public bool IsDay() => !IsNight();
    public float GetEnemyDamageMultiplier() => IsNight() ? nighttimeEnemyDamageMultiplier : daytimeEnemyDamageMultiplier;
    public float GetEnemyCooldownMultiplier() => IsNight() ? nighttimeEnemyCooldownMultiplier : daytimeEnemyCooldownMultiplier;
}
