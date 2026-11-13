#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Project.DollCreatorStandalone;

namespace Project.DollCreatorStandalone.Editor
{
    /// <summary>
    /// Optional repair helper for an already-authored Doll Creator scene.
    /// It only restores serialized button callbacks and a missing floor collider;
    /// it never changes Doll, floor, camera or page transforms/visibility.
    /// </summary>
    public static class DollCreatorSceneRepair
    {
        [MenuItem("Tools/Doll Creator/Repair Button Connections (Preserve Scene Layout)")]
        public static void RepairCurrentScene()
        {
            DollCreatorManager manager = Object.FindFirstObjectByType<DollCreatorManager>();
            if (manager == null)
            {
                EditorUtility.DisplayDialog("Doll Creator", "Aucun DollCreatorManager trouvé dans la scène active.", "OK");
                return;
            }

            Transform dollRoot = manager.dollRoot != null ? manager.dollRoot : manager.transform;
            manager.dollRoot = dollRoot;

            int repairedButtons = 0;
            repairedButtons += Bind("TAB_VISAGE", manager, DollCreatorButtonAction.ShowFace);
            repairedButtons += Bind("TAB_YEUX", manager, DollCreatorButtonAction.ShowEyes);
            repairedButtons += Bind("TAB_CORPS", manager, DollCreatorButtonAction.ShowBody);
            repairedButtons += Bind("TAB_VÊTEMENTS_ACCESSOIRES", manager, DollCreatorButtonAction.ShowClothingAccessories);
            repairedButtons += Bind("TAB_COIFFURE", manager, DollCreatorButtonAction.ShowHair);
            // Legacy tab names are supported so the existing-scene upgrade can be run before repair.
            repairedButtons += Bind("TAB_VÊTEMENTS", manager, DollCreatorButtonAction.ShowClothingAccessories);
            repairedButtons += Bind("TAB_ACCESSOIRES", manager, DollCreatorButtonAction.ShowHair);
            repairedButtons += Bind("SUBTAB_OUTFITS", manager, DollCreatorButtonAction.ShowClothingCategory, DollCreatorInventoryCategory.Outfit);
            repairedButtons += Bind("SUBTAB_BOTTOMS", manager, DollCreatorButtonAction.ShowClothingCategory, DollCreatorInventoryCategory.Bottom);
            repairedButtons += Bind("SUBTAB_TOPS", manager, DollCreatorButtonAction.ShowClothingCategory, DollCreatorInventoryCategory.Top);
            repairedButtons += Bind("SUBTAB_SHOES", manager, DollCreatorButtonAction.ShowClothingCategory, DollCreatorInventoryCategory.Shoes);
            repairedButtons += Bind("SUBTAB_WARDROBE_ACCESSORIES", manager, DollCreatorButtonAction.ShowClothingCategory, DollCreatorInventoryCategory.Accessory);
            repairedButtons += Bind("RESET_BUTTON", manager, DollCreatorButtonAction.Reset);
            repairedButtons += Bind("CONFIRM_BUTTON", manager, DollCreatorButtonAction.Confirm);

            // Ensure exactly one EventSystem module compatible with the project's active input backend.
            DollCreatorSceneBuilder.EnsureEventSystem();

            bool floorColliderVerified = EnsureExistingFloorCollider();

            // Do not force a starting page, reposition Doll, move the floor, or reset the camera.
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorUtility.SetDirty(manager);
            Debug.Log("[Doll Creator] Réparation terminée : " + repairedButtons + " boutons reliés, collider du sol " +
                      (floorColliderVerified ? "vérifié" : "sol non trouvé / collider non vérifié") +
                      ". Aucun Transform ni panneau n'a été déplacé ou réinitialisé.", manager);
            EditorUtility.DisplayDialog("Doll Creator",
                "Réparation terminée.\nBoutons reliés : " + repairedButtons + "\nCollider du sol : " + (floorColliderVerified ? "vérifié" : "non vérifié") +
                "\n\nAucune position, rotation, échelle, caméra ou visibilité de page n'a été réinitialisée.\nEnregistre la scène (Ctrl+S).", "OK");
        }

        private static int Bind(string objectName, DollCreatorManager manager, DollCreatorButtonAction action,
            DollCreatorInventoryCategory category = DollCreatorInventoryCategory.Outfit)
        {
            GameObject target = FindButtonObjectInActiveScene(objectName);
            if (target == null)
            {
                Debug.LogWarning("[Doll Creator] Bouton introuvable pendant la réparation : " + objectName);
                return 0;
            }

            Button button = target.GetComponent<Button>();
            if (button == null)
            {
                Debug.LogWarning("[Doll Creator] Objet " + objectName + " trouvé mais sans composant Button.", target);
                return 0;
            }

            DollCreatorUIButtonAction binding = target.GetComponent<DollCreatorUIButtonAction>();
            if (binding == null) binding = Undo.AddComponent<DollCreatorUIButtonAction>(target);
            binding.manager = manager;
            binding.uiController = null;
            binding.action = action;
            binding.inventoryCategory = category;

            // Remove only callbacks previously registered to this bridge, preserving any custom listeners.
            for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                if (button.onClick.GetPersistentTarget(i) == binding &&
                    button.onClick.GetPersistentMethodName(i) == nameof(DollCreatorUIButtonAction.InvokeAction))
                    UnityEventTools.RemovePersistentListener(button.onClick, i);
            }
            UnityEventTools.AddPersistentListener(button.onClick, binding.InvokeAction);
            EditorUtility.SetDirty(binding);
            EditorUtility.SetDirty(button);
            return 1;
        }


        private static GameObject FindButtonObjectInActiveScene(string objectName)
        {
            // Resources.FindObjectsOfTypeAll includes buttons under inactive pages,
            // unlike GameObject.Find which skips inactive clothing/accessory tabs.
            Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
            Scene activeScene = SceneManager.GetActiveScene();
            for (int i = 0; i < buttons.Length; i++)
            {
                Button candidate = buttons[i];
                if (candidate == null || candidate.gameObject.scene != activeScene) continue;
                if (candidate.gameObject.name == objectName) return candidate.gameObject;
            }
            return null;
        }

        private static bool EnsureExistingFloorCollider()
        {
            GameObject floor = GameObject.Find("Doll_Preview_Floor");
            if (floor == null) return false;

            MeshFilter filter = floor.GetComponent<MeshFilter>();
            MeshCollider meshCollider = floor.GetComponent<MeshCollider>();
            if (meshCollider == null && filter != null && filter.sharedMesh != null)
            {
                meshCollider = Undo.AddComponent<MeshCollider>(floor);
                meshCollider.sharedMesh = filter.sharedMesh;
                EditorUtility.SetDirty(meshCollider);
            }

            // Do not set Static flags or touch the floor Transform.
            EditorUtility.SetDirty(floor);
            return meshCollider != null || floor.GetComponent<Collider>() != null;
        }
    }
}
#endif
