using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class InventorySlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public int SlotIndex { get; private set; }
    public bool HasItem => currentKind >= 0 && currentCount > 0;

    private InventoryUI owner;
    private Image background;
    private TMP_Text iconText;
    private TMP_Text countText;
    private CanvasGroup canvasGroup;
    private int currentKind = -1;
    private int currentCount;
    private bool dragging;

    public void Initialize(InventoryUI inventoryUI, int slotIndex, Image slotImage,
        TMP_Text icon, TMP_Text count)
    {
        owner = inventoryUI;
        SlotIndex = slotIndex;
        background = slotImage;
        iconText = icon;
        countText = count;
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = true;
        canvasGroup.interactable = true;
        SetItem(-1, 0, string.Empty);
    }

    public void SetItem(int kind, int count, string abbreviation)
    {
        currentKind = count > 0 ? kind : -1;
        currentCount = Mathf.Max(0, count);
        if (iconText != null)
        {
            iconText.text = currentKind >= 0 ? abbreviation : string.Empty;
            iconText.color = GetKindColor(currentKind);
        }
        if (countText != null)
            countText.text = currentKind >= 0 ? currentCount.ToString() : string.Empty;
        RefreshAppearance();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if(eventData.button!=PointerEventData.InputButton.Left||!HasItem||owner==null)return;
        if(owner.IsCoffinMode)owner.TryDepositFromSlot(SlotIndex);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (HasItem && owner != null)
            owner.ShowTooltipForSlot(SlotIndex, eventData.position);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null && !dragging)
            owner.HideTooltip();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!HasItem || owner == null) return;
        dragging = true;
        if (canvasGroup != null) canvasGroup.blocksRaycasts = false;
        owner.BeginSlotDrag(this, eventData);
        RefreshAppearance();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (dragging && owner != null)
            owner.UpdateSlotDrag(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!dragging) return;
        if (owner != null)
            owner.EndSlotDrag(this, eventData);
        if (canvasGroup != null) canvasGroup.blocksRaycasts = true;
        dragging = false;
        RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        if (background == null) return;
        if (!HasItem)
            background.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceInset, 0.92f);
        else if (dragging)
            background.color = UIThemeRuntime.WithAlpha(UIThemeRuntime.SurfaceRaised, 0.45f);
        else
            background.color = UIThemeRuntime.SurfaceRaised;
    }

    private static Color GetKindColor(int kind)
    {
        switch (kind)
        {
            case 0: return UIThemeRuntime.Gold;
            case 1: return UIThemeRuntime.AccentLavender;
            case 2: return UIThemeRuntime.AccentRose;
            default: return Color.clear;
        }
    }
}
