using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    public enum DollCreatorButtonAction
    {
        // Keep the original numeric values for serialized compatibility.
        ShowBody = 0,
        ShowFace = 1,
        Reset = 2,
        Confirm = 3,
        ShowEyes = 4,
        ShowClothing = 5,
        ShowAccessories = 6,
        ShowClothingCategory = 7,
        ShowAccessoryCategory = 8,
        ShowHair = 9,
        ShowClothingAccessories = 10,
        SelectColorZoneX = 11,
        SelectColorZoneY = 12,
        SelectColorZoneZ = 13,
        ClearSelectedColorOverride = 14,
        ToggleGlobalPaletteEditing = 15
    }

    /// <summary>
    /// Persistent uGUI event target used by the generated standalone scene.
    /// The scene builder registers InvokeAction in Button.onClick as a persistent UnityEvent,
    /// so the callback survives saving/reopening the generated scene.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class DollCreatorUIButtonAction : MonoBehaviour
    {
        [Header("Standalone Doll Creator")]
        public DollCreatorManager manager;
        public DollCreatorButtonAction action;
        public DollCreatorInventoryCategory inventoryCategory;

        [Header("Legacy compatibility (optional)")]
        public DollCreatorUIController uiController;

        /// <summary>
        /// Called by the Button's serialized (persistent) onClick event.
        /// Keep this public and parameterless so UnityEventTools can register it in the scene.
        /// </summary>
        public void InvokeAction()
        {
            if (manager != null)
            {
                switch (action)
                {
                    case DollCreatorButtonAction.ShowBody: manager.ShowBody(); break;
                    case DollCreatorButtonAction.ShowFace: manager.ShowFace(); break;
                    case DollCreatorButtonAction.ShowEyes: manager.ShowEyes(); break;
                    case DollCreatorButtonAction.ShowClothing: manager.ShowClothing(); break;
                    case DollCreatorButtonAction.ShowAccessories: manager.ShowHair(); break; // Legacy action: old Accessories page is now Hair.
                    case DollCreatorButtonAction.ShowHair: manager.ShowHair(); break;
                    case DollCreatorButtonAction.ShowClothingAccessories: manager.ShowClothingAccessories(); break;
                    case DollCreatorButtonAction.ShowClothingCategory: manager.ShowClothingCategory(inventoryCategory); break;
                    case DollCreatorButtonAction.ShowAccessoryCategory: manager.ShowAccessoryCategory(inventoryCategory); break;
                    case DollCreatorButtonAction.Reset: manager.ResetAll(); break;
                    case DollCreatorButtonAction.Confirm: manager.ConfirmAndStartGame(); break;
                    case DollCreatorButtonAction.SelectColorZoneX: manager.SelectColorZoneX(); break;
                    case DollCreatorButtonAction.SelectColorZoneY: manager.SelectColorZoneY(); break;
                    case DollCreatorButtonAction.SelectColorZoneZ: manager.SelectColorZoneZ(); break;
                    case DollCreatorButtonAction.ClearSelectedColorOverride: manager.ClearSelectedItemColorOverride(); break;
                    case DollCreatorButtonAction.ToggleGlobalPaletteEditing: manager.ToggleGlobalPaletteEditing(); break;
                }
                return;
            }

            // Preserve compatibility with the earlier two-panel test controller.
            if (uiController == null) return;
            switch (action)
            {
                case DollCreatorButtonAction.ShowBody: uiController.ShowBody(); break;
                case DollCreatorButtonAction.ShowFace: uiController.ShowFace(); break;
                case DollCreatorButtonAction.Reset: uiController.ResetAll(); break;
                case DollCreatorButtonAction.Confirm: uiController.ConfirmAndSave(); break;
            }
        }
    }
}
