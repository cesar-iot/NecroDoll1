using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Preview-only protection for imported renderer bounds. It does not change mesh data,
    /// vertex positions, skin weights or the source FBX asset.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class DollCreatorRendererBoundsGuard : MonoBehaviour
    {
        [SerializeField] private Vector3 fallbackLocalBoundsSize = new Vector3(2f, 2.2f, 2f);
        [SerializeField, Min(1f)] private float maxLocalBoundsSize = 50f;
        [SerializeField, Min(1f)] private float maxLocalBoundsCenter = 100f;
        [SerializeField] private bool logCorrections = true;

        private bool isSanitizing;

        private void OnEnable()
        {
            SanitizeNow();
        }

        private void OnValidate()
        {
            if (!IsFinite(fallbackLocalBoundsSize) || fallbackLocalBoundsSize.x <= 0f || fallbackLocalBoundsSize.y <= 0f || fallbackLocalBoundsSize.z <= 0f)
                fallbackLocalBoundsSize = new Vector3(2f, 2.2f, 2f);
            maxLocalBoundsSize = IsFinite(maxLocalBoundsSize) ? Mathf.Clamp(maxLocalBoundsSize, 1f, 10000f) : 50f;
            maxLocalBoundsCenter = IsFinite(maxLocalBoundsCenter) ? Mathf.Clamp(maxLocalBoundsCenter, 1f, 10000f) : 100f;
        }

        [ContextMenu("Sanitize renderer local bounds now")]
        public void SanitizeNow()
        {
            if (isSanitizing) return;
            isSanitizing = true;
            try
            {
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (renderer == null) continue;

                    Bounds bounds = renderer.localBounds;
                    bool invalid = !IsFinite(bounds.center) || !IsFinite(bounds.size) ||
                                   MaxAbs(bounds.center) > maxLocalBoundsCenter ||
                                   MaxAbs(bounds.size) > maxLocalBoundsSize ||
                                   bounds.size.x < 0f || bounds.size.y < 0f || bounds.size.z < 0f;
                    if (!invalid) continue;

                    Bounds repairedBounds;
                    if (TryGetActualLocalBounds(renderer, out repairedBounds))
                    {
                        // A small margin avoids edge culling while keeping the real mesh proportions.
                        repairedBounds.Expand(0.02f);
                        renderer.localBounds = repairedBounds;
                    }
                    else
                    {
                        renderer.localBounds = new Bounds(Vector3.zero, fallbackLocalBoundsSize);
                    }

                    if (logCorrections)
                        Debug.LogWarning("[Doll Creator] Renderer.localBounds recalculé sur l'instance de preview : " + GetPath(renderer.transform) + ". Le FBX source n'est pas modifié.", renderer);
                }
            }
            finally
            {
                isSanitizing = false;
            }
        }

        private static bool TryGetActualLocalBounds(Renderer renderer, out Bounds bounds)
        {
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            if (renderer is SkinnedMeshRenderer skinned)
            {
                Mesh baked = new Mesh();
                baked.name = "__DollBoundsGuardBake_Temporary";
                try
                {
                    skinned.BakeMesh(baked, true);
                    bounds = baked.bounds;
                    return IsFinite(bounds.center) && IsFinite(bounds.size) &&
                           MaxAbs(bounds.center) <= maxLocalBoundsCenterStatic &&
                           MaxAbs(bounds.size) <= maxLocalBoundsSizeStatic &&
                           bounds.size.x > 0f && bounds.size.y > 0f && bounds.size.z > 0f;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(baked);
                    else UnityEngine.Object.DestroyImmediate(baked);
                }
            }

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                bounds = filter.sharedMesh.bounds;
                return IsFinite(bounds.center) && IsFinite(bounds.size) &&
                       MaxAbs(bounds.center) <= maxLocalBoundsCenterStatic &&
                       MaxAbs(bounds.size) <= maxLocalBoundsSizeStatic &&
                       bounds.size.x > 0f && bounds.size.y > 0f && bounds.size.z > 0f;
            }
            return false;
        }

        // Kept as constants for the static mesh-bounds repair helper above.
        private const float maxLocalBoundsSizeStatic = 50f;
        private const float maxLocalBoundsCenterStatic = 100f;

        private static string GetPath(Transform value)
        {
            string path = value != null ? value.name : "<null>";
            Transform parent = value != null ? value.parent : null;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }

        private static float MaxAbs(Vector3 value)
        {
            return Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }
    }
}
