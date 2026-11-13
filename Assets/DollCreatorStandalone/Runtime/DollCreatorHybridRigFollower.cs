using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Follows the Doll's base rig while keeping an asset's additional bones inside its own
    /// hierarchy. Secondary/jiggle bones are deliberately not synchronized, so physics systems
    /// attached to the asset can animate them independently.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class DollCreatorHybridRigFollower : MonoBehaviour
    {
        [Serializable]
        private sealed class BoneBinding
        {
            public Transform assetBone;
            public Transform dollBone;
        }

        [SerializeField] private List<BoneBinding> bindings = new List<BoneBinding>();

        public int BoundBoneCount => bindings != null ? bindings.Count : 0;

        public void Initialize(IList<KeyValuePair<Transform, Transform>> sourceBindings)
        {
            if (bindings == null) bindings = new List<BoneBinding>();
            bindings.Clear();

            if (sourceBindings != null)
            {
                for (int i = 0; i < sourceBindings.Count; i++)
                {
                    KeyValuePair<Transform, Transform> pair = sourceBindings[i];
                    if (pair.Key == null || pair.Value == null) continue;
                    bindings.Add(new BoneBinding { assetBone = pair.Key, dollBone = pair.Value });
                }
            }

            // Parents must be synchronized before children so that secondary bones inherit
            // the correct base pose before their own physics component runs later in LateUpdate.
            bindings.Sort((a, b) => GetDepth(a.assetBone).CompareTo(GetDepth(b.assetBone)));
            SynchronizeNow();
        }

        private void LateUpdate()
        {
            SynchronizeNow();
        }

        /// <summary>
        /// Public synchronization hook for provider-specific physics adapters that need to
        /// refresh the asset's Doll base bones immediately before their own simulation/update.
        /// Secondary bones are never written by this method.
        /// </summary>
        public void SynchronizeNow()
        {
            if (bindings == null) return;

            for (int i = 0; i < bindings.Count; i++)
            {
                BoneBinding binding = bindings[i];
                if (binding == null || binding.assetBone == null || binding.dollBone == null) continue;

                Transform assetBone = binding.assetBone;
                Transform dollBone = binding.dollBone;
                assetBone.SetPositionAndRotation(dollBone.position, dollBone.rotation);

                // Match world scale while retaining the asset bone hierarchy. This lets the
                // Doll's local thickness/length morphs propagate to the duplicated base rig.
                Vector3 parentScale = assetBone.parent != null ? assetBone.parent.lossyScale : Vector3.one;
                Vector3 targetScale = dollBone.lossyScale;
                assetBone.localScale = new Vector3(
                    SafeDivide(targetScale.x, parentScale.x),
                    SafeDivide(targetScale.y, parentScale.y),
                    SafeDivide(targetScale.z, parentScale.z));
            }
        }

        private static float SafeDivide(float numerator, float denominator)
        {
            if (Mathf.Abs(denominator) < 0.000001f) return 1f;
            return numerator / denominator;
        }

        private static int GetDepth(Transform value)
        {
            int depth = 0;
            Transform current = value;
            while (current != null)
            {
                depth++;
                current = current.parent;
            }
            return depth;
        }
    }
}
