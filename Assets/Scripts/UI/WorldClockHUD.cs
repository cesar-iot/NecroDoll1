using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Compact day, time, and day/night indicator for the playable HUD.
/// It is created by DayNightCycle so both gameplay scenes use the same display.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("")]
public sealed class WorldClockHUD : MonoBehaviour
{
    private DayNightCycle cycle;
    private CanvasGroup canvasGroup;
    private TMP_Text dayText;
    private TMP_Text timeText;
    private TMP_Text phaseText;
    private Image accentLine;
    private int displayedMinute = -1;
    private int displayedDay = -1;
    private bool displayedNight;
    private bool hasDisplayedPhase;

    public static void Attach(DayNightCycle dayNightCycle)
    {
        if (dayNightCycle == null) return;

        WorldClockHUD hud = FindAnyObjectByType<WorldClockHUD>();
        if (hud == null)
        {
            GameObject hudObject = new GameObject("World Clock HUD");
            hud = hudObject.AddComponent<WorldClockHUD>();
        }

        hud.Initialize(dayNightCycle);
    }

    private void Initialize(DayNightCycle dayNightCycle)
    {
        cycle = dayNightCycle;
        if (canvasGroup != null) return;

        gameObject.layer = 5;
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        RectTransform panel = CreateImage("World Clock Panel", transform,
            new Vector2(260f, 82f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f, -24f), UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.96f));
        Image panelImage = panel.GetComponent<Image>();
        panelImage.raycastTarget = false;

        Outline outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = UIThemeRuntime.Border;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;

        accentLine = CreateImage("World Clock Accent", panel,
            new Vector2(3f, 82f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            Vector2.zero, UIThemeRuntime.AccentRose).GetComponent<Image>();
        accentLine.raycastTarget = false;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        dayText = CreateText("World Clock Title", panel, "JOUR 01", font,
            14f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft,
            new Vector2(14f, -8f), new Vector2(142f, 22f));
        timeText = CreateText("World Clock Time", panel, "08:24", font,
            30f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft,
            new Vector2(14f, -31f), new Vector2(150f, 42f));
        phaseText = CreateText("World Clock Phase", panel, "JOUR", font,
            13f, FontStyles.Bold, TextAlignmentOptions.MidlineRight,
            new Vector2(-14f, -10f), new Vector2(82f, 22f),
            new Vector2(1f, 1f), new Vector2(1f, 1f));

        RefreshReadout();
    }

    private void Update()
    {
        if (cycle == null) return;

        bool shouldShow = !PauseManager.IsPaused && !GameOverManager.IsGameOver &&
                          !WorldMapOverlay.IsOpen && !InventoryUI.IsOpen &&
                          !CathedralMenuUI.IsOpen && !BedSleepInteraction.IsMenuOpen &&
                          !CoffinResourceInvestment.IsMenuOpen;
        float targetAlpha = shouldShow ? 1f : 0f;
        canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 8f);

        RefreshReadout();
    }

    private void RefreshReadout()
    {
        if (cycle == null || dayText == null || timeText == null || phaseText == null) return;

        int totalMinutes = Mathf.FloorToInt(Mathf.Repeat(cycle.GetTimeOfDay(), 1f) * 1440f);
        int day = Mathf.Max(1, cycle.CurrentDay);
        bool night = cycle.IsNight();

        if (displayedMinute != totalMinutes)
        {
            displayedMinute = totalMinutes;
            int hour = totalMinutes / 60;
            int minute = totalMinutes % 60;
            timeText.text = $"{hour:00}:{minute:00}";
        }

        if (displayedDay != day)
        {
            displayedDay = day;
            dayText.text = $"JOUR {day:00}";
        }

        if (!hasDisplayedPhase || displayedNight != night)
        {
            phaseText.text = night ? "NUIT" : "JOUR";
            Color phaseColor = night ? UIThemeRuntime.AccentLavender : UIThemeRuntime.AccentRose;
            phaseText.color = phaseColor;
            accentLine.color = phaseColor;
            displayedNight = night;
            hasDisplayedPhase = true;
        }
    }

    private static RectTransform CreateImage(
        string objectName, Transform parent, Vector2 size, Vector2 anchor,
        Vector2 pivot, Vector2 position, Color color)
    {
        GameObject imageObject = new GameObject(objectName,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.layer = 5;

        RectTransform rect = imageObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image image = imageObject.GetComponent<Image>();
        image.sprite = RuntimeUISprite.GetWhiteSprite();
        image.color = color;
        return rect;
    }

    private static TMP_Text CreateText(
        string objectName, Transform parent, string value, TMP_FontAsset font,
        float fontSize, FontStyles style, TextAlignmentOptions alignment,
        Vector2 position, Vector2 size)
    {
        return CreateText(objectName, parent, value, font, fontSize, style,
            alignment, position, size, new Vector2(0f, 1f), new Vector2(0f, 1f));
    }

    private static TMP_Text CreateText(
        string objectName, Transform parent, string value, TMP_FontAsset font,
        float fontSize, FontStyles style, TextAlignmentOptions alignment,
        Vector2 position, Vector2 size, Vector2 anchor, Vector2 pivot)
    {
        GameObject textObject = new GameObject(objectName,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.layer = 5;

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        TMP_Text text = textObject.GetComponent<TMP_Text>();
        if (font != null) text.font = font;
        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = UIThemeRuntime.TextPrimary;
        text.raycastTarget = false;
        return text;
    }
}
