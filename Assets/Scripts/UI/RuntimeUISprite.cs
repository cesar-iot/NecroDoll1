using UnityEngine;

/// <summary>
/// Supplies a plain white sprite for runtime-generated Unity UI.
/// This avoids depending on legacy editor built-in resource paths that are not
/// available in all Unity versions.
/// </summary>
public static class RuntimeUISprite
{
    private static Sprite whiteSprite;

    public static Sprite GetWhiteSprite()
    {
        if (whiteSprite != null)
            return whiteSprite;

        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            name = "Runtime UI White Sprite Texture",
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        texture.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        texture.Apply(false, true);

        whiteSprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, 2f, 2f),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect);

        whiteSprite.name = "Runtime UI White Sprite";
        whiteSprite.hideFlags = HideFlags.HideAndDontSave;
        return whiteSprite;
    }
}
