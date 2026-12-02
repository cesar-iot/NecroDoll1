using System.Collections.Generic;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Scene-level entry point for the shared wardrobe catalog.
    /// Keep this component on a clearly named empty GameObject in DollCreator.unity.
    /// Character-specific morphing, colors and save data remain on DollCreatorManager.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorLibraryManager : MonoBehaviour
    {
        public DollCreatorAssetCatalog catalog;

        public static DollCreatorLibraryManager Instance { get; private set; }

        public List<DollCreatorInventoryItem> BuildInventoryItems()
        {
            return catalog != null ? catalog.BuildInventoryItems() : new List<DollCreatorInventoryItem>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[Doll Creator] Plusieurs DollCreatorLibraryManager sont présents dans la scène.", this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}