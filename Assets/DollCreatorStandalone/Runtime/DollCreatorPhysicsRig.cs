using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// A manually assigned Doll body collider exposed to optional, package-specific physics adapters.
    /// IDs are stable semantic names such as "chest", "abdomen", "pelvis", or "thigh_l".
    /// The creator never creates, moves, or resizes these colliders automatically.
    /// </summary>
    [Serializable]
    public sealed class DollCreatorPhysicsColliderEntry
    {
        [Tooltip("Identifiant stable consommé par les adaptateurs physiques (ex. chest, abdomen, pelvis, thigh_l).")]
        public string id;
        [Tooltip("Nom lisible dans l'Inspector.")]
        public string displayName;
        [Tooltip("Collider assigné manuellement sur Doll. Un CapsuleCollider est recommandé pour le corps.")]
        public CapsuleCollider capsuleCollider;
        [Tooltip("Si désactivé, ce collider n'est pas exposé aux assets.")]
        public bool exposeToAssets = true;
    }

    /// <summary>
    /// Registry neutre vis-à-vis du moteur de jiggle/cloth choisi. Place ce composant sur Doll Root
    /// et référence manuellement les CapsuleColliders déjà placés sur les bones/ancres du personnage.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorPhysicsRig : MonoBehaviour
    {
        [SerializeField] private List<DollCreatorPhysicsColliderEntry> colliders = new List<DollCreatorPhysicsColliderEntry>();

        public int ColliderCount
        {
            get
            {
                int count = 0;
                if (colliders == null) return count;
                for (int i = 0; i < colliders.Count; i++)
                    if (colliders[i] != null && colliders[i].exposeToAssets && colliders[i].capsuleCollider != null)
                        count++;
                return count;
            }
        }

        public CapsuleCollider GetCollider(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || colliders == null) return null;
            for (int i = 0; i < colliders.Count; i++)
            {
                DollCreatorPhysicsColliderEntry entry = colliders[i];
                if (entry == null || !entry.exposeToAssets || entry.capsuleCollider == null) continue;
                if (string.Equals(entry.id, id, StringComparison.OrdinalIgnoreCase)) return entry.capsuleCollider;
            }
            return null;
        }

        public bool HasColliderId(string id)
        {
            return GetCollider(id) != null;
        }

        public string GetColliderIdAt(int exposedIndex)
        {
            if (exposedIndex < 0 || colliders == null) return string.Empty;
            int current = 0;
            for (int i = 0; i < colliders.Count; i++)
            {
                DollCreatorPhysicsColliderEntry entry = colliders[i];
                if (entry == null || !entry.exposeToAssets || entry.capsuleCollider == null) continue;
                if (current == exposedIndex) return entry.id;
                current++;
            }
            return string.Empty;
        }

        public string GetValidationReport()
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            report.AppendLine("DOLL PHYSICS COLLIDER REGISTRY");
            report.AppendLine("Exposed colliders: " + ColliderCount);
            if (colliders == null || colliders.Count == 0)
            {
                report.AppendLine("[INFO] Aucun collider assigné. Ajoute manuellement les entrées lorsque le rig physique sera prêt.");
                return report.ToString();
            }

            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < colliders.Count; i++)
            {
                DollCreatorPhysicsColliderEntry entry = colliders[i];
                if (entry == null)
                {
                    report.AppendLine("[ERROR] Entrée " + i + " nulle.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(entry.id))
                    report.AppendLine("[ERROR] Entrée " + i + " : ID manquant.");
                else if (!ids.Add(entry.id.Trim()))
                    report.AppendLine("[ERROR] ID dupliqué : " + entry.id);
                if (entry.capsuleCollider == null)
                    report.AppendLine("[WARN] " + (string.IsNullOrWhiteSpace(entry.id) ? "Entrée " + i : entry.id) + " : CapsuleCollider non assigné.");
                else if (entry.exposeToAssets)
                    report.AppendLine("[OK] " + entry.id + " → " + entry.capsuleCollider.name);
                else
                    report.AppendLine("[INFO] " + entry.id + " : masqué aux assets.");
            }
            return report.ToString();
        }
    }

    /// <summary>
    /// Per-asset access policy for the Doll colliders. Kept independent from any third-party package.
    /// </summary>
    [Serializable]
    public sealed class DollCreatorPhysicsAssetProfile
    {
        [Tooltip("Appelle les composants de l'asset qui implémentent IDollCreatorPhysicsAdapter après l'équipement.")]
        public bool bindAdaptersOnEquip = true;
        [Tooltip("Expose tous les colliders du Doll marqués 'Expose To Assets'. Désactive pour limiter l'accès aux IDs ci-dessous.")]
        public bool exposeAllDollColliders = true;
        [Tooltip("Liste blanche d'IDs si exposeAllDollColliders est désactivé (ex. chest, pelvis, thigh_l).")]
        public List<string> exposedColliderIds = new List<string>();
    }

    /// <summary>
    /// Runtime context delivered to a package-specific adapter on an equipped asset.
    /// It contains only references to Doll colliders explicitly exposed by the manual registry/profile.
    /// </summary>
    public sealed class DollCreatorPhysicsContext
    {
        private readonly DollCreatorPhysicsRig physicsRig;
        private readonly List<string> allowedColliderIds;

        public Transform DollRoot { get; private set; }
        public GameObject AssetRoot { get; private set; }
        public string ItemId { get; private set; }
        public string ItemName { get; private set; }
        public DollCreatorInventoryCategory Category { get; private set; }
        public bool HasColliderRegistry { get { return physicsRig != null; } }
        public int ColliderCount { get { return allowedColliderIds != null ? allowedColliderIds.Count : 0; } }
        public DollCreatorHybridRigFollower HybridRigFollower { get; private set; }

        internal DollCreatorPhysicsContext(Transform dollRoot, GameObject assetRoot,
            DollCreatorInventoryItem item, DollCreatorPhysicsRig rig, DollCreatorPhysicsAssetProfile profile)
        {
            DollRoot = dollRoot;
            AssetRoot = assetRoot;
            ItemId = item != null ? item.id : string.Empty;
            ItemName = item != null ? item.displayName : string.Empty;
            Category = item != null ? item.category : DollCreatorInventoryCategory.Accessory;
            physicsRig = rig;
            HybridRigFollower = assetRoot != null ? assetRoot.GetComponent<DollCreatorHybridRigFollower>() : null;
            allowedColliderIds = new List<string>();

            if (physicsRig == null) return;
            if (profile == null || profile.exposeAllDollColliders)
            {
                for (int i = 0; i < physicsRig.ColliderCount; i++)
                {
                    string id = physicsRig.GetColliderIdAt(i);
                    if (!string.IsNullOrWhiteSpace(id) && !allowedColliderIds.Contains(id)) allowedColliderIds.Add(id);
                }
            }
            else if (profile.exposedColliderIds != null)
            {
                for (int i = 0; i < profile.exposedColliderIds.Count; i++)
                {
                    string id = profile.exposedColliderIds[i];
                    if (string.IsNullOrWhiteSpace(id) || allowedColliderIds.Contains(id)) continue;
                    if (physicsRig.HasColliderId(id)) allowedColliderIds.Add(id);
                }
            }
        }

        public CapsuleCollider GetCollider(string id)
        {
            if (physicsRig == null || string.IsNullOrWhiteSpace(id) || allowedColliderIds == null) return null;
            for (int i = 0; i < allowedColliderIds.Count; i++)
                if (string.Equals(allowedColliderIds[i], id, StringComparison.OrdinalIgnoreCase))
                    return physicsRig.GetCollider(id);
            return null;
        }

        public bool TryGetCollider(string id, out CapsuleCollider collider)
        {
            collider = GetCollider(id);
            return collider != null;
        }

        public string GetColliderIdAt(int index)
        {
            if (allowedColliderIds == null || index < 0 || index >= allowedColliderIds.Count) return string.Empty;
            return allowedColliderIds[index];
        }

        /// <summary>Optional timing hook for adapters that must refresh Doll base bones before a physics step.</summary>
        public void SynchronizeAssetRigNow()
        {
            if (HybridRigFollower != null) HybridRigFollower.SynchronizeNow();
        }
    }

    /// <summary>
    /// Implement this interface on a small MonoBehaviour adapter placed on an asset prefab
    /// when a concrete physics package is selected. The core Character Creator has no dependency
    /// on Magica Cloth, Dynamic Bone, Unity Animation Rigging, or any other provider.
    /// </summary>
    public interface IDollCreatorPhysicsAdapter
    {
        void BindPhysics(DollCreatorPhysicsContext context);
        void UnbindPhysics();
    }
}
