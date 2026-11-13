using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Optional one-shot alignment utility. It is NOT called automatically by the Doll Creator.
    /// The authored Doll and floor transforms are preserved during Play Mode and morph changes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorGrounding : MonoBehaviour
    {
        [Header("Ground alignment")]
        [SerializeField] private Transform dollRoot;
        [SerializeField] private float groundY;
        [SerializeField, Min(0f)] private float clearance = 0.0025f;
        [SerializeField, Min(0.01f)] private float maximumCorrection = 1.5f;
        [SerializeField] private bool allowExplicitAlignment = false;
        [SerializeField] private bool logLargeCorrections = true;

        private bool warnedLargeCorrection;

        public void Configure(Transform root, float floorHeight, float surfaceClearance = 0.0025f)
        {
            dollRoot = root != null ? root : transform;
            groundY = IsFinite(floorHeight) ? floorHeight : 0f;
            clearance = IsFinite(surfaceClearance) ? Mathf.Max(0f, surfaceClearance) : 0.0025f;
            warnedLargeCorrection = false;
        }

        public bool AlignToGround()
        {
            if (!allowExplicitAlignment)
            {
                Debug.LogWarning("[Doll Creator] Alignement automatique désactivé. Active 'Allow Explicit Alignment' uniquement si tu demandes volontairement un alignement ponctuel.", this);
                return false;
            }
            Transform root = dollRoot != null ? dollRoot : transform;
            if (root == null || !IsFinite(groundY) || !IsFinite(clearance)) return false;

            float lowestY;
            if (!TryGetLowestWorldY(root, out lowestY)) return false;

            float correction = groundY + clearance - lowestY;
            if (!IsFinite(correction) || Mathf.Abs(correction) < 0.00005f) return true;
            if (Mathf.Abs(correction) > maximumCorrection)
            {
                if (logLargeCorrections && !warnedLargeCorrection)
                {
                    warnedLargeCorrection = true;
                    Debug.LogWarning("[Doll Creator] Alignement au sol ignoré : correction trop importante (" + correction.ToString("F3") + " m). Vérifie le pivot et le scale du FBX Doll.", this);
                }
                return false;
            }

            Vector3 position = root.position + Vector3.up * correction;
            if (!IsFinite(position)) return false;
            root.position = position;
            return true;
        }

        private static bool TryGetLowestWorldY(Transform root, out float lowestY)
        {
            lowestY = float.PositiveInfinity;
            bool found = false;
            SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);

            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer renderer = skinned[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Mesh baked = new Mesh();
                baked.name = "__DollGroundingBake_Temporary";
                try
                {
                    renderer.BakeMesh(baked, true);
                    Vector3[] vertices = baked.vertices;
                    if (vertices == null || vertices.Length == 0) continue;
                    Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
                    for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
                    {
                        Vector3 worldPoint = matrix.MultiplyPoint3x4(vertices[vertexIndex]);
                        if (!IsFinite(worldPoint)) continue;
                        lowestY = Mathf.Min(lowestY, worldPoint.y);
                        found = true;
                    }
                }
                catch (System.Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] Impossible de calculer le bas du mesh " + renderer.name + " : " + exception.Message, renderer);
                }
                finally
                {
                    DestroyTemporaryMesh(baked);
                }
            }

            // Include rigid accessories as well, so shoes or attached props can define the lowest point.
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer is SkinnedMeshRenderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Bounds bounds = renderer.bounds;
                if (!IsFinite(bounds.min) || !IsFinite(bounds.max)) continue;
                lowestY = Mathf.Min(lowestY, bounds.min.y);
                found = true;
            }

            return found && IsFinite(lowestY);
        }

        private static void DestroyTemporaryMesh(Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
