using System.Collections.Generic;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Shared runtime catalog. The editor tool fills itemPrefabs from Assets/Prefab/Armoire.
    /// The single Doll prefab uses this shared asset catalog.
    /// </summary>
    [CreateAssetMenu(menuName = "Doll Creator/Asset Catalog", fileName = "DollCreatorAssetCatalog")]
    public sealed class DollCreatorAssetCatalog : ScriptableObject
    {
        [Tooltip("Rempli depuis Assets/Prefab/Armoire avec le bouton Rebuild Catalog.")]
        public List<GameObject> itemPrefabs = new List<GameObject>();

        public List<DollCreatorInventoryItem> BuildInventoryItems()
        {
            List<DollCreatorInventoryItem> result = new List<DollCreatorInventoryItem>();
            if (itemPrefabs == null) return result;

            for (int i = 0; i < itemPrefabs.Count; i++)
            {
                GameObject prefab = itemPrefabs[i];
                if (prefab == null) continue;
                DollCreatorAssetItemDefinition definition = prefab.GetComponent<DollCreatorAssetItemDefinition>();
                if (definition == null)
                {
                    Debug.LogWarning("[Doll Creator] " + prefab.name + " n'a pas de DollCreatorAssetItemDefinition.", prefab);
                    continue;
                }
                result.Add(definition.ToInventoryItem());
            }
            return result;
        }
    }
}