using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum AnnouncementPriority
{
    Normal = 0,
    Important = 1,
    Critical = 2
}

public enum AnnouncementEvent
{
    WaveIncoming,
    WaveCompleted,
    FinalWaveWarning,
    EliteEnemyApproaching,
    BossAppeared,
    BossDefeated,
    EnemyEnteredCathedral,
    ServantCreated,
    ServantDestroyed,
    ServantCritical,
    ServantUpgraded,
    ServantTransformed,
    AllServantsLost,
    CathedralUnderAttack,
    CathedralCoreCritical,
    CathedralCoreDestroyed,
    DefensiveStructureDestroyed,
    CathedralBreached,
    AreaSecured,
    NewAreaDiscovered,
    SpecialObjectFound,
    PowerUnlocked,
    AbilityUnlocked,
    CoffinReady,
    SunsetApproaching,
    Sunrise
}

/// <summary>
/// Central in-game announcement banner. Builds its own overlay at runtime, so no scene
/// references are required. Gameplay systems can announce a catalogue event or custom text.
/// </summary>
[DefaultExecutionOrder(-32000)]
[DisallowMultipleComponent]
public sealed class AnnouncementManager : MonoBehaviour
{
    private sealed class Announcement
    {
        public string message;
        public AnnouncementPriority priority;
    }

    private static AnnouncementManager instance;
    private readonly List<Announcement> queue = new List<Announcement>();
    private CanvasGroup bannerGroup;
    private RectTransform canvasRect;
    private RectTransform bannerRect;
    private RectTransform textRect;
    private TextMeshProUGUI bannerText;
    private bool isPlaying;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;

        // With Enter Play Mode Options, Unity may keep scene objects while resetting
        // static fields. Reuse an existing manager instead of creating a second canvas.
        AnnouncementManager existing = FindAnyObjectByType<AnnouncementManager>();
        if (existing != null)
        {
            instance = existing;
            return;
        }

        GameObject host = new GameObject("AnnouncementManager");
        DontDestroyOnLoad(host);
        host.AddComponent<AnnouncementManager>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        BuildBanner();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    public static void Announce(AnnouncementEvent eventType, string detail = null,
        AnnouncementPriority priority = AnnouncementPriority.Normal)
    {
        string message = GetDefaultMessage(eventType, detail);
        if (!string.IsNullOrWhiteSpace(message))
            Announce(message, priority);
    }

    public static void Announce(string message, AnnouncementPriority priority = AnnouncementPriority.Normal)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (instance == null) Bootstrap();
        if (instance == null) return;

        Announcement entry = new Announcement { message = message.Trim(), priority = priority };
        int insertAt = instance.queue.FindIndex(item => item.priority < priority);
        if (insertAt < 0) instance.queue.Add(entry);
        else instance.queue.Insert(insertAt, entry);

        if (instance.queue.Count > 20)
            instance.queue.RemoveAt(instance.queue.Count - 1);

        if (!instance.isPlaying)
            instance.StartCoroutine(instance.PlayQueue());
    }

    private static string GetDefaultMessage(AnnouncementEvent eventType, string detail)
    {
        switch (eventType)
        {
            case AnnouncementEvent.WaveIncoming:
                return string.IsNullOrEmpty(detail) ? "Une nouvelle vague approche !" : "La vague " + detail + " approche !";
            case AnnouncementEvent.WaveCompleted:
                return string.IsNullOrEmpty(detail) ? "La vague a été repoussée." : "La vague " + detail + " a été repoussée.";
            case AnnouncementEvent.FinalWaveWarning: return "Préparez-vous : le dernier assaut approche !";
            case AnnouncementEvent.EliteEnemyApproaching: return "Une présence terrifiante approche...";
            case AnnouncementEvent.BossAppeared: return "Une créature redoutable est entrée dans la cathédrale !";
            case AnnouncementEvent.BossDefeated: return "La menace a été éliminée !";
            case AnnouncementEvent.EnemyEnteredCathedral: return "Les ennemis ont pénétré dans la cathédrale !";
            case AnnouncementEvent.ServantCreated: return "Un nouvel être s'éveille.";
            case AnnouncementEvent.ServantDestroyed:
                return string.IsNullOrEmpty(detail) ? "Un de vos servants a été détruit !" : "Votre servant « " + detail + " » a été détruit !";
            case AnnouncementEvent.ServantCritical:
                return string.IsNullOrEmpty(detail) ? "Un de vos servants est en danger !" : detail + " est en danger !";
            case AnnouncementEvent.ServantUpgraded: return "Un servant a gagné en puissance.";
            case AnnouncementEvent.ServantTransformed: return "Une de vos créations a changé de forme !";
            case AnnouncementEvent.AllServantsLost: return "Votre armée a été anéantie !";
            case AnnouncementEvent.CathedralUnderAttack: return "La cathédrale est attaquée !";
            case AnnouncementEvent.CathedralCoreCritical: return "Le cœur de la cathédrale est en danger !";
            case AnnouncementEvent.CathedralCoreDestroyed: return "Le cœur de la cathédrale a été détruit !";
            case AnnouncementEvent.DefensiveStructureDestroyed: return "Une défense vient de tomber !";
            case AnnouncementEvent.CathedralBreached: return "Les ennemis ont franchi les défenses !";
            case AnnouncementEvent.AreaSecured: return "Cette zone est désormais sécurisée.";
            case AnnouncementEvent.NewAreaDiscovered: return "Un nouvel endroit a été découvert.";
            case AnnouncementEvent.SpecialObjectFound: return "Vous avez découvert un objet mystérieux.";
            case AnnouncementEvent.PowerUnlocked: return "Un nouveau pouvoir s'éveille en vous.";
            case AnnouncementEvent.AbilityUnlocked: return "Une nouvelle capacité est disponible.";
            case AnnouncementEvent.CoffinReady: return "La maturation du cercueil est terminée : vos objets sont prêts !";
            case AnnouncementEvent.SunsetApproaching: return "Le soleil va bientôt se coucher. La nuit approche...";
            case AnnouncementEvent.Sunrise: return "Le soleil se lève. Un nouveau jour commence.";
            default: return null;
        }
    }

    private void BuildBanner()
    {
        GameObject canvasObject = new GameObject("AnnouncementCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvasRect = canvasObject.GetComponent<RectTransform>();

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject banner = new GameObject("AnnouncementBanner",
            typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(RectMask2D));
        banner.transform.SetParent(canvasObject.transform, false);
        bannerRect = banner.GetComponent<RectTransform>();
        bannerRect.anchorMin = new Vector2(0.18f, 1f);
        bannerRect.anchorMax = new Vector2(0.82f, 1f);
        bannerRect.pivot = new Vector2(0.5f, 1f);
        bannerRect.anchoredPosition = new Vector2(0f, -28f);
        bannerRect.sizeDelta = new Vector2(0f, 48f);

        Image background = banner.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.64f);
        background.raycastTarget = false;

        bannerGroup = banner.GetComponent<CanvasGroup>();
        bannerGroup.alpha = 0f;
        bannerGroup.interactable = false;
        bannerGroup.blocksRaycasts = false;
        banner.SetActive(false);

        GameObject textObject = new GameObject("ScrollingAnnouncementText",
            typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(banner.transform, false);
        textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0.5f, 0.5f);
        textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.pivot = new Vector2(0f, 0.5f);

        bannerText = textObject.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
            bannerText.font = TMP_Settings.defaultFontAsset;
        bannerText.color = Color.white;
        bannerText.fontSize = 20f;
        bannerText.alignment = TextAlignmentOptions.MidlineLeft;
        bannerText.textWrappingMode = TextWrappingModes.NoWrap;
        bannerText.overflowMode = TextOverflowModes.Overflow;
        bannerText.raycastTarget = false;
    }

    private IEnumerator PlayQueue()
    {
        isPlaying = true;
        while (queue.Count > 0)
        {
            Announcement next = queue[0];
            queue.RemoveAt(0);
            yield return PlayOne(next);
        }
        isPlaying = false;
    }

    private IEnumerator PlayOne(Announcement announcement)
    {
        bannerText.text = announcement.message;
        bannerText.ForceMeshUpdate();

        // CanvasScaler uses reference-resolution units; Screen.width would be wrong on non-1080p displays.
        float canvasWidth = canvasRect != null && canvasRect.rect.width > 0f ? canvasRect.rect.width : 1920f;
        float bannerWidth = Mathf.Max(320f, canvasWidth * 0.64f);
        float textWidth = Mathf.Max(40f, bannerText.preferredWidth + 36f);
        textRect.sizeDelta = new Vector2(textWidth, 48f);
        textRect.anchoredPosition = new Vector2(bannerWidth * 0.5f, 0f);

        bannerRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, bannerWidth);
        bannerGroup.alpha = 0f;
        bannerRect.gameObject.SetActive(true);
        yield return FadeTo(1f, 0.18f);

        const float scrollSpeed = 180f;
        float x = bannerWidth * 0.5f;
        float endX = -bannerWidth * 0.5f - textWidth;
        while (x > endX)
        {
            x -= scrollSpeed * Time.unscaledDeltaTime;
            textRect.anchoredPosition = new Vector2(x, 0f);
            yield return null;
        }

        yield return FadeTo(0f, 0.2f);
        bannerRect.gameObject.SetActive(false);
    }

    private IEnumerator FadeTo(float target, float duration)
    {
        float start = bannerGroup.alpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            bannerGroup.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        bannerGroup.alpha = target;
    }
}
