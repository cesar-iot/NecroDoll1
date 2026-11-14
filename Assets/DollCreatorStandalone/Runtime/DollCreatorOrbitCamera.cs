using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Orbit camera for the standalone Doll Creator.
    /// Zoom is anchored to the pointer position so the Doll is not forcibly kept at screen centre.
    /// The camera and its focus pivot are the only transforms modified by this component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorOrbitCamera : MonoBehaviour
    {
        public Camera targetCamera;
        [Tooltip("Point de cadrage de la caméra. Il peut être déplacé dans la scène pour définir le cadrage initial.")]
        public Transform target;
        [Min(0.2f)] public float distance = 2.8f;
        [Min(0.2f)] public float minDistance = 1.2f;
        [Min(0.5f)] public float maxDistance = 5.5f;
        [Min(0.01f)] public float minOrthographicSize = 0.5f;
        [Min(0.02f)] public float maxOrthographicSize = 10f;
        public float yaw = 0f;
        [Range(-20f, 45f)] public float pitch = 8f;
        [Tooltip("Conserve exactement la pose de caméra enregistrée dans la scène au lancement.")]
        public bool preserveScenePoseOnPlay = true;
        [Min(0.01f)] public float rotationSensitivity = 0.22f;
        [Min(0.01f)] public float zoomSensitivity = 0.35f;
        [Tooltip("Le zoom déplace progressivement le point de cadrage vers la position du pointeur. Désactive-le pour un zoom classique centré.")]
        public bool zoomTowardsPointer = true;
        [Range(0f, 1f)] public float pointerZoomInfluence = 1f;
        [Range(-89f, 89f)] public float minPitch = -10f;
        [Range(-89f, 89f)] public float maxPitch = 45f;
        [Min(0.1f)] public float focusTransitionSpeed = 7f;

        private Transform focusFollowTarget;
        private Vector3 focusLocalOffset;
        private Vector3 focusPanOffset;
        private float focusDesiredDistance;
        private float focusDesiredPitch;
        private bool focusRequested;

        private float initialDistance;
        private float initialYaw;
        private float initialPitch;
        private float initialOrthographicSize = 5f;
        private Vector3 initialCameraOffset;
        private Quaternion initialCameraWorldRotation = Quaternion.identity;
        private Vector3 initialTargetLocalPosition;
        private Quaternion initialTargetLocalRotation = Quaternion.identity;
        private bool hasInitialScenePose;

        private void OnValidate()
        {
            minDistance = IsFinite(minDistance) ? Mathf.Clamp(minDistance, 0.1f, 25f) : 1.2f;
            maxDistance = IsFinite(maxDistance) ? Mathf.Clamp(maxDistance, minDistance + 0.1f, 50f) : Mathf.Max(5.5f, minDistance + 0.1f);
            distance = IsFinite(distance) ? Mathf.Clamp(distance, minDistance, maxDistance) : Mathf.Clamp(2.8f, minDistance, maxDistance);
            minOrthographicSize = IsFinite(minOrthographicSize) ? Mathf.Clamp(minOrthographicSize, 0.01f, 50f) : 0.5f;
            maxOrthographicSize = IsFinite(maxOrthographicSize) ? Mathf.Clamp(maxOrthographicSize, minOrthographicSize + 0.01f, 100f) : Mathf.Max(10f, minOrthographicSize + 0.01f);
            yaw = IsFinite(yaw) ? Mathf.Repeat(yaw, 360f) : 0f;
            pitch = IsFinite(pitch) ? Mathf.Clamp(pitch, -80f, 80f) : 8f;
            rotationSensitivity = IsFinite(rotationSensitivity) ? Mathf.Clamp(rotationSensitivity, 0.01f, 5f) : 0.22f;
            zoomSensitivity = IsFinite(zoomSensitivity) ? Mathf.Clamp(zoomSensitivity, 0.01f, 5f) : 0.35f;
            pointerZoomInfluence = IsFinite(pointerZoomInfluence) ? Mathf.Clamp01(pointerZoomInfluence) : 1f;
            minPitch = IsFinite(minPitch) ? Mathf.Clamp(minPitch, -89f, 89f) : -10f;
            maxPitch = IsFinite(maxPitch) ? Mathf.Clamp(maxPitch, minPitch + 1f, 89f) : 45f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            focusTransitionSpeed = IsFinite(focusTransitionSpeed) ? Mathf.Clamp(focusTransitionSpeed, 0.1f, 30f) : 7f;
        }

        private void Awake()
        {
            OnValidate();
            if (preserveScenePoseOnPlay && CaptureScenePose()) return;

            initialDistance = distance;
            initialYaw = yaw;
            initialPitch = pitch;
            focusDesiredDistance = distance;
            focusDesiredPitch = pitch;
            if (!preserveScenePoseOnPlay) ApplyPose();
        }

        private void LateUpdate()
        {
            if (!focusRequested || focusFollowTarget == null || targetCamera == null || target == null) return;
            if (!IsSafeTransformChain(focusFollowTarget) || !IsSafeTransformChain(target)) return;

            float blend = 1f - Mathf.Exp(-focusTransitionSpeed * Time.deltaTime);
            Vector3 desiredTargetPosition = focusFollowTarget.TransformPoint(focusLocalOffset) + focusPanOffset;
            if (!IsFinite(desiredTargetPosition) || MaxAbsComponent(desiredTargetPosition) > 10000f) return;

            target.position = Vector3.Lerp(target.position, desiredTargetPosition, blend);
            distance = Mathf.Lerp(distance, focusDesiredDistance, blend);
            pitch = Mathf.Lerp(pitch, focusDesiredPitch, blend);
            ApplyPose();
        }

        /// <summary>
        /// Smoothly reframes the preview around a rig transform. Offset is local to the
        /// selected bone/root; orbit rotation and pointer zoom remain user-controlled.
        /// </summary>
        public void FocusOn(Transform followTarget, Vector3 localOffset, float targetDistance, float targetPitch)
        {
            if (followTarget == null || target == null || targetCamera == null) return;
            if (!IsSafeTransformChain(followTarget) || !IsSafeTransformChain(target)) return;
            if (!IsFinite(localOffset) || !IsFinite(targetDistance) || !IsFinite(targetPitch)) return;

            focusFollowTarget = followTarget;
            focusLocalOffset = localOffset;
            focusPanOffset = Vector3.zero;
            focusDesiredDistance = Mathf.Clamp(targetDistance, minDistance, maxDistance);
            focusDesiredPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
            focusRequested = true;
        }

        private bool CaptureScenePose()
        {
            if (targetCamera == null || target == null) return false;

            Vector3 offset = targetCamera.transform.position - target.position;
            float sceneDistance = offset.magnitude;
            if (!IsFinite(offset) || !IsFinite(sceneDistance) || sceneDistance < 0.01f) return false;

            Vector3 direction = offset / sceneDistance;
            float sceneYaw = Mathf.Atan2(-direction.x, -direction.z) * Mathf.Rad2Deg;
            float scenePitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (!IsFinite(sceneYaw) || !IsFinite(scenePitch)) return false;

            distance = sceneDistance;
            yaw = Mathf.Repeat(sceneYaw, 360f);
            pitch = scenePitch;
            minPitch = Mathf.Min(minPitch, scenePitch);
            maxPitch = Mathf.Max(maxPitch, scenePitch);
            minDistance = Mathf.Min(minDistance, sceneDistance);
            maxDistance = Mathf.Max(maxDistance, sceneDistance);

            initialDistance = distance;
            initialYaw = yaw;
            initialPitch = pitch;
            initialOrthographicSize = targetCamera.orthographicSize;
            minOrthographicSize = Mathf.Min(minOrthographicSize, initialOrthographicSize);
            maxOrthographicSize = Mathf.Max(maxOrthographicSize, initialOrthographicSize);
            initialCameraOffset = offset;
            initialCameraWorldRotation = targetCamera.transform.rotation;
            initialTargetLocalPosition = target.localPosition;
            initialTargetLocalRotation = target.localRotation;
            hasInitialScenePose = true;
            return true;
        }

        public void Orbit(Vector2 pointerDelta)
        {
            if (!IsFinite(pointerDelta.x) || !IsFinite(pointerDelta.y)) return;
            if (Mathf.Abs(pointerDelta.x) > 10000f || Mathf.Abs(pointerDelta.y) > 10000f) return;
            yaw = Mathf.Repeat(yaw + pointerDelta.x * rotationSensitivity, 360f);
            pitch = Mathf.Clamp(pitch - pointerDelta.y * rotationSensitivity, minPitch, maxPitch);
            if (focusRequested) focusDesiredPitch = pitch;
            ApplyPose();
        }

        /// <summary>Compatibility overload for callers which do not provide a pointer position.</summary>
        public void Zoom(float scrollDelta)
        {
            ZoomInternal(scrollDelta, targetCamera != null ? new Vector2(targetCamera.pixelWidth * 0.5f, targetCamera.pixelHeight * 0.5f) : Vector2.zero, false);
        }

        /// <summary>Zooms toward the pointer while preserving the camera's authored rotation.</summary>
        public void Zoom(float scrollDelta, Vector2 screenPosition)
        {
            ZoomInternal(scrollDelta, screenPosition, zoomTowardsPointer);
        }

        private void ZoomInternal(float scrollDelta, Vector2 screenPosition, bool usePointer)
        {
            if (targetCamera == null || target == null) return;
            if (!IsFinite(scrollDelta) || Mathf.Abs(scrollDelta) < 0.0001f || Mathf.Abs(scrollDelta) > 10000f) return;
            if (!IsSafeTransformChain(target) || !IsSafeTransformChain(targetCamera.transform)) return;

            // Legacy input backends can report a notch as +/-1 or +/-120.
            float normalizedScroll = Mathf.Abs(scrollDelta) > 10f ? scrollDelta / 120f : scrollDelta;
            normalizedScroll = Mathf.Clamp(normalizedScroll, -1f, 1f);

            Vector3 currentOffset = targetCamera.transform.position - target.position;
            float currentDistance = currentOffset.magnitude;
            if (!IsFinite(currentOffset) || !IsFinite(currentDistance) || currentDistance < 0.01f) return;

            minDistance = IsFinite(minDistance) ? Mathf.Clamp(minDistance, 0.1f, 25f) : 1.2f;
            maxDistance = IsFinite(maxDistance) ? Mathf.Clamp(maxDistance, minDistance + 0.1f, 50f) : Mathf.Max(5.5f, minDistance + 0.1f);
            zoomSensitivity = IsFinite(zoomSensitivity) ? Mathf.Clamp(zoomSensitivity, 0.01f, 2f) : 0.35f;

            // Small exponential steps avoid one wheel event jumping across the whole range.
            float zoomFactor = Mathf.Exp(-normalizedScroll * zoomSensitivity * 0.25f);
            if (targetCamera.orthographic)
            {
                float currentSize = targetCamera.orthographicSize;
                if (!IsFinite(currentSize) || currentSize <= 0f) return;
                float nextSize = Mathf.Clamp(currentSize * zoomFactor, minOrthographicSize, maxOrthographicSize);
                if (!IsFinite(nextSize) || nextSize <= 0f) return;
                Vector3 pivotShift = Vector3.zero;
                if (usePointer && targetCamera.pixelWidth > 0 && targetCamera.pixelHeight > 0)
                {
                    Rect pixelRect = targetCamera.pixelRect;
                    if (pixelRect.width <= 0f || pixelRect.height <= 0f) return;
                    float ndcX = Mathf.Clamp(((screenPosition.x - pixelRect.x) / pixelRect.width) * 2f - 1f, -1f, 1f);
                    float ndcY = Mathf.Clamp(((screenPosition.y - pixelRect.y) / pixelRect.height) * 2f - 1f, -1f, 1f);
                    Vector3 pointerOffset = targetCamera.transform.right * (ndcX * currentSize * targetCamera.aspect) +
                                            targetCamera.transform.up * (ndcY * currentSize);
                    pivotShift = pointerOffset * (1f - nextSize / currentSize) * pointerZoomInfluence;
                }
                Vector3 nextTargetPosition = target.position + pivotShift;
                Vector3 nextCameraPosition = targetCamera.transform.position + pivotShift;
                if (!IsFinite(nextTargetPosition) || !IsFinite(nextCameraPosition)) return;
                target.position = nextTargetPosition;
                if (focusRequested) focusPanOffset += pivotShift;
                targetCamera.transform.position = nextCameraPosition;
                targetCamera.orthographicSize = nextSize;
                return;
            }

            float nextDistance = Mathf.Clamp(currentDistance * zoomFactor, minDistance, maxDistance);
            if (!IsFinite(nextDistance) || nextDistance <= 0f) return;

            Vector3 perspectivePivotShift = Vector3.zero;
            if (usePointer && targetCamera.pixelWidth > 0 && targetCamera.pixelHeight > 0)
            {
                Rect pixelRect = targetCamera.pixelRect;
                if (pixelRect.width <= 0f || pixelRect.height <= 0f) return;
                float ndcX = Mathf.Clamp(((screenPosition.x - pixelRect.x) / pixelRect.width) * 2f - 1f, -1f, 1f);
                float ndcY = Mathf.Clamp(((screenPosition.y - pixelRect.y) / pixelRect.height) * 2f - 1f, -1f, 1f);
                float halfHeightAtPivot = currentDistance * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float halfWidthAtPivot = halfHeightAtPivot * targetCamera.aspect;
                Vector3 pointerOffset = targetCamera.transform.right * (ndcX * halfWidthAtPivot) +
                                        targetCamera.transform.up * (ndcY * halfHeightAtPivot);
                perspectivePivotShift = pointerOffset * (1f - nextDistance / currentDistance) * pointerZoomInfluence;
            }

            Vector3 newTargetPosition = target.position + perspectivePivotShift;
            Vector3 newCameraPosition = newTargetPosition + currentOffset / currentDistance * nextDistance;
            if (!IsFinite(newTargetPosition) || !IsFinite(newCameraPosition) || MaxAbsComponent(newCameraPosition) > 10000f) return;

            // The pivot is allowed to move locally relative to DollRoot. DollRoot itself is untouched.
            target.position = newTargetPosition;
            if (focusRequested)
            {
                focusPanOffset += perspectivePivotShift;
                focusDesiredDistance = nextDistance;
            }
            targetCamera.transform.position = newCameraPosition;

            Vector3 direction = (newCameraPosition - newTargetPosition) / nextDistance;
            yaw = Mathf.Repeat(Mathf.Atan2(-direction.x, -direction.z) * Mathf.Rad2Deg, 360f);
            pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg, minPitch, maxPitch);
            distance = nextDistance;
        }

        public void ResetView()
        {
            focusRequested = false;
            focusFollowTarget = null;
            focusPanOffset = Vector3.zero;
            distance = initialDistance;
            yaw = initialYaw;
            pitch = initialPitch;

            if (preserveScenePoseOnPlay && hasInitialScenePose && targetCamera != null && target != null)
            {
                target.localPosition = initialTargetLocalPosition;
                target.localRotation = initialTargetLocalRotation;
                targetCamera.transform.SetPositionAndRotation(target.position + initialCameraOffset, initialCameraWorldRotation);
                targetCamera.orthographicSize = initialOrthographicSize;
                return;
            }
            ApplyPose();
        }

        public void ApplyPose()
        {
            if (targetCamera == null || target == null) return;
            if (!IsFinite(distance) || !IsFinite(yaw) || !IsFinite(pitch)) return;
            if (!IsSafeTransformChain(target) || !IsSafeTransformChain(targetCamera.transform)) return;

            minDistance = IsFinite(minDistance) ? Mathf.Clamp(minDistance, 0.1f, 25f) : 1.2f;
            maxDistance = IsFinite(maxDistance) ? Mathf.Clamp(maxDistance, minDistance + 0.1f, 50f) : Mathf.Max(5.5f, minDistance + 0.1f);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            Vector3 targetPosition = target.position;
            if (!IsFinite(targetPosition) || MaxAbsComponent(targetPosition) > 10000f) return;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            if (!IsFinite(rotation)) return;
            Vector3 position = targetPosition + rotation * (Vector3.back * distance);
            if (!IsFinite(position) || MaxAbsComponent(position) > 10000f) return;

            targetCamera.nearClipPlane = IsFinite(targetCamera.nearClipPlane) ? Mathf.Clamp(targetCamera.nearClipPlane, 0.01f, 1f) : 0.05f;
            targetCamera.farClipPlane = IsFinite(targetCamera.farClipPlane) ? Mathf.Clamp(targetCamera.farClipPlane, targetCamera.nearClipPlane + 1f, 1000f) : 100f;
            targetCamera.transform.SetPositionAndRotation(position, rotation);
        }

        private static bool IsSafeTransformChain(Transform value)
        {
            Transform current = value;
            while (current != null)
            {
                if (!IsFinite(current.localPosition) || !IsFinite(current.localRotation) || !IsFinite(current.localScale)) return false;
                if (MaxAbsComponent(current.localPosition) > 10000f || MaxAbsComponent(current.localScale) > 1000f) return false;
                current = current.parent;
            }
            return true;
        }

        private static float MaxAbsComponent(Vector3 value) => Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector2 value) => IsFinite(value.x) && IsFinite(value.y);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        private static bool IsFinite(Quaternion value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
    }
}
