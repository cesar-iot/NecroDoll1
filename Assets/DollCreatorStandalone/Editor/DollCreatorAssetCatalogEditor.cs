using UnityEditor;
using UnityEngine;

namespace Project.DollCreatorStandalone.Editor
{
    [CustomEditor(typeof(DollCreatorAssetCatalog))]
    public sealed class DollCreatorAssetCatalogEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox("Chaque prefab de l'Armoire doit porter DollCreatorAssetItemDefinition. Le catalogue est utilisé par le prefab Doll unique.", MessageType.Info);
            if (GUILayout.Button("Rebuild Catalog depuis Assets/Prefab/Armoire"))
                Rebuild((DollCreatorAssetCatalog)target);
        }

        [MenuItem("Tools/Doll Creator/Rebuild Asset Catalog")]
        private static void RebuildFromMenu()
        {
            DollCreatorAssetCatalog catalog = AssetDatabase.LoadAssetAtPath<DollCreatorAssetCatalog>("Assets/DollCreatorStandalone/DollCreatorAssetCatalog.asset");
            if (catalog == null)
            {
                EditorUtility.DisplayDialog("Doll Creator", "Le catalogue partagé est introuvable.", "OK");
                return;
            }
            Rebuild(catalog);
        }

        private static void Rebuild(DollCreatorAssetCatalog catalog)
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/Armoire" });
            System.Collections.Generic.List<GameObject> prefabs = new System.Collections.Generic.List<GameObject>();
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<DollCreatorAssetItemDefinition>() != null)
                    prefabs.Add(prefab);
            }
            prefabs.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            Undo.RecordObject(catalog, "Rebuild Doll Creator Asset Catalog");
            catalog.itemPrefabs = prefabs;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[Doll Creator] Catalogue reconstruit : " + prefabs.Count + " prefab(s).", catalog);
        }
    }
}