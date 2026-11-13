using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Optional bridge to EZhex1991.EZSoftBone.EZSoftBone.
    /// Uses reflection deliberately: Doll Creator still compiles when EZSoftBone is not installed.
    /// Added at runtime to an equipped instance only; source library prefabs are never modified.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorEZSoftBoneAdapter : MonoBehaviour, IDollCreatorPhysicsAdapter
    {
        private const string EZSoftBoneFullTypeName = "EZhex1991.EZSoftBone.EZSoftBone";

        private sealed class BoundSoftBone
        {
            public Component component;
            public IList extraColliders;
            public readonly List<Collider> collidersAddedByAdapter = new List<Collider>();
            public MethodInfo initStructures;
            public MethodInfo setRestState;
            public MethodInfo revertTransforms;
        }

        private readonly List<BoundSoftBone> bound = new List<BoundSoftBone>();

        /// <summary>True when an EZSoftBone component exists anywhere under this asset.</summary>
        public static bool HasEZSoftBone(GameObject assetRoot)
        {
            if (assetRoot == null) return false;
            MonoBehaviour[] components = assetRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];
                if (component != null && component.GetType().FullName == EZSoftBoneFullTypeName)
                    return true;
            }
            return false;
        }

        public void BindPhysics(DollCreatorPhysicsContext context)
        {
            UnbindPhysics();
            if (context == null || context.AssetRoot == null) return;

            // A hybrid asset must first receive the current Doll base-bone pose. EZSoftBone then
            // rebuilds its rest state from the correctly placed secondary-bone hierarchy.
            context.SynchronizeAssetRigNow();

            MonoBehaviour[] components = context.AssetRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];
                if (component == null || component.GetType().FullName != EZSoftBoneFullTypeName)
                    continue;

                BoundSoftBone entry = CreateBinding(component);
                if (entry == null) continue;

                AddDollColliders(entry, context);
                bound.Add(entry);

                // Awake has already run on an instantiated prefab. Rebuild after the Doll rig
                // has been synchronized so the solver caches the correct equipped rest pose.
                InvokeOptional(entry.component, entry.initStructures, "InitStructures");
                InvokeOptional(entry.component, entry.setRestState, "SetRestState");
            }
        }

        public void UnbindPhysics()
        {
            for (int i = bound.Count - 1; i >= 0; i--)
            {
                BoundSoftBone entry = bound[i];
                if (entry == null) continue;

                // Restore the secondary bones before the equipped instance is removed.
                InvokeOptional(entry.component, entry.revertTransforms, "RevertTransforms");

                if (entry.extraColliders != null)
                {
                    for (int c = 0; c < entry.collidersAddedByAdapter.Count; c++)
                    {
                        Collider collider = entry.collidersAddedByAdapter[c];
                        if (collider != null && entry.extraColliders.Contains(collider))
                            entry.extraColliders.Remove(collider);
                    }
                }
            }
            bound.Clear();
        }

        private static BoundSoftBone CreateBinding(Component component)
        {
            Type type = component.GetType();
            PropertyInfo extraProperty = type.GetProperty("extraColliders", BindingFlags.Instance | BindingFlags.Public);
            IList extraList = null;
            if (extraProperty != null && extraProperty.CanRead)
            {
                try { extraList = extraProperty.GetValue(component, null) as IList; }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] EZSoftBone.extraColliders inaccessible : " + exception.Message, component);
                }
            }

            if (extraList == null)
            {
                Debug.LogWarning("[Doll Creator] EZSoftBone détecté, mais sa propriété publique extraColliders est absente ou incompatible. Vérifie la version du package.", component);
                return null;
            }

            return new BoundSoftBone
            {
                component = component,
                extraColliders = extraList,
                initStructures = type.GetMethod("InitStructures", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null),
                setRestState = type.GetMethod("SetRestState", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null),
                revertTransforms = type.GetMethod("RevertTransforms", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null)
            };
        }

        private static void AddDollColliders(BoundSoftBone entry, DollCreatorPhysicsContext context)
        {
            if (entry == null || entry.extraColliders == null || context == null) return;

            for (int i = 0; i < context.ColliderCount; i++)
            {
                string id = context.GetColliderIdAt(i);
                CapsuleCollider collider;
                if (!context.TryGetCollider(id, out collider) || collider == null) continue;

                // Preserve colliders authored directly on the prefab. Only remember references
                // introduced by this adapter so UnbindPhysics never removes user configuration.
                if (entry.extraColliders.Contains(collider)) continue;
                try
                {
                    entry.extraColliders.Add(collider);
                    entry.collidersAddedByAdapter.Add(collider);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] Impossible d'ajouter le collider Doll '" + id + "' à EZSoftBone : " + exception.Message, entry.component);
                }
            }
        }

        private static void InvokeOptional(Component target, MethodInfo method, string methodName)
        {
            if (target == null || method == null) return;
            try { method.Invoke(target, null); }
            catch (TargetInvocationException exception)
            {
                Exception cause = exception.InnerException != null ? exception.InnerException : exception;
                Debug.LogWarning("[Doll Creator] EZSoftBone." + methodName + " a échoué : " + cause.Message, target);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Doll Creator] EZSoftBone." + methodName + " a échoué : " + exception.Message, target);
            }
        }

        private void OnDestroy()
        {
            UnbindPhysics();
        }
    }
}
