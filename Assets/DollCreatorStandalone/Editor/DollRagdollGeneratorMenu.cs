#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    internal static class DollRagdollGeneratorMenu
    {
        private const string MenuPath = "GameObject/Doll Creator/Create Ragdoll Generator Empty";

        [MenuItem(MenuPath, false, 30)]
        private static void CreateGenerator()
        {
            GameObject generator = new GameObject("Doll Ragdoll Generator");
            Undo.RegisterCreatedObjectUndo(generator, "Create Doll Ragdoll Generator");

            if (Selection.activeTransform != null)
                generator.transform.position = Selection.activeTransform.position;

            generator.AddComponent<DollRagdollGenerator>();
            Selection.activeGameObject = generator;
            EditorSceneManager.MarkSceneDirty(generator.scene);
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateCreateGenerator()
        {
            return !EditorApplication.isPlaying;
        }
    }
}
#endif
