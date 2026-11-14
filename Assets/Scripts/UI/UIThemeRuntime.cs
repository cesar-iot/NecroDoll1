using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Shared dark-fantasy palette and runtime styling for authored and runtime-created UI.
/// It leaves gameplay icons and their semantic colours intact.
/// </summary>
[DefaultExecutionOrder(-32000)]
[AddComponentMenu("")]
public sealed class UIThemeRuntime : MonoBehaviour
{
    public static readonly Color InkBackdrop = new Color(0.055f, 0.039f, 0.075f, 1f);
    public static readonly Color Panel = new Color(0.145f, 0.105f, 0.165f, 1f);
    public static readonly Color SurfaceRaised = new Color(0.225f, 0.155f, 0.255f, 1f);
    public static readonly Color SurfaceInset = new Color(0.085f, 0.063f, 0.115f, 1f);
    public static readonly Color Border = new Color(0.48f, 0.33f, 0.49f, 1f);
    public static readonly Color AccentRose = new Color(0.91f, 0.57f, 0.71f, 1f);
    public static readonly Color AccentLavender = new Color(0.78f, 0.71f, 0.94f, 1f);
    public static readonly Color TextPrimary = new Color(0.97f, 0.93f, 0.96f, 1f);
    public static readonly Color TextMuted = new Color(0.75f, 0.68f, 0.77f, 1f);
    public static readonly Color Danger = new Color(0.82f, 0.32f, 0.46f, 1f);
    public static readonly Color DangerSurface = new Color(0.38f, 0.16f, 0.25f, 1f);
    public static readonly Color Gold = new Color(0.88f, 0.73f, 0.48f, 1f);
    public static readonly Color ArtTint = new Color(0.88f, 0.81f, 0.93f, 1f);
    public static readonly Color PrincessMarker = new Color(0.83f, 0.76f, 1f, 1f);
    public static readonly Color EnemyMarker = new Color(0.86f, 0.34f, 0.48f, 1f);
    public static readonly Color ServantMarker = new Color(0.95f, 0.61f, 0.78f, 1f);
    public static readonly Color CoreMarker = new Color(0.91f, 0.72f, 0.43f, 1f);
    public static readonly Color ButtonNormal = new Color(0.25f, 0.17f, 0.29f, 1f);
    public static readonly Color ButtonHover = new Color(0.49f, 0.29f, 0.46f, 1f);
    public static readonly Color ButtonPressed = new Color(0.70f, 0.42f, 0.59f, 1f);
    public static readonly Color ButtonClose = new Color(0.46f, 0.22f, 0.37f, 1f);
    public static readonly Color ButtonDisabled = new Color(0.22f, 0.19f, 0.26f, 0.75f);

    private static UIThemeRuntime instance;
    private readonly HashSet<Graphic> styledGraphics = new HashSet<Graphic>();
    private float nextScanTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (instance != null) return;

        GameObject host = new GameObject("NecroDoll UI Theme");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<UIThemeRuntime>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        styledGraphics.Clear();
        ApplyToLoadedGraphics();
        nextScanTime = Time.unscaledTime + 0.4f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextScanTime) return;

        ApplyToLoadedGraphics();
        nextScanTime = Time.unscaledTime + 0.5f;
    }

    private void ApplyToLoadedGraphics()
    {
        Graphic[] graphics = FindObjectsByType<Graphic>(FindObjectsSortMode.None);
        foreach (Graphic graphic in graphics)
        {
            if (graphic == null || !styledGraphics.Add(graphic)) continue;
            ApplyTheme(graphic);
        }
    }

    private static void ApplyTheme(Graphic graphic)
    {
        TMP_Text text = graphic as TMP_Text;
        if (text != null)
        {
            ApplyTextTheme(text);
            return;
        }

        Image image = graphic as Image;
        if (image == null) return;

        string objectName = image.gameObject.name.ToLowerInvariant();
        if (objectName.Contains("crosshair") || objectName.Contains("reticle")) return;

        if (TryGetMarkerColor(objectName, out Color markerColor))
        {
            TintPreservingAlpha(image, markerColor);
            return;
        }

        if (objectName.Contains("filldoll"))
        {
            TintPreservingAlpha(image, AccentRose);
            return;
        }

        if (objectName.Contains("fill") && HasAncestor(image.transform, "corehealthbar"))
        {
            TintPreservingAlpha(image, CoreMarker);
            return;
        }

        Button button = FindTargetButton(image);
        if (button != null)
        {
            StyleButton(button, image);
            return;
        }

        if (objectName.Contains("backgroundmap"))
        {
            TintPreservingAlpha(image, objectName.Contains("(1)") ? InkBackdrop : ArtTint);
            return;
        }

        if (objectName.Contains("blackbg") || objectName.Contains("backdrop"))
        {
            TintPreservingAlpha(image, InkBackdrop);
            return;
        }

        if (objectName.Contains("background") || objectName == "background")
        {
            TintPreservingAlpha(image, IsPlainUiSprite(image.sprite) ? InkBackdrop : ArtTint);
            return;
        }

        if (objectName.Contains("header"))
        {
            TintPreservingAlpha(image, SurfaceRaised);
            EnsureOutline(image);
            return;
        }

        if (objectName.Contains("slot") || objectName.Contains("grid") ||
            objectName.Contains("tooltip") || objectName.Contains("viewport"))
        {
            TintPreservingAlpha(image, SurfaceInset);
            EnsureOutline(image);
            return;
        }

        if (objectName.Contains("panel") || objectName.Contains("window") || objectName.Contains("frame"))
        {
            TintPreservingAlpha(image, Panel);
            EnsureOutline(image);
        }
    }

    private static void ApplyTextTheme(TMP_Text text)
    {
        string objectName = text.gameObject.name.ToLowerInvariant();
        if (objectName.Contains("item icon") || objectName == "icon") return;

        if (objectName.Contains("world clock phase")) return;

        Color color = TextPrimary;
        if (objectName.Contains("gameover"))
            color = AccentRose;
        else if (objectName.Contains("title") || objectName.Contains("header"))
            color = AccentLavender;
        else if (objectName.Contains("subtitle") || objectName.Contains("description") ||
                 objectName.Contains("hint") || objectName.Contains("status") ||
                 objectName.Contains("tooltip") || objectName.Contains("playtime"))
            color = TextMuted;

        Color current = text.color;
        color.a = current.a;
        text.color = color;
    }

    private static Button FindTargetButton(Image image)
    {
        for (Transform current = image.transform; current != null; current = current.parent)
        {
            Button button = current.GetComponent<Button>();
            if (button != null && button.targetGraphic == image) return button;
        }

        return null;
    }

    private static void StyleButton(Button button, Image image)
    {
        string objectName = button.gameObject.name.ToLowerInvariant();
        Color normal = objectName.Contains("offer") || objectName.Contains("delete")
            ? DangerSurface
            : objectName.Contains("close") ? ButtonClose : ButtonNormal;

        TintPreservingAlpha(image, normal);
        ColorBlock colors = button.colors;
        colors.normalColor = normal;
        colors.highlightedColor = ButtonHover;
        colors.pressedColor = ButtonPressed;
        colors.selectedColor = ButtonHover;
        colors.disabledColor = ButtonDisabled;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.12f;
        button.colors = colors;
        EnsureOutline(image);
    }

    private static bool TryGetMarkerColor(string objectName, out Color color)
    {
        if (objectName.Contains("enemymarker"))
            color = EnemyMarker;
        else if (objectName.Contains("servantmarker"))
            color = ServantMarker;
        else if (objectName.Contains("coremarker"))
            color = CoreMarker;
        else if (objectName.Contains("princessmarker") || objectName.Contains("dollmarker"))
            color = PrincessMarker;
        else
        {
            color = Color.white;
            return false;
        }

        return true;
    }

    private static bool HasAncestor(Transform current, string namePart)
    {
        for (; current != null; current = current.parent)
            if (current.name.ToLowerInvariant().Contains(namePart))
                return true;
        return false;
    }

    private static bool IsPlainUiSprite(Sprite sprite)
    {
        if (sprite == null || sprite.texture == Texture2D.whiteTexture) return true;
        string spriteName = sprite.name.ToLowerInvariant();
        return spriteName == "uisprite" || spriteName == "background" ||
               spriteName.Contains("runtime ui white sprite");
    }

    private static void TintPreservingAlpha(Graphic graphic, Color color)
    {
        color.a = graphic.color.a;
        graphic.color = color;
    }

    private static void EnsureOutline(Image image)
    {
        Outline outline = image.GetComponent<Outline>();
        if (outline == null) outline = image.gameObject.AddComponent<Outline>();
        outline.effectColor = Border;
        outline.effectDistance = new Vector2(1.25f, -1.25f);
        outline.useGraphicAlpha = true;
    }

    public static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }
}
