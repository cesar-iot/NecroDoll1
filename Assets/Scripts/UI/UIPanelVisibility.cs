using UnityEngine;

/// <summary>
/// Hides/shows scene-authored UI panels without repeatedly disabling their Button/Selectable children.
/// The panel remains active; CanvasGroup controls visibility, interaction and pointer blocking.
/// </summary>
public static class UIPanelVisibility
{
    public static CanvasGroup Prepare(GameObject panel, ref CanvasGroup group, bool visible = false)
    {
        if (panel == null) return null;
        if (group == null) group = panel.GetComponent<CanvasGroup>();
        if (group == null) group = panel.AddComponent<CanvasGroup>();

        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
        if (!panel.activeSelf) panel.SetActive(true);
        return group;
    }

    public static void SetVisible(GameObject panel, ref CanvasGroup group, bool visible)
    {
        if (panel == null) return;
        if (group == null) group = panel.GetComponent<CanvasGroup>();
        if (group == null) group = panel.AddComponent<CanvasGroup>();

        if (!visible)
        {
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            return;
        }

        // If authored inactive, prepare the panel as hidden before its first activation.
        if (!panel.activeSelf)
        {
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            panel.SetActive(true);
        }
        group.alpha = 1f;
        group.interactable = true;
        group.blocksRaycasts = true;
    }

    public static bool IsVisible(GameObject panel, CanvasGroup group)
    {
        return panel != null && panel.activeInHierarchy && group != null && group.alpha > 0.001f;
    }
}
