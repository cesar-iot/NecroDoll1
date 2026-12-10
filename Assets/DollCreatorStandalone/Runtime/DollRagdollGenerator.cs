using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Finds floor/wall junctions inside a circular scan area and drops dynamic Doll ragdolls there.
    /// Add this component to an empty GameObject. It only creates/destroys its own generated children.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollRagdollGenerator : MonoBehaviour
    {
        [Header("Source Doll")]
        [SerializeField] private Transform dollSource;
        [SerializeField] private GameObject dollPrefab;
        [SerializeField] private bool preferCurrentCreatorDoll = true;
        [SerializeField] private bool generateOnStart = true;

        [Header("Wall scan")]
        [Min(0.5f)] [SerializeField] private float scanRadius = 8f;
        [Min(0.2f)] [SerializeField] private float sampleSpacing = 0.45f;
        [Min(0.05f)] [SerializeField] private float wallProbeHeight = 0.3f;
        [Min(0.1f)] [SerializeField] private float wallProbeDistance = 1.1f;
        [Min(0.1f)] [SerializeField] private float raycastStartHeight = 2f;
        [Min(1f)] [SerializeField] private float raycastDownDistance = 12f;
        [Range(0.5f, 1f)] [SerializeField] private float minimumFloorUpDot = 0.88f;
        [Range(0.05f, 0.5f)] [SerializeField] private float maximumWallAbsUpDot = 0.22f;
        [SerializeField] private LayerMask floorMask = ~0;
        [SerializeField] private LayerMask wallMask = ~0;

        [Header("Density and drop")]
        [Min(0.05f)] [SerializeField] private float dollsPerMeter = 1f;
        [Min(1)] [SerializeField] private int maximumDolls = 60;
        [Min(0f)] [SerializeField] private float wallGap = 0.16f;
        [Min(0f)] [SerializeField] private float dropHeight = 0.75f;
        [Min(0f)] [SerializeField] private float dropHeightRandomness = 0.35f;
        [Min(0f)] [SerializeField] private float pushTowardWall = 0.8f;
        [Min(0f)] [SerializeField] private float randomFallTorque = 0.35f;
        [Range(0f, 90f)] [SerializeField] private float randomYawDegrees = 28f;
        [Tooltip("Correction d'orientation si le forward du mesh Doll n'est pas aligné sur son avant.")]
        [Range(-180f, 180f)] [SerializeField] private float modelForwardOffset;

        [Header("Physics")]
        [Range(0, 31)] [SerializeField] private int generatedLayer = 0;
        [SerializeField] private bool disableScriptsOnCopies = true;

        [Header("Runtime info")]
        [SerializeField] private int lastUsedSeed;
        [SerializeField] private float lastDetectedWallLength;
        [SerializeField] private int lastGeneratedCount;

        private Transform generatedRoot;
        private Transform currentSourceRoot;

        private static readonly Vector3[] ProbeDirections =
        {
            Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            new Vector3(1f, 0f, 1f).normalized,
            new Vector3(-1f, 0f, 1f).normalized,
            new Vector3(1f, 0f, -1f).normalized,
            new Vector3(-1f, 0f, -1f).normalized
        };

        private static readonly string[] BodyBoneNames =
        {
            "root",
            "pelvis", "spine_01", "spine_02", "neck", "head",
            "clavicle_l", "shoulder_l", "upperarm_l", "forearm_l",
            "clavicle_r", "shoulder_r", "upperarm_r", "forearm_r",
            "thigh_l", "calf_l", "foot_l",
            "thigh_r", "calf_r", "foot_r"
        };

        private sealed class WallSample
        {
            public Vector3 floorPoint;
            public Vector3 wallPoint;
            public Vector3 wallNormal;
            public Vector3 tangent;
            public float wallDistance;
        }

        private IEnumerator Start()
        {
            if (!generateOnStart) yield break;

            // Let the Creator apply its current appearance before cloning its Doll.
            yield return null;
            Generate();
        }

        /// <summary>
        /// Can be called at runtime to replace only this generator's previously spawned Dolls.
        /// The floor, walls and every unrelated scene object are left untouched.
        /// </summary>
        [ContextMenu("Generate Dolls Now")]
        public void Generate()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[DollRagdollGenerator] La génération physique doit être lancée en Play Mode.", this);
                return;
            }

            GameObject source = ResolveDollSource();
            if (source == null)
            {
                Debug.LogError("[DollRagdollGenerator] Assigne Doll Source / Doll Prefab, ou laisse un DollCreatorManager actif dans la scène.", this);
                return;
            }

            currentSourceRoot = source.transform;
            ClearGenerated();

            int seed = Guid.NewGuid().GetHashCode();
            lastUsedSeed = seed;
            System.Random random = new System.Random(seed);

            List<WallSample> samples = FindWallFloorSamples();
            if (samples.Count == 0)
            {
                lastDetectedWallLength = 0f;
                lastGeneratedCount = 0;
                Debug.LogWarning("[DollRagdollGenerator] Aucune jonction sol-mur détectée. Vérifie les colliders, les Layer Masks et la position de l'Empty.", this);
                return;
            }

            lastDetectedWallLength = samples.Count * sampleSpacing;
            int requestedCount = Mathf.CeilToInt(lastDetectedWallLength * dollsPerMeter);
            int count = Mathf.Clamp(requestedCount, 1, Mathf.Min(maximumDolls, samples.Count));

            Shuffle(samples, random);
            DollCreatorManager appearancePool = FindAppearancePoolManager();
            generatedRoot = new GameObject("Generated Doll Ragdolls (Runtime)").transform;
            generatedRoot.SetParent(transform, false);
            generatedRoot.localPosition = Vector3.zero;
            generatedRoot.localRotation = Quaternion.identity;
            generatedRoot.localScale = Vector3.one;

            for (int i = 0; i < count; i++)
            {
                WallSample sample = samples[i];
                SpawnRagdoll(source, appearancePool, sample, random, i);
            }

            lastGeneratedCount = count;
            Debug.Log(
                "[DollRagdollGenerator] Seed " + lastUsedSeed
                + " | mur détecté ~" + lastDetectedWallLength.ToString("0.0")
                + " m | Dolls générées : " + lastGeneratedCount,
                this);
        }

        [ContextMenu("Clear Generated Dolls")]
        public void ClearGenerated()
        {
            if (generatedRoot == null)
            {
                Transform existing = transform.Find("Generated Doll Ragdolls (Runtime)");
                if (existing != null) generatedRoot = existing;
            }

            if (generatedRoot != null)
            {
                Collider[] oldColliders = generatedRoot.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < oldColliders.Length; i++)
                    if (oldColliders[i] != null) oldColliders[i].enabled = false;

                if (Application.isPlaying) Destroy(generatedRoot.gameObject);
                else DestroyImmediate(generatedRoot.gameObject);
                generatedRoot = null;
            }

            lastGeneratedCount = 0;
        }

        private GameObject ResolveDollSource()
        {
            if (dollSource != null) return dollSource.gameObject;

            if (preferCurrentCreatorDoll)
            {
                DollCreatorManager manager = FindAppearancePoolManager();
                if (manager != null && manager.dollRoot != null)
                    return manager.dollRoot.gameObject;
            }

            return dollPrefab;
        }

        private DollCreatorManager FindAppearancePoolManager()
        {
            DollCreatorManager[] managers = FindObjectsByType<DollCreatorManager>(FindObjectsSortMode.None);
            for (int i = 0; i < managers.Length; i++)
            {
                DollCreatorManager candidate = managers[i];
                if (candidate == null || candidate.presetsPage == null || candidate.dollRoot == null) continue;
                if (candidate.dollRoot == candidate.transform) continue;
                return candidate;
            }
            return null;
        }

        private List<WallSample> FindWallFloorSamples()
        {
            Dictionary<string, WallSample> uniqueSamples = new Dictionary<string, WallSample>();
            Transform ignoredRoot = generatedRoot;

            int steps = Mathf.CeilToInt(scanRadius / sampleSpacing);
            Vector3 center = transform.position;

            for (int x = -steps; x <= steps; x++)
            {
                for (int z = -steps; z <= steps; z++)
                {
                    Vector3 offset = new Vector3(x * sampleSpacing, 0f, z * sampleSpacing);
                    if (offset.sqrMagnitude > scanRadius * scanRadius) continue;

                    Vector3 rayOrigin = center + offset + Vector3.up * raycastStartHeight;
                    if (!TryFindFloor(rayOrigin, ignoredRoot, out RaycastHit floorHit)) continue;

                    Vector3 probeOrigin = floorHit.point + Vector3.up * wallProbeHeight;
                    for (int directionIndex = 0; directionIndex < ProbeDirections.Length; directionIndex++)
                    {
                        Vector3 direction = ProbeDirections[directionIndex];
                        if (!TryFindWall(probeOrigin, direction, ignoredRoot, out RaycastHit wallHit)) continue;

                        Vector3 normal = Vector3.ProjectOnPlane(wallHit.normal, Vector3.up).normalized;
                        if (normal.sqrMagnitude < 0.5f) continue;

                        Vector3 tangent = Vector3.Cross(Vector3.up, normal).normalized;
                        Vector3 wallPointAtFloor = new Vector3(wallHit.point.x, floorHit.point.y, wallHit.point.z);

                        int normalX = Mathf.RoundToInt(normal.x * 4f);
                        int normalZ = Mathf.RoundToInt(normal.z * 4f);
                        int along = Mathf.RoundToInt(Vector3.Dot(wallPointAtFloor, tangent) / sampleSpacing);
                        int across = Mathf.RoundToInt(Vector3.Dot(wallPointAtFloor, normal) / 0.5f);
                        EntityId colliderId = wallHit.collider != null ? wallHit.collider.GetEntityId() : EntityId.None;
                        string key = colliderId.ToString() + ":" + normalX + ":" + normalZ + ":" + across + ":" + along;

                        float distance = Vector3.Distance(floorHit.point, wallPointAtFloor);
                        WallSample candidate = new WallSample
                        {
                            floorPoint = floorHit.point,
                            wallPoint = wallPointAtFloor,
                            wallNormal = normal,
                            tangent = tangent,
                            wallDistance = distance
                        };

                        if (!uniqueSamples.TryGetValue(key, out WallSample previous) || distance < previous.wallDistance)
                            uniqueSamples[key] = candidate;
                    }
                }
            }

            return new List<WallSample>(uniqueSamples.Values);
        }

        private bool TryFindFloor(Vector3 origin, Transform ignoredRoot, out RaycastHit bestHit)
        {
            bestHit = default;
            RaycastHit[] hits = Physics.RaycastAll(
                origin, Vector3.down, raycastDownDistance, floorMask, QueryTriggerInteraction.Ignore);

            float nearest = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || IsIgnored(hit.collider.transform, ignoredRoot)) continue;
                if (Vector3.Dot(hit.normal, Vector3.up) < minimumFloorUpDot) continue;
                if (hit.distance >= nearest) continue;

                nearest = hit.distance;
                bestHit = hit;
                found = true;
            }

            return found;
        }

        private bool TryFindWall(Vector3 origin, Vector3 direction, Transform ignoredRoot, out RaycastHit bestHit)
        {
            bestHit = default;
            RaycastHit[] hits = Physics.RaycastAll(
                origin, direction, wallProbeDistance, wallMask, QueryTriggerInteraction.Ignore);

            float nearest = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || IsIgnored(hit.collider.transform, ignoredRoot)) continue;
                if (Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > maximumWallAbsUpDot) continue;
                if (Vector3.Dot(hit.normal, direction) > -0.25f) continue;
                if (hit.distance >= nearest) continue;

                nearest = hit.distance;
                bestHit = hit;
                found = true;
            }

            return found;
        }

        private bool IsIgnored(Transform candidate, Transform ignoredRoot)
        {
            if (candidate == transform) return true;
            if (ignoredRoot != null && (candidate == ignoredRoot || candidate.IsChildOf(ignoredRoot))) return true;
            if (dollSource != null && (candidate == dollSource || candidate.IsChildOf(dollSource))) return true;
            if (currentSourceRoot != null && (candidate == currentSourceRoot || candidate.IsChildOf(currentSourceRoot))) return true;
            return false;
        }

        private void SpawnRagdoll(GameObject source, DollCreatorManager appearancePool, WallSample sample, System.Random random, int index)
        {
            GameObject copy = Instantiate(source, generatedRoot);
            copy.name = "Doll Ragdoll " + (index + 1);

            if (appearancePool != null && appearancePool.TryApplyRandomSavedAppearance(copy, random, out string presetName))
                copy.name += " - " + presetName;

            SetLayerRecursively(copy.transform, generatedLayer);

            float alongWall = NextFloat(random, -sampleSpacing * 0.4f, sampleSpacing * 0.4f);
            float drop = dropHeight + NextFloat(random, -dropHeightRandomness, dropHeightRandomness);
            drop = Mathf.Max(0.08f, drop);

            Vector3 floorPosition = sample.wallPoint + sample.tangent * alongWall + sample.wallNormal * wallGap;
            floorPosition.y = sample.floorPoint.y;

            float yaw = NextFloat(random, -randomYawDegrees, randomYawDegrees) + modelForwardOffset;
            Quaternion rotation = Quaternion.LookRotation(sample.wallNormal, Vector3.up)
                                  * Quaternion.Euler(0f, yaw, 0f);

            copy.transform.SetPositionAndRotation(floorPosition + Vector3.up * drop, rotation);
            AlignMeshBottom(copy.transform, sample.floorPoint.y + drop);

            BuildRagdoll(copy);

            Rigidbody chest = FindBody(copy.transform, "spine_02");
            if (chest == null) chest = FindBody(copy.transform, "pelvis");
            if (chest != null)
            {
                Vector3 side = Vector3.Cross(Vector3.up, sample.wallNormal).normalized;
                chest.AddForce(-sample.wallNormal * NextFloat(random, pushTowardWall * 0.45f, pushTowardWall), ForceMode.Impulse);
                chest.AddTorque(side * NextFloat(random, -randomFallTorque, randomFallTorque), ForceMode.Impulse);
            }
        }

        private static void AlignMeshBottom(Transform root, float desiredBottomY)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = new Bounds();

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else bounds.Encapsulate(renderers[i].bounds);
            }

            if (hasBounds)
                root.position += Vector3.up * (desiredBottomY - bounds.min.y);
        }

        private void BuildRagdoll(GameObject doll)
        {
            Animator[] animators = doll.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++) animators[i].enabled = false;

            if (disableScriptsOnCopies)
            {
                MonoBehaviour[] behaviours = doll.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < behaviours.Length; i++)
                    if (behaviours[i] != null) behaviours[i].enabled = false;
            }

            SkinnedMeshRenderer[] skinnedMeshes = doll.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedMeshes.Length; i++)
                skinnedMeshes[i].updateWhenOffscreen = true;

            Rigidbody[] existingBodies = doll.GetComponentsInChildren<Rigidbody>(true);
            Joint[] existingJoints = doll.GetComponentsInChildren<Joint>(true);
            if (existingBodies.Length > 0 && existingJoints.Length > 0)
            {
                for (int i = 0; i < existingBodies.Length; i++)
                {
                    existingBodies[i].isKinematic = false;
                    existingBodies[i].useGravity = true;
                }
                return;
            }

            Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            Dictionary<Transform, Rigidbody> bodies = new Dictionary<Transform, Rigidbody>();

            for (int i = 0; i < BodyBoneNames.Length; i++)
            {
                string boneName = BodyBoneNames[i];
                Transform bone = FindDeepChild(doll.transform, boneName);
                if (bone == null)
                {
                    Debug.LogWarning("[DollRagdollGenerator] Bone absent du rig Doll : " + boneName, doll);
                    continue;
                }

                bones[boneName] = bone;
                Rigidbody body = bone.GetComponent<Rigidbody>();
                if (body == null) body = bone.gameObject.AddComponent<Rigidbody>();

                body.mass = GetBoneMass(boneName);
                body.useGravity = true;
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.solverIterations = 12;
                body.solverVelocityIterations = 12;
                body.maxAngularVelocity = 20f;
                bodies[bone] = body;

                AddBoneCollider(bone, boneName);
            }

            foreach (KeyValuePair<Transform, Rigidbody> pair in bodies)
            {
                Transform bone = pair.Key;
                if (bone.name.Equals("root", StringComparison.OrdinalIgnoreCase)) continue;

                Transform ancestor = bone.parent;
                while (ancestor != null && !bodies.ContainsKey(ancestor))
                    ancestor = ancestor.parent;

                if (ancestor == null) continue;

                ConfigurableJoint joint = bone.gameObject.GetComponent<ConfigurableJoint>();
                if (joint == null) joint = bone.gameObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = bodies[ancestor];
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = Vector3.zero;
                joint.connectedAnchor = ancestor.InverseTransformPoint(bone.position);
                joint.xMotion = ConfigurableJointMotion.Locked;
                joint.yMotion = ConfigurableJointMotion.Locked;
                joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = ConfigurableJointMotion.Limited;
                joint.angularYMotion = ConfigurableJointMotion.Limited;
                joint.angularZMotion = ConfigurableJointMotion.Limited;
                float twistLimit = GetJointTwistLimit(bone.name);
                joint.lowAngularXLimit = new SoftJointLimit { limit = -twistLimit };
                joint.highAngularXLimit = new SoftJointLimit { limit = twistLimit };
                joint.angularYLimit = new SoftJointLimit { limit = GetJointSwingLimit(bone.name) };
                joint.angularZLimit = new SoftJointLimit { limit = GetJointSwingLimit(bone.name) };
                joint.enableCollision = false;
                joint.enablePreprocessing = false;
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = 0.08f;
                joint.projectionAngle = 8f;
            }

            IgnoreInternalCollisions(doll);
        }

        private static void AddBoneCollider(Transform bone, string boneName)
        {
            GameObject colliderRoot = new GameObject("Ragdoll Collider - " + boneName);
            colliderRoot.layer = bone.gameObject.layer;
            colliderRoot.transform.SetParent(bone, false);

            if (boneName.Equals("root", StringComparison.OrdinalIgnoreCase))
            {
                SphereCollider rootCollider = colliderRoot.AddComponent<SphereCollider>();
                rootCollider.radius = 0.06f;
                return;
            }

            if (boneName.Equals("pelvis", StringComparison.OrdinalIgnoreCase))
            {
                SphereCollider pelvis = colliderRoot.AddComponent<SphereCollider>();
                pelvis.radius = 0.16f;
                return;
            }

            if (boneName.Equals("head", StringComparison.OrdinalIgnoreCase))
            {
                SphereCollider head = colliderRoot.AddComponent<SphereCollider>();
                head.radius = 0.125f;
                head.center = Vector3.zero;
                return;
            }

            string nextName = GetNextBoneName(boneName);
            Transform end = string.IsNullOrEmpty(nextName) ? null : FindDirectChild(bone, nextName);
            Vector3 startPoint;
            Vector3 endPoint;

            if (end != null)
            {
                startPoint = bone.position;
                endPoint = end.position;
            }
            else if (bone.parent != null)
            {
                startPoint = bone.parent.position;
                endPoint = bone.position;
            }
            else
            {
                startPoint = bone.position;
                endPoint = bone.position + bone.up * 0.1f;
            }

            Vector3 segment = endPoint - startPoint;
            float length = Mathf.Max(0.06f, segment.magnitude);
            Vector3 localDirection = bone.InverseTransformDirection(segment.sqrMagnitude > 0.0001f ? segment.normalized : bone.up);
            Vector3 localCenter = bone.InverseTransformPoint((startPoint + endPoint) * 0.5f);

            float radius = GetBoneRadius(boneName);
            colliderRoot.transform.localPosition = localCenter;
            colliderRoot.transform.localRotation = Quaternion.FromToRotation(Vector3.up, localDirection.normalized);

            CapsuleCollider capsule = colliderRoot.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = radius;
            capsule.height = Mathf.Max(length + radius * 1.3f, radius * 2f);
        }

        private static string GetNextBoneName(string boneName)
        {
            switch (boneName)
            {
                case "pelvis": return "spine_01";
                case "spine_01": return "spine_02";
                case "spine_02": return "neck";
                case "neck": return "head";
                case "clavicle_l": return "shoulder_l";
                case "clavicle_r": return "shoulder_r";
                case "shoulder_l": return "upperarm_l";
                case "shoulder_r": return "upperarm_r";
                case "upperarm_l": return "forearm_l";
                case "upperarm_r": return "forearm_r";
                case "forearm_l": return "hand_l";
                case "forearm_r": return "hand_r";
                case "thigh_l": return "calf_l";
                case "thigh_r": return "calf_r";
                case "calf_l": return "foot_l";
                case "calf_r": return "foot_r";
                case "foot_l": return "toe_l";
                case "foot_r": return "toe_r";
                default: return null;
            }
        }

        private static float GetBoneMass(string boneName)
        {
            if (boneName == "root") return 0.5f;
            if (boneName == "pelvis") return 2.8f;
            if (boneName == "spine_01") return 2.1f;
            if (boneName == "spine_02") return 1.7f;
            if (boneName == "head") return 1.1f;
            if (boneName.StartsWith("thigh", StringComparison.OrdinalIgnoreCase)) return 1.15f;
            if (boneName.StartsWith("leg", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("calf", StringComparison.OrdinalIgnoreCase)) return 0.75f;
            if (boneName.StartsWith("foot", StringComparison.OrdinalIgnoreCase)) return 0.25f;
            if (boneName.StartsWith("arm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("upperarm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("forearm", StringComparison.OrdinalIgnoreCase)) return 0.65f;
            if (boneName.StartsWith("shoulder", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("clavicle", StringComparison.OrdinalIgnoreCase)) return 0.25f;
            return 0.25f;
        }

        private static float GetBoneRadius(string boneName)
        {
            if (boneName.StartsWith("spine", StringComparison.OrdinalIgnoreCase)) return 0.105f;
            if (boneName.StartsWith("thigh", StringComparison.OrdinalIgnoreCase)) return 0.085f;
            if (boneName.StartsWith("leg", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("calf", StringComparison.OrdinalIgnoreCase)) return 0.065f;
            if (boneName.StartsWith("foot", StringComparison.OrdinalIgnoreCase)) return 0.065f;
            if (boneName.StartsWith("arm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("upperarm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("forearm", StringComparison.OrdinalIgnoreCase)) return 0.06f;
            if (boneName.StartsWith("shoulder", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("clavicle", StringComparison.OrdinalIgnoreCase)) return 0.065f;
            if (boneName == "neck") return 0.055f;
            return 0.08f;
        }

        private static float GetJointTwistLimit(string boneName)
        {
            if (boneName.StartsWith("leg", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("calf", StringComparison.OrdinalIgnoreCase)) return 68f;
            if (boneName.StartsWith("thigh", StringComparison.OrdinalIgnoreCase)) return 52f;
            if (boneName.StartsWith("arm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("upperarm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("forearm", StringComparison.OrdinalIgnoreCase)) return 58f;
            if (boneName.StartsWith("shoulder", StringComparison.OrdinalIgnoreCase)) return 36f;
            if (boneName == "head" || boneName == "neck") return 30f;
            return 24f;
        }

        private static float GetJointSwingLimit(string boneName)
        {
            if (boneName.StartsWith("thigh", StringComparison.OrdinalIgnoreCase)) return 48f;
            if (boneName.StartsWith("leg", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("calf", StringComparison.OrdinalIgnoreCase)) return 42f;
            if (boneName.StartsWith("arm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("upperarm", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("forearm", StringComparison.OrdinalIgnoreCase)) return 58f;
            if (boneName.StartsWith("shoulder", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("clavicle", StringComparison.OrdinalIgnoreCase)) return 38f;
            if (boneName == "head") return 32f;
            return 28f;
        }

        private static void IgnoreInternalCollisions(GameObject doll)
        {
            Collider[] colliders = doll.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null || colliders[i].isTrigger) continue;
                for (int j = i + 1; j < colliders.Length; j++)
                {
                    if (colliders[j] == null || colliders[j].isTrigger) continue;
                    Physics.IgnoreCollision(colliders[i], colliders[j], true);
                }
            }
        }

        private static Transform FindDeepChild(Transform root, string name)
        {
            if (root.name.Equals(name, StringComparison.OrdinalIgnoreCase)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindDirectChild(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
                if (root.GetChild(i).name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return root.GetChild(i);
            return null;
        }

        private static Rigidbody FindBody(Transform root, string boneName)
        {
            Transform bone = FindDeepChild(root, boneName);
            return bone != null ? bone.GetComponent<Rigidbody>() : null;
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayerRecursively(root.GetChild(i), layer);
        }

        private static float NextFloat(System.Random random, float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private static void Shuffle<T>(IList<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }

        private void OnValidate()
        {
            scanRadius = Mathf.Max(0.5f, scanRadius);
            sampleSpacing = Mathf.Max(0.2f, sampleSpacing);
            wallProbeHeight = Mathf.Max(0.05f, wallProbeHeight);
            wallProbeDistance = Mathf.Max(0.1f, wallProbeDistance);
            dollsPerMeter = Mathf.Max(0.05f, dollsPerMeter);
            maximumDolls = Mathf.Max(1, maximumDolls);
            generatedLayer = Mathf.Clamp(generatedLayer, 0, 31);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.15f, 0.2f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, scanRadius);
        }
    }
}
