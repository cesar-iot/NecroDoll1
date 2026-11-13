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
            background.color = new Color(0.075f, 0.075f, 0.095f, 0.92f);
        else if (dragging)
            background.color = new Color(0.22f, 0.18f, 0.24f, 0.45f);
        else
            background.color = new Color(0.17f, 0.15f, 0.20f, 1f);
    }

    private static Color GetKindColor(int kind)
    {
        switch (kind)
        {
            case 0: return new Color(0.98f, 0.76f, 0.48f, 1f);
            case 1: return new Color(0.66f, 0.82f, 0.95f, 1f);
            case 2: return new Color(0.79f, 0.72f, 0.94f, 1f);
            default: return Color.clear;
        }
    }
}
