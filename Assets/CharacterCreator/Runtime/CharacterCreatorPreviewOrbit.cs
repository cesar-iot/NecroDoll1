using UnityEngine;
using UnityEngine.EventSystems;

namespace Project.CharacterCreator
{
    /// <summary>
    /// Put this on a transparent UGUI Image/RawImage covering the preview viewport.
    /// The user supplies the camera and the pivot (usually upper chest/head height).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterCreatorPreviewOrbit : MonoBehaviour, IDragHandler, IScrollHandler
    {
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Transform lookAtTarget;
        [SerializeField] private float distance = 3f;
        [SerializeField] private float minDistance = 1.2f;
        [SerializeField] private float maxDistance = 5f;
        [SerializeField] private float rotationSensitivity = 0.25f;
        [SerializeField] private float zoomSensitivity = 0.4f;
        [SerializeField] private float minPitch = -20f;
        [SerializeField] private float maxPitch = 55f;
        [SerializeField] private float initialYaw;
        [SerializeField] private float initialPitch = 10f;

        private float yaw;
        private float pitch;
        private bool warnedInvalidTarget;

        private void OnValidate()
        {
            SanitizeSettings();
        }

        private void OnEnable()
        {
            SanitizeSettings();
            yaw = initialYaw;
            pitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
            UpdateCameraPose();
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) && IsFinite(value.y) &&
                   IsFinite(value.z) && IsFinite(value.w);
        }

        private static bool IsReasonable(Vector3 value)
        {
            const float maximumMagnitude = 1000000f;
            return IsFinite(value) && Mathf.Abs(value.x) <= maximumMagnitude &&
                   Mathf.Abs(value.y) <= maximumMagnitude && Mathf.Abs(value.z) <= maximumMagnitude;
        }

        private static bool HasUsableScale(Vector3 scale)
        {
            const float minimumMagnitude = 0.000001f;
            return IsReasonable(scale) && Mathf.Abs(scale.x) >= minimumMagnitude &&
                   Mathf.Abs(scale.y) >= minimumMagnitude && Mathf.Abs(scale.z) >= minimumMagnitude;
        }

        private static bool IsSafeTransformChain(Transform target)
        {
            Transform current = target;
            while (current != null)
            {
                if (!IsReasonable(current.localPosition) || !HasUsableScale(current.localScale) ||
                    !IsFinite(current.localRotation) || !IsReasonable(current.position) ||
                    !IsReasonable(current.lossyScale))
                    return false;
                current = current.parent;
            }
            return true;
        }

        private void SanitizeSettings()
        {
            if (!IsFinite(minDistance) || minDistance < 0.05f || minDistance > 10000f) minDistance = 0.5f;
            if (!IsFinite(maxDistance) || maxDistance < minDistance + 0.05f || maxDistance > 10000f)
                maxDistance = Mathf.Max(5f, minDistance + 0.5f);
            if (!IsFinite(distance) || distance > 10000f) distance = Mathf.Clamp(3f, minDistance, maxDistance);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            if (!IsFinite(rotationSensitivity) || rotationSensitivity < 0f || rotationSensitivity > 10000f) rotationSensitivity = 0.25f;
            if (!IsFinite(zoomSensitivity) || zoomSensitivity < 0f || zoomSensitivity > 1000f) zoomSensitivity = 0.4f;
            if (!IsFinite(minPitch)) minPitch = -20f;
            minPitch = Mathf.Clamp(minPitch, -89f, 89f);
            if (!IsFinite(maxPitch)) maxPitch = 55f;
            maxPitch = Mathf.Clamp(maxPitch, minPitch, 89f);
            if (!IsFinite(initialYaw)) initialYaw = 0f;
            if (!IsFinite(initialPitch)) initialPitch = 10f;
            initialYaw = Mathf.Repeat(initialYaw, 360f);
            initialPitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            UpdateCameraPose();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null || !IsFinite(eventData.delta) || !IsFinite(rotationSensitivity)) return;
            float nextYaw = yaw + eventData.delta.x * rotationSensitivity;
            float nextPitch = pitch - eventData.delta.y * rotationSensitivity;
            if (!IsFinite(nextYaw) || !IsFinite(nextPitch)) return;
            yaw = Mathf.Repeat(nextYaw, 360f);
            pitch = Mathf.Clamp(nextPitch, minPitch, maxPitch);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (eventData == null || !IsFinite(eventData.scrollDelta) || !IsFinite(zoomSensitivity)) return;
            float nextDistance = distance - eventData.scrollDelta.y * zoomSensitivity;
            if (!IsFinite(nextDistance)) return;
            distance = Mathf.Clamp(nextDistance, minDistance, maxDistance);
        }

        public void ResetView()
        {
            SanitizeSettings();
            yaw = initialYaw;
            pitch = initialPitch;
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
            UpdateCameraPose();
        }

        private void UpdateCameraPose()
        {
            if (previewCamera == null || lookAtTarget == null) return;
            if (!IsSafeTransformChain(lookAtTarget) ||
                (previewCamera.transform.parent != null && !IsSafeTransformChain(previewCamera.transform.parent)) ||
                !HasUsableScale(previewCamera.transform.localScale) || !IsFinite(previewCamera.transform.localRotation) ||
                !IsReasonable(lookAtTarget.position) || !IsFinite(distance) || !IsFinite(yaw) || !IsFinite(pitch))
            {
                if (!warnedInvalidTarget)
                {
                    Debug.LogWarning("[Character Creator] Caméra de prévisualisation suspendue : Transform non fini, démesuré ou avec une échelle nulle. Vérifie Look At Target, la Preview Camera et leurs parents.", this);
                    warnedInvalidTarget = true;
                }
                return;
            }

            warnedInvalidTarget = false;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 offset = rotation * new Vector3(0f, 0f, -distance);
            Vector3 cameraPosition = lookAtTarget.position + offset;
            if (!IsFinite(cameraPosition)) return;

            previewCamera.transform.position = cameraPosition;
            previewCamera.transform.rotation = rotation;
        }
    }
}
