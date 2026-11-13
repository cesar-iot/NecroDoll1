using UnityEngine.EventSystems;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Invisible pointer handler for the existing colour-wheel caption.
    /// Left click cycles XYZ; right click toggles global-palette editing.
    /// It also captures pointer-down/drag so caption interactions never paint the wheel.
    /// </summary>
    public sealed class DollCreatorColorWheelLabelInput : UnityEngine.MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerClickHandler
    {
        public DollCreatorColorWheelUI owner;

        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner == null || eventData == null) return;
            if (eventData.button == PointerEventData.InputButton.Right)
                owner.ToggleGlobalPaletteFromLabel();
            else if (eventData.button == PointerEventData.InputButton.Left)
                owner.CycleZoneFromLabel();
            else if (eventData.button == PointerEventData.InputButton.Middle)
                owner.ClearAssetOverrideFromLabel();
        }
    }
}
