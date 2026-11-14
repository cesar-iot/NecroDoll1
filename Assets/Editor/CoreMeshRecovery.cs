#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Repairs a missing imported mesh reference on the world Core object.
/// It deliberately does not move or resize the Core and does not replace a valid mesh.
/// </summary>
[InitializeOnLoad]
internal static class CoreMeshRecovery
{
    private const string CorePrefabPath = "Assets/Prefab/Core.prefab";
    private const string CoreModelPath = "Assets/Mesh/Core.fbx";
    private const string CoreMaterialPath = "Assets/Material/Core.mat";

    static CoreMeshRecovery()
    {
        EditorApplication.delayCall += RunInitialRepair;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void RunInitialRepair()
    {
        RepairCorePrefabIfNeeded();
        RepairLoadedScenes();
    }

    private static void RunSceneRepair()
    {
        RepairLoadedScenes();
    }

    [MenuItem("NecroDoll/Repair Core Mesh")]
    private static void RepairNow()
    {
        bool prefabChanged = RepairCorePrefabIfNeeded();
        bool sceneChanged = RepairLoadedScenes();
        AssetDatabase.SaveAssets();

        if (prefabChanged || sceneChanged)
            Debug.Log("[CoreMeshRecovery] Référence du mesh Core réparée.");
        else
            Debug.Log("[CoreMeshRecovery] Le mesh Core est déjà assigné et son Renderer est actif.");
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += RunSceneRepair;
    }

    private static Mesh FindImportedCoreMesh()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(CoreModelPath);
        Mesh[] meshes = assets.OfType<Mesh>().ToArray();

        if (meshes.Length == 0)
        {
            Debug.LogError("[CoreMeshRecovery] Aucun sous-asset Mesh trouvé dans " + CoreModelPath +
                           ". Vérifie l'import du fichier FBX.");
            return null;
        }

        Mesh namedCore = meshes.FirstOrDefault(mesh =>
            mesh != null && mesh.name.IndexOf("core", System.StringComparison.OrdinalIgnoreCase) >= 0);

        return namedCore != null ? namedCore : meshes[0];
    }

    private static bool RepairCorePrefabIfNeeded()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return false;

        Mesh importedMesh = FindImportedCoreMesh();
        if (importedMesh == null)
            return false;

        GameObject prefabContents = null;
        bool changed = false;

        try
        {
            prefabContents = PrefabUtility.LoadPrefabContents(CorePrefabPath);
            MeshFilter[] filters = prefabContents.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MeshFilter>(true))
                .ToArray();
            MeshFilter coreFilter = filters.FirstOrDefault(filter =>
                filter != null && filter.gameObject.name == "Core");

            if (coreFilter == null)
            {
                Debug.LogError("[CoreMeshRecovery] Aucun MeshFilter nommé Core trouvé dans " + CorePrefabPath);
                return false;
            }

            if (coreFilter.sharedMesh == null)
            {
                coreFilter.sharedMesh = importedMesh;
                changed = true;
            }

            MeshRenderer renderer = coreFilter.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = coreFilter.gameObject.AddComponent<MeshRenderer>();
                changed = true;
            }

            if (!renderer.enabled)
            {
                renderer.enabled = true;
                changed = true;
            }

            if (!coreFilter.gameObject.activeSelf)
            {
                coreFilter.gameObject.SetActive(true);
                changed = true;
            }

            if (renderer.sharedMaterials == null || renderer.sharedMaterials.Length == 0)
            {
                Material coreMaterial = AssetDatabase.LoadAssetAtPath<Material>(CoreMaterialPath);
                if (coreMaterial != null)
                {
                    renderer.sharedMaterial = coreMaterial;
                    changed = true;
                }
            }

            if (changed)
            {
                PrefabUtility.SaveAsPrefabAsset(prefabContents, CorePrefabPath);
                AssetDatabase.SaveAssets();
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[CoreMeshRecovery] Réparation du prefab Core impossible : " + exception);
        }
        finally
        {
            if (prefabContents != null)
                PrefabUtility.UnloadPrefabContents(prefabContents);
        }

        return changed;
    }

    private static bool RepairLoadedScenes()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return false;

        Mesh importedMesh = FindImportedCoreMesh();
        if (importedMesh == null)
            return false;

        bool changed = false;
        CathedralCore[] cores = Object.FindObjectsByType<CathedralCore>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (CathedralCore core in cores)
        {
            if (core == null || !core.gameObject.scene.IsValid() || !core.gameObject.scene.isLoaded)
                continue;

            MeshFilter filter = core.GetComponent<MeshFilter>();
            if (filter == null)
                filter = core.GetComponentInChildren<MeshFilter>(true);

            if (filter == null)
            {
                Debug.LogError("[CoreMeshRecovery] Le Core de la scène " + core.gameObject.scene.name +
                               " ne possède aucun MeshFilter.", core);
                continue;
            }

            if (filter.sharedMesh == null)
            {
                filter.sharedMesh = importedMesh;
                EditorUtility.SetDirty(filter);
                changed = true;
            }

            MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = filter.gameObject.AddComponent<MeshRenderer>();
                changed = true;
            }

            if (!renderer.enabled)
            {
                renderer.enabled = true;
                EditorUtility.SetDirty(renderer);
                changed = true;
            }

            if (!filter.gameObject.activeSelf)
            {
                filter.gameObject.SetActive(true);
                changed = true;
            }
        }

        if (changed)
            EditorSceneManager.MarkAllScenesDirty();

        return changed;
    }
}
#endif
