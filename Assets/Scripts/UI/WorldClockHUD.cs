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
    private Image nightSector;
    private RectTransform currentTimeMarkerRect;
    private Canvas clockCanvas;
    private RectTransform panelRect;
    private WorldMapOverlay mapOverlay;
    private readonly Vector3[] minimapCorners = new Vector3[4];
    private bool searchedForMapOverlay;
    private const float MinimapClockGap = 12f;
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
        clockCanvas = canvas;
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

        panelRect = CreateImage("World Clock Panel", transform,
            new Vector2(260f, 82f), Vector2.one, Vector2.one,
            new Vector2(-24f, -24f), UIThemeRuntime.WithAlpha(UIThemeRuntime.Panel, 0.96f));
        RectTransform panel = panelRect;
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

        RectTransform dial = CreateImage("World Clock Dial", panel,
            new Vector2(68f, 68f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f),
            new Vector2(44f, -41f), UIThemeRuntime.AccentRose);
        Image dialImage = dial.GetComponent<Image>();
        dialImage.sprite = GetClockCircleSprite();
        dialImage.raycastTarget = false;
        Outline dialOutline = dial.gameObject.AddComponent<Outline>();
        dialOutline.effectColor = UIThemeRuntime.Border;
        dialOutline.effectDistance = new Vector2(1.5f, -1.5f);
        dialOutline.useGraphicAlpha = true;

        nightSector = CreateImage("World Clock Night Sector", dial,
            new Vector2(68f, 68f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Color(0.008f, 0.008f, 0.015f, 1f)).GetComponent<Image>();
        nightSector.sprite = GetClockCircleSprite();
        nightSector.type = Image.Type.Filled;
        nightSector.fillMethod = Image.FillMethod.Radial360;
        nightSector.fillOrigin = (int)Image.Origin360.Left;
        nightSector.fillClockwise = true;
        nightSector.fillAmount = cycle.GetNightDurationFraction();
        nightSector.raycastTarget = false;

        currentTimeMarkerRect = CreateImage("World Clock Current Time", dial,
            new Vector2(9f, 9f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, UIThemeRuntime.TextPrimary);
        Image timeMarker = currentTimeMarkerRect.GetComponent<Image>();
        timeMarker.sprite = GetClockCircleSprite();
        timeMarker.raycastTarget = false;
        Outline markerOutline = currentTimeMarkerRect.gameObject.AddComponent<Outline>();
        markerOutline.effectColor = UIThemeRuntime.InkBackdrop;
        markerOutline.effectDistance = new Vector2(1f, -1f);
        markerOutline.useGraphicAlpha = true;

        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        dayText = CreateText("World Clock Title", panel, "JOUR 01", font,
            14f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft,
            new Vector2(88f, -8f), new Vector2(76f, 22f));
        timeText = CreateText("World Clock Time", panel, "08:24", font,
            30f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft,
            new Vector2(88f, -31f), new Vector2(145f, 42f));
        phaseText = CreateText("World Clock Phase", panel, "JOUR", font,
            13f, FontStyles.Bold, TextAlignmentOptions.MidlineRight,
            new Vector2(-12f, -9f), new Vector2(82f, 22f),
            new Vector2(1f, 1f), new Vector2(1f, 1f));

        RefreshReadout();
        AlignBelowMinimap();
    }

    private void Update()
    {
        if (cycle == null) return;

        AlignBelowMinimap();
        bool shouldShow = !PauseManager.IsPaused && !GameOverManager.IsGameOver &&
                          !WorldMapOverlay.IsOpen && !InventoryUI.IsOpen &&
                          !CathedralMenuUI.IsOpen && !BedSleepInteraction.IsMenuOpen &&
                          !CoffinResourceInvestment.IsMenuOpen;
        float targetAlpha = shouldShow ? 1f : 0f;
        canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 8f);

        RefreshReadout();
    }

    private void AlignBelowMinimap()
    {
        if (panelRect == null || clockCanvas == null) return;

        if (!searchedForMapOverlay)
        {
            mapOverlay = FindAnyObjectByType<WorldMapOverlay>();
            searchedForMapOverlay = true;
        }

        RectTransform mapArea = mapOverlay != null ? mapOverlay.MapAreaRect : null;
        RectTransform canvasRect = clockCanvas.transform as RectTransform;
        if (mapArea == null || canvasRect == null) return;

        mapArea.GetWorldCorners(minimapCorners);
        Vector2 screenBottomRight = RectTransformUtility.WorldToScreenPoint(null, minimapCorners[3]);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect, screenBottomRight, null, out Vector2 localBottomRight))
            return;

        Vector2 topRightAnchor = new Vector2(canvasRect.rect.xMax, canvasRect.rect.yMax);
        panelRect.anchoredPosition =
            localBottomRight - topRightAnchor + Vector2.down * MinimapClockGap;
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

        nightSector.fillAmount = cycle.GetNightDurationFraction();
        float angle = Mathf.PI * 0.5f - cycle.GetTimeOfDay() * Mathf.PI * 2f;
        currentTimeMarkerRect.anchoredPosition =
            new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 26f;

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

    private static Sprite clockCircleSprite;

    private static Sprite GetClockCircleSprite()
    {
        if (clockCircleSprite != null)
            return clockCircleSprite;

        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "World Clock Circle Texture",
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size) * 2f - 1f;
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                float radius = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha = Mathf.Clamp01((1f - radius) * size * 0.5f + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false, true);
        clockCircleSprite = Sprite.Create(
            texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect);
        clockCircleSprite.name = "World Clock Circle Sprite";
        clockCircleSprite.hideFlags = HideFlags.HideAndDontSave;
        return clockCircleSprite;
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
